using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class ReceivableReminderChannels(Func<Guid, bool> email, Func<Guid, WhatsAppWebhook?> whatsapp)
{
    public WhatsAppWebhook? Webhook(Guid branch) => whatsapp(branch);
    public bool Supports(Guid branch, string channel) => channel switch
    {
        ReceivableReminders.Email => email(branch),
        ReceivableReminders.WhatsApp => whatsapp(branch) is not null,
        _ => false
    };

    public static ReceivableReminderChannels FromConfiguration(IConfiguration config, bool development)
    {
        IConfigurationSection Branch(Guid branch) => config.GetSection($"Tonni:ReceivableReminders:Branches:{branch:N}");
        var smtp = !string.IsNullOrWhiteSpace(config["Tonni:Smtp:Host"])
            || development && !string.IsNullOrWhiteSpace(config["Tonni:Smtp:PickupDirectory"]);
        return new(branch => smtp && Branch(branch).GetValue<bool>("EmailEnabled"), branch =>
        {
            var settings = Branch(branch);
            return WhatsAppWebhook.FromSettings(settings["WhatsAppEndpoint"], settings["WhatsAppToken"], development);
        });
    }
}

public sealed record ReceivableReminderInput(bool Enabled, string? Channel, TimeOnly Time, int[]? Offsets, int Version = 0);
public sealed record ReceivableReminderChannel(string Name, bool Available);
public sealed record ReceivableReminderSettings(ReceivableReminderInput Input, IReadOnlyList<ReceivableReminderChannel> Channels);
public sealed record ReceivableReminderPreview(DateTimeOffset Next, int Eligible, int WithoutContact, int AlreadyPlanned);
public sealed record ReceivableReminderEntry(Guid Id, Guid ReceivableId, string Number, string Client, int Part, DateOnly Day, DateOnly DueOn,
    string Channel, decimal Balance, string Status, string? Reason, int Attempts, DateTimeOffset? SentAt);
public sealed record ReceivableReminderHistory(IReadOnlyList<ReceivableReminderEntry> Entries, int Page, bool More,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? FailureContact = null);
public sealed record ReceivableReminderOutgoing(Guid Id, Guid Branch, string Channel, string Address, string Subject, string Message);

public sealed partial class ReceivableReminders(TonniDb db, Access access, AccessService audit, Product product,
    ReceivableReminderChannels channels, TimeProvider? clock = null)
{
    public const string Path = "/contas-a-receber/regua";
    public const string Title = "Régua de cobrança";
    public const string Email = "E-mail";
    public const string WhatsApp = "WhatsApp";
    public const string PlanJob = "recebivel.regua_planejar";
    public const string SendJob = "recebivel.regua_enviar";
    public const string Pending = "Pendente";
    public const string Sent = "Enviado";
    public const string Skipped = "Ignorado";
    public const string Failed = "Falha no envio";
    public static IReadOnlyList<string> States { get; } = [Pending, Sent, Skipped, Failed];
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    public static bool Supports(string? product) => product is "extintores" or "agua-e-gas";
    public bool MayManage => access.Unit.Administrator && access.Unit.Can(Permission.Finance) && access.Unit.Can(Permission.Clients);

    public void Require(bool manage = false)
    {
        if (!Supports(product.Slug)) throw new MissingRecord();
        access.Require(Permission.Finance);
        if (manage && !MayManage) throw new AccessDenied();
    }

    public async Task<ReceivableReminderSettings> SettingsAsync(CancellationToken ct)
    {
        Require(manage: true);
        var policy = await Policies(access.CompanyId, access.BranchId).AsNoTracking().SingleOrDefaultAsync(ct);
        var input = policy is null ? new(false, Email, new(9, 0), [-3, 0, 3])
            : new ReceivableReminderInput(policy.Enabled, policy.Channel, TimeOnly.MinValue.AddMinutes(policy.MinuteOfDay), RuleOffsets(policy), policy.Version);
        return new(input, [new(Email, channels.Supports(access.BranchId, Email)), new(WhatsApp, channels.Supports(access.BranchId, WhatsApp))]);
    }

    public async Task SaveAsync(ReceivableReminderInput input, CancellationToken ct)
    {
        Require(manage: true);
        var offsets = Validate(input);
        var company = access.CompanyId;
        var branch = access.BranchId;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) throw new MissingRecord();
        var policy = await Policies(company, branch).SingleOrDefaultAsync(ct);
        if ((policy?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (policy is null)
        {
            policy = new() { CompanyId = company, BranchId = branch };
            db.ReceivableReminderPolicies.Add(policy);
        }
        else policy.Version++;
        policy.OwnerId = access.User.Id;
        policy.Enabled = input.Enabled;
        policy.Channel = input.Channel!;
        policy.MinuteOfDay = input.Time.Hour * 60 + input.Time.Minute;
        policy.Offsets = JsonSerializer.Serialize(offsets);
        if (policy.Enabled)
        {
            var now = Now;
            var day = LocalDay(now);
            await QueuePlanAsync(policy, day, FirstRun(day, policy.MinuteOfDay, now), ct);
        }
        audit.Log(branch, "recebivel.regua_configurar", detail: policy.Enabled ? policy.Channel : "Pausada");
        await db.SaveChangesAsync(ct);
    }

    public async Task<ReceivableReminderPreview> PreviewAsync(ReceivableReminderInput input, CancellationToken ct)
    {
        Require(manage: true);
        var offsets = Validate(input);
        var now = Now;
        var day = LocalDay(now);
        var run = FirstRun(day, input.Time.Hour * 60 + input.Time.Minute, now);
        var candidates = await CandidatesAsync(access.CompanyId, access.BranchId, day, offsets, ct);
        var withoutContact = 0;
        var missingRecipient = new Dictionary<Guid, bool>();
        foreach (var candidate in candidates.Items)
        {
            if (!missingRecipient.TryGetValue(candidate.Client, out var missing))
            {
                missing = await RecipientAsync(access.CompanyId, access.BranchId, candidate.Client, input.Channel!, ct) is null;
                missingRecipient.Add(candidate.Client, missing);
            }
            if (missing) withoutContact++;
        }
        return new(run, candidates.Items.Length - withoutContact, withoutContact, candidates.Previous);
    }

    public async Task<ReceivableReminderHistory> HistoryAsync(Guid? receivable, string? state, int page, CancellationToken ct)
    {
        Require();
        if (state is not (null or "" or Pending or Sent or Skipped or Failed)) throw new InvalidData("Selecione uma situação válida.");
        var company = access.CompanyId;
        var branch = access.BranchId;
        var rows = from item in Scoped(db.ReceivableReminderNotices, company, branch).AsNoTracking()
                   join title in Scoped(db.WorkshopReceivables, company, branch).AsNoTracking() on item.ReceivableId equals title.Id
                   join job in Scoped(db.Jobs, company, branch).AsNoTracking() on item.Id equals job.Id
                   where receivable == null || item.ReceivableId == receivable
                   let status = item.SentAt != null ? Sent : item.SkipReason != null ? Skipped : job.Failed != null ? Failed : Pending
                   where string.IsNullOrEmpty(state) || status == state
                   orderby item.Day descending, title.SequenceNumber descending, item.PartNumber
                   select new { item.Id, item.ReceivableId, title.SequenceNumber, title.ClientName, item.PartNumber,
                       item.Day, item.DueOn, item.Channel, item.Balance, Status = status, item.SkipReason, job.Attempts, item.SentAt };
        const int size = 25;
        page = Math.Clamp(page, 1, 10000);
        var found = await rows.Skip((page - 1) * size).Take(size + 1).ToArrayAsync(ct);
        var visible = found.Take(size).ToArray();
        var contact = MayManage && WorkshopCommercialSettings.CanManage(access.Unit, product.Slug)
            && visible.Any(row => row.Status == Failed)
            ? (await WorkshopCommercialSettings.ReadAsync(db, access, ct)).Contacts?.NoticeWhatsApp : null;
        audit.Log(receivable ?? branch, "recebivel.regua_historico_consultar");
        await db.SaveChangesAsync(ct);
        return new(visible.Select(row => new ReceivableReminderEntry(row.Id, row.ReceivableId,
            RecordCode.Format(row.SequenceNumber, WorkshopReceivables.Prefix), row.ClientName, row.PartNumber, row.Day, row.DueOn,
            row.Channel, row.Balance, row.Status, row.SkipReason, row.Attempts, row.SentAt)).ToArray(), page, found.Length > size, contact);
    }

    private int[] Validate(ReceivableReminderInput input)
    {
        if (input.Channel is not (Email or WhatsApp) || input.Offsets is not { Length: >= 1 and <= 5 }
            || input.Offsets.Any(offset => offset is < -60 or > 90) || input.Offsets.Distinct().Count() != input.Offsets.Length
            || input.Time.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new InvalidData("Informe o canal, a hora e até cinco prazos distintos, de 60 dias antes a 90 dias após o vencimento.");
        if (input.Enabled && !channels.Supports(access.BranchId, input.Channel))
            throw new InvalidData("O canal selecionado ainda não está habilitado para cobrança automática nesta filial.");
        return input.Offsets.Order().ToArray();
    }

    private static DateOnly LocalDay(DateTimeOffset date) => DateOnly.FromDateTime(date.ToOffset(Brasilia).DateTime);
    private static DateTimeOffset At(DateOnly day, int minute) => new(day.ToDateTime(TimeOnly.MinValue).AddMinutes(minute), Brasilia);
    private static DateTimeOffset FirstRun(DateOnly day, int minute, DateTimeOffset now) => At(day, minute) > now ? At(day, minute) : now;
    private static int[] RuleOffsets(ReceivableReminderPolicy policy) => JsonSerializer.Deserialize<int[]>(policy.Offsets) ?? [];
    private IQueryable<ReceivableReminderPolicy> Policies(Guid company, Guid branch) => Scoped(db.ReceivableReminderPolicies.IgnoreQueryFilters(), company, branch);
    private static IQueryable<T> Scoped<T>(IQueryable<T> rows, Guid company, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == company && row.BranchId == branch);
}
