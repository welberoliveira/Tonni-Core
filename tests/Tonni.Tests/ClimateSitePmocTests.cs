using System.Data;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateSitePmocCombinesEquipmentAtTheSiteAndKeepsTheIssuedRevision()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var routines = new ClimatePlans(db, admin, audit, work, product);
        var procedures = new ClimateProcedures(db, admin, audit, product);
        var service = new ClimateSitePmocs(db, admin, audit, product);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var today = ClimatePortal.Today;
        var scope = await service.SiteAsync(fixture.Client, fixture.Place, ct);
        Assert.Contains(await service.ClientsAsync(fixture.Unique, null, ct), row => row.Id == fixture.Client);
        Assert.Contains(await service.PlacesAsync(fixture.Client, fixture.Place, ct), row => row.Id == fixture.Place);
        Assert.Equal(fixture.Assets.Take(2).Order(), (await service.EquipmentAsync(fixture.Client, fixture.Place, ct)).Select(row => row.Id).Order());
        var initial = new ClimateSitePmocData("Predial e comercial", "Responsável fictício", "Locatário", "Contato fictício",
            "", "", "", today, today.AddDays(20), "", "Manter a lista no local.", [fixture.Assets[0], fixture.Assets[1]]);
        var input = new ClimateSitePmocInput(Guid.NewGuid(), 0, fixture.Client, fixture.Place, initial);
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null,
            input with { Data = initial with { Equipment = [fixture.Assets[2]] } }, ct));
        var id = await service.SaveAsync(null, input, ct);
        Assert.Equal(id, await service.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var draft = await service.ReadAsync(id, 1, ct);
        Assert.Equal(ClimateSitePmocs.Draft, draft.Plan.Status);
        var locationStates = await service.LocationStatusesAsync([fixture.Place, fixture.Elsewhere], ct);
        Assert.Equal(new ClimateLocationPmoc(id, ClimateSitePmocs.Draft), Assert.Single(locationStates).Value);
        Assert.Equal(scope.Place, draft.Plan.Place);
        Assert.Matches("^PC[0-9]+$", draft.Plan.Code);
        Assert.Equal(id, Assert.Single((await service.ListAsync(fixture.Unique, ClimateSitePmocs.Draft, fixture.Place, 1, ct)).Rows).Id);
        Assert.False((await service.PreviewAsync(id, ct)).Ready);

        var checklist = await procedures.SaveAsync(null, new(Guid.NewGuid(), 0, "Limpeza mensal", "Climatização",
            "Preventiva", "Manual interno fictício", null, [new("Inspeção", ["Conferir filtro", "Verificar dreno"])], false), ct);
        var plan1 = new ClimateRoutineInput(Guid.NewGuid(), fixture.Assets[0], null, admin.User.Id, "Ciclo mensal", "Rotina fictícia",
            today, 1, ProcedureId: checklist);
        var first = await routines.SaveRoutineAsync(null, plan1, ct);
        var plan2 = new ClimateRoutineInput(Guid.NewGuid(), fixture.Assets[1], null, admin.User.Id, "Ciclo semestral", "Inspecionar ventilação",
            today, 6);
        await routines.SaveRoutineAsync(null, plan2, ct);
        var ready = initial with { TechnicalResponsible = "Técnica fictícia", ProfessionalRegistration = "Registro fictício 123",
            TechnicalReference = "Referência técnica fictícia", EmergencyPlan = "Registre a ocorrência e avise o responsável." };
        await service.SaveAsync(id, input with { Version = draft.Plan.Version, Data = ready }, ct);
        var previous = await service.PreviewAsync(id, ct);
        Assert.True(previous.Ready);
        Assert.Contains(previous.Lines, line => line.Contains("Verificar dreno"));
        await routines.SaveRoutineAsync(first, plan1 with { Version = 1, Name = "Ciclo mensal atualizado" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(id, new(Guid.NewGuid(), previous.Version, previous.Digest), ct));
        var withoutBrandChange = await service.PreviewAsync(id, ct);
        var appearance = new AppearanceService(db, admin, audit, product, new FileVerification(null, 0, false));
        var identity = new ClimateCompanyIdentity(db, admin, audit, new CompanyService(db, admin, audit), appearance);
        var company = await identity.ReadAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveTechnicalAsync(company.Technical with { Responsible = "Engenheira fictícia", Registration = "" }, ct));
        await identity.SaveTechnicalAsync(company.Technical with { Responsible = "Engenheira fictícia", Registration = "CREA-MG 000000" }, ct);
        Assert.Equal("CREA-MG 000000", (await service.DefaultTechnicalAsync(ct))?.Registration);
        Assert.Equal("Técnica fictícia", (await service.ReadAsync(id, 1, ct)).Data.TechnicalResponsible);
        var profile = await identity.ReadAsync(ct);
        using var bitmap = new SKBitmap(160, 50);
        bitmap.Erase(SKColors.DeepSkyBlue);
        using var image = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        using var stream = new MemoryStream(image.ToArray());
        var brand = profile.Brand with { Name = "Identidade QA Climatização", Color = "#2457A7", Contact = "contato@teste.example" };
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveBrandAsync(brand with { Version = company.Brand.Version }, null, false, ct));
        await identity.SaveBrandAsync(brand, new Upload("marca.jpg", stream, stream.Length), false, ct);
        var saved = await identity.ReadAsync(ct);
        Assert.Equal("contato@teste.example", saved.Brand.Contact);
        Assert.NotNull(saved.LogoPath);
        var logo = await appearance.LogoAsync(admin.CompanyId, saved.Brand.AppearanceVersion, ct);
        Assert.Equal("image/png", FileVerification.MediaType("marca.png", logo));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(id, new(Guid.NewGuid(), withoutBrandChange.Version, withoutBrandChange.Digest), ct));
        var beforeAddress = await service.PreviewAsync(id, ct);
        var provider = new ClimateCompanyProvider("(31) 99999-0000", "Comercial@example.invalid", "30000000",
            "Rua Prestadora de Teste", "12", "Sala 3", "Centro", "Belo Horizonte", "mg");
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveDataAsync(saved.Data with { Provider = provider with { PostalCode = "XYZ" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveDataAsync(saved.Data with { Provider = provider with { State = "XY" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveDataAsync(saved.Data with { Provider = provider with { Email = "inválido" } }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => identity.SaveDataAsync(saved.Data with { Provider = provider with { Phone = "999 letras" } }, ct));
        await identity.SaveDataAsync(saved.Data with { Provider = provider }, ct);
        var companyRecord = (await identity.ReadAsync(ct)).Data;
        Assert.Equal(provider with { State = "MG", PostalCode = "30000-000", Email = "comercial@example.invalid" }, companyRecord.Provider);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => identity.SaveDataAsync(saved.Data with { Provider = new() }, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => service.IssueAsync(id, new(Guid.NewGuid(), beforeAddress.Version, beforeAddress.Digest), ct));
        var confirmed = await service.PreviewAsync(id, ct);
        Assert.Contains(confirmed.Lines, line => line.Contains("Endereço da prestadora: Rua Prestadora de Teste"));
        Assert.Contains(confirmed.Lines, line => line.Contains("CEP 30000-000"));
        var request = new ClimateSitePmocConfirmation(Guid.NewGuid(), confirmed.Version, confirmed.Digest);
        var issuance = await service.IssueAsync(id, request, ct);
        Assert.Equal(issuance, await service.IssueAsync(id, request, ct));
        var issued = await service.ReadAsync(id, 1, ct);
        Assert.Equal(ClimateSitePmocs.Current, issued.Plan.Status);
        Assert.Equal(new ClimateLocationPmoc(id, ClimateSitePmocs.Current), (await service.LocationStatusesAsync([fixture.Place], ct))[fixture.Place]);
        Assert.Equal(1, Assert.Single(issued.History).Revision);
        Assert.Equal(id, Assert.Single((await service.ListAsync(fixture.Unique, ClimateSitePmocs.Current, fixture.Place, 1, ct)).Rows).Id);
        var pdf = await service.DownloadAsync(id, issuance, ct);
        Assert.Equal(issued.Plan.Code + "-R1.pdf", pdf.Name);
        var contents = Encoding.Latin1.GetString(pdf.Content);
        Assert.Contains("Ciclo mensal atualizado", contents);
        Assert.Contains("Ciclo semestral", contents);
        Assert.Contains("Verificar dreno", contents);
        Assert.Contains("Técnica fictícia", contents);
        Assert.Contains("Identidade QA Climatização", contents);
        Assert.Contains("contato@teste.example", contents);
        Assert.Contains("Rua Prestadora de Teste", contents);
        Assert.Contains("comercial@example.invalid", contents);
        Assert.Contains("/Marca Do", contents);
        var repeat = await service.PreviewAsync(id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => service.IssueAsync(id, new(Guid.NewGuid(), repeat.Version, repeat.Digest), ct));

        var assets = new ClimateAssets(db, admin, audit, product);
        var equipmentPdf = await assets.EquipmentPdfAsync(fixture.Assets[0], ct);
        Assert.Contains("contato@teste.example", Encoding.Latin1.GetString(equipmentPdf.Content));
        Assert.Contains("Rua Prestadora de Teste", Encoding.Latin1.GetString(equipmentPdf.Content));
        await identity.SaveDataAsync(companyRecord with { Provider = null }, ct);
        var previousProvider = (await identity.ReadAsync(ct)).Data;
        Assert.Equal(companyRecord.Provider, previousProvider.Provider);
        await identity.SaveDataAsync(previousProvider with { Provider = provider with { Street = "Rua Nova da Prestadora" } }, ct);
        var newBrand = (await identity.ReadAsync(ct)).Brand;
        await identity.SaveBrandAsync(newBrand with { Contact = "novo-contato@teste.example" }, null, true, ct);
        var pmocRoom = (await service.EquipmentAsync(fixture.Client, fixture.Place, ct)).First().RoomId;
        var room = await assets.GetAsync("ambientes", pmocRoom, ct);
        await assets.SaveAsync("ambientes", pmocRoom, room.Form with
        {
            Room = new ClimateRoomProfile
            {
                Type = "Sala técnica", FixedOccupants = 2, FloatingOccupants = 3, OutsideAir = "Com sistema de ar exterior",
                MinimumTemperature = 18.5m, MaximumTemperature = 25m, TargetTemperature = 20m, TargetHumidity = 60m
            }
        }, ct);
        await service.SaveAsync(id, input with { Version = issued.Plan.Version, Data = ready with { Notes = "Novo texto da revisão." } }, ct);
        var updated = await service.PreviewAsync(id, ct);
        Assert.Contains(updated.Lines, line => line == "Faixa de temperatura: 18,5 a 25 °C");
        Assert.Contains(updated.Lines, line => line == "Ocupantes fixos: 2");
        var revision = await service.IssueAsync(id, new(Guid.NewGuid(), updated.Version, updated.Digest), ct);
        Assert.Equal(pdf.Content, (await service.DownloadAsync(id, issuance, ct)).Content);
        var revisedPdf = Encoding.Latin1.GetString((await service.DownloadAsync(id, revision, ct)).Content);
        Assert.Contains("Novo texto da revisão.", revisedPdf);
        Assert.Contains("novo-contato@teste.example", revisedPdf);
        Assert.Contains("Rua Nova da Prestadora", revisedPdf);
        Assert.DoesNotContain("Rua Prestadora de Teste", revisedPdf);
        Assert.DoesNotContain("/Marca Do", revisedPdf);
        Assert.Equal(new[] { 2, 1 }, (await service.ReadAsync(id, 1, ct)).History.Select(row => row.Revision));

        var alternate = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id
            && row.BranchId != admin.BranchId && row.Active, ct);
        var outside = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var other = new ClimateSitePmocs(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => other.DownloadAsync(id, issuance, ct));
        Assert.Empty(await other.LocationStatusesAsync([fixture.Place], ct));
        Assert.DoesNotContain((await other.ListAsync(fixture.Unique, null, null, 1, ct)).Rows, row => row.Id == id);
        var tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var restricted = new ClimateSitePmocs(db, tech, new(db, tech), product);
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(null, input, ct));
        var techAudit = new AccessService(db, tech);
        var restrictedIdentity = new ClimateCompanyIdentity(db, tech, techAudit, new CompanyService(db, tech, techAudit),
            new AppearanceService(db, tech, techAudit, product, new FileVerification(null, 0, false)));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedIdentity.ReadAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedIdentity.SaveBrandAsync(brand, null, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedIdentity.SaveDataAsync(companyRecord with { Provider = new() }, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await identity.SaveDataAsync((await identity.ReadAsync(ct)).Data with { Provider = new() }, ct);
        Assert.Null((await identity.ReadAsync(ct)).Data.Provider);
        Assert.Equal(pdf.Content, (await service.DownloadAsync(id, issuance, ct)).Content);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateSitePmocPortalChecksDateScopeAndRevocationForEachDownload()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var commercial = new ClimateCommercial(db, admin, audit, product, work, plans, company);
        var stageDocuments = new StageDocuments(db, work, new(db, admin, audit, product), admin, audit, product);
        var portal = new ClimatePortal(db, admin, audit, product, company, stageDocuments, commercial);
        var pmoc = new ClimateSitePmocs(db, admin, audit, product);
        var today = ClimatePortal.Today;
        var expiry = today.AddDays(2);
        await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), fixture.Assets[0], null, admin.User.Id, "Ciclo mensal", "Inspeção fictícia",
            today, 1), ct);
        var id = await pmoc.SaveAsync(null, new(Guid.NewGuid(), 0, fixture.Client, fixture.Place, new("Predial e comercial",
            "Responsável fictício", "Preposto", null, "Técnico fictício", "Cadastro fictício", "Referência fictícia", today, expiry,
            "Registre a ocorrência e avise a equipe.", null, [fixture.Assets[0]])), ct);
        var check = await pmoc.PreviewAsync(id, ct);
        var edition = await pmoc.IssueAsync(id, new(Guid.NewGuid(), check.Version, check.Digest), ct);
        var source = await portal.OriginAsync(ClimatePortal.SitePmocOrigin, edition, ct);
        Assert.Equal(fixture.Place, source.Place);
        Assert.Equal(expiry, source.MaximumExpiry);
        Assert.Contains(await portal.DocumentsAsync(fixture.Client, fixture.Place, "PMOC", null, null, ct), row => row.Id == edition);
        Assert.DoesNotContain(await portal.DocumentsAsync(fixture.Client, fixture.Elsewhere, null, null, null, ct), row => row.Id == edition);
        var link = new ClimatePortalInput(Guid.NewGuid(), fixture.Client, fixture.Place, ClimatePortal.SitePmocOrigin, edition, expiry);
        await Assert.ThrowsAsync<InvalidData>(() => portal.SaveAsync(null, link with { ExpiresOn = expiry.AddDays(1) }, ct));
        var share = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null, link, ct));
        Assert.Equal((await pmoc.DownloadAsync(id, edition, ct)).Content, (await portal.DownloadAsync(share.Secret, ct)).Content);
        var detail = await pmoc.ReadAsync(id, 1, ct);
        await pmoc.RevokeAsync(id, edition, new(detail.Plan.Version, "Revisão técnica necessária."), ct);
        Assert.Equal(ClimatePortal.Revoked, (await portal.ReadAsync(share.Id, ct)).Status);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.AccessAsync(share.Secret, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(share.Secret, ct));
        var revoked = await pmoc.ReadAsync(id, 1, ct);
        Assert.Equal(ClimateSitePmocs.Revoked, revoked.Plan.Status);
        Assert.Equal("Revisão técnica necessária.", Assert.Single(revoked.History).Reason);

        var next = await pmoc.PreviewAsync(id, ct);
        var secondEdition = await pmoc.IssueAsync(id, new(Guid.NewGuid(), next.Version, next.Digest), ct);
        var secondLink = Assert.IsType<ClimatePortalCreated>(await portal.SaveAsync(null,
            link with { Operation = Guid.NewGuid(), Document = secondEdition }, ct));
        var active = await pmoc.ReadAsync(id, 1, ct);
        await pmoc.SetArchivedAsync(id, active.Plan.Version, true, ct);
        var archived = await pmoc.ReadAsync(id, 1, ct);
        Assert.Equal(ClimateSitePmocs.Archived, archived.Plan.Status);
        Assert.Equal(ClimatePortal.Revoked, (await portal.ReadAsync(secondLink.Id, ct)).Status);
        await pmoc.SetArchivedAsync(id, archived.Plan.Version, false, ct);
        await Assert.ThrowsAsync<MissingRecord>(() => portal.DownloadAsync(secondLink.Secret, ct));
        Assert.NotEmpty((await pmoc.DownloadAsync(id, secondEdition, ct)).Content);
        await tx.RollbackAsync(ct);
    }
}
