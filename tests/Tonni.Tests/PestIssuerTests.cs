using System.Data;
using System.Text;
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
    public async Task PestIssuerUsesTheFilialAndPreservesPreviouslyIssuedCertificates()
    {
        await using var db = Open("dedetizacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("dedetizacao")!;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var issuer = new PestIssuer(db, admin, audit, new EphemeralDataProtectionProvider());
        var previous = await issuer.GetAsync(ct);
        const string cpf = "12345678900";
        var fields = new PestIssuerDetails
        {
            Cnpj = "99.900.111/0001-22", LegalName = "Emitente fictício da matriz", TradeName = "Unidade de teste",
            Email = "emitente@example.invalid", Phone = "(31) 3555-0505", PostalCode = "30000-001",
            Street = "Rua fictícia", Number = "15", District = "Centro", City = "Belo Horizonte", State = "MG",
            LegalRepresentative = "Representante fictício", TechnicalLead = "Técnica fictícia", Registration = "RT081",
            SanitaryLicense = "LS-FICTICIA-081", SanitaryExpiry = new DateOnly(2030, 10, 15), EnvironmentalLicense = "LA-FICTICIA-082",
            ValidationUrl = "https://example.invalid/licencas", AuthenticityCode = "LIC-TESTE"
        };
        var input = new PestIssuerChange(fields, cpf, false, previous.Version);
        await Assert.ThrowsAsync<InvalidData>(() => issuer.SaveAsync(input with { Details = fields with { Registration = null } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => issuer.SaveAsync(input with { Details = fields with { ValidationUrl = "http://example.invalid/licencas" } }, ct));
        await issuer.SaveAsync(input, ct);

        var saved = await issuer.GetAsync(ct);
        Assert.True(saved.Configured && saved.HasRepresentativeCpf);
        Assert.Equal("99900111000122", saved.Details.Cnpj);
        Assert.Equal(previous.Version + 1, saved.Version);
        Assert.DoesNotContain(cpf, JsonSerializer.Serialize(saved));
        var stored = await db.Branches.AsNoTracking().Where(row => row.Id == admin.BranchId).Select(row => row.PestIssuerJson).SingleAsync(ct);
        Assert.NotNull(stored);
        Assert.DoesNotContain(cpf, stored);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => issuer.SaveAsync(input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => issuer.SaveAsync(new(fields with { LegalRepresentative = "Outra pessoa" }, null, false, saved.Version), ct));

        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício do emitente", null, "Rua fictícia", "", ""), ct);
        var work = new WorkService(db, admin, audit, product);
        var order = await work.CreateAsync(new NewWork("Ordem fictícia do emitente", client, admin.User.Id, PestMonitoring.Today.AddDays(4)), ct);
        var application = await PreparePestApplicationAsync(db, admin, audit, product, work, client);
        foreach (var stage in product.Stages)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage.Key, current.Next?.Key);
            var values = stage.Key == PestInventory.ApplicationStage ? application : Values(product.Slug, stage);
            await work.AdvanceAsync(order, new WorkAction(Guid.NewGuid(), current.Order.Version, stage.Key, values), false, ct);
            if (stage.Key == "certificados") break;
        }
        var source = (await work.GetAsync(order, false, ct)).History.Single(row => row.Stage == "certificados");
        var documents = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var certificate = new StageDocumentInput("certificado-servico", source.Id);
        var preview = Encoding.Latin1.GetString(await documents.PreviewAsync(order, certificate, ct));
        Assert.Contains("LS-FICTICIA-081", preview);
        Assert.Contains("15/10/2030", preview);
        Assert.Contains("RT081", preview);
        Assert.DoesNotContain(cpf, preview);
        var issued = await documents.IssueAsync(order, certificate, ct);
        var original = (await documents.DownloadAsync(order, issued.Id, ct)).Content;
        var contract = (await work.GetAsync(order, false, ct)).History.Single(row => row.Stage == "contratos");
        var contractPdf = await documents.PreviewAsync(order, new("contrato-servico", contract.Id), ct);
        Assert.Contains("LS-FICTICIA-081", Encoding.Latin1.GetString(contractPdf));

        var monitoring = new PestMonitoring(db, admin, audit, product, work);
        var area = await monitoring.SaveAssetAsync(null, new(client, null, null, PestMonitoring.Area, "Área fictícia de inspeção", "LAUDO-AREA", null), ct);
        var point = await monitoring.SaveAssetAsync(null, new(client, null, area, PestMonitoring.Point, "Ponto fictício de inspeção", "LAUDO-PONTO", null), ct);
        var inspection = await monitoring.SaveInspectionAsync(null, new(point, null, order, "Indício fictício", PestMonitoring.Today,
            PestMonitoring.EvidenceLevels[0], null, Operation: Guid.NewGuid()), ct);
        await monitoring.ChangeAsync(inspection, new(1, PestMonitoring.Registered, null), ct);
        var library = new PestDocuments(db, admin, audit, product, work, new(db, admin, audit, product, work, monitoring),
            new(db, admin, audit, product), new ArchiveTestStore(), new FileVerification(null, 0, false));
        var report = await library.SaveAsync(null, new(Guid.NewGuid(), order, PestDocuments.Report, PestDocuments.Generated, admin.User.Id,
            "Laudo fictício do serviço", inspection, null, null, null), ct);
        Assert.Contains("LS-FICTICIA-081", Encoding.Latin1.GetString((await library.PreviewAsync(report, ct)).Bytes));
        await library.RegisterAsync(report, 1, ct);
        var issuedReport = (await library.DownloadAsync(report, null, ct)).Bytes;
        Assert.DoesNotContain(cpf, Encoding.Latin1.GetString(issuedReport));
        await issuer.SaveAsync(new(fields with { SanitaryLicense = "LS-FICTICIA-092" }, null, true, saved.Version), ct);
        Assert.False((await issuer.GetAsync(ct)).HasRepresentativeCpf);
        Assert.Contains("LS-FICTICIA-092", Encoding.Latin1.GetString(await documents.PreviewAsync(order, certificate, ct)));
        Assert.Equal(original, (await documents.DownloadAsync(order, issued.Id, ct)).Content);
        Assert.Equal(issuedReport, (await library.DownloadAsync(report, null, ct)).Bytes);
        Assert.Equal(issued.Id, (await documents.IssueAsync(order, certificate, ct)).Id);

        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new PestIssuer(db, technician, new(db, technician), new EphemeralDataProtectionProvider());
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.GetAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(input, ct));
        var sibling = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherIssuer = new PestIssuer(db, other, new(db, other), new EphemeralDataProtectionProvider());
        Assert.NotEqual("LS-FICTICIA-092", (await otherIssuer.GetAsync(ct)).Details.SanitaryLicense);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var auditRecords = await db.Audit.AsNoTracking()
            .Where(row => row.EntityId == admin.BranchId && row.Action == "dedet.emitente_salvar").ToArrayAsync(ct);
        Assert.Equal(2, auditRecords.Length);
        Assert.All(auditRecords, record => Assert.Null(record.Detail));
        await transaction.RollbackAsync(ct);
    }
}
