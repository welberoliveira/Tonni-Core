using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateFeedbackPolicy(bool Enabled, bool WhatsApp, int Version, bool EmailAvailable, bool WhatsAppAvailable);
public sealed record ClimateFeedbackEntry(Guid Order, ushort Number, string Client, DateTimeOffset DueAt,
    string Email, string? WhatsApp, DateTimeOffset? AnsweredAt, int? Rating, string? Comment)
{
    public string OrderCode => RecordCode.Format(Number, RecordCode.OrderPrefix);
}
public sealed record ClimateFeedbackReport(IReadOnlyList<ClimateFeedbackEntry> Rows, int Responses, double? Average, bool More);
public sealed record ClimateFeedbackPublic(string Company, bool Answered);

public sealed partial class ClimateFeedback(TonniDb db, Access access, AccessService audit, Product product,
    IDataProtectionProvider protection, ClimateFeedbackChannels channels, TimeProvider? clock = null)
{
    public const string Title = "Nota do cliente";
    public const string Path = "/nota-do-cliente";
    public const string PublicPath = "/avaliar-atendimento";
    public const string EmailJob = "clima.avaliacao.email";
    public const string WhatsAppJob = "clima.avaliacao.whatsapp";
    public const int PageSize = 25;
    public const int MaxComment = 1000;
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();
    private IDataProtector Codes => protection.CreateProtector("Tonni.Climatizacao.Avaliacao.v1");

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations);
    public static bool CanRead(AllowedUnit unit) => CanManage(unit) || unit.Can(Permission.Reports);

    public async Task<ClimateFeedbackPolicy> PolicyAsync(CancellationToken ct)
    {
        RequireRead();
        var settings = await SettingsAsync(access.CompanyId, access.BranchId, ct);
        return new(settings?.Enabled ?? false, settings?.WhatsApp ?? false, settings?.Version ?? 0,
            channels.Email, channels.WhatsApp(access.BranchId) is not null);
    }

    public async Task SavePolicyAsync(bool enabled, bool whatsapp, int version, CancellationToken ct)
    {
        EnsureProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
        if (enabled && !channels.Email) throw new InvalidData("Configure o e-mail transacional antes de ligar o envio.");
        if (enabled && whatsapp && channels.WhatsApp(access.BranchId) is null)
            throw new InvalidData("Configure o WhatsApp desta filial antes de ligar esse canal.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();

        var existing = await db.ClimateFeedbackSettings.SingleOrDefaultAsync(
            row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId, ct);
        if ((existing?.Version ?? 0) != version) throw new ConcurrentEdit();
        var settings = existing ?? new ClimateFeedbackSettings { CompanyId = access.CompanyId, BranchId = access.BranchId };
        settings.Enabled = enabled;
        settings.WhatsApp = enabled && whatsapp;
        if (existing is null) db.ClimateFeedbackSettings.Add(settings);
        else settings.Version++;
        audit.Log(access.BranchId, "clima.avaliacao_configurar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<ClimateFeedbackReport> ReportAsync(bool responsesOnly, int page, CancellationToken ct)
    {
        RequireRead();
        var items = db.ClimateFeedbackInvitations.AsNoTracking()
            .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
        var responses = items.Where(row => row.Rating != null);
        var count = await responses.CountAsync(ct);
        var average = await responses.AverageAsync(row => (double?)row.Rating, ct);
        var orders = db.Orders.AsNoTracking();
        var clients = db.Clients.AsNoTracking();
        var jobs = db.Jobs.AsNoTracking();
        var rows = await (from row in responsesOnly ? responses : items
                          join order in orders on new { row.CompanyId, row.BranchId, Id = row.OrderId }
                              equals new { order.CompanyId, order.BranchId, order.Id }
                          join client in clients on new { row.CompanyId, Id = row.ClientId } equals new { client.CompanyId, client.Id }
                          orderby row.DueAt descending, row.Id
                          select new
                          {
                              Row = row, order.SequenceNumber, client.Name,
                              EmailFailed = jobs.Any(job => job.Id == row.EmailJobId && job.Failed != null),
                              WhatsAppFailed = jobs.Any(job => job.Id == row.WhatsAppJobId && job.Failed != null)
                          }).Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(access.BranchId, "clima.avaliacao_consultar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(PageSize).Select(item => new ClimateFeedbackEntry(item.Row.OrderId, item.SequenceNumber, item.Name,
            item.Row.DueAt, Status(item.Row.EmailStatus, item.EmailFailed),
            item.Row.WhatsAppStatus is { } whatsapp ? Status(whatsapp, item.WhatsAppFailed) : null,
            item.Row.AnsweredAt, item.Row.Rating, item.Row.Comment)).ToArray(), count, average, rows.Length > PageSize);
    }

    public async Task<ClimateFeedbackPublic> OpenAsync(string? code, CancellationToken ct)
    {
        var invitation = await InvitationAsync(code, ct);
        var name = await db.Companies.IgnoreQueryFilters().Where(row => row.Id == invitation.CompanyId)
            .Select(row => row.Name).SingleAsync(ct);
        return new(name, invitation.AnsweredAt.HasValue);
    }

    public async Task AnswerAsync(string? code, int rating, string? comment, CancellationToken ct)
    {
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var invitation = await InvitationAsync(code, ct);
        if (invitation.AnsweredAt.HasValue) return;
        comment = comment?.Trim();
        if (rating is < 1 or > 5) throw new InvalidData("Selecione uma nota de 1 a 5.");
        if (comment?.Length > MaxComment) throw new InvalidData("O comentário pode ter até 1.000 caracteres.");
        var now = Now;
        var changed = await db.ClimateFeedbackInvitations.IgnoreQueryFilters()
            .Where(row => row.Id == invitation.Id && row.CompanyId == invitation.CompanyId && row.BranchId == invitation.BranchId
                && row.AnsweredAt == null && row.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.AnsweredAt, now)
                .SetProperty(row => row.Rating, rating).SetProperty(row => row.Comment, string.IsNullOrEmpty(comment) ? null : comment), ct);
        if (changed == 0) return;
        db.Audit.Add(new() { CompanyId = invitation.CompanyId, BranchId = invitation.BranchId, EntityId = invitation.Id,
            Action = "clima.avaliacao_responder", Result = "ok", Created = now });
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task<ClimateFeedbackInvitation> InvitationAsync(string? code, CancellationToken ct)
    {
        EnsureProduct();
        if (!DocumentShareTokens.IsCode(code)) throw new MissingRecord();
        var hash = DocumentShareTokens.Hash(code!);
        var now = Now;
        return await db.ClimateFeedbackInvitations.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(
            row => row.SecretHash == hash && row.ExpiresAt > now && (row.EmailSentAt != null || row.WhatsAppSentAt != null) &&
                db.Branches.IgnoreQueryFilters().Any(branch => branch.Id == row.BranchId && branch.CompanyId == row.CompanyId && branch.Active), ct)
            ?? throw new MissingRecord();
    }

    private async Task<ClimateFeedbackSettings?> SettingsAsync(Guid company, Guid branch, CancellationToken ct) =>
        await db.ClimateFeedbackSettings.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(row => row.CompanyId == company && row.BranchId == branch, ct);

    private void RequireRead()
    {
        EnsureProduct();
        if (!CanRead(access.Unit)) throw new AccessDenied();
    }

    private void EnsureProduct()
    {
        if (product.Slug != "climatizacao" || db.ProductSlug != product.Slug) throw new MissingRecord();
    }

    private static string Status(string status, bool failed) => failed ? "Falha no envio" : status switch
    {
        "enviado" => "Enviado",
        "sem_contato" => "Sem contato",
        "limite_semanal" => "Limite semanal",
        "desativado" => "Envio desativado",
        "expirado" => "Prazo expirado",
        _ => "Agendado"
    };
}
