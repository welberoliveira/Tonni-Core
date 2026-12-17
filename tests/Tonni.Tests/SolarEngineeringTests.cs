using System.Data;
using System.IO.Compression;
using System.Xml.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed class SolarCompanyExportFactAttribute : FactAttribute
{
    public SolarCompanyExportFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")))
            Skip = "Configure a conexão administrativa do MySQL de testes para verificar a geração e o download na mesma transação.";
    }
}

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SolarEngineeringVerifiesSourcesAndPreservesTheSelectedSizingThroughTheOrder()
    {
        await using var db = Open("energia-solar");
        await VerifySolarEngineeringAsync(db, checkExport: false);
    }

    [SolarCompanyExportFact]
    public async Task SolarCompanyExportPreservesBusinessFilesAndEnforcesItsScopeUntilExpiration()
    {
        var database = Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), database).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, Products.Find("energia-solar")!);
        await VerifySolarEngineeringAsync(db, checkExport: true);
    }

    private static async Task VerifySolarEngineeringAsync(TonniDb db, bool checkExport)
    {
        var product = Products.Find("energia-solar")!;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var sales = new SolarSales(db, admin, audit, product, work, company, new FileVerification(null, 3310, false));
        using var handler = new SolarRadiationHandler();
        using var http = new HttpClient(handler);
        var protection = new EphemeralDataProtectionProvider();
        var verification = new FileVerification(null, 3310, false);
        var engineering = new SolarEngineering(db, admin, audit, product, work, new ExternalEstimates(http, admin, product, null), protection, verification);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        var review = new ApprovalRule(Guid.NewGuid(), "Revisão do aceite", "aceite", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null);
        var installationReview = review with { Id = Guid.NewGuid(), Name = "Revisão da instalação", Stage = "instalacao" };
        var connectionReview = review with { Id = Guid.NewGuid(), Name = "Revisão da homologação", Stage = "homologacao" };
        var deliveryReview = review with { Id = Guid.NewGuid(), Name = "Revisão da entrega", Stage = "entrega" };
        await work.ConfigureAsync(new(new() { ["aceite"] = new(null, [], false, [review]),
            ["instalacao"] = new(null, [], false, [installationReview]), ["homologacao"] = new(null, [], false, [connectionReview]),
            ["entrega"] = new(null, [], false, [deliveryReview]) }, product.CaseName), ct);
        Account? reviewerAccount = null;

        var itemInput = new SolarCatalogInput(Guid.NewGuid(), SolarEngineering.Module, "Módulo " + stamp, "Fabricante fictício",
            "Modelo 550", "Distribuidor fictício", 550, 2.5m, 440);
        var module = await engineering.SaveItemAsync(null, itemInput, ct);
        Assert.Equal(module, await engineering.SaveItemAsync(null, itemInput with { PowerWatts = 550 }, ct));
        Assert.Equal(440, (await engineering.ReadItemAsync(module, ct)).Price);
        Assert.Equal(module, Assert.Single((await engineering.ListItemsAsync(stamp, SolarEngineering.Module, false, 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveItemAsync(null, itemInput with { Operation = Guid.NewGuid(),
            Category = SolarEngineering.Service }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveItemAsync(module, itemInput with { Version = 0 }, ct));

        var solarInput = new SolarResourceInput(Guid.NewGuid(), "Ponto fictício " + stamp, SolarEngineering.Pvgis, null, null,
            -19.9208m, -43.9378m, 18, 0, 14, null, null, null);
        await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveSourceAsync(null, solarInput, null, ct));
        var preview = await engineering.PreviewSourceAsync(null, solarInput, ct);
        Assert.Equal(1537.65m, preview.Values.SpecificYield);
        Assert.Equal(2029.32m, preview.Values.Irradiation);
        Assert.Contains("PVGIS-SARAH3", preview.Values.SourceVersion);
        Assert.Equal(2005, preview.Values.DataFromYear);
        Assert.Equal("re.jrc.ec.europa.eu", handler.Request?.Host);
        Assert.Contains("angle=18.00&aspect=-180.00", handler.Request!.Query);
        await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveSourceAsync(null, solarInput with { Azimuth = 90 }, preview.Proof, ct));
        var pvgis = await engineering.SaveSourceAsync(null, solarInput, preview.Proof, ct);
        Assert.Equal(pvgis, await engineering.SaveSourceAsync(null, solarInput, null, ct));
        Assert.Equal(1, handler.Calls);
        var sourceInput = solarInput with { Operation = Guid.NewGuid(), Provider = SolarEngineering.Manual,
            SourceVersion = "Exemplo local 2026", Note = "Geração líquida de referência para teste.", SpecificYield = 1400,
            Irradiation = 1600, ReferenceDay = today };
        var source = await engineering.SaveSourceAsync(null, sourceInput, null, ct);

        var client = await company.AddClientAsync(new("Cliente dimensionamento " + stamp, null, "Endereço de teste", "", ""), ct);
        var unit = await sales.SaveUnitAsync(null, new(Guid.NewGuid(), client, "UT" + stamp, "Unidade " + stamp, "Distribuidora fictícia",
            "Rua fictícia, 10", "Belo Horizonte", "MG", "Comércio"), null, ct);
        var premise = await sales.SavePremiseAsync(null, new(Guid.NewGuid(), unit, "Premissa " + stamp, 840, 0.97m,
            today.AddDays(-40), today.AddDays(-10), today.AddDays(-10), 100), null, ct);
        await sales.SetPremiseStateAsync(premise, 1, "conferir", ct);
        var opportunity = await sales.SaveOpportunityAsync(null, new(Guid.NewGuid(), unit, "Engenharia " + stamp,
            "Indicação", null, null, admin.User.Id, today.AddDays(3), null), ct);
        var order = await sales.OpenWorkAsync(opportunity, 1, premise, today.AddDays(5), ct);
        await Advance("oportunidades", []);
        await Advance("consumo", []);

        var input = new SolarSizingInput(Guid.NewGuid(), order, "Cenário " + stamp, module, source, 40, null);
        var size = await engineering.PreviewSizingAsync(null, input, ct);
        Assert.Equal(14, size.RequiredModules);
        Assert.Equal(16, size.AreaLimit);
        Assert.Equal(35, size.AreaUsed);
        Assert.Equal(7.7m, size.PowerKwp);
        Assert.Equal(10780, size.AnnualKwh);
        Assert.Equal(898.33m, size.MonthlyKwh);
        var first = await engineering.SaveSizingAsync(null, input, ct);
        Assert.Equal(first, await engineering.SaveSizingAsync(null, input, ct));
        var limited = input with { Operation = Guid.NewGuid(), Name = "Área parcial " + stamp, AvailableArea = 30 };
        await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewSizingAsync(null, limited with { ModuleCount = 13 }, ct));
        var second = await engineering.SaveSizingAsync(null, limited, ct);
        Assert.Equal(9240, (await engineering.ReadSizingAsync(second, ct)).Snapshot.AnnualKwh);
        await engineering.UpdateSizingAsync(first, 1, "conferir", ct);
        await engineering.UpdateSizingAsync(second, 1, "conferir", ct);
        var compare = new SolarComparisonInput(Guid.NewGuid(), order, "Comparativo " + stamp, 5, null, 0, 0, "Simulação de teste.",
            [new(first, 32400, 500), new(second, 24000, 420)]);
        await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewComparisonAsync(null, compare with { Options = [new(first, 1, 0), new(first, 2, 0)] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewComparisonAsync(null, compare with { Options = [new(first, 1, 0), new(Guid.NewGuid(), 2, 0)] }, ct));
        var forecast = await engineering.PreviewComparisonAsync(null, compare, ct);
        Assert.Equal(10080, forecast.Options[0].FirstYearCompensated);
        Assert.Equal(814.80m, forecast.Options[0].MonthlyEconomy);
        Assert.Equal(13988, forecast.Options[0].TotalBalance);
        Assert.Equal(4, forecast.Options[0].ReturnYear);
        Assert.Equal(3, forecast.Options[1].ReturnYear);
        var growing = await engineering.PreviewComparisonAsync(null, compare with { Years = 2, TariffOverride = 1, TariffChange = 10, Degradation = 10 }, ct);
        Assert.Equal(-12647.80m, growing.Options[0].TotalBalance);
        Assert.Null(growing.Options[0].ReturnYear);
        Assert.Contains(await engineering.ComparisonOrdersAsync(ct), row => row.Id == order);
        var comparison = await engineering.SaveComparisonAsync(null, compare, ct);
        Assert.Equal(comparison, await engineering.SaveComparisonAsync(null, compare, ct));
        Assert.Equal(comparison, Assert.Single((await engineering.ListComparisonsAsync(order, stamp, false, 1, ct)).Rows).Id);
        await engineering.UpdateComparisonAsync(comparison, 1, "conferir", null, ct);
        await engineering.UpdateComparisonAsync(comparison, 2, "vincular", second, ct);
        Assert.True((await engineering.ReadSizingAsync(second, ct)).Selected);
        Assert.Equal(24000, (await work.GetAsync(order, false, ct)).SolarSource!.Comparison!.Investment);
        await engineering.UpdateSizingAsync(first, 2, "selecionar", ct);
        Assert.False((await engineering.ReadSizingAsync(second, ct)).Selected);
        Assert.False((await engineering.ReadComparisonAsync(comparison, ct)).Selected);
        await engineering.SaveItemAsync(module, itemInput with { Version = 1, PowerWatts = 580 }, ct);
        await engineering.SetSourceActiveAsync(source, 1, false, ct);
        Assert.Equal(550, (await engineering.ReadSizingAsync(first, ct)).Snapshot.Module.PowerWatts);
        await Advance("dimensionamento", new() { ["potencia"] = "99", ["geracao"] = "99", ["fonte"] = "Tentativa de alteração" });
        var registered = (await work.GetAsync(order, false, ct)).History.Single(row => row.Stage == "dimensionamento");
        Assert.Contains("10780", registered.Values);
        Assert.Contains((await engineering.ReadSizingAsync(first, ct)).Code, registered.Values);
        Assert.DoesNotContain("Tentativa de alteração", registered.Values);
        await Assert.ThrowsAsync<InvalidData>(() => engineering.UpdateSizingAsync(second, 4, "selecionar", ct));
        await Assert.ThrowsAsync<InvalidData>(() => engineering.UpdateComparisonAsync(comparison, 4, "vincular", second, ct));
        await engineering.UpdateComparisonAsync(comparison, 4, "vincular", first, ct);
        var linkedComparison = await engineering.ReadComparisonAsync(comparison, ct);
        Assert.Equal(first, linkedComparison.Chosen);
        Assert.Equal(forecast.Options, linkedComparison.Snapshot.Options);
        Assert.Contains(linkedComparison.Code, Encoding.Latin1.GetString((await engineering.ComparisonPdfAsync(comparison, ct)).Content));
        var (approvedLayout, publishedProposal, acceptedOffer, projectId) = await VerifyLayout();
        var (installedTask, installedPhoto) = await VerifyInstallation();
        var (technicalDocument, connectionId, connectionProof, handoverId) = await VerifyTechnicalDocumentsAsync();
        if (checkExport)
        {
            await VerifyCompanyExportAsync();
            await VerifyPublicLinksDuringClosureAsync(publishedProposal, handoverId);
        }

        var branch = admin.Units.First(row => row.Active && row.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outsiderAudit = new AccessService(db, outsider);
        var outsiderServices = new SolarEngineering(db, outsider, outsiderAudit, product, new WorkService(db, outsider, outsiderAudit, product),
            new ExternalEstimates(http, outsider, product, null), protection, verification);
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadSizingAsync(first, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadItemAsync(module, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadSourceAsync(pvgis, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadLayoutAsync(approvedLayout, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.DownloadPlanAsync(approvedLayout, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadComparisonAsync(comparison, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadProposalAsync(publishedProposal, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ProposalShareAsync(publishedProposal, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadAcceptanceAsync(acceptedOffer, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.AcceptanceProofAsync(acceptedOffer, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadProjectAsync(projectId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadInstallationTaskAsync(installedTask, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.DownloadInstallationPhotoAsync(installedTask, installedPhoto, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ListInstallationAsync(projectId, today, today, null, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadTechnicalDocumentAsync(technicalDocument, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.TechnicalDocumentFileAsync(technicalDocument, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ListTechnicalDocumentsAsync(projectId, null, null, null, 1, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadConnectionAsync(connectionId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ConnectionFileAsync(connectionId, connectionProof, ct));
        Assert.Empty((await outsiderServices.ListConnectionsAsync(null, stamp, null, 1, ct)).Rows);
        Assert.Empty((await outsiderServices.ListHandoversAsync(null, stamp, false, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.ReadHandoverAsync(handoverId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.HandoverProofAsync(handoverId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.PreviewHandoverAsync(handoverId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.HandoverShareAsync(handoverId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderServices.HandoverShareCodeAsync(handoverId, ct));
        Assert.Null((await outsiderServices.HandoverTermSettingsAsync(ct)).Template);

        async Task VerifyPublicLinksDuringClosureAsync(Guid proposal, Guid handover)
        {
            var publicProposal = await engineering.ProposalShareAsync(proposal, ct);
            if (!publicProposal.HasLink || publicProposal.RevokedAt.HasValue)
                await engineering.ChangeProposalShareAsync(proposal, publicProposal.Version, "gerar", ct);
            var proposalCode = await engineering.ProposalShareCodeAsync(proposal, ct);
            var publicTerm = await engineering.HandoverShareAsync(handover, ct);
            await engineering.ChangeHandoverShareAsync(handover, publicTerm.Version, "gerar", ct);
            var termCode = await engineering.HandoverShareCodeAsync(handover, ct);
            Assert.NotNull(await engineering.OpenPublicProposalAsync(proposalCode, ct));
            Assert.NotNull(await engineering.OpenPublicHandoverAsync(termCode, ct));

            var matrix = await SignIn(db, "admin", admin.CompanyId,
                admin.Units.Single(row => row.CompanyId == admin.CompanyId && row.IsHeadquarters).BranchId);
            var lifecycle = new SolarCompanyLifecycle(db, matrix, new(db, matrix), TimeProvider.System);
            var initial = await lifecycle.ReadAsync(ct);
            await lifecycle.CloseAsync(initial.Version, "ENCERRAR", ct);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicProposalAsync(proposalCode, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicHandoverAsync(termCode, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicProposalAsync(proposalCode, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicHandoverAsync(termCode, ct));

            var suspended = await SignIn(db, "admin", admin.CompanyId, matrix.BranchId);
            var recovery = new SolarCompanyLifecycle(db, suspended, new(db, suspended), TimeProvider.System);
            var closed = Assert.Single(await recovery.ListSuspendedAsync(ct), row => row.Company == matrix.CompanyId);
            await recovery.RestoreAsync(closed.Company, closed.Version, ct);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            Assert.Equal(publicProposal.ProposalCode, (await engineering.OpenPublicProposalAsync(proposalCode, ct)).Code);
            Assert.Equal(publicTerm.Code, (await engineering.OpenPublicHandoverAsync(termCode, ct)).Code);
        }

        async Task VerifyCompanyExportAsync()
        {
            var matrix = await SignIn(db, "admin", admin.CompanyId, admin.Units.Single(row => row.CompanyId == admin.CompanyId && row.IsHeadquarters).BranchId);
            var stampClock = new ExportTestClock(DateTimeOffset.UtcNow);
            SolarCompanyExports Service(Access scope) => new(db, scope, new AccessService(db, scope), protection, stampClock);
            var service = Service(matrix);
            var archived = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Histórico solar " + stamp, "Contagem", ct);
            var historicalScope = await SignIn(db, "admin", matrix.CompanyId, archived);
            var historicalClient = "=1+1 " + stamp;
            await new CompanyService(db, historicalScope, new(db, historicalScope)).AddClientAsync(new(historicalClient, null,
                "Rua de teste arquivada", "", ""), ct);
            await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
            matrix = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
            await new CompanyService(db, matrix, new(db, matrix)).SetBranchActiveAsync(archived, false, 1, ct);

            var distinctCompany = matrix.Units.First(unit => unit.CompanyId != matrix.CompanyId && unit.IsHeadquarters && unit.Administrator);
            var outside = await SignIn(db, "admin", distinctCompany.CompanyId, distinctCompany.BranchId);
            var unrelated = "Fora do ZIP " + stamp;
            await new CompanyService(db, outside, new(db, outside)).AddClientAsync(new(unrelated, null, "Rua externa", "", ""), ct);
            Assert.Empty((await Service(outside).ReadAsync(ct)).Rows);

            matrix = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
            service = Service(matrix);
            Assert.True((await service.ReadAsync(ct)).Allowed);
            var id = Guid.NewGuid();
            Assert.Equal(id, await service.RequestAsync(id, ct));
            Assert.Equal(id, await service.RequestAsync(id, ct));
            Assert.Equal(id, await service.RequestAsync(Guid.NewGuid(), ct));
            var pending = Assert.Single((await service.ReadAsync(ct)).Rows);
            Assert.Equal("Aguardando geração", pending.Status);
            Assert.False(pending.CanDownload);
            await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(id, ct));
            var job = await db.Jobs.SingleAsync(row => row.Id == id, ct);

            var permission = await db.Memberships.SingleAsync(row => row.CompanyId == matrix.CompanyId && row.BranchId == archived
                && row.AccountId == matrix.User.Id, ct);
            var original = permission.Permissions;
            permission.Permissions = [Permission.Clients, Permission.Operations, Permission.Reports];
            await db.SaveChangesAsync(ct);
            await Assert.ThrowsAsync<AccessDenied>(() => service.GenerateAsync(job, ct));
            Assert.False((await service.ReadAsync(ct)).Allowed);
            permission.Permissions = original;
            await db.SaveChangesAsync(ct);

            Assert.Equal(id, await service.GenerateAsync(job, ct));
            Assert.Equal(id, await service.GenerateAsync(job, ct));
            var technician = await SignIn(db, "tecnico", matrix.CompanyId, matrix.BranchId);
            await Assert.ThrowsAsync<AccessDenied>(() => Service(technician).DownloadAsync(id, ct));
            outside = await SignIn(db, "admin", distinctCompany.CompanyId, distinctCompany.BranchId);
            await Assert.ThrowsAsync<MissingRecord>(() => Service(outside).DownloadAsync(id, ct));
            await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);

            var result = await service.DownloadAsync(id, ct);
            Assert.Matches(@"^dados-empresa-EX\d{3}\.zip$", result.Name);
            Assert.True(Assert.Single((await service.ReadAsync(ct)).Rows).CanDownload);
            using var zip = new ZipArchive(new MemoryStream(result.Bytes), ZipArchiveMode.Read);
            foreach (var table in new[] { "clientes", "propostas", "itens-propostas", "documentos-tecnicos", "assinaturas", "produtos", "marcas", "agenda", "usuarios", "faturas-da-assinatura", "cupons-da-assinatura" })
                Assert.NotNull(zip.GetEntry($"planilhas/{table}.xlsx"));
            Assert.Contains(zip.Entries, row => row.FullName.StartsWith("propostas/PS", StringComparison.Ordinal) && row.Name.EndsWith(".pdf"));
            var pdfs = zip.Entries.Where(row => row.FullName.StartsWith("arquivos/", StringComparison.Ordinal) && row.Name.EndsWith(".pdf"))
                .Select(row =>
                {
                    using var file = row.Open();
                    using var copy = new MemoryStream();
                    file.CopyTo(copy);
                    return copy.ToArray();
                }).ToArray();
            var signed = await db.SolarTermSignatures.AsNoTracking().FirstAsync(row => row.CompanyId == matrix.CompanyId
                && row.OrderId == order && row.SignedAt != null && row.ReceiptPdf != null, ct);
            Assert.Contains(pdfs, bytes => bytes.SequenceEqual(signed.ReceiptPdf!));
            Assert.Contains(pdfs, bytes => Encoding.ASCII.GetString(bytes).Contains("Memorial original", StringComparison.Ordinal));
            using var workbookFile = new MemoryStream();
            await using (var sheet = zip.GetEntry("planilhas/clientes.xlsx")!.Open()) await sheet.CopyToAsync(workbookFile, ct);
            workbookFile.Position = 0;
            using var workbook = new ZipArchive(workbookFile, ZipArchiveMode.Read);
            using var sheetXml = workbook.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            var xml = XDocument.Load(sheetXml);
            Assert.Contains(xml.Descendants(), row => row.Name.LocalName == "t" && row.Value == historicalClient);
            Assert.DoesNotContain(xml.Descendants(), row => row.Name.LocalName == "f" || row.Value.Trim() == unrelated);
            var parts = await db.SolarCompanyExportParts.AsNoTracking().Where(row => row.ExportId == id).ToArrayAsync(ct);
            Assert.NotEmpty(parts);
            Assert.All(parts, part => Assert.False(part.Content.AsSpan().StartsWith("PK"u8)));
            Assert.True(await db.Audit.AnyAsync(row => row.EntityId == id && row.Action == "solar.empresa_exportacao_baixar", ct));

            stampClock.Current = stampClock.Current.AddDays(7);
            await Assert.ThrowsAsync<MissingRecord>(() => service.DownloadAsync(id, ct));
            await service.PurgeExpiredAsync(ct);
            Assert.False(await db.SolarCompanyExportParts.AnyAsync(row => row.ExportId == id, ct));
            Assert.Equal("Expirada", Assert.Single((await service.ReadAsync(ct)).Rows).Status);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        }

        async Task<(Guid Document, Guid Connection, Guid Proof, Guid Handover)> VerifyTechnicalDocumentsAsync()
        {
            var pdf1 = new SolarFileInput("memorial-original.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nMemorial original\n%%EOF"));
            var pdf2 = new SolarFileInput("memorial-atualizado.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nMemorial atualizado\n%%EOF"));
            var input = new SolarTechnicalInput(Guid.NewGuid(), projectId, null, "Memorial de instalação", "Memorial",
                "Engenharia fictícia", "R-A", "Dados do arranjo conferidos.");
            var draft = new SolarConnectionInput(Guid.NewGuid(), projectId, "Distribuidora de exemplo", "DEMO-TEC-" + stamp, today, "Primeiro protocolo.");
            Assert.Contains(await engineering.ConnectionProjectsAsync(ct), option => option.Id == projectId);
            Assert.Equal("Distribuidora fictícia", (await engineering.ConnectionProjectAsync(projectId, ct)).Distributor);
            var proof1 = new SolarFileInput("protocolo-ficticio.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nProtocolo\n%%EOF"));
            var connection = await engineering.SaveConnectionAsync(null, draft, proof1, ct);
            Assert.Equal(connection, await engineering.SaveConnectionAsync(null, draft, proof1, ct));
            Assert.Equal(proof1.Content, (await engineering.ConnectionFileAsync(connection, null, ct)).Content);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveConnectionAsync(connection, draft, null, ct));
            await engineering.SaveConnectionAsync(connection, draft with { Version = 1, Notes = "Protocolo conferido." }, null, ct);
            var firstProtocol = draft with { Operation = Guid.NewGuid(), Version = 2 };
            await Assert.ThrowsAsync<InvalidData>(() => engineering.MoveConnectionAsync(connection, firstProtocol, "protocolar", null, ct));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("homologacao", new() { ["protocolo"] = "ATALHO", ["resultado"] = "Aprovado" }));
            Assert.Contains(await engineering.TechnicalProjectChoicesAsync(ct), option => option.Id == projectId);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewTechnicalDocumentAsync(null, input with { Kind = "Fatura" }, null, ct));
            Assert.Equal(pdf1.Name, (await engineering.PreviewTechnicalDocumentAsync(null, input, pdf1, ct)).FileName);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveTechnicalDocumentAsync(null, input, new("inválido.pdf", [1, 2, 3]), ct));
            Assert.Empty((await engineering.ListTechnicalDocumentsAsync(projectId, null, null, null, 1, ct)).Rows);
            var id = await engineering.SaveTechnicalDocumentAsync(null, input, null, ct);
            Assert.Equal(id, await engineering.SaveTechnicalDocumentAsync(null, input, null, ct));
            Assert.Equal(id, Assert.Single((await engineering.ListTechnicalDocumentsAsync(projectId, "Memorial", "Memorial",
                SolarEngineering.TechnicalDraft, 1, ct)).Rows).Document.Id);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ChangeTechnicalDocumentAsync(id, 1, "publicar", ct));
            await engineering.ChangeTechnicalDocumentAsync(id, 1, "arquivar", ct);
            Assert.Empty((await engineering.ListTechnicalDocumentsAsync(projectId, null, null, null, 1, ct)).Rows);
            Assert.Equal(id, Assert.Single((await engineering.ListTechnicalDocumentsAsync(projectId, null, null, SolarEngineering.TechnicalArchived, 1, ct)).Rows).Document.Id);
            await engineering.ChangeTechnicalDocumentAsync(id, 2, "restaurar", ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveTechnicalDocumentAsync(id, input with { Version = 1 }, pdf1, ct));
            await engineering.SaveTechnicalDocumentAsync(id, input with { Version = 3 }, pdf1, ct);

            var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.AccountId == admin.User.Id, ct);
            var permissions = membership.Permissions;
            membership.Role = Roles.Technician;
            membership.Permissions = [Permission.Operations];
            await db.SaveChangesAsync(ct);
            var technician = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            var technicianAudit = new AccessService(db, technician);
            var technicianService = new SolarEngineering(db, technician, technicianAudit, product, new WorkService(db, technician, technicianAudit, product),
                new ExternalEstimates(http, technician, product, null), protection, verification);
            Assert.Equal(pdf1.Content, (await technicianService.TechnicalDocumentFileAsync(id, true, ct)).Content);
            await Assert.ThrowsAsync<AccessDenied>(() => technicianService.ChangeTechnicalDocumentAsync(id, 4, "publicar", ct));
            membership.Role = Roles.Administrator;
            membership.Permissions = permissions;
            await db.SaveChangesAsync(ct);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

            await engineering.ChangeTechnicalDocumentAsync(id, 4, "publicar", ct);
            await engineering.ChangeTechnicalDocumentAsync(id, 4, "publicar", ct);
            Assert.True((await engineering.ReadTechnicalDocumentAsync(id, ct)).CanRevise);
            var current = await work.SolarTechnicalStageAsync(order, ct);
            Assert.Equal(id, Assert.Single(current!.Documents).Id);
            var firstPreview = await engineering.PreviewConnectionAsync(connection, firstProtocol, "protocolar", null, ct);
            Assert.Equal(proof1.Name, firstPreview.FileName);
            Assert.Equal(id, Assert.Single(firstPreview.Documents).Id);
            var protocolEntry = await engineering.MoveConnectionAsync(connection, firstProtocol, "protocolar", null, ct);
            Assert.Equal(protocolEntry, await engineering.MoveConnectionAsync(connection, firstProtocol, "protocolar", null, ct));
            Assert.Equal(proof1.Content, (await engineering.ConnectionFileAsync(connection, protocolEntry, ct)).Content);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.ConnectionFileAsync(connection, null, ct));
            var pending = draft with { Operation = Guid.NewGuid(), Version = 3, Notes = "Substituir o memorial." };
            await Assert.ThrowsAsync<InvalidData>(() => engineering.MoveConnectionAsync(connection, pending with { Day = today.AddDays(-1) }, "pendencia", null, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.MoveConnectionAsync(connection, pending with { Notes = "" }, "pendencia", null, ct));
            await engineering.MoveConnectionAsync(connection, pending, "pendencia", null, ct);
            Assert.Equal(SolarEngineering.ConnectionPending, (await engineering.ReadConnectionAsync(connection, ct)).Summary.Status);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.MoveConnectionAsync(connection, pending with { Operation = Guid.NewGuid(), Version = 4 }, "aprovar", proof1, ct));
            var next = input with { Operation = Guid.NewGuid(), BasedOn = id, ExternalRevision = "R-B", Title = "Memorial atualizado" };
            var revision = await engineering.SaveTechnicalDocumentAsync(null, next, null, ct);
            Assert.Equal(pdf1.Content, (await engineering.TechnicalDocumentFileAsync(revision, false, ct)).Content);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveTechnicalDocumentAsync(null, next with { Operation = Guid.NewGuid() }, pdf2, ct));
            await engineering.SaveTechnicalDocumentAsync(revision, next with { Version = 1 }, pdf2, ct);
            await engineering.ChangeTechnicalDocumentAsync(revision, 2, "publicar", ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveTechnicalDocumentAsync(id, input with { Version = 5 }, pdf2, ct));
            Assert.Equal(pdf1.Content, (await engineering.TechnicalDocumentFileAsync(id, false, ct)).Content);
            Assert.Equal(pdf2.Content, (await engineering.TechnicalDocumentFileAsync(revision, false, ct)).Content);
            Assert.Equal(SolarEngineering.TechnicalSuperseded, (await engineering.ReadTechnicalDocumentAsync(id, ct)).Summary.Status);
            var published = await engineering.ReadTechnicalDocumentAsync(revision, ct);
            Assert.Equal(2, published.History.Count);
            Assert.Equal(2, published.Summary.Document.Revision);
            var reapplied = draft with { Operation = Guid.NewGuid(), Version = 4, Protocol = draft.Protocol + "-R2", Notes = "Memorial revisado para reapresentação." };
            var proof2 = new SolarFileInput("recibo-reapresentacao.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nReapresentacao\n%%EOF"));
            var newPreview = await engineering.PreviewConnectionAsync(connection, reapplied, "reapresentar", proof2, ct);
            Assert.Equal(revision, Assert.Single(newPreview.Documents).Id);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.MoveConnectionAsync(connection, reapplied, "reapresentar", null, ct));
            var mandate = await VerifyMandateAsync();
            var withMandate = await engineering.PreviewConnectionAsync(connection, reapplied, "reapresentar", proof2, ct);
            Assert.Equal([revision, mandate], withMandate.Documents.Select(row => row.Id).ToArray());
            var reapplication = await engineering.MoveConnectionAsync(connection, reapplied, "reapresentar", proof2, ct);
            Assert.Single((await engineering.ListConnectionsAsync(projectId, draft.Protocol, SolarEngineering.ConnectionSubmitted, 1, ct)).Rows);
            var proof3 = new SolarFileInput("aprovacao-ficticia.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nResultado\n%%EOF"));
            var approval = reapplied with { Operation = Guid.NewGuid(), Version = 5, Notes = "Conexão aprovada em teste." };
            await Assert.ThrowsAsync<InvalidData>(() => engineering.MoveConnectionAsync(connection, approval with { Protocol = draft.Protocol }, "aprovar", proof3, ct));
            var approvalEntry = await engineering.MoveConnectionAsync(connection, approval, "aprovar", proof3, ct);
            var approved = await engineering.ReadConnectionAsync(connection, ct);
            Assert.Equal(SolarEngineering.ConnectionApproved, approved.Summary.Status);
            Assert.Equal(["aprovar", "reapresentar", "pendencia", "protocolar"], approved.History.Select(row => row.Action).ToArray());
            Assert.Equal([revision, mandate], approved.History.Single(row => row.Id == reapplication).Documents.Select(row => row.Id).ToArray());
            Assert.Equal(proof3.Content, (await engineering.ConnectionFileAsync(connection, approvalEntry, ct)).Content);
            var latter = await engineering.SaveTechnicalDocumentAsync(null,
                input with { Operation = Guid.NewGuid(), Title = "Desenho complementar da entrega", Kind = "Projeto elétrico" }, pdf2, ct);
            await engineering.ChangeTechnicalDocumentAsync(latter, 1, "publicar", ct);
            var currentOrder = await work.GetAsync(order, false, ct);
            var register = new WorkAction(Guid.NewGuid(), currentOrder.Order.Version, "homologacao",
                new() { ["protocolo"] = "TENTATIVA DE TROCA", ["resultado"] = "Outro resultado" });
            Assert.True((await work.AdvanceAsync(order, register, false, ct)).AwaitingApproval);
            Assert.False((await engineering.ReadConnectionAsync(connection, ct)).Summary.Registered);
            await ReviewAsPeerAsync();
            Assert.True((await work.AdvanceAsync(order, register, false, ct)).Repeated);
            Assert.True((await engineering.ReadConnectionAsync(connection, ct)).Summary.Registered);
            Assert.Equal(SolarEngineering.DeliveryTitle, (await engineering.ReadProjectAsync(projectId, ct)).Stage);
            await Assert.ThrowsAsync<InvalidData>(() => Advance("entrega", new() { ["data"] = today.ToString("yyyy-MM-dd"), ["recebedor"] = "Atalho indevido" }));
            Assert.Contains(await engineering.HandoverProjectsAsync(ct), option => option.Id == projectId);
            var templates = new DocumentTemplates(db, admin, audit, product);
            var termInput = new DocumentInput("Termo de teste " + stamp, "Termo", "Modelo original de entrega", "Entrega de {{cliente}}.", null);
            var templateId = await templates.SaveAsync(null, termInput, true, ct);
            var template = (await templates.GetAsync(templateId, 1, ct)).Revision!;
            var defaults = await engineering.HandoverTermSettingsAsync(ct);
            Assert.Contains(await engineering.HandoverTermTemplatesAsync(ct), option => option.Id == template.Id);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(defaults with { Template = Guid.NewGuid() }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(defaults with
            {
                Signers = string.Join('\n', Enumerable.Repeat("Excesso de assinantes", 9))
            }, ct));
            var clauses = string.Join('\n', Enumerable.Repeat("Cláusula original da entrega.", 45));
            await engineering.SaveHandoverTermSettingsAsync(defaults with
            {
                Template = template.Id, Signers = "Equipe fictícia — Entregante\r\nCliente fictício — Recebedor",
                Witnesses = true, PageInitials = true, Parties = "Qualificação fictícia", Clauses = clauses
            }, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveHandoverTermSettingsAsync(defaults, ct));
            var handoverInput = new SolarHandoverInput(Guid.NewGuid(), projectId, today, "Responsavel pela entrega",
                "Recebedor fictício", false, "Orientações registradas");
            var deliveryProof = new SolarFileInput("recebimento-ficticio.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nEntrega de teste\n%%EOF"));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverAsync(null, handoverInput with { Day = today.AddDays(-1) }, deliveryProof, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverAsync(null, handoverInput, new("invalido.pdf", [1, 2, 3]), ct));
            var handover = await engineering.SaveHandoverAsync(null, handoverInput, deliveryProof, ct);
            Assert.Equal(handover, await engineering.SaveHandoverAsync(null, handoverInput, deliveryProof, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ConfirmHandoverAsync(handover, 1, Guid.NewGuid(), ct));
            await engineering.SetHandoverActiveAsync(handover, 1, false, ct);
            Assert.Equal(handover, Assert.Single((await engineering.ListHandoversAsync(projectId, null, true, 1, ct)).Rows).Record.Id);
            await engineering.SetHandoverActiveAsync(handover, 2, true, ct);
            await engineering.SaveHandoverAsync(handover, handoverInput with { Version = 3, Documented = true }, null, ct);
            Assert.Equal(deliveryProof.Content, (await engineering.HandoverProofAsync(handover, ct)).Content);
            var preview = Encoding.Latin1.GetString((await engineering.PreviewHandoverAsync(handover, ct)).Content);
            Assert.Contains(deliveryProof.Name, preview);
            VerifyTerm(preview);

            var termDefaults = await engineering.HandoverTermSettingsAsync(ct);
            await engineering.SaveHandoverTermSettingsAsync(termDefaults with { Clauses = "Cláusula alterada", Witnesses = false, PageInitials = false }, ct);
            var templateVersion = (await templates.GetAsync(templateId, null, ct)).Template.Version;
            await templates.SaveAsync(templateId, termInput with { Heading = "Modelo posterior de entrega", Version = templateVersion }, true, ct);
            Assert.Equal(handover, await engineering.SaveHandoverAsync(null, handoverInput, deliveryProof, ct));
            var newer = await engineering.SaveTechnicalDocumentAsync(null, next with { Operation = Guid.NewGuid(), BasedOn = revision,
                ExternalRevision = "R-C", Title = "Memorial revisado depois da ficha" }, null, ct);
            await engineering.ChangeTechnicalDocumentAsync(newer, 1, "publicar", ct);
            await Assert.ThrowsAsync<InvalidData>(() => Advance("entrega", new() { ["recebedor"] = "Atalho indevido" }));
            var operation = Guid.NewGuid();
            Assert.True((await engineering.ConfirmHandoverAsync(handover, 4, operation, ct)).Pending);
            Assert.True((await engineering.ReadHandoverAsync(handover, ct)).Pending);
            Assert.False((await work.GetAsync(order, false, ct)).Order.Closed.HasValue);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverAsync(handover, handoverInput with { Version = 4 }, null, ct));
            await ReviewAsPeerAsync();
            Assert.True((await engineering.ConfirmHandoverAsync(handover, 4, operation, ct)).Registered);
            var delivered = await work.GetAsync(order, false, ct);
            Assert.True(delivered.Order.Closed.HasValue);
            var homologation = Assert.Single(delivered.History, row => row.Stage == "homologacao");
            var delivery = Assert.Single(delivered.History, row => row.Stage == "entrega");
            Assert.Equal([revision, mandate], WorkService.SolarTechnicalDocumentsAt(homologation).Select(row => row.Id).ToArray());
            Assert.Equal(reapplied.Protocol, WorkService.SolarConnectionAt(homologation)!.Protocol);
            Assert.DoesNotContain("TENTATIVA DE TROCA", homologation.Values);
            Assert.Equal([revision, mandate, latter], WorkService.SolarTechnicalDocumentsAt(delivery).Select(row => row.Id).ToArray());
            Assert.Equal(handover, WorkService.SolarHandoverAt(delivery)!.Id);
            Assert.Equal(template.Id, WorkService.SolarHandoverAt(delivery)!.Term?.Template);
            var documents = new StageDocuments(db, work, templates, admin, audit, product);
            var documentInput = new StageDocumentInput("termo-entrega", delivery.Id);
            var term = await documents.PreviewAsync(order, documentInput, ct);
            VerifyTerm(Encoding.Latin1.GetString(term));
            var beforeIssue = await engineering.HandoverShareAsync(handover, ct);
            Assert.False(beforeIssue.CanShare);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ChangeHandoverShareAsync(handover, beforeIssue.Version, "gerar", ct));
            var numbering = await engineering.HandoverTermSettingsAsync(ct);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(numbering with { Numbering = new("TD-", 91) }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(numbering with { Numbering = new("TD", 1000) }, ct));
            await engineering.SaveHandoverTermSettingsAsync(numbering with { Numbering = new("td", 91) }, ct);
            Assert.Equal(91, (await engineering.HandoverTermSettingsAsync(ct)).AvailableNumber);
            _ = await documents.PreviewAsync(order, documentInput, ct);
            Assert.Equal(91, (await engineering.HandoverTermSettingsAsync(ct)).AvailableNumber);
            var issued = await documents.IssueAsync(order, documentInput, ct);
            Assert.Equal(new StageDocumentResult(issued.Id, true), await documents.IssueAsync(order, documentInput, ct));
            var (stored, termName) = await documents.DownloadAsync(order, issued.Id, ct);
            Assert.Equal("TD091-termo.pdf", termName);
            Assert.Contains("Termo de entrega TD091", Encoding.Latin1.GetString(stored));
            Assert.Equal("TD091", (await engineering.ReadHandoverAsync(handover, ct)).TermCode);
            Assert.Equal(handover, Assert.Single((await engineering.ListHandoversAsync(null, "td091", false, 1, ct)).Rows).Record.Id);
            Assert.Contains("TD091", Encoding.Latin1.GetString((await engineering.PreviewHandoverAsync(handover, ct)).Content));
            Assert.Equal(92, (await engineering.HandoverTermSettingsAsync(ct)).AvailableNumber);
            VerifyTerm(Encoding.Latin1.GetString(stored));
            Assert.Equal(template.Id, (await documents.ReadAsync(order, "entrega", ct)).Issued.Single(row => row.Id == issued.Id).Revision);
            var finalDefaults = await engineering.HandoverTermSettingsAsync(ct);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(finalDefaults with { Numbering = new("TD", 90) }, ct));
            await engineering.SaveHandoverTermSettingsAsync(finalDefaults with { Template = null, Signers = null, Numbering = new("TR", 5) }, ct);
            Assert.Equal("TD091-termo.pdf", (await documents.DownloadAsync(order, issued.Id, ct)).Name);
            Assert.Equal(stored, (await documents.DownloadAsync(order, issued.Id, ct)).Content);
            await VerifyHandoverShareAsync(handover, stored, beforeIssue.Version);
            await VerifyHandoverSignaturesAsync(handover, stored);
            Assert.Contains("Memorial atualizado", Encoding.Latin1.GetString(term));
            Assert.Contains(reapplied.Protocol!, Encoding.Latin1.GetString(term));
            Assert.DoesNotContain("Memorial de instalação", Encoding.Latin1.GetString(term));
            Assert.DoesNotContain("Memorial revisado depois da ficha", Encoding.Latin1.GetString(term));
            Assert.Contains(deliveryProof.Name, Encoding.Latin1.GetString(term));
            Assert.Contains(handoverInput.Responsible!, Encoding.Latin1.GetString(term));
            Assert.False((await engineering.ReadTechnicalDocumentAsync(revision, ct)).CanRevise);
            return (revision, connection, approvalEntry, handover);
        }

        async Task VerifyHandoverShareAsync(Guid id, byte[] original, int version)
        {
            var settings = await engineering.HandoverTermSettingsAsync(ct);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveHandoverTermSettingsAsync(settings with { LinkDays = 0 }, ct));
            await engineering.SaveHandoverTermSettingsAsync(settings with { LinkDays = 2 }, ct);
            await engineering.ChangeHandoverShareAsync(id, version, "gerar", ct);
            var first = await engineering.HandoverShareAsync(id, ct);
            Assert.Equal(today.AddDays(2), first.ExpiresOn);
            Assert.Equal("TD091", first.Code);
            var code = await engineering.HandoverShareCodeAsync(id, ct);
            Assert.Matches("^[0-9a-f]{64}$", code);
            var record = await db.SolarHandovers.SingleAsync(row => row.Id == id, ct);
            Assert.NotEqual(code, record.TermShareHash);
            Assert.NotEqual(code, record.TermShareSecret);
            Assert.Equal(first.Code, (await engineering.OpenPublicHandoverAsync(code, ct)).Code);
            var publicFile = await engineering.DownloadPublicHandoverAsync(code, ct);
            Assert.Equal("TD091-termo.pdf", publicFile.Name);
            Assert.Equal(original, publicFile.Content);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicProposalAsync(code, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.ChangeHandoverShareAsync(id, version, "gerar", ct));

            settings = await engineering.HandoverTermSettingsAsync(ct);
            await engineering.SaveHandoverTermSettingsAsync(settings with { LinkDays = null }, ct);
            Assert.Equal(2, (await engineering.HandoverTermSettingsAsync(ct)).LinkDays);
            settings = await engineering.HandoverTermSettingsAsync(ct);
            await engineering.SaveHandoverTermSettingsAsync(settings with { LinkDays = 5 }, ct);
            Assert.Equal(first.ExpiresOn, (await engineering.HandoverShareAsync(id, ct)).ExpiresOn);

            record.TermShareUntil = today.AddDays(-1);
            await db.SaveChangesAsync(ct);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicHandoverAsync(code, ct));
            await engineering.ChangeHandoverShareAsync(id, first.Version, "gerar", ct);
            var renewed = await engineering.HandoverShareAsync(id, ct);
            Assert.Equal(today.AddDays(5), renewed.ExpiresOn);
            var renewalCode = await engineering.HandoverShareCodeAsync(id, ct);
            Assert.NotEqual(code, renewalCode);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicHandoverAsync(code, ct));
            Assert.Equal(original, (await engineering.DownloadPublicHandoverAsync(renewalCode, ct)).Content);

            var archived = await db.Orders.SingleAsync(row => row.Id == record.OrderId, ct);
            archived.Archived = true;
            await db.SaveChangesAsync(ct);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicHandoverAsync(renewalCode, ct));
            archived.Archived = false;
            await db.SaveChangesAsync(ct);
            await engineering.ChangeHandoverShareAsync(id, renewed.Version, "revogar", ct);
            Assert.Equal("Revogado", (await engineering.HandoverShareAsync(id, ct)).Status);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicHandoverAsync(renewalCode, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.HandoverShareCodeAsync(id, ct));
            Assert.True(await db.Audit.AsNoTracking().AnyAsync(row => row.EntityId == id && row.Action == "solar.termo_publico_baixar", ct));
        }

        async Task VerifyHandoverSignaturesAsync(Guid id, byte[] original)
        {
            var staff = new SolarHandoverSignatures(db, admin, audit, protection, product);
            var anonymous = new Access();
            var signer = new SolarHandoverSignatures(db, anonymous, new AccessService(db, anonymous), protection, product);
            const string email = "termo-solar@tonni.test";
            var input = new SolarSigningInput("Signatário fictício", email, today.AddDays(7));
            var initial = await staff.HistoryAsync(id, ct);
            Assert.True(initial.HasPdf);
            Assert.False(initial.Enabled);
            await Assert.ThrowsAsync<InvalidData>(() => staff.CreateAsync(id, input, ct));
            var settings = await engineering.HandoverTermSettingsAsync(ct);
            await engineering.SaveHandoverTermSettingsAsync(settings with { ElectronicSignature = true }, ct);
            Assert.True((await staff.HistoryAsync(id, ct)).CanCreate);
            await Assert.ThrowsAsync<InvalidData>(() => staff.CreateAsync(id, input with { ExpiresOn = today.AddDays(31) }, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => signer.OpenAsync("inexistente", ct));

            var invite = await staff.CreateAsync(id, input, ct);
            Assert.Equal(invite, await staff.CreateAsync(id, input, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => staff.CreateAsync(id, input with { Signer = "Outro nome" }, ct));
            var other = await staff.CreateAsync(id, input with { Signer = "Testemunha fictícia", Email = "testemunha@tonni.test" }, ct);
            var secret = await staff.ShareCodeAsync(id, invite, ct);
            var otherSecret = await staff.ShareCodeAsync(id, other, ct);
            Assert.NotEqual(secret, otherSecret);
            Assert.Equal("t***@***", (await signer.OpenAsync(secret, ct)).MaskedEmail);
            Assert.False((await signer.OpenAsync(secret, ct)).HasCode);
            await Assert.ThrowsAsync<MissingRecord>(() => signer.DownloadAsync(secret, null, false, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => signer.AcceptAsync(secret, "prova inválida", true, ct));

            var otherVersion = (await staff.HistoryAsync(id, ct)).Invites.Single(row => row.Id == other).Version;
            Assert.True((await signer.SendCodeAsync(otherSecret, ct)).Landing.HasCode);
            var otherRecord = await db.SolarTermSignatures.SingleAsync(row => row.Id == other, ct);
            var oldJob = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == otherRecord.ChallengeJobId, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => staff.RevokeAsync(id, other, otherVersion, ct));
            await staff.RevokeAsync(id, other, otherRecord.Version, ct);
            Assert.Null(await signer.DeliverAsync(oldJob, (_, _, _) => throw new InvalidOperationException("Convite revogado."), ct));
            await Assert.ThrowsAsync<MissingRecord>(() => signer.OpenAsync(otherSecret, ct));

            Assert.True((await signer.SendCodeAsync(secret, ct)).Landing.HasCode);
            Assert.Contains("um minuto", (await signer.SendCodeAsync(secret, ct)).Notice);
            var stored = await db.SolarTermSignatures.SingleAsync(row => row.Id == invite, ct);
            var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Id == stored.ChallengeJobId, ct);
            Assert.DoesNotContain(email, stored.Recipient);
            Assert.DoesNotContain(secret, stored.SecretHash);
            Assert.DoesNotContain(secret, stored.ShareSecret);
            string? code = null;
            Assert.Equal(invite, await signer.DeliverAsync(job, (message, dispatch, _) =>
            {
                Assert.Equal(email, message.Email);
                Assert.Equal(job.Id, dispatch);
                code = Regex.Match(message.Message, @"\b[0-9]{6}\b").Value;
                Assert.NotEmpty(code);
                return Task.CompletedTask;
            }, ct));
            using var payload = System.Text.Json.JsonDocument.Parse(job.Payload);
            Assert.NotEqual(code, payload.RootElement.GetProperty("code").GetString());
            var wrong = code == "000000" ? "111111" : "000000";
            Assert.Null((await signer.VerifyAsync(secret, wrong, ct)).Verification);
            var verified = Assert.IsType<SolarSigningVerification>((await signer.VerifyAsync(secret, code, ct)).Verification);
            Assert.Null((await signer.VerifyAsync(secret, code, ct)).Verification);
            Assert.Equal("TD091", verified.Document.Code);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original)), verified.Document.DocumentHash);
            Assert.Equal(original, (await signer.DownloadAsync(secret, verified.Proof, false, ct)).Content);
            await Assert.ThrowsAsync<MissingRecord>(() => signer.DownloadAsync(secret, verified.Proof, true, ct));
            await Assert.ThrowsAsync<InvalidData>(() => signer.AcceptAsync(secret, verified.Proof, false, ct));
            var signed = await signer.AcceptAsync(secret, verified.Proof, true, ct);
            Assert.NotNull(signed.SignedAt);
            Assert.Equal(signed, await signer.AcceptAsync(secret, verified.Proof, true, ct));
            Assert.Equal(SolarHandoverSignatures.ConsentText, stored.Consent);
            var receipt = await staff.ReceiptAsync(id, invite, ct);
            Assert.Equal("TD091-assinatura.pdf", receipt.Name);
            var receiptText = Encoding.Latin1.GetString(receipt.Content);
            Assert.StartsWith("%PDF", receiptText);
            Assert.Contains(signed.DocumentHash, receiptText);
            Assert.Contains(email, receiptText);
            Assert.Equal(receipt.Content, (await signer.DownloadAsync(secret, verified.Proof, true, ct)).Content);
            await Assert.ThrowsAsync<MissingRecord>(() => staff.ShareCodeAsync(id, invite, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => staff.CreateAsync(id, input, ct));
            await Assert.ThrowsAsync<InvalidData>(() => staff.RevokeAsync(id, invite, stored.Version, ct));

            var otherBranch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
                .Select(row => row.Id).FirstAsync(ct);
            var elsewhere = await SignIn(db, "admin", admin.CompanyId, otherBranch);
            var scoped = new SolarHandoverSignatures(db, elsewhere, new AccessService(db, elsewhere), protection, product);
            await Assert.ThrowsAsync<MissingRecord>(() => scoped.ReceiptAsync(id, invite, ct));
            await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
            settings = await engineering.HandoverTermSettingsAsync(ct);
            await engineering.SaveHandoverTermSettingsAsync(settings with { ElectronicSignature = false }, ct);
            await Assert.ThrowsAsync<MissingRecord>(() => signer.DownloadAsync(secret, verified.Proof, true, ct));
            Assert.Equal(receipt.Content, (await staff.ReceiptAsync(id, invite, ct)).Content);
            Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == invite && row.Action == "solar.termo_assinatura_registrar", ct));
            Assert.True(await db.Audit.AnyAsync(row => row.EntityId == invite && row.Action == "solar.termo_codigo_validar" && row.Result == "restrito", ct));
        }

        async Task<string> VerifyPublicMeasurementAsync(string code)
        {
            var original = await engineering.TrackingOverviewAsync(ct);
            var initial = original.Settings.Enabled
                ? (await engineering.SaveTrackingSettingsAsync(original.Settings with { Enabled = false }, ct)) : original.Settings;
            Assert.Null((await engineering.OpenPublicProposalAsync(code, ct)).MeasurementProviders);
            Assert.Null((await engineering.ChooseProposalMeasurementAsync(code, true, null, ct)).Ticket);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveTrackingSettingsAsync(new(Enabled: true, Version: initial.Version), ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveTrackingSettingsAsync(new("<marcacao>", Version: initial.Version), ct));
            var enabled = await engineering.SaveTrackingSettingsAsync(new("g-medicao123", "gtm-teste123", true, "1122334455", true, initial.Version), ct);
            Assert.Equal("G-MEDICAO123", enabled.GoogleAnalytics);
            Assert.Equal("GTM-TESTE123", enabled.TagManager);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveTrackingSettingsAsync(initial, ct));
            var publicPage = await engineering.OpenPublicProposalAsync(code, ct);
            Assert.Equal("Google Analytics, Google Tag Manager, Meta", publicPage.MeasurementProviders);
            Assert.Null((await engineering.ChooseProposalMeasurementAsync(code, false, null, ct)).Ticket);
            Assert.Null(await engineering.UseProposalMeasurementAsync("comprovante-invalido", SolarEngineering.ViewMeasurementEvent, false, ct));
            Assert.Equal(original.Views, (await engineering.TrackingOverviewAsync(ct)).Views);

            var agreed = await engineering.ChooseProposalMeasurementAsync(code, true, null, ct);
            var ticket = Assert.IsType<string>(agreed.Ticket);
            Assert.True(agreed.FallbackEnabled);
            Assert.DoesNotContain(code, ticket);
            Assert.Null(await engineering.UseProposalMeasurementAsync(ticket, "evento_nao_configurado", false, ct));
            Assert.Null(await engineering.UseProposalMeasurementAsync(ticket, SolarEngineering.PdfMeasurementEvent, true, ct));
            var viewed = Assert.IsType<SolarMeasurementFrame>(
                await engineering.UseProposalMeasurementAsync(ticket, SolarEngineering.ViewMeasurementEvent, false, ct));
            Assert.Equal(enabled, viewed.Configuration);
            Assert.Null(await engineering.UseProposalMeasurementAsync(ticket, SolarEngineering.ViewMeasurementEvent, false, ct));
            Assert.NotNull(await engineering.UseProposalMeasurementAsync(ticket, SolarEngineering.PdfMeasurementEvent, false, ct));
            Assert.Null(await engineering.UseProposalMeasurementAsync(ticket, SolarEngineering.PdfMeasurementEvent, false, ct));

            var fallback = await engineering.ChooseProposalMeasurementAsync(code, true, null, ct);
            Assert.NotNull(await engineering.UseProposalMeasurementAsync(fallback.Ticket, SolarEngineering.ViewMeasurementEvent, true, ct));
            Assert.Null(await engineering.UseProposalMeasurementAsync(fallback.Ticket, SolarEngineering.ViewMeasurementEvent, false, ct));
            Assert.Null((await engineering.ChooseProposalMeasurementAsync(code, false, fallback.Ticket, ct)).Ticket);
            Assert.Null(await engineering.UseProposalMeasurementAsync(fallback.Ticket, SolarEngineering.PdfMeasurementEvent, false, ct));
            var counts = await engineering.TrackingOverviewAsync(ct);
            Assert.Equal(original.Views + 2, counts.Views);
            Assert.Equal(original.PdfRequests + 1, counts.PdfRequests);

            var boundary = await engineering.ChooseProposalMeasurementAsync(code, true, null, ct);
            var measurement = await db.SolarProposalMeasurements.Where(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId)
                .OrderByDescending(row => row.ConsentAt).FirstAsync(ct);
            var firstDay = new DateTimeOffset(today.AddDays(-29).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
            measurement.ConsentAt = firstDay.AddMinutes(-10);
            measurement.ViewAt = firstDay.AddMinutes(5);
            measurement.PdfAt = firstDay.AddMinutes(-5);
            measurement.ValidUntil = firstDay.AddMinutes(10);
            await db.SaveChangesAsync(ct);
            var boundaryCounts = await engineering.TrackingOverviewAsync(ct);
            Assert.Equal(original.Views + 3, boundaryCounts.Views);
            Assert.Equal(original.PdfRequests + 1, boundaryCounts.PdfRequests);
            Assert.Null(await engineering.UseProposalMeasurementAsync(boundary.Ticket, SolarEngineering.ViewMeasurementEvent, false, ct));

            var edited = await engineering.ChooseProposalMeasurementAsync(code, true, null, ct);
            var updated = await engineering.SaveTrackingSettingsAsync(enabled with { MetaPixel = null }, ct);
            Assert.Null(await engineering.UseProposalMeasurementAsync(edited.Ticket, SolarEngineering.ViewMeasurementEvent, false, ct));
            var otherBranch = await db.Branches.AsNoTracking().Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId)
                .Select(row => row.Id).FirstAsync(ct);
            var elsewhere = await SignIn(db, "admin", admin.CompanyId, otherBranch);
            var scoped = new SolarEngineering(db, elsewhere, new(db, elsewhere), product, work,
                new ExternalEstimates(http, elsewhere, product, null), protection, verification);
            var other = await scoped.TrackingOverviewAsync(ct);
            Assert.NotEqual(updated, other.Settings);
            await audit.ResolveLocalAsync(admin.User.Id, true, admin.CompanyId, admin.BranchId, ct);
            return Assert.IsType<string>((await engineering.ChooseProposalMeasurementAsync(code, true, null, ct)).Ticket);
        }

        static void VerifyTerm(string pdf)
        {
            Assert.Contains("Modelo original de entrega", pdf);
            Assert.Contains("Qualificação fictícia", pdf);
            Assert.Contains("Cláusula original da entrega.", pdf);
            Assert.Contains("Testemunha 1", pdf);
            Assert.Contains("Testemunha 2", pdf);
            Assert.Contains("Equipe fictícia", pdf);
            Assert.DoesNotContain("Modelo posterior de entrega", pdf);
            Assert.DoesNotContain("Cláusula alterada", pdf);
            var pages = pdf.Split("/Type /Page /Parent", StringSplitOptions.None).Length - 1;
            Assert.True(pages > 1);
            Assert.Equal(pages, pdf.Split("Rubricas:", StringSplitOptions.None).Length - 1);
        }

        async Task<(Guid Task, Guid Photo)> VerifyInstallation()
        {
            var photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+j0x0AAAAASUVORK5CYII=");
            var installValues = new Dictionary<string, string?> { ["servico"] = "Instalação conferida em campo" };
            var existingDates = (await db.SolarInstallationTasks.AsNoTracking().Where(row => row.AssignedId == admin.User.Id
                && row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.Cancelled == null).Select(row => row.Starts).ToListAsync(ct))
                .Select(start => DateOnly.FromDateTime(start.ToOffset(SolarEngineering.BrazilianOffset).Date)).ToHashSet();
            var scheduleDay = Enumerable.Range(0, 365).Select(offset => today.AddDays(offset)).First(day => !existingDates.Contains(day));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("instalacao", installValues));
            var input = new SolarTaskInput(Guid.NewGuid(), projectId, "Preparar a visita", "Equipe fotovoltaica fictícia", scheduleDay,
                new(9, 0), 60, "Conferência dos equipamentos", "Acesso ao telhado confirmado.");
            var crew = await engineering.InstallationProjectAsync(projectId, ct);
            Assert.True(crew.CanSchedule);
            Assert.Contains(input.Title!, crew.Project.PlannedTasks);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveInstallationTaskAsync(null, input with { Day = today.AddDays(-1) }, [], ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveInstallationTaskAsync(null, input, [new("fraude.png", [1, 2, 3])], ct));
            var task = await engineering.SaveInstallationTaskAsync(null, input, [new("primeira.png", photo)], ct);
            Assert.Equal(task, await engineering.SaveInstallationTaskAsync(null, input, [new("primeira.png", photo)], ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveInstallationTaskAsync(null, input with { Team = "Outra equipe" }, [], ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveInstallationTaskAsync(null, input with { Operation = Guid.NewGuid(),
                Time = new(9, 30) }, [], ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveInstallationTaskAsync(task, input, [], ct));
            await engineering.SaveInstallationTaskAsync(task, input with { Version = 1, Time = new(8, 30) }, [new("segunda.png", photo)], ct);
            var edited = await engineering.ReadInstallationTaskAsync(task, ct);
            Assert.Equal(new TimeOnly(8, 30), TimeOnly.FromTimeSpan(edited.Plan.Starts.ToOffset(SolarEngineering.BrazilianOffset).TimeOfDay));
            Assert.Equal(2, edited.Photos.Count);
            Assert.Equal(photo, (await engineering.DownloadInstallationPhotoAsync(task, edited.Photos[0].Id, ct)).Content);
            await engineering.ChangeInstallationTaskAsync(task, 2, true, null, ct);
            Assert.Equal(SolarEngineering.TaskCompleted, (await engineering.ReadInstallationTaskAsync(task, ct)).Status);
            var cancelled = await engineering.SaveInstallationTaskAsync(null, input with { Operation = Guid.NewGuid(), Time = new(11, 0) }, [], ct);
            await engineering.ChangeInstallationTaskAsync(cancelled, 1, false, "Programação substituída", ct);
            Assert.Equal(cancelled, Assert.Single((await engineering.ListInstallationAsync(projectId, scheduleDay, scheduleDay, SolarEngineering.TaskCancelled, 1, ct)).Rows).Plan.Id);
            var pending = await engineering.SaveInstallationTaskAsync(null, input with { Operation = Guid.NewGuid(), Title = "Conferir o material",
                Time = new(11, 0), Checklist = null, Report = null }, [], ct);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ChangeInstallationTaskAsync(pending, 1, true, null, ct));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("instalacao", installValues));
            var field = Assert.Single(await work.FieldQueueAsync(ct), row => row.Order.Id == order);
            Assert.Collection(field.SolarInstallation!, row => Assert.True(row.Completed), row => Assert.False(row.Completed));
            var action = new WorkAction(Guid.NewGuid(), field.Order.Version, "instalacao", installValues,
                FieldReport: new(FieldReportInput.Completed, null, new(true, true, true, "Materiais identificados")), InstallationTasks: [pending]);
            await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(order, action with { InstallationTasks = [] }, true, ct));
            await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(order, action with { FieldReport = new(FieldReportInput.Completed, null) }, true, ct));
            var result = await work.AdvanceAsync(order, action, true, ct);
            Assert.False(result.Repeated);
            Assert.True(result.AwaitingApproval);
            Assert.False((await engineering.ReadInstallationTaskAsync(pending, ct)).Plan.Completed);
            Assert.True((await work.AdvanceAsync(order, action, true, ct)).AwaitingApproval);
            await ReviewAsPeerAsync();
            var replay = await work.AdvanceAsync(order, action, true, ct);
            Assert.True(replay.Repeated);
            Assert.False(replay.AwaitingApproval);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => work.AdvanceAsync(order, action with { InstallationTasks = [task] }, true, ct));
            var installed = await work.GetAsync(order, false, ct);
            Assert.Equal("homologacao", installed.Next!.Key);
            var installationEvent = Assert.Single(installed.History, entry => entry.Stage == "instalacao");
            var finalTask = await engineering.ReadInstallationTaskAsync(pending, ct);
            Assert.Equal(installationEvent.Id, finalTask.Event);
            Assert.Equal("Materiais identificados", finalTask.Checklist);
            Assert.Equal(installationEvent.Id, (await engineering.ReadInstallationTaskAsync(task, ct)).Event);
            Assert.False(finalTask.CanEdit);
            return (task, edited.Photos[0].Id);
        }

        async Task<(Guid Layout, Guid Proposal, Guid Acceptance, Guid Project)> VerifyLayout()
        {
            var proposal = new Dictionary<string, string?> { ["revisao"] = "1", ["validade"] = today.AddDays(12).ToString("yyyy-MM-dd") };
            await Assert.ThrowsAsync<InvalidData>(() => Advance("propostas", proposal));
            var inverterData = new SolarCatalogInput(Guid.NewGuid(), SolarEngineering.Inverter, "Inversor " + stamp, "Marca fictícia",
                "6K", "Fornecedor fictício", 6000, null, null);
            var inverter = await engineering.SaveItemAsync(null, inverterData, ct);
            var origin = await engineering.LayoutOriginAsync(order, ct);
            Assert.Equal(first, origin.Sizing.Id);
            Assert.Equal(40, origin.AvailableArea);
            Assert.Contains(await engineering.LayoutOrdersAsync(ct), row => row.Id == order);
            var draft = new SolarLayoutInput(Guid.NewGuid(), order, "Arranjo " + stamp, inverter, 1, 39, 3,
                "Fileiras paralelas.", "Verificar sombra do beiral ao fim da tarde.");
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewLayoutAsync(null, draft with { Area = 34 }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewLayoutAsync(null, draft with { Inverter = module }, ct));
            var arrangement = await engineering.PreviewLayoutAsync(null, draft, ct);
            Assert.Equal(14, arrangement.ModuleCount);
            Assert.Equal(4, arrangement.ModulesPerRow);
            Assert.Equal(2, arrangement.ExtraRows);
            Assert.Equal(18, arrangement.Tilt);
            Assert.Equal(6, arrangement.AcKw);
            Assert.Equal(1.283m, arrangement.DcAc);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveLayoutAsync(null, draft, new("planta.pdf", [1, 2, 3]), ct));
            var plant = new SolarFileInput("planta-de-teste.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF"));
            var id = await engineering.SaveLayoutAsync(null, draft, plant, ct);
            Assert.Equal(id, await engineering.SaveLayoutAsync(null, draft, plant, ct));
            Assert.Equal(id, Assert.Single((await engineering.ListLayoutsAsync(order, stamp, false, 1, ct)).Rows).Id);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveLayoutAsync(id, draft, null, ct));
            var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
                && row.AccountId == admin.User.Id, ct);
            var permissions = membership.Permissions;
            membership.Role = Roles.Technician;
            membership.Permissions = [Permission.Operations];
            await db.SaveChangesAsync(ct);
            var technician = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            var technicianAudit = new AccessService(db, technician);
            var technicianService = new SolarEngineering(db, technician, technicianAudit, product,
                new WorkService(db, technician, technicianAudit, product), new ExternalEstimates(http, technician, product, null), protection, verification);
            Assert.Equal(id, (await technicianService.ReadLayoutAsync(id, ct)).Id);
            await Assert.ThrowsAsync<AccessDenied>(() => technicianService.UpdateLayoutAsync(id, 1, "aprovar", ct));
            await Assert.ThrowsAsync<AccessDenied>(() => technicianService.ReadComparisonAsync(comparison, ct));
            await Assert.ThrowsAsync<AccessDenied>(() => technicianService.ComparisonPdfAsync(comparison, ct));
            Assert.Null((await new WorkService(db, technician, technicianAudit, product).GetAsync(order, false, ct)).SolarSource!.Comparison);
            membership.Role = Roles.Administrator;
            membership.Permissions = permissions;
            await db.SaveChangesAsync(ct);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            await engineering.SaveItemAsync(inverter, inverterData with { PowerWatts = 6250, Version = 1 }, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.UpdateLayoutAsync(id, 1, "aprovar", ct));
            await engineering.SaveLayoutAsync(id, draft with { Version = 1, Rows = 2 }, null, ct);
            Assert.Equal(plant.Content, (await engineering.DownloadPlanAsync(id, ct)).Content);
            var alternate = await engineering.SaveLayoutAsync(null, draft with { Operation = Guid.NewGuid(), Name = "Alternativa solar" }, null, ct);
            await engineering.UpdateLayoutAsync(alternate, 1, "arquivar", ct);
            Assert.Equal(alternate, Assert.Single((await engineering.ListLayoutsAsync(order, null, true, 1, ct)).Rows).Id);
            await engineering.UpdateLayoutAsync(alternate, 2, "restaurar", ct);
            await engineering.UpdateLayoutAsync(alternate, 3, "aprovar", ct);
            await engineering.UpdateLayoutAsync(id, 2, "aprovar", ct);
            Assert.False((await engineering.ReadLayoutAsync(alternate, ct)).Selected);
            var approved = await engineering.ReadLayoutAsync(id, ct);
            Assert.Equal(6250, approved.Snapshot.InverterWatts);
            Assert.Equal(admin.User.Name, approved.ApprovedBy);
            Assert.True(approved.Selected);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString((await engineering.LayoutPdfAsync(id, ct)).Content));
            var (acceptedRevision, acceptanceId) = await VerifyProposals(inverter, technicianService, approved, proposal);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.UpdateLayoutAsync(alternate, 5, "vincular", ct));
            Assert.False(await engineering.MayChangeLayoutAsync(order, ct));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("projetos", new() { ["referencia"] = "Sem conversão", ["responsavel"] = "Responsável de teste" }));
            var project = new SolarProjectInput(Guid.NewGuid(), acceptanceId, $"Projeto fotovoltaico {stamp}", admin.User.Id, today, today.AddDays(18),
                "Preparar a visita\nConferir o material");
            Assert.Contains(await engineering.ProjectChoicesAsync(ct), row => row.Id == acceptanceId);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewProjectAsync(null, project with { Start = today.AddDays(-1) }, ct));
            var plan = await engineering.PreviewProjectAsync(null, project, ct);
            Assert.Equal(acceptedRevision, plan.Scope.Proposal);
            Assert.Equal(2, plan.Scope.Revision);
            Assert.Equal(3, plan.Scope.Items.Count);
            Assert.Equal(["Preparar a visita", "Conferir o material"], plan.Tasks);
            var created = await engineering.SaveProjectAsync(null, project, ct);
            Assert.Equal(created, await engineering.SaveProjectAsync(null, project, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveProjectAsync(null, project with { Operation = Guid.NewGuid() }, ct));
            await engineering.SaveProjectAsync(created, project with { Version = 1, Due = today.AddDays(20) }, ct);
            Assert.Equal(created, Assert.Single((await engineering.ListProjectsAsync(order, stamp, false, 1, ct)).Rows).Id);
            Assert.Equal(created, (await engineering.ReadAcceptanceAsync(acceptanceId, ct)).Project);
            Assert.Equal(today.AddDays(20), (await engineering.ReadProjectAsync(created, ct)).Plan.Due);
            await Advance("projetos", new() { ["referencia"] = "Tentativa de troca", ["responsavel"] = "Responsável de teste" });
            var linked = await work.GetAsync(order, false, ct);
            Assert.Equal(id, linked.SolarSource!.Layout!.Id);
            Assert.True(linked.SolarSource.Project!.Registered);
            Assert.Equal(created, linked.SolarSource.Project.Id);
            var registeredProject = await engineering.ReadProjectAsync(created, ct);
            Assert.Contains(registeredProject.Code, linked.History.Single(row => row.Stage == "projetos").Values);
            Assert.DoesNotContain("Tentativa de troca", linked.History.Single(row => row.Stage == "projetos").Values);
            Assert.Equal("Instalação", registeredProject.Stage);
            Assert.Equal("instalacao", linked.Next!.Key);
            return (id, acceptedRevision, acceptanceId, created);
        }

        async Task<(Guid Proposal, Guid Acceptance)> VerifyProposals(Guid inverter, SolarEngineering technician, SolarLayoutView layout,
            Dictionary<string, string?> legacyFields)
        {
            var templates = new DocumentTemplates(db, admin, audit, product);
            var team = new TeamAdministration(db, admin, audit, product, protection);
            var salesAccount = new Account { Issuer = "teste.solar", Subject = Guid.NewGuid().ToString("D"),
                Name = "Nome da conta de teste", Email = $"vendas-{stamp}@example.invalid" };
            var otherUnitAccount = new Account { Issuer = "teste.solar", Subject = Guid.NewGuid().ToString("D"),
                Name = "Vendedor de outra filial", Email = $"vendas-filial-{stamp}@example.invalid" };
            var anotherBranch = await db.Branches.Where(row => row.CompanyId == admin.CompanyId && row.Id != admin.BranchId && row.Active)
                .Select(row => row.Id).FirstAsync(ct);
            var salesMember = new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = salesAccount.Id,
                Role = Roles.Technician, Permissions = [Permission.Operations], Active = true };
            db.Accounts.AddRange(salesAccount, otherUnitAccount);
            db.Memberships.AddRange(salesMember, new Membership { CompanyId = admin.CompanyId, BranchId = anotherBranch,
                AccountId = otherUnitAccount.Id, Role = Roles.Technician, Permissions = [Permission.Operations], Active = true });
            await db.SaveChangesAsync(ct);

            var sellerName = "Marina Comerciante";
            var sellerTitle = "Consultora solar";
            const string privateCpf = "111.444.777-35";
            var sellerProfile = new SolarTeamProfile(JobTitle: sellerTitle, Cpf: privateCpf, Phone: "(31) 3333-0100");
            await team.UpdateSolarMemberAsync(salesMember.Id, new(sellerName,
                new(Roles.Technician, [Permission.Operations], true, salesMember.Version, null), sellerProfile), null, verification, ct);

            var template = new DocumentInput("Modelo solar " + stamp, "Proposta", "Projeto especial",
                "Preparada para {{cliente}}.\nComercial {{vendedor.nome}} / {{vendedor.cargo}}.", null);
            Assert.Throws<InvalidData>(() => templates.Preview(template with { Kind = "Relatório" }));
            var samplePdf = Encoding.Latin1.GetString(templates.PreviewPdf(templates.Preview(template)));
            Assert.Contains("Marina Exemplo", samplePdf);
            Assert.Contains("Consultora comercial", samplePdf);
            var model = await templates.SaveAsync(null, template, true, ct);
            var modelRevision = (await templates.GetAsync(model, 1, ct)).Revision!.Id;
            var material = new SolarCommercialInput(Guid.NewGuid(), null, "Material fotovoltaico " + stamp, SolarEngineering.ProposalModel,
                "PDF", "Texto do catálogo comercial para {{cliente}}.\nAtendimento por {{vendedor.nome}} / {{vendedor.cargo}}.", today.AddDays(10));
            Assert.Throws<InvalidData>(() => SolarEngineering.PreviewCommercial(material with { Body = "{{desconhecido}}" }));
            Assert.Throws<InvalidData>(() => SolarEngineering.PreviewCommercial(material with { ReviewOn = new(2200, 1, 1) }));
            var materialId = await engineering.SaveCommercialAsync(null, material, ct);
            Assert.DoesNotContain(await engineering.ProposalTemplatesAsync(null, ct), row => row.Id == materialId);
            await Assert.ThrowsAsync<AccessDenied>(() => technician.ChangeCommercialAsync(materialId, 1, "publicar", ct));
            await engineering.ChangeCommercialAsync(materialId, 1, "publicar", ct);
            Assert.Contains(await engineering.ProposalTemplatesAsync(null, ct), row => row.Id == materialId);
            var service = await engineering.SaveItemAsync(null, new(Guid.NewGuid(), SolarEngineering.Service, "Instalação " + stamp,
                null, null, null, null, null, 5000), ct);
            var initialDefaults = await engineering.ProposalDefaultsAsync(ct, manage: true);
            var defaults = new SolarProposalDefaults(45, true, modelRevision, "Condições comerciais de teste", "Termos iniciais de teste",
                new(.95m, 5.25m, 12m, 679.37m), initialDefaults.Version, LinkDays: 60);
            await Assert.ThrowsAsync<AccessDenied>(() => technician.SaveProposalDefaultsAsync(defaults, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveProposalDefaultsAsync(defaults with { Template = Guid.NewGuid() }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveProposalDefaultsAsync(defaults with { ValidityDays = 0 }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveProposalDefaultsAsync(defaults with { LinkDays = 0 }, ct));
            await engineering.SaveProposalDefaultsAsync(defaults, ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveProposalDefaultsAsync(defaults, ct));
            var standardModule = await engineering.SaveItemAsync(null, new(Guid.NewGuid(), SolarEngineering.Module, "Módulo padrão " + stamp,
                null, null, null, defaults.Design!.ModuleWatts, 2.25m, 650), ct);
            Assert.Equal(standardModule, await engineering.SuggestedModuleAsync(ct));
            Assert.Equal(1916.25m, (await engineering.DesignDefaultsAsync(ct)).AnnualIrradiation());
            var input = new SolarProposalInput(Guid.NewGuid(), order, null, "Proposta " + stamp, 20, null,
                "Entrada de 40% e saldo na instalação.", null, [new(module, 14, null), new(inverter, 1, 6000), new(service, 1, null)]);
            Assert.Contains(await engineering.ProposalOrdersAsync(ct), row => row.Id == order);
            var choices = await engineering.ProposalSellerOptionsAsync(order, ct);
            Assert.Equal(admin.User.Id, choices.Suggested);
            Assert.Contains(choices.People, row => row.Id == salesAccount.Id && row.Label == sellerName);
            Assert.DoesNotContain(choices.People, row => row.Id == otherUnitAccount.Id);
            await Assert.ThrowsAsync<AccessDenied>(() => technician.ProposalSellerOptionsAsync(order, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewProposalAsync(null, input with { Seller = otherUnitAccount.Id }, ct));
            Assert.Equal(admin.User.Id, (await engineering.PreviewProposalAsync(null, input, ct)).Seller?.Id);
            input = input with { Seller = salesAccount.Id };
            Assert.Contains(await engineering.ProposalTemplatesAsync(null, ct), row => row.Id == modelRevision);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewProposalAsync(null,
                input with { Items = [new(module, 12, null), new(inverter, 1, 6000)] }, ct));
            var preview = await engineering.PreviewProposalAsync(null, input, ct);
            Assert.Equal(21450, preview.Total);
            Assert.Equal(17160, preview.SubtotalCost);
            Assert.Equal(today.AddDays(45), preview.ValidUntil);
            Assert.Equal(modelRevision, preview.Template?.Id);
            Assert.Equal(defaults.Terms, preview.Terms);
            Assert.Equal(defaults.CommercialNotes, preview.CommercialNotes);
            Assert.Equal(new SolarProposalSeller(salesAccount.Id, sellerName, sellerTitle), preview.Seller);
            var cleared = await engineering.PreviewProposalAsync(null, input with { Template = Guid.Empty, Terms = "", Seller = Guid.Empty }, ct);
            Assert.Null(cleared.Template);
            Assert.Null(cleared.Seller);
            Assert.Equal("", cleared.Terms);
            Assert.Equal(layout.Id, preview.Basis.Layout.Id);
            Assert.Equal(comparison, preview.Basis.Comparison!.Id);
            Assert.Equal(1, preview.Items[0].Revision);
            var firstQuote = await engineering.SaveProposalAsync(null, input, ct);
            Assert.Equal(firstQuote, await engineering.SaveProposalAsync(null, input, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveProposalAsync(null, input with { Seller = Guid.Empty }, ct));
            Assert.Equal(firstQuote, Assert.Single((await engineering.ListProposalsAsync(order, stamp, false, 1, ct)).Rows).Id);
            await Assert.ThrowsAsync<AccessDenied>(() => technician.ReadProposalAsync(firstQuote, ct));
            await Assert.ThrowsAsync<AccessDenied>(() => technician.ProposalPreviewPdfAsync(firstQuote, ct));
            await Assert.ThrowsAsync<AccessDenied>(() => technician.ProposalShareAsync(firstQuote, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ChangeProposalShareAsync(firstQuote, 1, "gerar", ct));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("propostas", legacyFields));
            await engineering.UpdateProposalAsync(firstQuote, 1, "arquivar", ct);
            await engineering.UpdateProposalAsync(firstQuote, 2, "restaurar", ct);
            await engineering.SaveProposalAsync(firstQuote, input with { Version = 3, Title = "Proposta confirmada " + stamp }, ct);
            var quoteDraft = await engineering.ReadProposalAsync(firstQuote, ct);
            var draftPdf = Encoding.Latin1.GetString((await engineering.ProposalPreviewPdfAsync(firstQuote, ct)).Content);
            Assert.Contains("Projeto especial", draftPdf);
            Assert.Contains($"Comercial {sellerName} / {sellerTitle}", draftPdf);
            Assert.DoesNotContain(privateCpf, draftPdf);
            Assert.DoesNotContain("3333-0100", draftPdf);
            Assert.DoesNotContain("17.160,00", draftPdf);
            await engineering.UpdateProposalAsync(firstQuote, quoteDraft.Version, "publicar", ct);
            await engineering.UpdateProposalAsync(firstQuote, quoteDraft.Version, "publicar", ct);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveProposalAsync(firstQuote, input with { Version = 5 }, ct));
            await Advance("propostas", new() { ["valor"] = "1", ["revisao"] = "9", ["validade"] = "2099-01-01" });
            var firstVersion = await engineering.ReadProposalAsync(firstQuote, ct);
            Assert.NotNull(firstVersion.Registered);
            Assert.True(firstVersion.Snapshot.MarkExpired);
            Assert.Equal("Expirada", (firstVersion with { ValidUntil = today.AddDays(-1) }).Status);
            Assert.Equal("Registrada na operação", (firstVersion with
            {
                ValidUntil = today.AddDays(-1), Snapshot = firstVersion.Snapshot with { MarkExpired = false }
            }).Status);
            var persistedDefaults = await engineering.ProposalDefaultsAsync(ct, manage: true);
            await engineering.SaveProposalDefaultsAsync(persistedDefaults with
            {
                ValidityDays = 5, MarkExpired = false, CommercialNotes = "Condições futuras", Terms = "Termos futuros", Template = null, LinkDays = null
            }, ct);
            Assert.Equal(60, (await engineering.ProposalDefaultsAsync(ct, manage: true)).LinkDays);
            Assert.Equal(firstQuote, await engineering.SaveProposalAsync(null, input, ct));
            var documents = new StageDocuments(db, work, templates, admin, audit, product);
            var offer = Assert.Single((await documents.ReadAsync(order, "propostas", ct)).Options);
            var issued = await documents.IssueAsync(order, new(offer.Definition.Key, offer.Source!.Value), ct);
            var oldPdf = (await documents.DownloadAsync(order, issued.Id, ct)).Content;
            var share = await engineering.ProposalShareAsync(firstQuote, ct);
            Assert.True(share.CanShare);
            Assert.Equal(today.AddDays(45), share.SuggestedExpiry);
            await engineering.ChangeProposalShareAsync(firstQuote, share.Version, "gerar", ct);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.ChangeProposalShareAsync(firstQuote, share.Version, "gerar", ct));
            var accessCode = await engineering.ProposalShareCodeAsync(firstQuote, ct);
            var publicProposal = await engineering.OpenPublicProposalAsync(accessCode, ct);
            Assert.Equal(firstVersion.Code, publicProposal.Code);
            Assert.Equal(firstVersion.ValidUntil, publicProposal.ExpiresOn);
            Assert.Equal(oldPdf, (await engineering.DownloadPublicProposalAsync(accessCode, ct)).Content);
            var measurement = await VerifyPublicMeasurementAsync(accessCode);

            var sharedRevision = await db.SolarProposalRevisions.SingleAsync(row => row.Id == firstQuote, ct);
            Assert.NotEqual(accessCode, sharedRevision.ShareHash);
            Assert.NotEqual(accessCode, sharedRevision.ShareSecret);
            var originalExpiry = sharedRevision.ShareUntil;
            sharedRevision.ShareUntil = today.AddDays(-1);
            await db.SaveChangesAsync(ct);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.DownloadPublicProposalAsync(accessCode, ct));
            sharedRevision.ShareUntil = originalExpiry;
            await db.SaveChangesAsync(ct);

            await engineering.ChangeProposalShareAsync(firstQuote, sharedRevision.Version, "revogar", ct);
            Assert.Null(await engineering.UseProposalMeasurementAsync(measurement, SolarEngineering.ViewMeasurementEvent, false, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicProposalAsync(accessCode, ct));
            await engineering.ChangeProposalShareAsync(firstQuote, sharedRevision.Version, "gerar", ct);
            var renewedCode = await engineering.ProposalShareCodeAsync(firstQuote, ct);
            Assert.NotEqual(accessCode, renewedCode);
            Assert.Equal(oldPdf, (await engineering.DownloadPublicProposalAsync(renewedCode, ct)).Content);
            var pdfText = Encoding.Latin1.GetString(oldPdf);
            Assert.Contains(layout.Code, pdfText);
            Assert.Contains(linkedComparison.Code, pdfText);
            Assert.Contains("21.450,00", pdfText);
            Assert.Contains("Projeto especial", pdfText);
            Assert.Contains($"Comercial {sellerName} / {sellerTitle}", pdfText);
            Assert.DoesNotContain(privateCpf, pdfText);
            Assert.Contains("Termos iniciais de teste", pdfText);
            Assert.DoesNotContain("Termos futuros", pdfText);
            Assert.DoesNotContain("17.160,00", pdfText);
            var stale = await engineering.SaveAcceptanceAsync(null, new(Guid.NewGuid(), firstQuote, "Responsável da revisão anterior", today, ""), null, ct);

            var newSellerTitle = "Gerente comercial";
            var currentSeller = await team.SolarMemberAsync(salesMember.Id, ct);
            await team.UpdateSolarMemberAsync(salesMember.Id, new(sellerName,
                new(Roles.Technician, [Permission.Operations], true, currentSeller.Member.Version, null), sellerProfile with { JobTitle = newSellerTitle }),
                null, verification, ct);
            Assert.Equal(sellerTitle, (await engineering.ReadProposalAsync(firstQuote, ct)).Snapshot.Seller?.JobTitle);

            await templates.SaveAsync(model, template with { Version = 1, Heading = "Modelo revisado" }, true, ct);
            var alternate = input with { Operation = Guid.NewGuid(), BasedOn = firstQuote, Margin = 0, Payment = "Pagamento em três etapas.", Template = materialId };
            var secondQuote = await engineering.SaveProposalAsync(null, alternate, ct);
            await engineering.ChangeCommercialAsync(materialId, 2, "arquivar", ct);
            Assert.DoesNotContain(await engineering.ProposalTemplatesAsync(null, ct), row => row.Id == materialId);
            Assert.Contains(await engineering.ProposalTemplatesAsync(materialId, ct), row => row.Id == materialId);
            var retained = await engineering.PreviewProposalAsync(secondQuote, alternate with { Version = 1 }, ct);
            Assert.Equal(materialId, retained.Template?.Id);
            Assert.True(retained.Template!.Commercial);
            Assert.Equal(newSellerTitle, retained.Seller?.JobTitle);
            Assert.Contains("Texto do catálogo comercial para", Encoding.Latin1.GetString((await engineering.ProposalPreviewPdfAsync(secondQuote, ct)).Content));
            var secondVersion = await engineering.ReadProposalAsync(secondQuote, ct);
            Assert.Equal(firstVersion.Code, secondVersion.Code);
            Assert.Equal(2, secondVersion.Number);
            Assert.Equal(17160, secondVersion.Total);
            Assert.Equal(firstVersion.ValidUntil, secondVersion.ValidUntil);
            Assert.Equal(defaults.Terms, secondVersion.Snapshot.Terms);
            Assert.True(secondVersion.Snapshot.MarkExpired);
            Assert.Equal(firstQuote, (await engineering.CompareProposalAsync(secondQuote, firstQuote, ct)).Id);
            await engineering.UpdateProposalAsync(secondQuote, secondVersion.Version, "publicar", ct);
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.OpenPublicProposalAsync(renewedCode, ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.ProposalShareCodeAsync(firstQuote, ct));
            Assert.Equal("propostas", (await work.GetAsync(order, false, ct)).Next!.Key);
            await Advance("propostas", []);
            Assert.Equal("Substituída", (await engineering.ReadProposalAsync(firstQuote, ct)).Status);
            Assert.Equal(oldPdf, (await documents.DownloadAsync(order, issued.Id, ct)).Content);
            var updated = await engineering.ReadProposalAsync(secondQuote, ct);
            Assert.NotNull(updated.Registered);
            Assert.Equal(2, (await documents.ReadAsync(order, "propostas", ct)).Options.Count);
            var send = await documents.IssueAsync(order, new("proposta-solar", updated.Registered!.Value), ct);
            var newPdf = Encoding.Latin1.GetString((await documents.DownloadAsync(order, send.Id, ct)).Content);
            Assert.Contains("17.160,00", newPdf);
            Assert.Contains("Pagamento em três etapas", newPdf);
            Assert.Contains("Texto do catálogo comercial para", newPdf);
            Assert.Contains("Material fotovoltaico " + stamp, newPdf);
            Assert.Contains($"Atendimento por {sellerName} / {newSellerTitle}", newPdf);
            Assert.DoesNotContain(sellerTitle, newPdf);
            var activeOpportunity = await sales.ReadOpportunityAsync(opportunity, ct);
            await sales.MoveAsync(opportunity, activeOpportunity.Version, "negociar", null, ct);
            var radar = await sales.ReadRadarAsync(new(SolarSales.Negotiating, "Indicação", admin.User.Id, today, today), 1, true, ct);
            var negotiation = Assert.Single(radar.Rows, row => row.Id == opportunity);
            var commercialDuringProposal = await sales.CommercialDashboardAsync(null, "meus", ct);
            Assert.Equal(1, Assert.Single(commercialDuringProposal.ByProposalStatus, row => row.Name == "Substituída").Count);
            Assert.Equal(1, Assert.Single(commercialDuringProposal.ByProposalStatus, row => row.Name == "Registrada").Count);
            Assert.Equal("Proposta registrada", negotiation.AmountSource);
            Assert.Equal(updated.Total, negotiation.NegotiationAmount);
            Assert.True(negotiation.HasProposal);
            await Assert.ThrowsAsync<InvalidData>(() => Advance("aceite", new() { ["aceito"] = "true", ["data"] = today.AddDays(-1).ToString("yyyy-MM-dd") }));
            await Assert.ThrowsAsync<InvalidData>(() => Advance("aceite", new() { ["aceito"] = "true", ["data"] = today.ToString("yyyy-MM-dd") }));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ConfirmAcceptanceAsync(stale, 1, Guid.NewGuid(), ct));
            var accepted = new SolarAcceptanceInput(Guid.NewGuid(), secondQuote, "Responsável fictício", today, "Pagamento em três etapas conferido.");
            var receipt = new SolarFileInput("comprovante-ficticio.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF"));
            Assert.Equal(secondQuote, (await engineering.PreviewAcceptanceAsync(accepted, ct)).Revision);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveAcceptanceAsync(null, accepted, new("invalido.pdf", [1, 2, 3]), ct));
            var capture = await engineering.SaveAcceptanceAsync(null, accepted, receipt, ct);
            Assert.Equal(capture, await engineering.SaveAcceptanceAsync(null, accepted, receipt, ct));
            await Assert.ThrowsAsync<AccessDenied>(() => technician.AcceptanceProofAsync(capture, ct));
            await engineering.SaveAcceptanceAsync(capture, accepted with { Version = 1, Notes = "Comprovante preservado após edição." }, null, ct);
            Assert.Equal(receipt.Content, (await engineering.AcceptanceProofAsync(capture, ct)).Content);
            var confirmation = Guid.NewGuid();
            Assert.True((await engineering.ConfirmAcceptanceAsync(capture, 2, confirmation, ct)).Pending);
            Assert.True((await engineering.ConfirmAcceptanceAsync(capture, 2, confirmation, ct)).Pending);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveAcceptanceAsync(capture, accepted with { Version = 2 }, null, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ProjectScopeAsync(capture, ct));
            var queue = await work.GetAsync(order, false, ct);
            var pending = Assert.Single(queue.Approvals!, row => row.Pending);
            await Assert.ThrowsAsync<AccessDenied>(() => work.DecideApprovalAsync(order, pending.Id, new(queue.Order.Version, true, null), ct));
            await ReviewAsPeerAsync();
            Assert.True((await engineering.ReadAcceptanceAsync(capture, ct)).Confirmed);
            Assert.True((await engineering.ConfirmAcceptanceAsync(capture, 2, confirmation, ct)).Confirmed);
            Assert.Null((await engineering.ReadProposalAsync(firstQuote, ct)).Accepted);
            Assert.NotNull((await engineering.ReadProposalAsync(secondQuote, ct)).Accepted);
            Assert.Equal(SolarSales.Won, (await sales.ReadOpportunityAsync(opportunity, ct)).State);
            var commercialAfterAcceptance = await sales.CommercialDashboardAsync(null, "meus", ct);
            Assert.Equal(commercialDuringProposal.Period.Proposals, commercialAfterAcceptance.Period.Proposals);
            Assert.Equal(commercialDuringProposal.Period.ApprovedRevenue + updated.Total, commercialAfterAcceptance.Period.ApprovedRevenue);
            Assert.Equal(1, Assert.Single(commercialAfterAcceptance.ByProposalStatus, row => row.Name == "Aceita").Count);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveProposalAsync(null, alternate with { Operation = Guid.NewGuid(), BasedOn = secondQuote }, ct));
            return (secondQuote, capture);
        }

        async Task<Guid> VerifyMandateAsync()
        {
            var reviewer = new Access();
            var reviewerAudit = new AccessService(db, reviewer);
            var colleague = Assert.IsType<Account>(reviewerAccount);
            async Task UseReviewerAsync() => await reviewerAudit.ResolveAsync(colleague.Issuer, colleague.Subject, colleague.Name, colleague.Email,
                false, admin.CompanyId, admin.BranchId, ct);

            var team = new TeamAdministration(db, reviewer, reviewerAudit, product, protection);
            var target = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
                && row.AccountId == admin.User.Id, ct);
            var profile = new SolarTeamProfile(Engineer: true, Crea: "MG-123456", CreaState: "MG");
            const string engineerName = "Engenheiro responsável fictício";
            async Task SetEngineerAsync(SolarTeamProfile change)
            {
                await UseReviewerAsync();
                await team.UpdateSolarMemberAsync(target.Id, new(engineerName, new(target.Role, target.Permissions, true, target.Version, null),
                    change), null, verification, ct);
                await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
            }

            await SetEngineerAsync(new SolarTeamProfile());
            var file = new SolarFileInput("procuracao-demonstracao.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\nDocumento ficticio\n%%EOF"));
            var input = new SolarTechnicalInput(Guid.NewGuid(), projectId, null, "Procuração de demonstração", SolarEngineering.TechnicalMandate,
                "Nome enviado pelo formulário", "A", "");
            await Assert.ThrowsAsync<InvalidData>(() => engineering.PreviewTechnicalDocumentAsync(null, input, file, ct));
            await SetEngineerAsync(profile);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveTechnicalDocumentAsync(null, input, null, ct));
            Assert.Equal(engineerName, (await engineering.PreviewTechnicalDocumentAsync(null, input, file, ct)).Responsible);
            var mandate = await engineering.SaveTechnicalDocumentAsync(null, input, file, ct);
            Assert.Equal(mandate, await engineering.SaveTechnicalDocumentAsync(null, input, file, ct));
            var draft = await engineering.ReadTechnicalDocumentAsync(mandate, ct);
            Assert.False(draft.CanPublish);
            var digest = Convert.ToHexString(SHA256.HashData(file.Content));
            Assert.Equal(digest, draft.Mandate?.HashToSign);
            var confirmation = new SolarMandateConfirmation(draft.Version, digest, true);
            await Assert.ThrowsAsync<InvalidData>(() => engineering.ChangeTechnicalDocumentAsync(mandate, draft.Version, "publicar", ct));
            await Assert.ThrowsAsync<MissingRecord>(() => engineering.MandateReceiptAsync(mandate, ct));
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SignMandateAsync(mandate, confirmation with { Confirmed = false }, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SignMandateAsync(mandate, confirmation with { Sha256 = new string('A', 64) }, ct));
            await UseReviewerAsync();
            var other = new SolarEngineering(db, reviewer, reviewerAudit, product, new WorkService(db, reviewer, reviewerAudit, product),
                new ExternalEstimates(http, reviewer, product, null), protection, verification);
            Assert.Null((await other.ReadTechnicalDocumentAsync(mandate, ct)).Mandate?.HashToSign);
            await Assert.ThrowsAsync<AccessDenied>(() => other.SignMandateAsync(mandate, confirmation, ct));
            await SetEngineerAsync(new SolarTeamProfile());
            Assert.Null((await engineering.ReadTechnicalDocumentAsync(mandate, ct)).Mandate?.HashToSign);
            await Assert.ThrowsAsync<AccessDenied>(() => engineering.SignMandateAsync(mandate, confirmation, ct));
            await SetEngineerAsync(profile);

            await engineering.SignMandateAsync(mandate, confirmation, ct);
            await engineering.SignMandateAsync(mandate, confirmation, ct);
            var signed = await engineering.ReadTechnicalDocumentAsync(mandate, ct);
            Assert.False(signed.CanEdit);
            Assert.True(signed.CanPublish);
            Assert.Equal(confirmation.Version + 1, signed.Version);
            Assert.Equal("MG-123456", signed.Mandate?.Signature?.Crea);
            Assert.Equal(admin.User.Id, signed.Mandate?.Signature?.Actor);
            Assert.Equal(1, await db.Audit.CountAsync(row => row.EntityId == mandate && row.Action == "solar.procuracao_assinar", ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => engineering.SaveTechnicalDocumentAsync(mandate, input with { Version = signed.Version }, file, ct));
            Assert.Equal(file.Content, (await engineering.TechnicalDocumentFileAsync(mandate, false, ct)).Content);
            var receipt = Encoding.Latin1.GetString((await engineering.MandateReceiptAsync(mandate, ct)).Content);
            Assert.Contains(digest, receipt);
            Assert.Contains("MG-123456", receipt);
            await engineering.ChangeTechnicalDocumentAsync(mandate, signed.Version, "publicar", ct);
            var again = input with { Operation = Guid.NewGuid(), BasedOn = mandate, ExternalRevision = "B" };
            await Assert.ThrowsAsync<InvalidData>(() => engineering.SaveTechnicalDocumentAsync(null, again with { Kind = "Termo" }, file, ct));
            var next = await engineering.SaveTechnicalDocumentAsync(null, again, null, ct);
            Assert.Null((await engineering.ReadTechnicalDocumentAsync(next, ct)).Mandate?.Signature);
            Assert.Equal(receipt, Encoding.Latin1.GetString((await engineering.MandateReceiptAsync(mandate, ct)).Content));
            return mandate;
        }

        async Task ReviewAsPeerAsync()
        {
            var queue = await work.GetAsync(order, false, ct);
            var pending = Assert.Single(queue.Approvals!, row => row.Pending);
            if (reviewerAccount is null)
            {
                reviewerAccount = new Account { Issuer = "teste.solar", Subject = Guid.NewGuid().ToString("D"), Name = "Revisora de teste", Email = stamp + "@example.test" };
                db.Accounts.Add(reviewerAccount);
                db.Memberships.Add(new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId,
                    AccountId = reviewerAccount.Id, Role = Roles.Administrator, Permissions = [Permission.Operations, Permission.Finance] });
                await db.SaveChangesAsync(ct);
            }
            var reviewer = new Access();
            var reviewerAudit = new AccessService(db, reviewer);
            await reviewerAudit.ResolveAsync(reviewerAccount.Issuer, reviewerAccount.Subject, reviewerAccount.Name, reviewerAccount.Email,
                false, admin.CompanyId, admin.BranchId, ct);
            await new WorkService(db, reviewer, reviewerAudit, product).DecideApprovalAsync(order, pending.Id, new(queue.Order.Version, true, null), ct);
            await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        }

        async Task Advance(string stage, Dictionary<string, string?> fields)
        {
            var current = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            Assert.False((await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, fields), false, ct)).Held);
        }
    }

    private sealed class ExportTestClock(DateTimeOffset current) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = current;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    private sealed class SolarRadiationHandler : HttpMessageHandler
    {
        public Uri? Request { get; private set; }
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request.RequestUri;
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"inputs":{"meteo_data":{"radiation_db":"PVGIS-SARAH3","year_min":2005,"year_max":2023}},
                     "outputs":{"totals":{"fixed":{"E_y":1537.65,"H(i)_y":2029.32}}}}
                    """, Encoding.UTF8, "application/json")
            });
        }
    }
}
