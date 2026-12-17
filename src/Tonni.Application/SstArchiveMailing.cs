using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstArchiveRecipientOption(Guid Id, string Label);
public sealed record SstArchiveMailView(int Revision, string Recipient, string Kind, DateOnly Due, DateTimeOffset Available,
    DateTimeOffset? Sent, DateTimeOffset? Canceled, bool Failed)
{
    public string Status => Sent.HasValue ? "Enviado" : Canceled.HasValue ? "Cancelado" : Failed ? "Falha no envio" : "Agendado";
}

public sealed partial class SstArchive
{
    private IQueryable<SstArchiveRuleRecipient> RuleRecipients => Local(db.SstArchiveRuleRecipients);

    public async Task<IReadOnlyList<SstArchiveRecipientOption>> RecipientOptionsAsync(CancellationToken ct)
    {
        RequireRules();
        var directory = await (from membership in Local(db.Memberships).AsNoTracking()
                               join account in db.Accounts.AsNoTracking() on membership.AccountId equals account.Id
                               join credential in db.Credentials.AsNoTracking() on account.Id equals credential.AccountId
                               where membership.Active && account.Active && credential.EmailVerified
                                   && credential.Email != null && credential.Email != ""
                               orderby account.Name, credential.Login
                               select new { account.Id, account.Name, credential.Login, membership.Permissions }).ToArrayAsync(ct);
        return directory.Where(row => row.Permissions.Contains(Permission.Operations) && row.Permissions.Contains(Permission.Reports))
            .Select(row => new SstArchiveRecipientOption(row.Id, $"{row.Name} · {row.Login}")).ToArray();
    }

    private async Task UpdateRuleRecipientsAsync(Guid rule, Guid[] recipients, CancellationToken ct)
    {
        var desired = recipients.Distinct().ToHashSet();
        if (desired.Count > 0)
        {
            var allowed = (await RecipientOptionsAsync(ct)).Select(item => item.Id).ToHashSet();
            if (!desired.IsSubsetOf(allowed))
                throw new InvalidData("Selecione contas ativas da filial com e-mail confirmado e acesso ao Arquivo digital.");
        }
        var saved = await RuleRecipients.Where(row => row.RuleId == rule).ToArrayAsync(ct);
        db.SstArchiveRuleRecipients.RemoveRange(saved.Where(row => !desired.Contains(row.AccountId)));
        db.SstArchiveRuleRecipients.AddRange(desired.Except(saved.Select(row => row.AccountId)).Select(account => new SstArchiveRuleRecipient
        {
            CompanyId = Company, BranchId = Branch, RuleId = rule, AccountId = account
        }));
    }

    private async Task<(QueuedJob Job, SstArchiveMail Mail)[]> PlanRuleMailsAsync(SstArchiveRevision revision,
        SstArchiveAppliedRule? rule, CancellationToken ct)
    {
        if (rule is null || rule.WarnOn is null && rule.AttachBy is null) return [];
        var recipients = await RuleRecipients.AsNoTracking().Where(row => row.RuleId == rule.RuleId)
            .Select(row => row.AccountId).ToArrayAsync(ct);
        var planned = new List<(QueuedJob, SstArchiveMail)>();
        void Add(Guid account, string kind, DateOnly due, DateOnly sendOn)
        {
            var job = new QueuedJob
            {
                CompanyId = Company, BranchId = Branch, Kind = SstArchiveMailDelivery.JobKind,
                Available = new DateTimeOffset(sendOn.ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(-3))
            };
            planned.Add((job, new SstArchiveMail
            {
                Id = job.Id, CompanyId = Company, BranchId = Branch, RevisionId = revision.Id, AccountId = account, Kind = kind, Due = due
            }));
        }
        foreach (var account in recipients)
        {
            if (rule.WarnOn is DateOnly warning && SstArchiveMailDelivery.EffectiveDue(revision.EndsOn, rule.RenewOn) is DateOnly due)
                Add(account, SstArchiveMailDelivery.Validity, due, warning);
            if (rule.AttachBy is DateOnly attach) Add(account, SstArchiveMailDelivery.Attachment, attach, attach);
        }
        return planned.ToArray();
    }

    private async Task<IReadOnlyList<SstArchiveMailView>> MailHistoryAsync(Guid document, CancellationToken ct)
    {
        if (!CanManageRules) return [];
        return await (from delivery in Local(db.SstArchiveMails).AsNoTracking()
                      join revision in Revisions.AsNoTracking() on delivery.RevisionId equals revision.Id
                      join job in Local(db.Jobs).AsNoTracking() on delivery.Id equals job.Id
                      join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on delivery.AccountId equals account.Id
                      where revision.DocumentId == document && job.Kind == SstArchiveMailDelivery.JobKind
                      orderby revision.Number descending, job.Available descending, delivery.Id
                      select new SstArchiveMailView(revision.Number, account.Name, delivery.Kind, delivery.Due, job.Available,
                          delivery.Sent, delivery.Canceled, job.Failed != null)).Take(100).ToArrayAsync(ct);
    }
}
