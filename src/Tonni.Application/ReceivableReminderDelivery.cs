using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ReceivableReminders
{
    private sealed record PlanRequest(int Version, DateOnly Day);
    private sealed class Candidate
    {
        public Guid Receivable { get; init; }
        public Guid Client { get; init; }
        public int Part { get; init; }
        public DateOnly Due { get; init; }
        public decimal Balance { get; init; }
        public int Version { get; init; }
        public ushort Sequence { get; init; }
    }
    private sealed record PendingCandidates(Candidate[] Items, int Previous);

    public async Task<Guid?> PlanAsync(QueuedJob job, CancellationToken ct)
    {
        RequireJob(job, PlanJob);
        var request = JsonSerializer.Deserialize<PlanRequest>(job.Payload) ?? throw new InvalidData("Agendamento de cobrança inválido.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var policy = await Policies(job.CompanyId, job.BranchId).AsNoTracking().SingleOrDefaultAsync(ct);
        if (policy is not { Enabled: true } || policy.Version != request.Version) return null;

        var now = Now;
        var day = LocalDay(now);
        if (request.Day < day && At(day, policy.MinuteOfDay) > now)
        {
            await QueuePlanAsync(policy, day, At(day, policy.MinuteOfDay), ct);
            await db.SaveChangesAsync(ct);
            return policy.BranchId;
        }
        var tomorrow = day.AddDays(1);
        await QueuePlanAsync(policy, tomorrow, At(tomorrow, policy.MinuteOfDay), ct);
        if (!await ResolveOwnerAsync(policy, ct) || !channels.Supports(policy.BranchId, policy.Channel))
        {
            await db.SaveChangesAsync(ct);
            return null;
        }

        var candidates = await CandidatesAsync(job.CompanyId, job.BranchId, day, RuleOffsets(policy), ct);
        var recipients = new Dictionary<Guid, string?>();
        foreach (var candidate in candidates.Items)
        {
            if (!recipients.TryGetValue(candidate.Client, out var recipient))
            {
                recipient = await RecipientAsync(job.CompanyId, job.BranchId, candidate.Client, policy.Channel, ct);
                recipients.Add(candidate.Client, recipient);
            }
            var notice = new ReceivableReminderNotice
            {
                CompanyId = job.CompanyId, BranchId = job.BranchId, ReceivableId = candidate.Receivable, PartNumber = candidate.Part,
                ReceivableVersion = candidate.Version, PolicyVersion = policy.Version, DueOn = candidate.Due, Day = day,
                Offset = day.DayNumber - candidate.Due.DayNumber, Channel = policy.Channel, Balance = candidate.Balance,
                RecipientFingerprint = recipient is null ? "" : Fingerprint(recipient),
                SkipReason = recipient is null ? "Cliente sem contato válido para o canal." : null
            };
            db.Jobs.Add(new() { Id = notice.Id, CompanyId = job.CompanyId, BranchId = job.BranchId,
                Kind = SendJob, Available = now, Done = recipient is null ? now : null });
            db.ReceivableReminderNotices.Add(notice);
        }
        audit.Log(job.BranchId, "recebivel.regua_planejar", detail: $"{day:dd/MM/yyyy}. Parcelas avaliadas: {candidates.Items.Length}.");
        await db.SaveChangesAsync(ct);
        return policy.BranchId;
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<ReceivableReminderOutgoing, CancellationToken, Task> send, CancellationToken ct)
    {
        RequireJob(job, SendJob);
        var branchActive = await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true);
        var notice = await Scoped(db.ReceivableReminderNotices.IgnoreQueryFilters(), job.CompanyId, job.BranchId)
            .SingleOrDefaultAsync(row => row.Id == job.Id, ct) ?? throw new MissingRecord();
        if (notice.SentAt.HasValue) return notice.Id;
        if (notice.SkipReason is not null) return null;
        if (!branchActive) return await SkipAsync(notice, "Filial indisponível.", ct);

        var policy = await Policies(job.CompanyId, job.BranchId).AsNoTracking().SingleOrDefaultAsync(ct);
        if (policy is not { Enabled: true } || policy.Version != notice.PolicyVersion)
            return await SkipAsync(notice, "Régua pausada ou alterada após o agendamento.", ct);
        if (notice.Day != LocalDay(Now)) return await SkipAsync(notice, "Dia de envio encerrado.", ct);
        if (!channels.Supports(policy.BranchId, notice.Channel))
            return await SkipAsync(notice, "Canal indisponível para esta filial.", ct);
        if (!await ResolveOwnerAsync(policy, ct))
            return await SkipAsync(notice, "Permissão do responsável pela régua alterada.", ct);

        var source = await OpenParts(job.CompanyId, job.BranchId)
            .SingleOrDefaultAsync(row => row.Receivable == notice.ReceivableId && row.Part == notice.PartNumber, ct);
        if (source is null || source.Version != notice.ReceivableVersion || source.Balance != notice.Balance || source.Due != notice.DueOn)
            return await SkipAsync(notice, "Parcela recebida, cancelada ou alterada após o agendamento.", ct);
        var recipient = await RecipientAsync(job.CompanyId, job.BranchId, source.Client, notice.Channel, ct);
        if (recipient is null || Fingerprint(recipient) != notice.RecipientFingerprint)
            return await SkipAsync(notice, "Contato indisponível ou alterado após o agendamento.", ct);

        var protocol = RecordCode.Format(source.Sequence, WorkshopReceivables.Prefix);
        var message = $"{access.Unit.Company} · {access.Unit.Branch}\n\nAviso sobre a parcela {notice.PartNumber} da cobrança {protocol}. "
            + $"Vencimento em {source.Due:dd/MM/yyyy}. Saldo em aberto de {source.Balance.ToString("C", Culture)}.\n\n"
            + "Caso já tenha efetuado o pagamento, aguarde a confirmação da empresa.";
        await send(new(notice.Id, notice.BranchId, notice.Channel, recipient, $"Aviso de cobrança · {protocol}", message), ct);
        notice.SentAt = Now;
        audit.Log(notice.Id, "recebivel.regua_enviar", detail: protocol);
        await db.SaveChangesAsync(ct);
        return notice.Id;
    }

    private async Task<Guid?> SkipAsync(ReceivableReminderNotice notice, string reason, CancellationToken ct)
    {
        notice.SkipReason = reason;
        await db.SaveChangesAsync(ct);
        return null;
    }

    private void RequireJob(QueuedJob job, string kind)
    {
        if (!Supports(product.Slug) || job.Kind != kind || db.Database.CurrentTransaction is null
            || job.Available > Now) throw new InvalidData("Tarefa de cobrança indisponível.");
    }

    private async Task<bool> ResolveOwnerAsync(ReceivableReminderPolicy policy, CancellationToken ct)
    {
        try
        {
            await audit.ResolveBranchAutomationAsync(policy.OwnerId, policy.CompanyId, policy.BranchId, ct, requireFinance: true, requireOperations: false);
            return access.Unit.Can(Permission.Clients);
        }
        catch (AccessDenied) { return false; }
    }

    private async Task QueuePlanAsync(ReceivableReminderPolicy policy, DateOnly day, DateTimeOffset available, CancellationToken ct)
    {
        var identity = $"{product.Slug}|{policy.CompanyId:N}|{policy.BranchId:N}|{policy.Version}|{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
        if (db.Jobs.Local.Any(row => row.Id == id) || await Scoped(db.Jobs.IgnoreQueryFilters(), policy.CompanyId, policy.BranchId)
                .AnyAsync(row => row.Id == id, ct)) return;
        db.Jobs.Add(new() { Id = id, CompanyId = policy.CompanyId, BranchId = policy.BranchId,
            Kind = PlanJob, Payload = JsonSerializer.Serialize(new PlanRequest(policy.Version, day)), Available = available });
    }

    private IQueryable<Candidate> OpenParts(Guid company, Guid branch) =>
        from part in Scoped(db.WorkshopReceivableParts.IgnoreQueryFilters(), company, branch).AsNoTracking()
        join title in Scoped(db.WorkshopReceivables.IgnoreQueryFilters(), company, branch).AsNoTracking() on part.ReceivableId equals title.Id
        where title.CancelledAt == null && part.Amount > part.Received
        select new Candidate
        {
            Receivable = title.Id, Client = title.ClientUnitId, Part = part.Number, Due = part.DueOn,
            Balance = part.Amount - part.Received, Version = title.Version, Sequence = title.SequenceNumber
        };

    private async Task<PendingCandidates> CandidatesAsync(Guid company, Guid branch, DateOnly day, int[] offsets, CancellationToken ct)
    {
        var dates = offsets.Select(offset => day.AddDays(-offset)).ToArray();
        var found = await OpenParts(company, branch).Where(row => dates.Contains(row.Due))
            .OrderBy(row => row.Due).ThenBy(row => row.Sequence).ThenBy(row => row.Part).ToArrayAsync(ct);
        var already = (await Scoped(db.ReceivableReminderNotices.IgnoreQueryFilters(), company, branch).AsNoTracking().Where(row => row.Day == day)
            .Select(row => new { row.ReceivableId, row.PartNumber, row.DueOn }).ToArrayAsync(ct))
            .Select(row => (row.ReceivableId, row.PartNumber, row.DueOn)).ToHashSet();
        var pending = found.Where(row => !already.Contains((row.Receivable, row.Part, row.Due))).ToArray();
        return new(pending, found.Length - pending.Length);
    }

    private async Task<string?> RecipientAsync(Guid company, Guid branch, Guid client, string channel, CancellationToken ct)
    {
        var unit = await Scoped(db.ClientUnits.IgnoreQueryFilters(), company, branch).AsNoTracking().Where(row => row.Id == client && row.Active)
            .Select(row => new { row.Email, row.Contact }).SingleOrDefaultAsync(ct);
        if (unit is null) return null;
        var email = channel == Email;
        var reference = NormalizeRecipient(email ? unit.Email : unit.Contact, email);
        if (reference is not null) return reference;
        var related = await Scoped(db.ClientContacts.IgnoreQueryFilters(), company, branch).AsNoTracking()
            .Where(row => row.ClientUnitId == client && row.Active).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => email ? row.Email : row.Phone).ToArrayAsync(ct);
        return related.Select(value => NormalizeRecipient(value, email)).FirstOrDefault(value => value is not null);
    }

    private static string? NormalizeRecipient(string value, bool email)
    {
        var trimmed = value.Trim();
        if (email) return MailAddress.TryCreate(trimmed, out var address) && address.Address == trimmed ? trimmed.ToLowerInvariant() : null;
        return trimmed.All(ch => char.IsAsciiDigit(ch) || ch is ' ' or '+' or '(' or ')' or '.' or '-')
            ? ClientDirectory.WhatsAppPhone(trimmed) : null;
    }

    private static string Fingerprint(string address) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)));
}
