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
    public async Task SstAccidentKeepsItsClassificationAndConfinesS2230ToTheLinkedRegisteredAbsence()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var ordinary = await SignIn(db, "admin");
        var clinician = await TestWithClinicalGrant(db, ordinary);
        var audit = new AccessService(db, clinician);
        var directory = new SstStructure(db, clinician, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var keys = new EphemeralDataProtectionProvider();
        SstAccidents Accidents(Access actor) => new(db, new(db, actor, new(db, actor), product),
            new(db, actor, new(db, actor), product, storage, verifier), actor, new(db, actor), storage, verifier);
        var accidents = Accidents(clinician);
        var encounters = new SstEncounters(db, clinician, audit, directory, new(db, clinician, audit, product), storage, verifier, keys);
        var certificates = new SstCertificates(db, clinician, audit, directory, encounters, storage, verifier);
        var today = SstEsocialProfiles.Today;
        var day = today.AddDays(-5);
        var start = day.AddDays(1);
        var end = day.AddDays(4);
        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var taxId = $"Q{stamp}00199";
        var employer = await new CompanyService(db, clinician, audit).AddClientAsync(new("Empregador de acidente " + stamp, taxId,
            "Rua fictícia", "", ""), ct);
        var site = await directory.SaveAsync(SstStructure.Establishments, null, new()
            { Parent = employer, Name = "Oficina fictícia", Responsible = "Responsável fictício" }, ct);
        var role = await directory.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Técnico", Sector = "Operação" }, ct);
        var worker = await directory.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Code = stamp, Name = "Pessoa fictícia", Employment = "Próprio" }, ct);
        var otherWorker = await directory.SaveAsync(SstStructure.Workers, null, new()
            { Parent = site, Role = role, Code = stamp + "-2", Name = "Outra pessoa fictícia", Employment = "Próprio" }, ct);
        var investigation = new SstAccidentInput(site, worker, null, clinician.User.Id,
            new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-3)), "Ocorrência fictícia", "", SstAccidents.Open,
            Operation: Guid.NewGuid(), AccidentType: "Trajeto");
        var accident = await accidents.SaveAsync(null, investigation, null, ct);
        var initial = await accidents.ReadAsync(accident, ct);
        Assert.Equal("Trajeto", initial.Record.AccidentType);
        Assert.NotNull(initial.Record.LastChangedAt);
        Assert.Single((await accidents.BrowseAsync(new(initial.Code, site, null, false, AccidentType: "Trajeto"), 1, ct)).Rows);
        Assert.Empty((await accidents.BrowseAsync(new(initial.Code, site, null, false, AccidentType: "Típico"), 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => accidents.SaveAsync(accident,
            investigation with { AccidentType = "Incidente", Version = 1 }, null, ct));

        var absence = new SstCertificateInput(worker, null, SstCertificates.Kinds[0], start, end, start, "Médico fictício", true,
            "Z00", "Classificação reservada", ConfirmRegistration: true);
        var confirmed = await certificates.SaveAsync(null, absence, null, ct);
        var draft = await certificates.SaveAsync(null, absence with { ConfirmRegistration = false }, null, ct);
        var different = await certificates.SaveAsync(null, absence with { Worker = otherWorker }, null, ct);
        Assert.Equal(confirmed, Assert.Single(await accidents.AbsenceCandidatesAsync(accident, null, ct)).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => Accidents(ordinary).SetAbsenceAsync(accident, confirmed, 1, true, ct));
        Assert.Null((await Accidents(ordinary).ReadAsync(accident, ct)).Absences);
        await Assert.ThrowsAsync<InvalidData>(() => accidents.SetAbsenceAsync(accident, draft, 1, true, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => accidents.SetAbsenceAsync(accident, different, 1, true, ct));
        await accidents.SetAbsenceAsync(accident, confirmed, 1, true, ct);
        await accidents.SetAbsenceAsync(accident, confirmed, 1, true, ct);
        Assert.Equal(2, Assert.Single((await accidents.ReadAsync(accident, ct)).Absences!).Version);
        await Assert.ThrowsAsync<InvalidData>(() => accidents.SaveAsync(accident,
            investigation with { Occurred = investigation.Occurred!.Value.AddDays(3), Version = 1 }, null, ct));
        await accidents.SaveAsync(accident, investigation with { Status = SstAccidents.Investigating, Version = 1, AccidentType = null }, null, ct);
        await accidents.SaveAsync(accident, investigation with { Status = SstAccidents.Closed, Version = 2, Findings = "Apuração fictícia" }, null, ct);
        Assert.Equal("Trajeto", (await accidents.DraftAsync(accident, true, ct))!.AccidentType);

        var scratch = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "esocial-fixtures", "s2230-" + stamp));
        var schema = Path.Combine(scratch.FullName, "EnvioLoteEventos-v1_1_1.xsd");
        var eventSchema = Path.Combine(scratch.FullName, "evtAfastTemp.xsd");
        var catSchema = Path.Combine(scratch.FullName, "evtCAT.xsd");
        var pfx = Path.Combine(scratch.FullName, "certificado-ficticio.pfx");
        string[] dependencies = ["tipos.xsd", "xmldsig-core-schema.xsd"];
        try
        {
            const string ns = "http://www.esocial.gov.br/schema/evt/evtAfastTemp/v_S_01_03_00";
            const string cpf = "12345678909";
            WriteSchema(schema, "http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1");
            var official = Environment.GetEnvironmentVariable("TONNI_TEST_S2230_XSD");
            if (string.IsNullOrEmpty(official)) WriteSchema(eventSchema, ns);
            else
            {
                File.Copy(Path.Combine(official, "evtAfastTemp.xsd"), eventSchema);
                foreach (var dependency in dependencies)
                    File.Copy(Path.Combine(official, dependency), Path.Combine(scratch.FullName, dependency));
            }
            WriteSchema(catSchema, "http://www.esocial.gov.br/schema/evt/evtCAT/v_S_01_03_00");
            var sources = new SstEsocialSources(db, clinician);
            var layouts = new SstEsocialEventXml(scratch.FullName);
            var events = new SstEsocialEvents(db, clinician, audit, product, sources, layouts, keys, schema);
            var profiles = new SstEsocialProfiles(db, clinician, audit, product);
            var profileId = await profiles.SaveAsync(null, new(Guid.NewGuid(), employer, IntegrationCatalog.Testing, taxId[..8], taxId,
                "ref-s2230-" + stamp, "Representante fictício", today.AddDays(2)), ct);
            var profile = await db.SstEsocialProfiles.SingleAsync(row => row.Id == profileId, ct);
            Assert.Equal(confirmed, Assert.Single(await sources.OptionsAsync(SstEsocialSources.Absence, employer, null, null, ct)).Id);
            await Assert.ThrowsAsync<MissingRecord>(() => sources.ReadAsync(SstEsocialSources.Absence, different, ct));
            var id = await events.SaveAsync(null, new(Guid.NewGuid(), SstEsocialSources.Absence, employer, confirmed, IntegrationCatalog.Testing, cpf), ct);
            await Assert.ThrowsAsync<InvalidData>(() => events.BeginAbsenceEndAsync(id, ct));
            var duplicate = await certificates.SaveAsync(null, absence with { EndsOn = end.AddDays(1) }, null, ct);
            await accidents.SetAbsenceAsync(accident, duplicate, 1, true, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.SaveAsync(null,
                new(Guid.NewGuid(), SstEsocialSources.Absence, employer, duplicate, IntegrationCatalog.Testing, cpf), ct));
            await accidents.SetAbsenceAsync(accident, duplicate, 2, false, ct);
            var cat = await events.SaveAsync(null, new(Guid.NewGuid(), SstEsocialSources.Accident, employer, accident, IntegrationCatalog.Testing, cpf), ct);
            Assert.Equal(end, (await events.DetailAsync(id, ct)).Source.AbsenceThrough);
            Assert.Equal(id, Assert.Single(Assert.Single((await accidents.ReadAsync(accident, ct)).Absences!).Events).Id);
            await Assert.ThrowsAsync<InvalidData>(() => accidents.SetAbsenceAsync(accident, confirmed, 2, false, ct));
            var protectedDetail = JsonSerializer.Serialize(await accidents.ReadAsync(accident, ct));
            Assert.DoesNotContain(cpf, protectedDetail);
            Assert.DoesNotContain("Classificação reservada", protectedDetail);

            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Teste Ficticio S2230", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(5));
            File.WriteAllBytes(pfx, certificate.Export(X509ContentType.Pfx, stamp));
            var xmlId = "ID1" + taxId[..12] + new string('0', 20) + "8";
            var catId = "ID1" + taxId[..12] + new string('0', 20) + "9";
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(cat, 1, SignCat(key, certificate, catId, taxId[..8], cpf, stamp, day), true, ct));
            var validCat = UnsignedCat(catId, taxId[..8], cpf, stamp, day).Replace("<tpAcid>1</tpAcid>", "<tpAcid>3</tpAcid>", StringComparison.Ordinal);
            await events.ValidateXmlAsync(cat, 1, SignFixtureXml(key, certificate, validCat), true, ct);
            var packet = $"""
                <eSocial xmlns="{ns}"><evtAfastTemp Id="{xmlId}"><ideEvento><indRetif>1</indRetif><tpAmb>2</tpAmb><procEmi>1</procEmi><verProc>TonniTeste</verProc></ideEvento>
                <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{taxId[..8]}</nrInsc></ideEmpregador>
                <ideVinculo><cpfTrab>{cpf}</cpfTrab><matricula>{stamp}</matricula></ideVinculo>
                <infoAfastamento><iniAfastamento><dtIniAfast>{start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtIniAfast>
                <codMotAfast>01</codMotAfast></iniAfastamento><fimAfastamento><dtTermAfast>{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtTermAfast>
                </fimAfastamento></infoAfastamento></evtAfastTemp></eSocial>
                """;
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(id, 1, SignFixtureXml(key, certificate,
                packet.Replace("<codMotAfast>01", "<codMotAfast>03", StringComparison.Ordinal)), true, ct));
            await events.ValidateXmlAsync(id, 1, SignFixtureXml(key, certificate, packet), false, ct);
            var endingGroup = $"<fimAfastamento><dtTermAfast>{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtTermAfast>\n</fimAfastamento>";
            var startPacket = packet.ReplaceLineEndings("\n").Replace(endingGroup, "", StringComparison.Ordinal);
            Assert.DoesNotContain("fimAfastamento", startPacket);
            await events.ValidateXmlAsync(id, 1, SignFixtureXml(key, certificate, startPacket), true, ct);
            const string protocol = "1.2.202612.0000000000000000008";
            const string endProtocol = "1.2.202612.0000000000000000009";
            const string startReceipt = "1.2.0000000000000000028";
            const string endReceipt = "1.2.0000000000000000029";
            var endXmlId = "ID1" + taxId[..12] + new string('0', 19) + "10";
            var execution = new SstEsocialExecution(_ => new(pfx, stamp, taxId), schema, layouts, keys, (kind, payload, _, _, identifier) =>
            {
                Assert.Contains(identifier, new[] { xmlId, endXmlId });
                var closing = identifier == endXmlId;
                var responseProtocol = closing ? endProtocol : protocol;
                if (kind == "esocial.envio")
                {
                    Assert.Contains("evtAfastTemp", payload);
                    if (closing) Assert.DoesNotContain("iniAfastamento", payload);
                    return Task.FromResult(new EsocialResult(responseProtocol, "201", "Recepção fictícia"));
                }
                Assert.Equal(responseProtocol, payload);
                return Task.FromResult(Esocial.Result(FakeReturn(responseProtocol, identifier!, "201", closing ? endReceipt : startReceipt), identifier!));
            });
            var ready = execution.Inspect(profile, DateTimeOffset.UtcNow);
            Assert.Equal(SstEsocialProfiles.LocalReady, ready.Result);
            db.SstEsocialChecks.Add(new() { CompanyId = clinician.CompanyId, BranchId = clinician.BranchId, ProfileId = profileId,
                ProfileVersion = profile.Version, ActorId = clinician.User.Id, Actor = clinician.User.Name, OperationId = Guid.NewGuid(),
                Result = ready.Result, Fingerprint = ready.Fingerprint, CertificateExpiry = ready.Expires,
                Requested = DateTimeOffset.UtcNow, Finished = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            var job = await events.SendAsync(id, new(Guid.NewGuid(), (await events.DetailAsync(id, ct)).Version, true), ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.BeginAbsenceEndAsync(id, ct));
            await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == job, ct), ct);
            await db.SaveChangesAsync(ct);
            job = await events.QueryAsync(id, new(Guid.NewGuid(), (await events.DetailAsync(id, ct)).Version, true), ct);
            await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == job, ct), ct);
            await db.SaveChangesAsync(ct);
            Assert.Equal(SstEsocialEvents.Accepted, Assert.Single(Assert.Single((await accidents.ReadAsync(accident, ct)).Absences!).Events).Status);
            Assert.True((await events.DetailAsync(id, ct)).MayPrepareAbsenceEnd);
            var closingInput = await events.BeginAbsenceEndAsync(id, ct);
            Assert.Equal(end, closingInput.AbsenceEndOn);
            Assert.Null(closingInput.WorkerDocument);
            await Assert.ThrowsAsync<InvalidData>(() => events.PreviewAsync(null, closingInput with { AbsenceEndOn = start.AddDays(-1) }, ct));
            var preview = await events.PreviewAsync(null, closingInput, ct);
            Assert.Equal(startReceipt, preview.Source.AbsenceEnding!.StartReceipt);
            Assert.Equal(end.AddDays(1), preview.Deadline?.ReferenceDay);
            Assert.Empty(preview.PreviousReceipt);
            Assert.DoesNotContain(cpf, JsonSerializer.Serialize(preview));
            var reviewed = closingInput with { ReviewToken = preview.ReviewToken };
            await Assert.ThrowsAsync<InvalidData>(() => events.SaveAsync(null, reviewed with { AbsenceEndOn = end.AddDays(1) }, ct));
            var newPreview = await events.PreviewAsync(null, reviewed with { AbsenceEndOn = end.AddDays(-1) }, ct);
            Assert.Equal(end.AddDays(-1), newPreview.Source.AbsenceEnding!.Day);
            var closingId = await events.SaveAsync(null, reviewed, ct);
            Assert.NotEqual(id, closingId);
            Assert.Equal(closingId, await events.SaveAsync(null, reviewed, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.SaveAsync(null, closingInput with { Operation = Guid.NewGuid() }, ct));
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<ConcurrentEdit>(() => events.BeginAbsenceEndAsync(id, ct));
            Assert.Equal(closingId, (await events.DetailAsync(id, ct)).AbsenceEndId);
            Assert.Equal(end, (await events.EditAsync(closingId, ct)).AbsenceEndOn);
            Assert.Equal(end, (await events.DetailAsync(closingId, ct)).Row.AbsenceEndOn);

            var closingPacket = $"""
                <eSocial xmlns="{ns}"><evtAfastTemp Id="{endXmlId}"><ideEvento><indRetif>1</indRetif><tpAmb>2</tpAmb><procEmi>1</procEmi><verProc>TonniTeste</verProc></ideEvento>
                <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{taxId[..8]}</nrInsc></ideEmpregador>
                <ideVinculo><cpfTrab>{cpf}</cpfTrab><matricula>{stamp}</matricula></ideVinculo>
                <infoAfastamento><fimAfastamento><dtTermAfast>{end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</dtTermAfast></fimAfastamento></infoAfastamento></evtAfastTemp></eSocial>
                """;
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(closingId, 1, SignFixtureXml(key, certificate, packet), false, ct));
            var wrongEnd = closingPacket.Replace(end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal);
            await Assert.ThrowsAsync<InvalidData>(() => events.ValidateXmlAsync(closingId, 1, SignFixtureXml(key, certificate, wrongEnd), false, ct));
            await events.ValidateXmlAsync(closingId, 1, SignFixtureXml(key, certificate, closingPacket), true, ct);
            job = await events.SendAsync(closingId, new(Guid.NewGuid(), (await events.DetailAsync(closingId, ct)).Version, true), ct);
            await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == job, ct), ct);
            await db.SaveChangesAsync(ct);
            job = await events.QueryAsync(closingId, new(Guid.NewGuid(), (await events.DetailAsync(closingId, ct)).Version, true), ct);
            await execution.SendAsync(db, await db.Jobs.SingleAsync(row => row.Id == job, ct), ct);
            await db.SaveChangesAsync(ct);
            var close = await events.DetailAsync(closingId, ct);
            Assert.Equal(SstEsocialEvents.Accepted, close.Row.Status);
            Assert.Equal(endReceipt, close.Revisions[0].Receipt);
            Assert.Equal(endProtocol, close.Revisions[0].Protocol);
            Assert.Equal(startReceipt, (await events.DetailAsync(id, ct)).Revisions[0].Receipt);
            Assert.Equal(end, Assert.Single(Assert.Single((await accidents.ReadAsync(accident, ct)).Absences!).Events,
                item => item.Id == closingId).AbsenceEndOn);
            Assert.Equal(end, Assert.Single((await events.ListAsync(new(Kind: SstEsocialSources.Absence, Employer: employer), 1, true, ct)).Rows,
                item => item.Id == closingId).AbsenceEndOn);
            var correction = await events.CorrectAsync(closingId, new(Guid.NewGuid(), close.Version, true, "Conferir data de encerramento"), true, ct);
            Assert.Equal(endReceipt, correction.PreviousReceipt);
            Assert.Equal(startReceipt, correction.Source.AbsenceEnding!.StartReceipt);
            var rectified = (await events.DetailAsync(closingId, ct));
            Assert.Equal(endReceipt, rectified.Revisions[0].PreviousReceipt);
            Assert.Equal(endReceipt, rectified.Revisions[1].Receipt);
            var sibling = clinician.Units.First(unit => unit.BranchId != clinician.BranchId);
            var outside = await TestWithClinicalGrant(db, await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId));
            await Assert.ThrowsAsync<MissingRecord>(() => Accidents(outside).AbsenceCandidatesAsync(accident, null, ct));
            SstEsocialEvents EventsAs(Access actor) => new(db, actor, new(db, actor), product, new(db, actor), layouts, keys, schema);
            await Assert.ThrowsAsync<AccessDenied>(() => EventsAs(ordinary).BeginAbsenceEndAsync(id, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => EventsAs(outside).DetailAsync(closingId, ct));
        }
        finally
        {
            await transaction.RollbackAsync(ct);
            File.Delete(pfx);
            File.Delete(schema);
            File.Delete(eventSchema);
            File.Delete(catSchema);
            foreach (var dependency in dependencies) File.Delete(Path.Combine(scratch.FullName, dependency));
            scratch.Delete();
        }
    }
}
