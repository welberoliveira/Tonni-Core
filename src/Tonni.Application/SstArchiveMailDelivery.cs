using System.Globalization;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class SstArchiveMailDelivery(TonniDb db)
{
    public const string JobKind = "sst.arquivo_email";
    public const string Validity = "Vigência";
    public const string Attachment = "Anexo";

    internal static DateOnly? EffectiveDue(DateOnly? expiry, DateOnly? renewOn) =>
        expiry is DateOnly end && (renewOn is null || end <= renewOn.Value) ? expiry : renewOn;

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? publicOrigin, bool development,
        Func<IdentityMessage, Guid, CancellationToken, Task> transport, CancellationToken ct)
    {
        if (db.ProductSlug != "sst" || job.Kind != JobKind) throw new MissingRecord();
        IQueryable<T> Scope<T>(DbSet<T> rows) where T : class, IBranchRecord => rows.IgnoreQueryFilters()
            .Where(row => row.CompanyId == job.CompanyId && row.BranchId == job.BranchId);
        var branchActive = await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true);
        var mail = await Scope(db.SstArchiveMails).SingleOrDefaultAsync(row => row.Id == job.Id, ct) ?? throw new MissingRecord();
        if (mail.Sent.HasValue) return mail.Id;
        if (mail.Canceled.HasValue) return null;
        var source = await (from revision in Scope(db.SstArchiveRevisions).AsNoTracking()
                            join document in Scope(db.SstArchiveDocuments).AsNoTracking() on revision.DocumentId equals document.Id
                            join applied in Scope(db.SstArchiveAppliedRules).AsNoTracking() on revision.Id equals applied.RevisionId
                            join rule in Scope(db.SstArchiveRules).AsNoTracking() on applied.RuleId equals rule.Id
                            join recipient in Scope(db.SstArchiveRuleRecipients).AsNoTracking() on rule.Id equals recipient.RuleId
                            join cycle in Scope(db.SstCipaCycles).AsNoTracking() on document.CipaCycleId equals (Guid?)cycle.Id into cycles
                            from cycle in cycles.DefaultIfEmpty()
                            where revision.Id == mail.RevisionId && recipient.AccountId == mail.AccountId && rule.Active
                                && document.Active && document.CurrentRevision == revision.Number && applied.Approved != false
                            select new { document.Id, document.Clinical, document.Financial, document.CreatorId, revision.ActorId, revision.EndsOn,
                                document.CipaCycleId, CipaOwner = (Guid?)cycle.OwnerId,
                                applied.AttachBy, applied.RenewOn, applied.WarnOn, rule.ReminderDays }).SingleOrDefaultAsync(ct);
        var stillDue = source is not null && (mail.Kind == Attachment && source.AttachBy == mail.Due
            || mail.Kind == Validity && source.ReminderDays.HasValue && source.WarnOn.HasValue
                && EffectiveDue(source.EndsOn, source.RenewOn) == mail.Due);
        var recipientEmail = branchActive && stillDue
            ? await RecipientEmailAsync(job, mail.AccountId, source!.Clinical, source.Financial, source.CreatorId,
                source.CipaCycleId.HasValue, source.CipaOwner, ct)
            : null;
        if (recipientEmail is null)
        {
            mail.Canceled = DateTimeOffset.UtcNow;
            if (source is not null) Log(job, source.ActorId, source.Id, "sst.arquivo_email_cancelar");
            await db.SaveChangesAsync(ct);
            return null;
        }

        var date = mail.Due.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        var reason = mail.Kind == Attachment ? "anexo" : "vigência ou renovação";
        var message = $"Há um prazo de {reason} no Arquivo digital de Medicina e SST em {date}.{Environment.NewLine}"
            + "Acesse o Tonni com sua conta e consulte a filial responsável.";
        if (Uri.TryCreate(publicOrigin, UriKind.Absolute, out var origin)
            && (origin.Scheme == Uri.UriSchemeHttps || development && origin.IsLoopback && origin.Scheme == Uri.UriSchemeHttp)
            && origin.AbsolutePath == "/" && origin.UserInfo.Length == 0 && origin.Query.Length == 0 && origin.Fragment.Length == 0)
            message += Environment.NewLine + new Uri(origin, "/sst/arquivo-digital");
        await transport(new IdentityMessage(recipientEmail, "Prazo de documento de SST", message), mail.Id, ct);
        mail.Sent = DateTimeOffset.UtcNow;
        Log(job, source!.ActorId, source.Id, "sst.arquivo_email_enviar");
        await db.SaveChangesAsync(ct);
        return mail.Id;
    }

    private async Task<string?> RecipientEmailAsync(QueuedJob job, Guid accountId, bool clinical, bool financial, Guid creator,
        bool cipa, Guid? cipaOwner, CancellationToken ct)
    {
        var recipient = await (from member in db.Memberships.IgnoreQueryFilters().AsNoTracking()
                               join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on member.AccountId equals account.Id
                               join credential in db.Credentials.IgnoreQueryFilters().AsNoTracking() on account.Id equals credential.AccountId
                               where member.CompanyId == job.CompanyId && member.BranchId == job.BranchId && member.AccountId == accountId
                                   && member.Active && account.Active && credential.EmailVerified && credential.Email != null
                               select new { member.Role, member.Permissions, credential.Email }).SingleOrDefaultAsync(ct);
        if (recipient is null || !recipient.Permissions.Contains(Permission.Operations) || !recipient.Permissions.Contains(Permission.Reports)
            || financial && !recipient.Permissions.Contains(Permission.Finance)
            || cipa && recipient.Role != Roles.Administrator && cipaOwner != accountId) return null;
        if (clinical)
        {
            if (!recipient.Permissions.Contains(Permission.Clinical) || recipient.Role != Roles.Administrator && accountId != creator) return null;
            DbScope.Actor(db, accountId, false, "");
            if ((await SstClinicalAccess.RestrictedBranchesAsync(db, accountId, ct)).Contains(job.BranchId)) return null;
        }
        return MailAddress.TryCreate(recipient.Email, out var address) ? address.Address : null;
    }

    private void Log(QueuedJob job, Guid actor, Guid document, string action) => db.Audit.Add(new Audit
    {
        CompanyId = job.CompanyId, BranchId = job.BranchId, ActorId = actor, EntityId = document,
        Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow
    });
}
