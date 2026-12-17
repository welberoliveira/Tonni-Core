using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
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
    public async Task SstMedicalDispatchConfirmsOnlyReviewedAsosAcrossTheFilteredPages()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var clinician = await TestWithClinicalGrant(db, ordinary);
        var audit = new AccessService(db, clinician);
        var company = new CompanyService(db, clinician, audit);
        var structure = new SstStructure(db, clinician, audit, product);
        var work = new WorkService(db, clinician, audit, product);
        var profiles = new SstEsocialProfiles(db, clinician, audit, product);
        const string eventNamespace = "http://www.esocial.gov.br/schema/evt/evtMonit/v_S_01_03_00";
        const string cpf = "12345678909";
        var today = SstEsocialProfiles.Today;
        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var group = $"Grupo fictício {stamp}";
        var documentNumber = $"Q{stamp}00199";
        var employer = await company.AddClientAsync(new("Empregador de ASO fictício " + stamp, documentNumber, "Rua de teste", "", "", group), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Responsável fictício" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Oficina" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Code = stamp, Name = "Trabalhadora fictícia", Employment = "Próprio" }, ct);
        var doctor = new SstProfessional { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, OperationId = Guid.NewGuid(),
            Number = 59801, Name = "Médica fictícia", Category = SstClinicalGrant.ClinicalCategory, Credential = "CRM/MG 4321", Scope = "Teste" };
        db.Add(doctor);
        await db.SaveChangesAsync(ct);

        // Write test inputs beside the test artifacts. The workspace invocation places all artifacts on E:.
        var scratch = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "esocial-fixtures", "s2220-" + stamp));
        var schema = Path.Combine(scratch.FullName, "EnvioLoteEventos-v1_1_1.xsd");
        var eventSchema = Path.Combine(scratch.FullName, "evtMonit.xsd");
        var pfx = Path.Combine(scratch.FullName, "certificado-ficticio.pfx");
        try
        {
            WriteSchema(schema, "http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1");
            WriteSchema(eventSchema, eventNamespace);
            var protection = new EphemeralDataProtectionProvider();
            var layouts = new SstEsocialEventXml(scratch.FullName);
            SstEsocialEvents Service(Access actor) => new(db, actor, new(db, actor), product, new(db, actor), layouts, protection, schema);
            var service = Service(clinician);
            var profileId = await profiles.SaveAsync(null, new(Guid.NewGuid(), employer, IntegrationCatalog.Testing, documentNumber[..8], documentNumber,
                "ref-s2220-" + stamp, "Representante fictício", today.AddDays(2)), ct);
            var profile = await db.SstEsocialProfiles.SingleAsync(row => row.Id == profileId, ct);

            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Lote Ficticio S2220", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(5));
            File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pfx, stamp));
            var submitted = new Dictionary<string, string>();
            var execution = new SstEsocialExecution(_ => new(pfx, stamp, documentNumber), schema, layouts, protection, (kind, value, _, _, id) =>
            {
                Assert.NotNull(id);
                var protocol = "1.2.202612.000000000000000000" + id[^1];
                if (kind == "esocial.envio")
                {
                    submitted.Add(id, protocol);
                    return Task.FromResult(new EsocialResult(protocol, "201", "Recepção fictícia"));
                }
                Assert.Equal(submitted[id], value);
                return Task.FromResult(Esocial.Result(FakeReturn(protocol, id, "201", "1.2.000000000000000002" + id[^1]), id));
            });
            var ready = execution.Inspect(profile, DateTimeOffset.UtcNow);
            Assert.Equal(SstEsocialProfiles.LocalReady, ready.Result);
            db.SstEsocialChecks.Add(new() { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, ProfileId = profileId,
                ProfileVersion = profile.Version, ActorId = clinician.User.Id, Actor = clinician.User.Name, OperationId = Guid.NewGuid(),
                Result = ready.Result, Fingerprint = ready.Fingerprint, CertificateExpiry = ready.Expires,
                Requested = DateTimeOffset.UtcNow, Finished = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);

            var ids = new List<Guid>();
            var signed = new List<string>();
            for (var index = 1; index <= 7; index++)
            {
                var day = index == 7 ? today.AddDays(-20) : today.AddDays(-1);
                var source = await AsoAsync(index, day);
                var id = await service.SaveAsync(null, new(Guid.NewGuid(), SstEsocialSources.Medical, employer, source, IntegrationCatalog.Testing, cpf), ct);
                var xmlId = "ID1" + documentNumber[..12] + new string('0', 20) + index.ToString(CultureInfo.InvariantCulture);
                var packet = $"""
                    <eSocial xmlns="{eventNamespace}"><evtMonit Id="{xmlId}">
                    <ideEvento><indRetif>1</indRetif><tpAmb>2</tpAmb></ideEvento>
                    <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{documentNumber[..8]}</nrInsc></ideEmpregador>
                    <ideVinculo><cpfTrab>{cpf}</cpfTrab><matricula>{stamp}</matricula></ideVinculo>
                    <exMedOcup><aso><dtAso>{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtAso></aso></exMedOcup>
                    </evtMonit></eSocial>
                    """;
                var xml = SignFixtureXml(key, certificate, packet);
                await service.ValidateXmlAsync(id, 1, xml, true, ct);
                ids.Add(id);
                signed.Add(xml);
            }

            var filter = new EsocialEventFilter(Kind: SstEsocialSources.Medical, Worker: "Trabalhadora fictícia", Professional: "Médica",
                ExamKind: "Periódico", From: today.AddDays(-2), Through: today, EmployerGroup: group, PageSize: 5);
            var listing = await service.ListAsync(filter, 1, false, ct);
            Assert.Equal(5, listing.Rows.Count);
            Assert.True(listing.HasNext);
            Assert.Empty((await service.ListAsync(filter with { EmployerGroup = "Outro grupo" }, 1, false, ct)).Rows);
            var send = new SstMedicalDispatchInput(SstEsocialEvents.SendExposure, null, filter);
            await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).PreviewMedicalDispatchAsync(send, ct));
            await Assert.ThrowsAsync<InvalidData>(() => service.PreviewMedicalDispatchAsync(send with
                { Filter = filter with { Environment = IntegrationCatalog.Production } }, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => service.PreviewExposureDispatchAsync(new(SstEsocialEvents.SendExposure, [ids[0]]), ct));

            var stale = await service.PreviewMedicalDispatchAsync(send, ct);
            Assert.NotNull(stale.Token);
            Assert.Equal(ids.Take(6), stale.Rows.Select(row => row.EventId));
            Assert.DoesNotContain(cpf, JsonSerializer.Serialize(stale));
            await Assert.ThrowsAsync<InvalidData>(() => service.ConfirmExposureDispatchAsync(stale.Token, ct));
            var eventVersion = (await service.DetailAsync(ids[1], ct)).Version;
            await service.ValidateXmlAsync(ids[1], eventVersion, signed[1], true, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => service.ConfirmMedicalDispatchAsync(stale.Token, ct));
            Assert.False(await db.SstEsocialEventRevisions.AnyAsync(row => ids.Contains(row.EventId) && row.SendJobId != null, ct));

            var preview = await service.PreviewMedicalDispatchAsync(send, ct);
            var sent = await service.ConfirmMedicalDispatchAsync(preview.Token, ct);
            Assert.Equal(ids.Take(6), sent.Jobs.Select(row => row.EventId));
            Assert.Equal(sent.Jobs, (await service.ConfirmMedicalDispatchAsync(preview.Token, ct)).Jobs);
            foreach (var item in sent.Jobs)
            {
                var job = await db.Jobs.SingleAsync(row => row.Id == item.JobId, ct);
                Assert.DoesNotContain(cpf, job.Payload);
                await execution.SendAsync(db, job, ct);
            }
            await db.SaveChangesAsync(ct);
            Assert.Equal(6, submitted.Count);
            Assert.Equal(SstEsocialEvents.Validated, (await service.DetailAsync(ids[^1], ct)).Row.Status);

            var queries = await service.PreviewMedicalDispatchAsync(send with { Action = SstEsocialEvents.QueryExposure }, ct);
            Assert.All(queries.Rows, row => Assert.Equal(SstEsocialEvents.Pending, row.Status));
            var jobs = await service.ConfirmMedicalDispatchAsync(queries.Token, ct);
            foreach (var item in jobs.Jobs)
                await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == item.JobId, ct), ct);
            await db.SaveChangesAsync(ct);
            foreach (var id in ids.Take(6)) Assert.Equal(SstEsocialEvents.Accepted, (await service.DetailAsync(id, ct)).Row.Status);
            var sibling = clinician.Units.First(unit => unit.BranchId != clinician.BranchId);
            var elsewhere = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
            await Assert.ThrowsAsync<MissingRecord>(() => Service(elsewhere).ConfirmMedicalDispatchAsync(queries.Token, ct));
        }
        finally
        {
            await transaction.RollbackAsync(ct);
            File.Delete(pfx);
            File.Delete(eventSchema);
            File.Delete(schema);
            scratch.Delete();
        }

        async Task<Guid> AsoAsync(int index, DateOnly day)
        {
            var order = await work.CreateAsync(new($"Ordem fictícia com ASO {index}", employer, clinician.User.Id, today.AddDays(1)), ct);
            var stage = new WorkEvent { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, OrderId = order,
                ActorId = clinician.User.Id, OperationId = Guid.NewGuid(), Stage = "aso", Clinical = true, ResultVersion = 3, Created = DateTimeOffset.UtcNow,
                Values = JsonSerializer.Serialize(new Dictionary<string, string> { ["emissao"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }) };
            var document = new IssuedStageDocument { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, OrderId = order,
                EventId = stage.Id, Kind = "aso", Name = "ASO fictício emitido", AuthorId = clinician.User.Id, Author = clinician.User.Name,
                Issued = DateTimeOffset.UtcNow };
            var exam = new SstExam { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, OrderId = order, WorkerId = worker,
                EstablishmentId = site, ProfessionalId = doctor.Id, RecorderId = clinician.User.Id, OperationId = Guid.NewGuid(),
                Number = (ushort)(59800 + index), Worker = "Trabalhadora fictícia", Registration = stamp, Establishment = "Estabelecimento fictício",
                Professional = doctor.Name, Kind = "Periódico", Day = day, PerformedOn = day, Status = SstExams.Performed };
            db.AddRange(stage, document, exam);
            await db.SaveChangesAsync(ct);
            return document.Id;
        }
    }
}
