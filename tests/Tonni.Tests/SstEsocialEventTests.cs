using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text.Json;
using System.Xml;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task EsocialEventRetainsSignedRevisionAndCorrelatesOfficialReturnByEventId()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var cpf = "12345678909";
        var today = SstEsocialProfiles.Today;
        var day = today.AddDays(-2);
        var fullDocument = $"Q{stamp}00199";
        var directory = Directory.CreateTempSubdirectory("tonni-esocial-eventos-");
        try
        {
            var official = Environment.GetEnvironmentVariable("TONNI_TEST_ESOCIAL_XSD");
            var batchSchema = Path.Combine(official ?? directory.FullName, "EnvioLoteEventos-v1_1_1.xsd");
            if (official is null)
            {
                WriteSchema(Path.Combine(directory.FullName, "evtCAT.xsd"), "http://www.esocial.gov.br/schema/evt/evtCAT/v_S_01_03_00");
                WriteSchema(batchSchema, "http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1");
            }
            var layouts = new SstEsocialEventXml(official ?? directory.FullName);
            var protection = new EphemeralDataProtectionProvider();
            SstEsocialEvents Service(Access access) => new(db, access, new(db, access), product, new(db, access), layouts, protection, batchSchema);
            await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).ListAsync(new(), 1, false, ct));
            var admin = await TestWithClinicalGrant(db, ordinary);
            var audit = new AccessService(db, admin);
            var company = new CompanyService(db, admin, audit);
            var structure = new SstStructure(db, admin, audit, product);
            var profiles = new SstEsocialProfiles(db, admin, audit, product);
            var employer = await company.AddClientAsync(new("Empregador fictício de eventos " + stamp, fullDocument, "Endereço de teste", "", ""), ct);
            var otherEmployer = await company.AddClientAsync(new("Outro empregador " + stamp, null, "Endereço de teste", "", ""), ct);
            var site = await structure.SaveAsync(SstStructure.Establishments, null,
                new() { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Pessoa fictícia" }, ct);
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função fictícia", Sector = "Setor de teste" }, ct);
            var worker = await structure.SaveAsync(SstStructure.Workers, null,
                new() { Parent = site, Role = role, Name = "Trabalhador fictício", Code = stamp, Employment = "Próprio" }, ct);
            var accident = new SstAccident { CompanyId = admin.CompanyId, BranchId = admin.BranchId, EstablishmentId = site,
                WorkerId = worker, InvestigatorId = admin.User.Id, OperationId = Guid.NewGuid(), Number = 58901, Worker = "Trabalhador fictício",
                Registration = stamp, Employer = "Empregador fictício", Establishment = "Estabelecimento fictício", Investigator = "Investigador fictício",
                Occurred = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-3)), Status = SstAccidents.Closed };
            db.SstAccidents.Add(accident);
            await db.SaveChangesAsync(ct);
            var storage = new ArchiveTestStore();
            var verifier = new FileVerification(null, 0, false);
            SstAccidents Accidents(Access user)
            {
                var log = new AccessService(db, user);
                return new(db, new(db, user, log, product), new(db, user, log, product, storage, verifier), user, log, storage, verifier);
            }
            var investigation = Accidents(admin);
            var cats = new SstAccidentFilter(RecordCode.Format(accident.Number, "AC"), site, SstAccidents.Closed, false, day, day,
                SstAccidents.NoEsocialEvent, IntegrationCatalog.Testing, PageSize: 5);
            Assert.Equal(accident.Id, Assert.Single((await investigation.BrowseAsync(cats, 1, ct)).Rows).Record.Id);
            await Assert.ThrowsAsync<AccessDenied>(() => Accidents(ordinary).BrowseAsync(cats, 1, ct));
            Assert.Null((await Accidents(ordinary).ReadAsync(accident.Id, ct)).Esocial);
            var sources = new SstEsocialSources(db, admin);
            Assert.Equal(accident.Id, Assert.Single(await sources.OptionsAsync(SstEsocialSources.Accident, employer, "Trabalhador", null, ct)).Id);
            Assert.Empty(await sources.OptionsAsync(SstEsocialSources.Accident, otherEmployer, null, null, ct));
            var aso = await CheckMedicalSourceAsync(db, admin, product, sources, employer, site, worker, stamp, day, ct);
            var profileId = await profiles.SaveAsync(null, new(Guid.NewGuid(), employer, IntegrationCatalog.Testing, fullDocument[..8],
                fullDocument, "ref-evento-" + stamp, "Representante fictício", today.AddDays(2)), ct);
            var profile = await db.SstEsocialProfiles.SingleAsync(row => row.Id == profileId, ct);
            var pfx = Path.Combine(directory.FullName, "assinatura.pfx");
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Certificado Ficticio de Evento Tonni", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(20));
            File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pfx, stamp));

            const string protocol = "1.2.202612.0000000000000000001";
            const string receipt = "1.2.0000000000000000021";
            string? sentId = null;
            var executions = 0;
            var reject = true;
            var execution = new SstEsocialExecution(_ => new(pfx, stamp, fullDocument), batchSchema, layouts, protection,
                (kind, value, _, _, xmlId) =>
                {
                    executions++;
                    if (kind == "esocial.envio")
                    {
                        Assert.NotNull(xmlId);
                        sentId = xmlId;
                        Assert.Equal(xmlId, Esocial.Read(value).Descendants().Single(node => node.Name.LocalName == "evento").Attribute("Id")!.Value);
                        return Task.FromResult(new EsocialResult(protocol, "201", "Recepção de teste"));
                    }
                    Assert.Equal(protocol, value);
                    return Task.FromResult(Esocial.Result(FakeReturn(protocol, sentId!, reject ? "401" : "201", reject ? null : receipt), xmlId));
                });
            var ready = execution.Inspect(profile, DateTimeOffset.UtcNow);
            Assert.Equal(SstEsocialProfiles.LocalReady, ready.Result);
            db.SstEsocialChecks.Add(new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, ProfileId = profileId,
                OperationId = Guid.NewGuid(), ActorId = admin.User.Id, Actor = admin.User.Name, ProfileVersion = 1, Result = ready.Result,
                Fingerprint = ready.Fingerprint, CertificateExpiry = ready.Expires, Requested = DateTimeOffset.UtcNow, Finished = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            var events = Service(admin);
            SstAgenda Agenda(Access actor)
            {
                var security = new AccessService(db, actor);
                var hierarchy = new SstStructure(db, actor, security, product);
                var prevention = new SstPrevention(db, actor, security, product, storage, verifier);
                return new(db, hierarchy, prevention, new(db, hierarchy, prevention, actor, security, storage, verifier), actor, security, Service(actor));
            }
            var agenda = Agenda(admin);
            var agendaFilter = new SstAgendaFilter(Site: site, Kind: SstAgenda.EsocialDeadlineKind, From: day, To: today.AddMonths(2));
            var initialAgenda = await agenda.ObligationsAsync(agendaFilter, 1, 25, ct);
            var unprepared = Assert.Single(initialAgenda.Rows, row => row.EsocialPreparation?.SourceId == accident.Id);
            var accidentSource = await sources.ReadAsync(SstEsocialSources.Accident, accident.Id, ct);
            var catDeadline = SstEsocialDeadlines.Calculate(SstEsocialSources.Accident, accidentSource);
            Assert.Equal(catDeadline.Day, unprepared.Day);
            Assert.Null(unprepared.EsocialPreparation!.EventId);
            Assert.False(agenda.MayManageObligation(unprepared));
            Assert.Empty((await Agenda(ordinary).ObligationsAsync(agendaFilter, 1, 25, ct)).Rows);
            Assert.Contains(initialAgenda.Rows, row => row.EsocialPreparation?.SourceId == aso.Evidence && row.LegalReferenceDay == day);
            var medicalId = await events.SaveAsync(null, new(Guid.NewGuid(), SstEsocialSources.Medical, employer, aso.Evidence,
                IntegrationCatalog.Testing, cpf), ct);
            var medicalFilter = new EsocialEventFilter(Kind: SstEsocialSources.Medical, Employer: employer,
                Establishment: "estabelecimento ficticio", Worker: "trabalhador ficticio", Professional: "medico ficticio",
                ExamKind: "Periódico", From: day, Through: day, PageSize: 5);
            var medicalRow = Assert.Single((await events.ListAsync(medicalFilter, 1, false, ct)).Rows);
            Assert.Equal(medicalId, medicalRow.Id);
            Assert.Equal(aso.Professional, medicalRow.Origin!.Professional);
            Assert.Equal(day, medicalRow.Origin.Day);
            Assert.Equal(day.AddMonths(10), medicalRow.Origin.ValidUntil);
            Assert.Equal(SstEsocialDeadlines.Calculate(SstEsocialSources.Medical, aso), medicalRow.Deadline);
            Assert.DoesNotContain(cpf, JsonSerializer.Serialize(medicalRow));
            Assert.Empty((await events.ListAsync(medicalFilter with { ExamKind = "Admissional" }, 1, false, ct)).Rows);
            Assert.Empty((await events.ListAsync(medicalFilter with { From = null, Through = day.AddDays(-1) }, 1, false, ct)).Rows);
            Assert.Empty((await events.ListAsync(medicalFilter, 2, false, ct)).Rows);
            await Assert.ThrowsAsync<InvalidData>(() => events.ListAsync(medicalFilter with { Through = day.AddDays(-1) }, 1, false, ct));
            var input = new EsocialEventInput(Guid.NewGuid(), SstEsocialSources.Accident, employer, accident.Id, IntegrationCatalog.Testing, cpf);
            var preview = await events.PreviewAsync(null, input, ct);
            Assert.Equal(day, preview.Source.EventDay);
            Assert.Equal(catDeadline, preview.Deadline);
            Assert.Equal("***.***.***-09", preview.WorkerDocument);
            Assert.NotNull(preview.ReviewToken);
            await Assert.ThrowsAsync<InvalidData>(() => events.SaveAsync(null, input with { Employer = otherEmployer }, ct));
            var id = await events.SaveAsync(null, input with { WorkerDocument = null, ReviewToken = preview.ReviewToken }, ct);
            Assert.Equal(id, await events.SaveAsync(null, input, ct));
            Assert.Empty((await investigation.BrowseAsync(cats, 1, ct)).Rows);
            var matching = await investigation.BrowseAsync(cats with { EsocialStatus = SstEsocialEvents.Draft }, 1, ct);
            Assert.False(matching.HasNext);
            Assert.Equal(id, Assert.Single(Assert.Single(matching.Rows).Esocial!).Id);
            Assert.Empty((await investigation.BrowseAsync(cats with
            {
                EsocialStatus = SstEsocialEvents.Draft, EsocialEnvironment = IntegrationCatalog.Production
            }, 1, ct)).Rows);
            Assert.Equal(id, Assert.Single((await investigation.ReadAsync(accident.Id, ct)).Esocial!).Id);
            var detail = await events.DetailAsync(id, ct);
            Assert.Equal(SstEsocialEvents.Draft, detail.Row.Status);
            Assert.Equal(id, Assert.Single((await events.ListAsync(new(detail.Row.Code), 1, false, ct)).Rows).Id);
            Assert.Empty((await events.ListAsync(new(detail.Row.Code), 1, true, ct)).Rows);
            Assert.DoesNotContain(cpf, JsonSerializer.Serialize(detail));
            var edit = await events.EditAsync(id, ct);
            await events.SaveAsync(id, edit, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.SaveAsync(id, edit, ct));
            var version = (await events.DetailAsync(id, ct)).Version;
            var xmlId = "ID1" + fullDocument[..12] + new string('0', 20) + "1";
            var xml = SignCat(key, certificate, xmlId, fullDocument[..8], cpf, stamp, day);
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(id, version, xml.Replace("<tpAmb>2", "<tpAmb>1"), false, ct));
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(id, version, xml.Replace("<tpAcid>1", "<tpAcid>2"), false, ct));
            Assert.Equal(xmlId, (await events.ValidateXmlAsync(id, version, xml, false, ct)).XmlId);
            Assert.Equal(SstEsocialEvents.Draft, (await events.DetailAsync(id, ct)).Row.Status);
            await events.ValidateXmlAsync(id, version, xml, true, ct);
            var validated = await events.DetailAsync(id, ct);
            var stored = await db.SstEsocialEventRevisions.SingleAsync(row => row.EventId == id, ct);
            Assert.DoesNotContain("<evtCAT", stored.Xml);
            Assert.DoesNotContain(cpf, stored.WorkerDocument);
            Assert.Equal(SstEsocialEvents.Validated, validated.Row.Status);
            var signed = await events.SignedXmlAsync(id, 1, ct);
            Assert.Equal($"{validated.Row.Code}-revisao-1.xml", signed.Name);
            Assert.Equal(xmlId, (await events.ValidateXmlAsync(id, validated.Version, signed.Xml, false, ct)).XmlId);
            Assert.Equal(xml, signed.Xml);
            await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).SignedXmlAsync(id, 1, ct));
            Assert.True(validated.CanSend);
            await Assert.ThrowsAsync<InvalidData>(() => events.SendAsync(id, new(Guid.NewGuid(), validated.Version), ct));

            async Task<EsocialEventDetail> TransmitAsync(EsocialEventDetail current)
            {
                var send = new EsocialEventAction(Guid.NewGuid(), current.Version, true);
                var sendId = await events.SendAsync(id, send, ct);
                Assert.Equal(sendId, await events.SendAsync(id, send, ct));
                var job = await db.Jobs.SingleAsync(row => row.Id == sendId, ct);
                Assert.DoesNotContain(cpf, job.Payload);
                await execution.SendAsync(db, job, ct);
                await db.SaveChangesAsync(ct);
                var pending = await events.DetailAsync(id, ct);
                Assert.Equal(SstEsocialEvents.Pending, pending.Row.Status);
                Assert.Equal(protocol, pending.Row.Protocol);
                var query = new EsocialEventAction(Guid.NewGuid(), pending.Version, true);
                var queryId = await events.QueryAsync(id, query, ct);
                Assert.Equal(queryId, await events.QueryAsync(id, query, ct));
                var lookup = await db.Jobs.SingleAsync(row => row.Id == queryId, ct);
                await execution.SendAsync(db, lookup, ct);
                await db.SaveChangesAsync(ct);
                return await events.DetailAsync(id, ct);
            }

            var denied = await TransmitAsync(validated);
            Assert.Equal(SstEsocialEvents.Rejected, denied.Row.Status);
            Assert.Equal(2, executions);
            var revise = new EsocialEventAction(Guid.NewGuid(), denied.Version, true, "Correção fictícia após rejeição");
            Assert.Equal("", (await events.CorrectAsync(id, revise, false, ct)).PreviousReceipt);
            await events.CorrectAsync(id, revise, true, ct);
            var next = await events.DetailAsync(id, ct);
            Assert.Equal(2, next.Revisions.Count);
            Assert.Equal(SstEsocialEvents.Rejected, next.Revisions[1].Status);
            var renewedXmlId = xmlId[..^1] + "2";
            await events.ValidateXmlAsync(id, next.Version, SignCat(key, certificate, renewedXmlId, fullDocument[..8], cpf, stamp, day), true, ct);
            reject = false;
            var accepted = await TransmitAsync(await events.DetailAsync(id, ct));
            Assert.Equal(SstEsocialEvents.Accepted, accepted.Row.Status);
            Assert.Equal(receipt, accepted.Revisions[0].Receipt);
            Assert.Equal(4, executions);
            var rectify = new EsocialEventAction(Guid.NewGuid(), accepted.Version, true, "Retificação fictícia");
            Assert.Equal(receipt, (await events.CorrectAsync(id, rectify, false, ct)).PreviousReceipt);
            await events.CorrectAsync(id, rectify, true, ct);
            var revised = await events.DetailAsync(id, ct);
            Assert.Equal(3, revised.Revisions.Count);
            Assert.Equal(receipt, revised.Revisions[0].PreviousReceipt);
            Assert.Equal(id, Assert.Single((await events.ListAsync(new(revised.Row.Code), 1, true, ct)).Rows).Id);
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(id, revised.Version,
                SignCat(key, certificate, xmlId[..^1] + "3", fullDocument[..8], cpf, stamp, day), true, ct));
            var newXmlId = xmlId[..^1] + "3";
            var unsigned = UnsignedCat(newXmlId, fullDocument[..8], cpf, stamp, day, receipt);
            var sign = new EsocialEventAction(Guid.NewGuid(), revised.Version, true);
            await Assert.ThrowsAsync<InvalidData>(() => events.QueueSignatureAsync(id, sign with { Confirmed = false }, unsigned, ct));
            await Assert.ThrowsAsync<InvalidData>(() => events.QueueSignatureAsync(id, sign, xml, ct));
            await Assert.ThrowsAsync<InvalidData>(() => events.QueueSignatureAsync(id, sign, unsigned.Replace(cpf, "98765432100"), ct));
            await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).QueueSignatureAsync(id, sign, unsigned, ct));
            Assert.True(revised.CanSign);
            var jobId = await events.QueueSignatureAsync(id, sign, unsigned, ct);
            Assert.Equal(jobId, await events.QueueSignatureAsync(id, sign, unsigned, ct));
            var signing = await events.DetailAsync(id, ct);
            Assert.True(signing.Signing);
            Assert.False(signing.CanSend);
            Assert.False(signing.CanSign);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.QueueSignatureAsync(id, new(Guid.NewGuid(), signing.Version, true), unsigned, ct));
            // Exercise the processor inside the app transaction, with the outbox write reserved for the worker account.
            Task<QueuedJob> ReadJobAsync() => db.Jobs.AsNoTracking().SingleAsync(row => row.Id == jobId, ct);
            var changedJob = await ReadJobAsync();
            var unavailableCertificate = new SstEsocialExecution(_ => new(null, null, fullDocument), batchSchema, layouts, protection);
            await unavailableCertificate.ProcessSignatureAsync(db, changedJob, ct);
            Assert.NotNull(changedJob.Failed);
            Assert.Equal(nameof(EsocialProfileChanged), changedJob.LastError);

            var signatureJob = await ReadJobAsync();
            Assert.DoesNotContain(cpf, signatureJob.Payload);
            Assert.DoesNotContain("evtCAT", signatureJob.Payload);
            await execution.ProcessSignatureAsync(db, signatureJob, ct);
            await execution.ProcessSignatureAsync(db, signatureJob, ct);
            Assert.NotNull(signatureJob.Done);
            Assert.Null(signatureJob.Failed);
            Assert.Equal(1, signatureJob.Attempts);
            Assert.DoesNotContain(cpf, signatureJob.Payload);
            Assert.Equal(4, executions);
            await db.SaveChangesAsync(ct);
            var signedRevised = await events.SignedXmlAsync(id, 3, ct);
            Assert.Equal(SignCat(key, certificate, newXmlId, fullDocument[..8], cpf, stamp, day, receipt), signedRevised.Xml);
            var staleJob = await ReadJobAsync();
            await execution.ProcessSignatureAsync(db, staleJob, ct);
            Assert.NotNull(staleJob.Failed);
            Assert.Equal(nameof(EsocialProfileChanged), staleJob.LastError);

            var stillOpen = Assert.Single((await agenda.ObligationsAsync(agendaFilter, 1, 25, ct)).Rows,
                row => row.EsocialPreparation?.SourceId == accident.Id);
            Assert.Null(stillOpen.EsocialPreparation!.EventId);
            var production = await events.SaveAsync(null, input with { Operation = Guid.NewGuid(), Environment = IntegrationCatalog.Production }, ct);
            var productionDraft = Assert.Single((await agenda.ObligationsAsync(agendaFilter, 1, 25, ct)).Rows,
                row => row.EsocialPreparation?.SourceId == accident.Id);
            Assert.Equal(production, productionDraft.EsocialPreparation!.EventId);
            var productionRevision = await db.SstEsocialEventRevisions.SingleAsync(row => row.EventId == production, ct);
            productionRevision.Status = SstEsocialEvents.Accepted;
            productionRevision.Receipt = receipt;
            await db.SaveChangesAsync(ct);
            Assert.DoesNotContain((await agenda.ObligationsAsync(agendaFilter, 1, 25, ct)).Rows,
                row => row.EsocialPreparation?.SourceId == accident.Id);
            var resolvedDeadline = Assert.Single((await agenda.ObligationsAsync(agendaFilter with { Status = SstAgenda.RecentlyResolved }, 1, 25, ct)).Rows,
                row => row.EsocialPreparation?.SourceId == accident.Id);
            Assert.Equal(production, resolvedDeadline.Id);
            Assert.Equal(SstAgenda.Held, resolvedDeadline.Status);

            await investigation.SetActiveAsync(accident.Id, accident.Version, false, ct);
            var match = cats with { EsocialStatus = null, EsocialEnvironment = null };
            Assert.Empty((await investigation.BrowseAsync(match, 1, ct)).Rows);
            var archivedFeeds = Assert.Single((await investigation.BrowseAsync(match with { IncludeArchived = true }, 1, ct)).Rows).Esocial!;
            Assert.Equal(new[] { id, production }.Order(), archivedFeeds.Select(row => row.Id).Order());
            var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
            var other = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
            Assert.Empty((await Accidents(other).BrowseAsync(match with { IncludeArchived = true }, 1, ct)).Rows);
            await Assert.ThrowsAsync<MissingRecord>(() => Service(other).DetailAsync(id, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => Service(other).SignedXmlAsync(id, 1, ct));
            Assert.Empty((await Agenda(other).ObligationsAsync(agendaFilter, 1, 25, ct)).Rows);
            await transaction.RollbackAsync(ct);
        }
        finally
        {
            foreach (var file in new[] { "assinatura.pfx", "evtCAT.xsd", "EnvioLoteEventos-v1_1_1.xsd" })
                File.Delete(Path.Combine(directory.FullName, file));
            directory.Delete();
        }
    }

    private static async Task<EsocialSource> CheckMedicalSourceAsync(TonniDb db, Access admin, Product product, SstEsocialSources sources, Guid employer,
        Guid site, Guid worker, string registration, DateOnly day, CancellationToken ct)
    {
        var work = new WorkService(db, admin, new(db, admin), product);
        var order = await work.CreateAsync(new("Ordem fictícia com ASO", employer, admin.User.Id, SstEsocialProfiles.Today.AddDays(1)), ct);
        var doctor = new SstProfessional { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OperationId = Guid.NewGuid(), Number = 58601,
            Name = "Médico fictício", Category = SstClinicalGrant.ClinicalCategory, Credential = "CRM/MG 1234", Scope = "Teste" };
        var stage = new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "aso", Clinical = true, ResultVersion = 3, Created = DateTimeOffset.UtcNow,
            Values = JsonSerializer.Serialize(new Dictionary<string, string> { ["emissao"] = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }) };
        var document = new IssuedStageDocument { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, EventId = stage.Id,
            Kind = "aso", Name = "ASO fictício emitido", AuthorId = admin.User.Id, Author = admin.User.Name, Issued = DateTimeOffset.UtcNow };
        var exam = new SstExam { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, WorkerId = worker, EstablishmentId = site,
            ProfessionalId = doctor.Id, RecorderId = admin.User.Id, OperationId = Guid.NewGuid(), Number = 58601, Worker = "Trabalhador fictício",
            Registration = registration, Establishment = "Estabelecimento fictício", Professional = doctor.Name, Kind = "Periódico",
            Day = day, Status = SstExams.Scheduled };
        db.AddRange(doctor, stage, document, exam);
        await db.SaveChangesAsync(ct);
        Assert.Empty(await sources.OptionsAsync(SstEsocialSources.Medical, employer, null, null, ct));
        exam.Status = SstExams.Performed;
        exam.PerformedOn = day;
        await db.SaveChangesAsync(ct);
        Assert.Equal(document.Id, Assert.Single(await sources.OptionsAsync(SstEsocialSources.Medical, employer, "Ordem fictícia", null, ct)).Id);
        var asoSource = await sources.ReadAsync(SstEsocialSources.Medical, document.Id, ct);
        Assert.Equal(order, asoSource.Order);
        Assert.Equal(day, asoSource.EventDay);
        Assert.Equal(registration, asoSource.Registration);
        Assert.Null(asoSource.ValidUntil);
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(stage.Values)!;
        fields[StageDocumentCatalog.AsoValidityField] = day.AddMonths(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var renewal = new WorkEvent { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, ActorId = admin.User.Id,
            OperationId = Guid.NewGuid(), Stage = "aso", Clinical = true, ResultVersion = 4, Created = DateTimeOffset.UtcNow,
            Values = JsonSerializer.Serialize(fields) };
        var renewed = new IssuedStageDocument { CompanyId = admin.CompanyId, BranchId = admin.BranchId, OrderId = order, EventId = renewal.Id,
            Kind = "aso", Name = "ASO fictício renovado", AuthorId = admin.User.Id, Author = admin.User.Name, Issued = DateTimeOffset.UtcNow };
        db.AddRange(renewal, renewed);
        await db.SaveChangesAsync(ct);
        Assert.Null((await sources.ReadAsync(SstEsocialSources.Medical, document.Id, ct)).ValidUntil);
        return await sources.ReadAsync(SstEsocialSources.Medical, renewed.Id, ct);
    }

    private static string UnsignedCat(string id, string employer, string cpf, string registration, DateOnly day, string? receipt = null)
    {
        var date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var revision = receipt is null ? "<indRetif>1</indRetif>" : $"<indRetif>2</indRetif><nrRecibo>{receipt}</nrRecibo>";
        return $"""
            <eSocial xmlns="http://www.esocial.gov.br/schema/evt/evtCAT/v_S_01_03_00"><evtCAT Id="{id}">
            <ideEvento>{revision}<tpAmb>2</tpAmb><procEmi>1</procEmi><verProc>TonniTeste</verProc></ideEvento>
            <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{employer}</nrInsc></ideEmpregador>
            <ideVinculo><cpfTrab>{cpf}</cpfTrab><matricula>{registration}</matricula></ideVinculo>
            <cat><dtAcid>{date}</dtAcid><tpAcid>1</tpAcid><tpCat>1</tpCat><indCatObito>N</indCatObito><indComunPolicia>N</indComunPolicia>
            <codSitGeradora>200016300</codSitGeradora><iniciatCAT>1</iniciatCAT><localAcidente><tpLocal>9</tpLocal>
            <dscLograd>Rua Ficticia</dscLograd><nrLograd>10</nrLograd></localAcidente><parteAtingida><codParteAting>753070000</codParteAting>
            <lateralidade>0</lateralidade></parteAtingida><agenteCausador><codAgntCausador>302010100</codAgntCausador></agenteCausador>
            <atestado><dtAtendimento>{date}</dtAtendimento><hrAtendimento>1200</hrAtendimento><indInternacao>N</indInternacao>
            <durTrat>1</durTrat><indAfast>N</indAfast><dscLesao>702010000</dscLesao><codCID>S60</codCID>
            <emitente><nmEmit>Pessoa Ficticia</nmEmit><ideOC>1</ideOC><nrOC>1234</nrOC><ufOC>MG</ufOC></emitente></atestado></cat>
            </evtCAT></eSocial>
            """;
    }

    private static string SignCat(RSA key, X509Certificate2 certificate, string id, string employer, string cpf, string registration,
        DateOnly day, string? receipt = null) =>
        SignFixtureXml(key, certificate, UnsignedCat(id, employer, cpf, registration, day, receipt));

    private static string SignFixtureXml(RSA key, X509Certificate2 certificate, string unsigned)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        document.LoadXml(unsigned);
        var signer = new SignedXml(document) { SigningKey = key, KeyInfo = new KeyInfo() };
        signer.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signer.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        var reference = new Reference("") { DigestMethod = SignedXml.XmlDsigSHA256Url };
        reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        reference.AddTransform(new XmlDsigC14NTransform());
        signer.AddReference(reference);
        signer.KeyInfo.AddClause(new KeyInfoX509Data(certificate));
        signer.ComputeSignature();
        document.DocumentElement!.AppendChild(document.ImportNode(signer.GetXml(), true));
        return document.OuterXml;
    }

    private static void WriteSchema(string path, string ns) => File.WriteAllText(path,
        $"<xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema' targetNamespace='{ns}'><xs:element name='eSocial' type='xs:anyType'/></xs:schema>");

    private static string FakeReturn(string protocol, string id, string code, string? receipt) => $"""
        <eSocial><retornoProcessamentoLoteEventos><status><cdResposta>201</cdResposta></status><dadosRecepcaoLote><protocoloEnvio>{protocol}</protocoloEnvio>
        </dadosRecepcaoLote><retornoEventos><evento Id="outro"><retornoEvento><eSocial><retornoEvento><processamento><cdResposta>201</cdResposta>
        </processamento></retornoEvento></eSocial></retornoEvento></evento><evento Id="{id}"><retornoEvento><eSocial><retornoEvento><processamento>
        <cdResposta>{code}</cdResposta><ocorrencias><ocorrencia><codigo>999</codigo><descricao>Ocorrência fictícia</descricao></ocorrencia></ocorrencias>
        </processamento>{(receipt is null ? "" : $"<recibo><nrRecibo>{receipt}</nrRecibo></recibo>")}</retornoEvento></eSocial></retornoEvento></evento>
        </retornoEventos></retornoProcessamentoLoteEventos></eSocial>
        """;
}
