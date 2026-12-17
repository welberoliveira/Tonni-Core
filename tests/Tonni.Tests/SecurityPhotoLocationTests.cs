using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SecurityPhotoLocationPersistsItsRevisionAndStampsTheSyncedPhoto()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente foto fictícia " + Guid.NewGuid().ToString("N")[..8], null, "Rua fictícia", "", ""), ct);
        var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var settings = await work.ReadSecurityPhotoLocationAsync(ct);
        if (settings.Enabled)
        {
            await work.SaveSecurityPhotoLocationAsync(settings with { Enabled = false }, ct);
            settings = await work.ReadSecurityPhotoLocationAsync(ct);
        }

        var input = new NewWork("Ordem anterior ao carimbo", client, technician.User.Id, today.AddDays(1));
        var legacy = await work.CreateAsync(input, ct);
        await work.SaveSecurityPhotoLocationAsync(settings with { Enabled = true }, ct);
        var enabled = await work.ReadSecurityPhotoLocationAsync(ct);
        Assert.Equal(settings.Version + 1, enabled.Version);
        await work.SaveSecurityPhotoLocationAsync(enabled, ct);
        Assert.Equal(enabled, await work.ReadSecurityPhotoLocationAsync(ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => work.SaveSecurityPhotoLocationAsync(settings, ct));
        var order = await work.CreateAsync(input with { Title = "Ordem com carimbo" }, ct);
        var optional = await work.CreateAsync(input with { Title = "Registro sem permissão de localização" }, ct);
        var other = await work.CreateAsync(input with { Title = "Ordem atribuída ao administrador", Assigned = admin.User.Id }, ct);
        await work.SaveSecurityPhotoLocationAsync(enabled with { Enabled = false }, ct);
        var later = await work.CreateAsync(input with { Title = "Ordem posterior à desativação" }, ct);

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var field = new WorkService(db, technician, new(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => field.ReadSecurityPhotoLocationAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => field.SaveSecurityPhotoLocationAsync(enabled, ct));
        var location = new SecurityPhotoLocation(-19.93711149m, -43.91895572m, DateTimeOffset.UtcNow.AddMinutes(-5), 12.34m);
        var picture = PhotoStampTestImage(SKColors.LightGray);
        var legacyVisit = await GoToPhotoChecklistAsync(field, legacy, ct);
        Assert.False(legacyVisit.Next!.PhotoLocationEnabled);
        Assert.False((await field.GetAsync(later, false, ct)).StageDefinitions!["checklists"].PhotoLocationEnabled);
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(legacy,
            PhotoStampAction(legacyVisit, picture, location, today), true, ct));

        var visit = await GoToPhotoChecklistAsync(field, order, ct);
        Assert.Equal(enabled.Version, visit.Order.WorkflowVersion);
        Assert.True(visit.Next!.PhotoLocationEnabled);
        Assert.True(Assert.Single(await field.FieldQueueAsync(ct), item => item.Order.Id == order).Next!.PhotoLocationEnabled);
        var submit = PhotoStampAction(visit, picture, location, today);
        await Assert.ThrowsAsync<MissingRecord>(() => field.AdvanceAsync(other, submit, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, submit with { Evidence = null, FieldReport = null }, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, submit with { PhotoLocation = location with { Latitude = 91 } }, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order, submit with { PhotoLocation = location with { Longitude = null } }, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order,
            submit with { PhotoLocation = location with { RecordedAt = DateTimeOffset.UtcNow.AddHours(1) } }, true, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(order,
            submit with { Evidence = "data:image/jpeg;base64," + Convert.ToBase64String(new byte[] {255,216,255,0,0,0,0,0,0,0}) }, true, ct));
        var completed = await field.AdvanceAsync(order, submit, true, ct);
        Assert.True((await field.AdvanceAsync(order, submit, true, ct)).Repeated);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.AdvanceAsync(order, submit with { PhotoLocation = null }, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.AdvanceAsync(order,
            submit with { PhotoLocation = location with { Longitude = -43.7m } }, true, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.AdvanceAsync(order,
            submit with { Evidence = PhotoStampTestImage(SKColors.Salmon) }, true, ct));
        var saved = Assert.Single((await field.GetAsync(order, true, ct)).History, row => row.Stage == "checklists");
        Assert.Equal(completed.Version, saved.ResultVersion);
        var coordinates = WorkService.ReadSecurityPhotoLocation(saved.Evidence);
        Assert.NotNull(coordinates);
        Assert.Equal(-19.937111m, coordinates.Latitude);
        Assert.Equal(-43.918956m, coordinates.Longitude);
        Assert.Equal(12.3m, coordinates.AccuracyMeters);
        Assert.Equal(location.RecordedAt!.Value.ToUnixTimeSeconds(), coordinates.RecordedAt!.Value.ToUnixTimeSeconds());
        var stamped = PhotoStampData(saved.Evidence);
        Assert.StartsWith("data:image/jpeg;base64,", stamped);
        Assert.NotEqual(picture, stamped);
        using var image = SKBitmap.Decode(Convert.FromBase64String(stamped.Split(',')[1]));
        Assert.Equal((480, 320), (image.Width, image.Height));
        Assert.True(image.GetPixel(300, 260).Red < 80);
        Assert.True(image.GetPixel(20, 20).Red > 175);

        var noLocation = await GoToPhotoChecklistAsync(field, optional, ct);
        var plain = PhotoStampAction(noLocation, picture, location, today) with { PhotoLocation = null };
        await field.AdvanceAsync(optional, plain, true, ct);
        var raw = Assert.Single((await field.GetAsync(optional, false, ct)).History, row => row.Stage == "checklists");
        Assert.Equal(picture, PhotoStampData(raw.Evidence));
        Assert.Null(WorkService.ReadSecurityPhotoLocation(raw.Evidence));
        var events = await db.Audit.AsNoTracking().Where(row => row.EntityId == order && row.Action.StartsWith("seguranca.evidencia_localizacao"))
            .Select(row => new { row.Action, row.Detail }).ToArrayAsync(ct);
        Assert.Equal(2, events.Length);
        Assert.All(events, row => Assert.Null(row.Detail));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task SecurityPhotoLocationSurvivesApprovalWithTheExactOriginalStamp()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", tech.CompanyId, tech.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var settings = await work.CurrentSettingsAsync(ct);
        var rules = WorkService.ReadRules(settings);
        var rule = new ApprovalRule(Guid.NewGuid(), "Conferência fictícia da foto", "checklists", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null);
        var checklist = rules.GetValueOrDefault("checklists") ?? new FlowRule(null, [], false);
        rules["checklists"] = checklist with { StampSecurityPhotos = true, Reviews = [rule] };
        await work.ConfigureAsync(new(rules, settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId), ct);
        var client = await new CompanyService(db, admin, audit).AddClientAsync(
            new("Cliente aprovação foto fictícia " + Guid.NewGuid().ToString("N")[..8], null, "Rua fictícia", "", ""), ct);
        var today = SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        var order = await work.CreateAsync(new("Ordem com aprovação de foto", client, tech.User.Id, today.AddDays(1)), ct);
        tech = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var field = new WorkService(db, tech, new(db, tech), product);
        var visit = await GoToPhotoChecklistAsync(field, order, ct);
        var location = new SecurityPhotoLocation(-19.9m, -44.0m, DateTimeOffset.UtcNow.AddMinutes(-2));
        var submit = PhotoStampAction(visit, PhotoStampTestImage(SKColors.LightGray), location, today);
        var sent = await field.AdvanceAsync(order, submit, true, ct);
        Assert.True(sent.AwaitingApproval);
        var approval = Assert.Single((await field.GetAsync(order, true, ct)).Approvals!);
        Assert.True(await db.Audit.AnyAsync(row => row.EntityId == order
            && row.Action == "seguranca.evidencia_localizacao_consultar", ct));
        Assert.True((await field.AdvanceAsync(order, submit, true, ct)).Repeated);
        var before = PhotoStampData(approval.Evidence);
        Assert.StartsWith("data:image/jpeg;base64,", before);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var confirmation = await work.DecideApprovalAsync(order, approval.Id, new(sent.Version, true, null), ct);
        await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.Equal(confirmation.Version, (await field.AdvanceAsync(order, submit, true, ct)).Version);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => field.AdvanceAsync(order, submit with { PhotoLocation = null }, true, ct));
        var approved = Assert.Single((await field.GetAsync(order, false, ct)).History, row => row.Stage == "checklists");
        Assert.Equal(before, PhotoStampData(approved.Evidence));
        Assert.Equal(location.Latitude, WorkService.ReadSecurityPhotoLocation(approved.Evidence)!.Latitude);
        await transaction.RollbackAsync(ct);
    }

    private static async Task<WorkView> GoToPhotoChecklistAsync(WorkService work, Guid id, CancellationToken ct)
    {
        var view = await work.GetAsync(id, false, ct);
        while (view.Next?.Key != "checklists")
        {
            var stage = Assert.IsType<Stage>(view.Next);
            await work.AdvanceAsync(id, new(Guid.NewGuid(), view.Order.Version, stage.Key, Values("seguranca", stage)), false, ct);
            view = await work.GetAsync(id, false, ct);
        }
        return view;
    }

    private static WorkAction PhotoStampAction(WorkView view, string picture, SecurityPhotoLocation location, DateOnly day) =>
        new(Guid.NewGuid(), view.Order.Version, "checklists", Values("seguranca", view.Next!), picture,
            FieldReport: new(FieldReportInput.Completed, null, Photo: new("Foto da portaria", day, null)), PhotoLocation: location);

    private static string PhotoStampTestImage(SKColor color)
    {
        using var bitmap = new SKBitmap(480, 320);
        bitmap.Erase(color);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return "data:image/png;base64," + Convert.ToBase64String(encoded.ToArray());
    }

    private static string PhotoStampData(string? evidence)
    {
        using var data = JsonDocument.Parse(evidence!);
        return data.RootElement.GetProperty("photo").GetString()!;
    }
}
