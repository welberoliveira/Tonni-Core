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
    public async Task SstExposureDispatchReviewsAndQueuesEveryRevisionAtomically()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("sst")!;
        var ordinary = await SignIn(db, "admin");
        var clinician = await TestWithClinicalGrant(db, ordinary);
        var audit = new AccessService(db, clinician);
        var structure = new SstStructure(db, clinician, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, clinician, audit, storage, verifier);
        var templates = new DocumentTemplates(db, clinician, audit, product);
        var reports = new SstTechnicalReports(db, clinician, audit, new(db, clinician, audit, structure, storage, verifier), templates, verifier);
        var sources = new SstEsocialSources(db, clinician);
        var files = Directory.CreateTempSubdirectory("tonni-s2240-lote-");
        try
        {
            const string eventNamespace = "http://www.esocial.gov.br/schema/evt/evtExpRisco/v_S_01_03_00";
            const string cpf = "12345678909";
            var today = SstEsocialProfiles.Today;
            var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            var document = $"Q{stamp}00199";
            var employer = await new CompanyService(db, clinician, audit).AddClientAsync(new("Empregador de lote fictício " + stamp,
                document, "Endereço de teste", "", ""), ct);
            var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
                { Parent = employer, Name = "Estabelecimento fictício", Responsible = "Responsável fictício" }, ct);
            var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnico", Sector = "Operação" }, ct);
            var person = await structure.SaveAsync(SstStructure.Workers, null, new()
                { Parent = site, Role = role, Code = stamp, Name = "Pessoa de teste", Employment = "Próprio" }, ct);
            var group = await structure.SaveAsync(SstStructure.Groups, null, new()
                { Parent = site, Name = "GHE fictício", Environment = "Sala técnica", Roles = [role], Workers = [person] }, ct);
            await new SstPrevention(db, clinician, audit, product, storage, verifier).SaveAsync(SstPrevention.Risks, null,
                new() { Source = group, Name = "Ruído fictício", Category = "Físico", Control = "Barreira", Severity = 1, Probability = 1 }, ct);
            var professional = await relationships.SavePersonAsync(null, new("Responsável fictício", "Engenharia",
                "Registro " + stamp, "Segurança do trabalho", today.AddDays(20), employer, Operation: Guid.NewGuid()), ct);
            var model = await templates.SaveAsync(null, new("Modelo de teste " + stamp, "Relatório", "PPP", "Laudo de {{cliente}}", null), true, ct);
            var template = (await templates.GetAsync(model, 1, ct)).Revision!;
            var batchSchema = Path.Combine(files.FullName, "EnvioLoteEventos-v1_1_1.xsd");
            WriteSchema(batchSchema, "http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1");
            WriteSchema(Path.Combine(files.FullName, "evtExpRisco.xsd"), eventNamespace);
            var protect = new EphemeralDataProtectionProvider();
            var layouts = new SstEsocialEventXml(files.FullName);
            SstEsocialEvents Service(Access actor) => new(db, actor, new(db, actor), product, new(db, actor), layouts, protect, batchSchema);
            var events = Service(clinician);
            var profiles = new SstEsocialProfiles(db, clinician, audit, product);
            var profileId = await profiles.SaveAsync(null, new(Guid.NewGuid(), employer, IntegrationCatalog.Testing, document[..8], document,
                "ref-lote-s2240-" + stamp, "Representante fictício", today.AddDays(2)), ct);
            var profile = await db.SstEsocialProfiles.SingleAsync(row => row.Id == profileId, ct);
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Lote Ficticio S2240", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(5));
            var pfx = Path.Combine(files.FullName, "certificado-ficticio.pfx");
            File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pfx, stamp));
            var protocols = new Dictionary<string, string>();
            var execution = new SstEsocialExecution(_ => new(pfx, stamp, document), batchSchema, layouts, protect, (kind, value, _, _, id) =>
            {
                Assert.NotNull(id);
                var protocol = "1.2.202612.000000000000000000" + id[^1];
                if (kind == "esocial.envio")
                {
                    protocols.Add(id, protocol);
                    return Task.FromResult(new EsocialResult(protocol, "201", "Recepção fictícia"));
                }
                Assert.Equal(protocols[id], value);
                return Task.FromResult(Esocial.Result(FakeReturn(protocol, id, "201", "1.2.000000000000000002" + id[^1]), id));
            });
            var ready = execution.Inspect(profile, DateTimeOffset.UtcNow);
            Assert.Equal(SstEsocialProfiles.LocalReady, ready.Result);
            db.SstEsocialChecks.Add(new() { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, ProfileId = profileId,
                OperationId = Guid.NewGuid(), ActorId = clinician.User.Id, Actor = clinician.User.Name, ProfileVersion = profile.Version,
                Result = ready.Result, Fingerprint = ready.Fingerprint, CertificateExpiry = ready.Expires, Requested = DateTimeOffset.UtcNow,
                Finished = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);

            var first = await CreateAsync(today.AddDays(-10));
            var second = await CreateAsync(today.AddDays(-5));
            var ids = new[] { first, second };
            var send = new SstExposureDispatchInput(SstEsocialEvents.SendExposure, ids);
            await Assert.ThrowsAsync<AccessDenied>(() => Service(ordinary).PreviewExposureDispatchAsync(send, ct));
            await SignAsync(first, '1');
            var rejected = await events.PreviewExposureDispatchAsync(send, ct);
            Assert.Null(rejected.Token);
            Assert.Single(rejected.Rows, row => row.Error is not null && row.EventId == second);
            Assert.False(await db.SstEsocialEventRevisions.AnyAsync(row => ids.Contains(row.EventId) && row.SendJobId != null, ct));
            await SignAsync(second, '2');
            var stale = await events.PreviewExposureDispatchAsync(send, ct);
            Assert.NotNull(stale.Token);
            var secondDetail = await events.DetailAsync(second, ct);
            await events.ValidateXmlAsync(second, secondDetail.Version, (await events.SignedXmlAsync(second, 1, ct)).Xml, true, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.ConfirmExposureDispatchAsync(stale.Token, ct));
            Assert.False(await db.SstEsocialEventRevisions.AnyAsync(row => ids.Contains(row.EventId) && row.SendJobId != null, ct));
            var reviewed = await events.PreviewExposureDispatchAsync(send, ct);
            Assert.DoesNotContain(cpf, JsonSerializer.Serialize(reviewed));
            var sent = await events.ConfirmExposureDispatchAsync(reviewed.Token, ct);
            Assert.Equal(2, sent.Jobs.Count);
            Assert.Equal(sent.Jobs, (await events.ConfirmExposureDispatchAsync(reviewed.Token, ct)).Jobs);
            foreach (var item in sent.Jobs)
            {
                var job = await db.Jobs.SingleAsync(row => row.Id == item.JobId, ct);
                Assert.DoesNotContain(cpf, job.Payload);
                await execution.SendAsync(db, job, ct);
            }
            await db.SaveChangesAsync(ct);
            Assert.Equal(2, protocols.Count);
            var query = send with { Action = SstEsocialEvents.QueryExposure };
            var lookup = await events.PreviewExposureDispatchAsync(query, ct);
            Assert.NotNull(lookup.Token);
            Assert.All(lookup.Rows, row => Assert.Equal(SstEsocialEvents.Pending, row.Status));
            var queued = await events.ConfirmExposureDispatchAsync(lookup.Token, ct);
            Assert.Equal(2, queued.Jobs.Count);
            Assert.Null((await events.PreviewExposureDispatchAsync(query, ct)).Token);
            foreach (var item in queued.Jobs)
                await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == item.JobId, ct), ct);
            await db.SaveChangesAsync(ct);
            foreach (var id in ids) Assert.Equal(SstEsocialEvents.Accepted, (await events.DetailAsync(id, ct)).Row.Status);
            Assert.Equal(queued.Jobs, (await events.ConfirmExposureDispatchAsync(lookup.Token, ct)).Jobs);
            var sibling = clinician.Units.First(unit => unit.BranchId != clinician.BranchId);
            var outside = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
            await Assert.ThrowsAsync<MissingRecord>(() => Service(outside).ConfirmExposureDispatchAsync(lookup.Token, ct));

            async Task<Guid> CreateAsync(DateOnly day)
            {
                var report = await reports.SaveAsync(null, new()
                {
                    Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Ppp, Title = $"PPP fictício {day:dd/MM/yyyy}", Employer = employer,
                    Site = site, Group = group, Worker = person, Professional = professional, Template = template.Id, Day = today,
                    ExposureFrom = day, ExposureTo = today, Representative = "Representante de teste", Method = "Visita fictícia",
                    Conclusion = "Conclusão de teste"
                }, ct);
                var preview = await reports.PreviewAsync(report, ct);
                await reports.PublishAsync(report, new(Guid.NewGuid(), preview.Version, preview.Fingerprint, true), ct);
                return await events.SaveAsync(null, new(Guid.NewGuid(), SstEsocialSources.Exposure, employer, report, IntegrationCatalog.Testing, cpf), ct);
            }

            async Task SignAsync(Guid id, char ending)
            {
                var detail = await events.DetailAsync(id, ct);
                var xmlId = "ID1" + document[..12] + new string('0', 20) + ending;
                var unsigned = $"""
                    <eSocial xmlns="{eventNamespace}"><evtExpRisco Id="{xmlId}">
                    <ideEvento><indRetif>1</indRetif><tpAmb>2</tpAmb></ideEvento>
                    <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{document[..8]}</nrInsc></ideEmpregador>
                    <ideVinculo><cpfTrab>{cpf}</cpfTrab><matricula>{stamp}</matricula></ideVinculo>
                    <infoExpRisco><dtIniCondicao>{detail.Source.EventDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtIniCondicao></infoExpRisco>
                    </evtExpRisco></eSocial>
                    """;
                await events.ValidateXmlAsync(id, detail.Version, SignFixtureXml(key, certificate, unsigned), true, ct);
            }
        }
        finally
        {
            await transaction.RollbackAsync(ct);
            files.Delete(true);
        }
    }
}
