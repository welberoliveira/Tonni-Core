using System.Net.Mail;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed class RentalReminderChannels(Func<Guid, bool> email, Func<Guid, WhatsAppWebhook?> whatsapp)
{
    public WhatsAppWebhook? Webhook(Guid branch) => whatsapp(branch);
    public bool Supports(Guid branch, string channel) => channel switch
    {
        RentalReminders.Panel => true,
        RentalReminders.Email => email(branch),
        RentalReminders.WhatsApp => whatsapp(branch) is not null,
        _ => false
    };

    public static RentalReminderChannels FromConfiguration(IConfiguration config, bool development)
    {
        IConfigurationSection Branch(Guid branch) => config.GetSection($"Tonni:RentalReminders:Branches:{branch:N}");
        var smtp = !string.IsNullOrWhiteSpace(config["Tonni:Smtp:Host"])
            || development && !string.IsNullOrWhiteSpace(config["Tonni:Smtp:PickupDirectory"]);
        return new(branch => smtp && Branch(branch).GetValue<bool>("EmailEnabled"), branch =>
        {
            var settings = Branch(branch);
            return WhatsAppWebhook.FromSettings(settings["WhatsAppEndpoint"], settings["WhatsAppToken"]);
        });
    }
}

public sealed record RentalReminderInput(Guid Operation, int Version, string? Subject, string? Note, DateOnly Day, TimeOnly Time, string? Channel,
    Guid? ClientId = null, Guid? OrderId = null, Guid? ReceivableId = null, Guid? ContactId = null, Guid? AttachmentId = null,
    Guid? IssuedId = null, string? FileKind = null);
public sealed record RentalReminderPreview(string Subject, string Note, DateTimeOffset Due, string Channel, string Recipient, Guid Client,
    string ClientName, Guid? Order, string? OrderCode);
public sealed record RentalReminderRow(Guid Id, string Number, string Subject, string Client, Guid ClientId, Guid? OrderId, Guid? ReceivableId,
    DateTimeOffset Due, string Channel, string Status, int Version, bool Automatic = false);
public sealed record RentalReminderDetails(RentalReminderRow Row, string Note, Guid? Contact, Guid? Attachment, Guid? Issued,
    DateTimeOffset? Delivered, DateTimeOffset? Completed, DateTimeOffset? Cancelled, RentalReminderDelivery? Delivery,
    IReadOnlyList<RentalReminderActivity> History);
public sealed record RentalReminderDelivery(int Attempts, DateTimeOffset? NextAttempt, DateTimeOffset? FailedAt);
public sealed record RentalReminderActivity(string Action, DateTimeOffset At);
public sealed record RentalReminderChannelStatus(string Channel, bool Available);
public sealed record RentalReminderFilter(string? Search, string? Status, Guid? Client, Guid? Order, int Page = 1,
    string? Channel = null, DateOnly? From = null, DateOnly? To = null);
public sealed record RentalReminderPage(IReadOnlyList<RentalReminderRow> Rows, bool More);
public sealed record RentalReminderCounts(int Total, int Sent, int Pending, int Failed);
public sealed record RentalReminderDirectory(IReadOnlyList<RentalReminderRow> Rows, bool More, RentalReminderCounts Counts);
public sealed record RentalReminderOptions(Guid? Client, IReadOnlyList<RentalContactChoice> Contacts,
    IReadOnlyList<RentalDocumentChoice> Documents, Guid? Order = null);
public sealed record RentalOutgoingReminder(Guid Dispatch, Guid Branch, string Channel, string Recipient, string Subject, string Message);

public sealed partial class RentalReminders
{
    public const string Panel = "Painel";
    public const string Email = "E-mail";
    public const string WhatsApp = "WhatsApp";
    public const string JobKind = "locacao.enviar_lembrete";
    public const string Scheduled = "Programado";
    public const string Ready = "Disponível no painel";
    public const string Sent = "Enviado";
    public const string Done = "Concluído";
    public const string Cancelled = "Cancelado";
    public const string Failed = "Falha no envio";
    public const string SentHistory = "enviados";
    public const string PendingDelivery = "pendentes";
    public const string HistoryFilter = "historico";
    public static IReadOnlyList<string> Statuses { get; } = [Scheduled, Ready, Sent, Done, Cancelled, Failed];
    public static IReadOnlyList<string> ChannelNames { get; } = [Panel, Email, WhatsApp];
    public IReadOnlyList<string> AvailableChannels => ChannelNames.Where(channel => channels.Supports(Branch, channel)).ToArray();
    private static readonly IReadOnlyDictionary<string, string> HistoryActions = new Dictionary<string, string>
    {
        ["locacao.lembrete_agendar"] = "Agendamento registrado",
        ["locacao.lembrete_editar"] = "Agendamento atualizado",
        ["locacao.lembrete_enviar"] = "Envio confirmado",
        ["locacao.lembrete_concluir"] = "Lembrete concluído",
        ["locacao.lembrete_cancelar"] = "Lembrete cancelado",
        [DailyCreated] = "Gerado pela programação diária",
        [DailyExpired] = "Envio automático cancelado após conferência"
    };

    private sealed record Source(Guid Client, WorkOrder? Order);
    private sealed record Prepared(RentalReminderPreview Preview, bool Financial, string? FileKind);
    private sealed record Dispatch(Guid Reminder);
    private IQueryable<RentalReminder> Visible => Local(db.RentalReminders).Where(row =>
        (Finance || !row.Financial) && (row.OrderId != null ? Orders.Any(order => order.Id == row.OrderId && order.ClientUnitId == row.ClientUnitId)
            : access.Unit.Can(Permission.Clients)));

    public IReadOnlyList<RentalReminderChannelStatus> ChannelStatus()
    {
        Require(manage: true);
        return ChannelNames.Select(channel => new RentalReminderChannelStatus(channel, channels.Supports(Branch, channel))).ToArray();
    }

    private IQueryable<ReminderEntry> ReminderRows(DateTimeOffset now) =>
                   from row in Visible.AsNoTracking() join unit in Units on row.ClientUnitId equals unit.Id
                   join person in db.Clients.AsNoTracking() on unit.ClientId equals person.Id
                   join work in Orders on row.OrderId equals (Guid?)work.Id into related
                   from found in related.DefaultIfEmpty()
                   join job in Local(db.Jobs).AsNoTracking().Where(job => job.Kind == JobKind) on row.JobId equals (Guid?)job.Id into queue
                   from scheduled in queue.DefaultIfEmpty()
                   select new ReminderEntry { Record = row, Client = person.Name, Order = found == null ? (ushort?)null : found.SequenceNumber,
                       Attempts = scheduled == null ? null : scheduled.Attempts, QueueFailed = scheduled == null ? null : scheduled.Failed,
                       QueueAvailable = scheduled != null && scheduled.Done == null && scheduled.Failed == null ? scheduled.Available : null,
                       State = row.Cancelled != null ? Cancelled : row.Completed != null ? Done : row.Delivered != null ? Sent
                           : scheduled != null && scheduled.Failed != null ? Failed
                           : row.Channel == Panel && row.Due <= now ? Ready : Scheduled };

    public Task<RentalReminderPage> ListAsync(string? search, string? status, Guid? client, Guid? order, int page, CancellationToken ct) =>
        ListAsync(new(search, status, client, order, page), ct);

    public async Task<RentalReminderPage> ListAsync(RentalReminderFilter filter, CancellationToken ct)
    {
        Require();
        await CheckFiltersAsync(filter, ct);
        var rows = ByStatus(Matching(filter), filter.Status);
        var page = await ReadRemindersAsync(rows, filter.Page, ct);
        await RecordAsync(Guid.Empty, "locacao.lembretes_consultar", ct);
        return page;
    }

    public async Task<RentalReminderDirectory> DirectoryAsync(RentalReminderFilter filter, CancellationToken ct)
    {
        Require();
        await CheckFiltersAsync(filter, ct);
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct, shared: true)) throw new MissingRecord();
        var matching = Matching(filter);
        var groups = await matching.GroupBy(row => new { row.State, Sent = row.Record.Delivered != null })
            .Select(group => new { group.Key.State, group.Key.Sent, Count = group.Count() }).ToArrayAsync(ct);
        var counts = new RentalReminderCounts(groups.Sum(row => row.Count), groups.Where(row => row.Sent).Sum(row => row.Count),
            groups.Where(row => row.State is Scheduled or Ready).Sum(row => row.Count), groups.Where(row => row.State == Failed).Sum(row => row.Count));
        var page = await ReadRemindersAsync(ByStatus(matching, filter.Status), filter.Page, ct);
        await RecordAsync(Guid.Empty, "locacao.lembretes_consultar", ct);
        return new(page.Rows, page.More, counts);
    }

    private async Task CheckFiltersAsync(RentalReminderFilter filter, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status) && !Statuses.Contains(filter.Status)
            && filter.Status is not (SentHistory or PendingDelivery or HistoryFilter)) throw new InvalidData("Selecione uma situação válida.");
        if (!string.IsNullOrWhiteSpace(filter.Channel) && !ChannelNames.Contains(filter.Channel)) throw new InvalidData("Selecione um canal válido.");
        if (filter.From?.Year is < 1000 or > 9998 || filter.To?.Year is < 1000 or > 9998 || filter.From > filter.To)
            throw new InvalidData("Informe um período válido entre 1000 e 9998.");
        if (filter.Order is Guid order && !await Orders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
    }

    private IQueryable<ReminderEntry> Matching(RentalReminderFilter filter)
    {
        var rows = ReminderRows(DateTimeOffset.UtcNow);
        if (filter.Client is Guid client) rows = rows.Where(row => row.Record.ClientUnitId == client);
        if (filter.Order is Guid order) rows = rows.Where(row => row.Record.OrderId == order);
        if (!string.IsNullOrWhiteSpace(filter.Channel)) rows = rows.Where(row => row.Record.Channel == filter.Channel);
        if (filter.From is DateOnly from)
        {
            var first = ClimateAgenda.At(from, TimeOnly.MinValue);
            rows = rows.Where(row => row.Record.Due >= first);
        }
        if (filter.To is DateOnly to)
        {
            var end = ClimateAgenda.At(to.AddDays(1), TimeOnly.MinValue);
            rows = rows.Where(row => row.Record.Due < end);
        }
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "LM");
            var source = RecordCode.Parse(term, RecordCode.OrderPrefix);
            rows = rows.Where(row => row.Record.Subject.Contains(term) || row.Record.Note.Contains(term) || row.Client.Contains(term)
                || number != null && row.Record.SequenceNumber == number || source != null && row.Order == source);
        }
        return rows;
    }

    private static IQueryable<ReminderEntry> ByStatus(IQueryable<ReminderEntry> rows, string? status) => status switch
    {
        SentHistory => rows.Where(row => row.Record.Delivered != null),
        PendingDelivery => rows.Where(row => row.State == Scheduled || row.State == Ready),
        HistoryFilter => rows.Where(row => row.State != Scheduled && row.State != Ready),
        _ when string.IsNullOrWhiteSpace(status) => rows,
        _ => rows.Where(row => row.State == status)
    };

    private static async Task<RentalReminderPage> ReadRemindersAsync(IQueryable<ReminderEntry> rows, int page, CancellationToken ct)
    {
        var list = await rows.OrderByDescending(row => row.Record.Completed == null && row.Record.Cancelled == null)
            .ThenBy(row => row.Record.Due).ThenBy(row => row.Record.Id).Skip(Offset(page)).Take(26)
            .Select(row => new { row.Record, row.Client, row.State }).ToArrayAsync(ct);
        return new(list.Take(25).Select(row => View(row.Record, row.Client, row.State)).ToArray(), list.Length > 25);
    }

    private sealed class ReminderEntry
    {
        public RentalReminder Record { get; init; } = null!;
        public string Client { get; init; } = "";
        public ushort? Order { get; init; }
        public string State { get; init; } = "";
        public int? Attempts { get; init; }
        public DateTimeOffset? QueueAvailable { get; init; }
        public DateTimeOffset? QueueFailed { get; init; }
    }

    public async Task<RentalReminderDetails> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        var entry = await ReminderRows(DateTimeOffset.UtcNow).SingleOrDefaultAsync(item => item.Record.Id == id, ct) ?? throw new MissingRecord();
        var row = entry.Record;
        var actions = HistoryActions.Keys.ToArray();
        var records = await Local(db.Audit).AsNoTracking().Where(item => item.EntityId == id && actions.Contains(item.Action))
            .OrderByDescending(item => item.Created).ThenByDescending(item => item.Id).Take(30)
            .Select(item => new { item.Action, item.Created }).ToArrayAsync(ct);
        var reminderKey = id.ToString("D");
        var failed = await Local(db.Jobs).AsNoTracking().Where(job => job.Kind == JobKind && job.Failed != null
                && TonniDb.JsonText(job.Payload, "$.Reminder") == reminderKey)
            .OrderByDescending(job => job.Failed).ThenByDescending(job => job.Id).Take(30)
            .Select(job => new { At = job.Failed!.Value, job.Attempts }).ToArrayAsync(ct);
        var history = records.Select(item => new RentalReminderActivity(HistoryActions[item.Action], item.Created))
            .Concat(failed.Select(item => new RentalReminderActivity(item.Attempts == 1
                ? "Falha no envio após 1 tentativa" : $"Falha no envio após {item.Attempts} tentativas", item.At)))
            .OrderByDescending(item => item.At).Take(30).ToArray();
        var delivery = entry.Attempts is int attempts ? new RentalReminderDelivery(attempts,
            entry.State == Scheduled ? entry.QueueAvailable : null, entry.QueueFailed) : null;
        await RecordAsync(id, "locacao.lembrete_consultar", ct);
        return new(View(row, entry.Client, entry.State), row.Note, row.ContactId, row.AttachmentId, row.IssuedId, row.Delivered, row.Completed,
            row.Cancelled, delivery, history);
    }

    public async Task<RentalReminderOptions> OptionsAsync(Guid? client, Guid? order, Guid? receivable, CancellationToken ct)
    {
        Require(manage: true);
        if (!client.HasValue && !order.HasValue && !receivable.HasValue) return new(null, [], []);
        var source = await ResolveSourceAsync(client, order, receivable, ct);
        var names = access.Unit.Can(Permission.Clients)
            ? await Local(db.ClientContacts).AsNoTracking().Where(row => row.ClientUnitId == source.Client && row.Active)
                .OrderBy(row => row.Name).Take(100).Select(row => new RentalContactChoice(row.Id, row.Name)).ToArrayAsync(ct) : [];
        var orderId = source.Order?.Id;
        var files = await Attachments.AsNoTracking().Where(row => !row.Archived && row.ClientUnitId == source.Client
            && (row.OrderId == null || row.OrderId == orderId)).OrderByDescending(row => row.Created).Take(100)
            .Select(row => new RentalDocumentChoice(row.Id, false, row.Title)).ToArrayAsync(ct);
        if (orderId.HasValue)
        {
            var kinds = StageDocumentCatalog.For(product).Where(item => StageDocuments.CanView(access.Unit, product, item)).Select(item => item.Key).ToArray();
            var issued = await Local(db.IssuedStageDocuments).AsNoTracking().Where(row => row.OrderId == orderId && kinds.Contains(row.Kind))
                .OrderByDescending(row => row.Issued).Take(100).Select(row => new RentalDocumentChoice(row.Id, true, row.Name)).ToArrayAsync(ct);
            files = [.. files, .. issued];
        }
        return new(source.Client, names, files, orderId);
    }

    public async Task<RentalReminderPreview> PreviewAsync(Guid? id, RentalReminderInput input, bool newFile, CancellationToken ct)
    {
        Require(manage: true);
        if (id.HasValue) CheckEditable(await FindReminderAsync(id.Value, false, ct), input.Version);
        return (await PrepareAsync(input, newFile, ct)).Preview;
    }

    public async Task<Guid> SaveAsync(Guid? id, RentalReminderInput input, Upload? upload, CancellationToken ct)
    {
        Require(manage: true);
        var file = upload is null ? null : await ReadFileAsync(upload, ct);
        await LockAsync(ct);
        var prepared = await PrepareAsync(input, file is not null, ct);
        var preview = prepared.Preview;
        var submission = Hash(new { input, File = file is null ? null : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file.Bytes)), Name = file?.Name });
        if (id is null && await Visible.AsNoTracking().Where(row => row.Id == input.Operation)
            .Select(row => new { row.AuthorId, row.Submission }).SingleOrDefaultAsync(ct) is { } previous)
        {
            if (previous.AuthorId != access.User.Id || previous.Submission != submission) throw new ConcurrentEdit("Identificador já usado em outro lembrete.");
            return input.Operation;
        }
        var reminder = id.HasValue ? await FindReminderAsync(id.Value, true, ct) :
            new RentalReminder { Id = input.Operation, CompanyId = Company, BranchId = Branch, Submission = submission };
        if (id.HasValue) CheckEditable(reminder, input.Version);
        var attachment = file is null ? input.AttachmentId
            : await AddAttachmentAsync(input.Operation, preview.Client, preview.Order, preview.Subject, prepared.FileKind!, file, ct, persist: false);
        reminder.Subject = preview.Subject;
        reminder.Note = preview.Note;
        reminder.Due = preview.Due;
        reminder.Channel = preview.Channel;
        reminder.Recipient = preview.Recipient;
        reminder.ClientUnitId = preview.Client;
        reminder.OrderId = preview.Order;
        reminder.ReceivableId = input.ReceivableId;
        reminder.ContactId = preview.Channel == Panel ? null : input.ContactId;
        reminder.AttachmentId = attachment;
        reminder.IssuedId = input.IssuedId;
        reminder.Financial = prepared.Financial;
        reminder.AuthorId = access.User.Id;
        reminder.JobId = null;
        if (preview.Channel != Panel)
        {
            var job = new QueuedJob { CompanyId = Company, BranchId = Branch, Kind = JobKind, Available = preview.Due,
                Payload = JsonSerializer.Serialize(new Dispatch(reminder.Id)) };
            reminder.JobId = job.Id;
            db.Jobs.Add(job);
        }
        if (id.HasValue) reminder.Version++;
        else db.RentalReminders.Add(reminder);
        await RecordAsync(reminder.Id, id.HasValue ? "locacao.lembrete_editar" : "locacao.lembrete_agendar", ct);
        return reminder.Id;
    }

    public async Task ChangeAsync(Guid id, int version, bool complete, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindReminderAsync(id, true, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Completed.HasValue || row.Cancelled.HasValue) throw new InvalidData("Este lembrete já foi encerrado.");
        if (complete) row.Completed = DateTimeOffset.UtcNow;
        else if (row.Delivered.HasValue) throw new InvalidData("Conclua o lembrete já enviado para conservá-lo no histórico.");
        else row.Cancelled = DateTimeOffset.UtcNow;
        row.Version++;
        await RecordAsync(id, complete ? "locacao.lembrete_concluir" : "locacao.lembrete_cancelar", ct);
    }

    internal async Task<IReadOnlyList<AccountNotice>> PanelNoticesAsync(DateTimeOffset recent, CancellationToken ct)
    {
        if (!MayRead || !access.RentalModuleEnabled(RentalModules.Reminders)) return [];
        var now = DateTimeOffset.UtcNow;
        var rows = await Visible.AsNoTracking().Where(row => row.Channel == Panel && row.Due >= recent && row.Due <= now
            && row.Cancelled == null && row.Completed == null).OrderByDescending(row => row.Due).Take(100)
            .Select(row => new { row.Id, row.Subject, row.Due }).ToArrayAsync(ct);
        return rows.Select(row => new AccountNotice("lembrete-locacao", row.Id, row.Subject, access.Unit.Branch, row.Due,
            $"/lembretes/{row.Id:D}")).ToArray();
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, Func<RentalOutgoingReminder, CancellationToken, Task> transport, CancellationToken ct)
    {
        if (product.Slug != "locacao" || job.Kind != JobKind) throw new AccessDenied();
        var dispatch = JsonSerializer.Deserialize<Dispatch>(job.Payload) ?? throw new InvalidData("Envio sem lembrete.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        if (!await RentalModules.EnabledAsync(db, job.CompanyId, job.BranchId, RentalModules.Reminders, ct)) return null;
        var row = await db.RentalReminders.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.CompanyId == job.CompanyId
            && item.BranchId == job.BranchId && item.Id == dispatch.Reminder, ct);
        if (row is null || row.JobId != job.Id || row.Cancelled.HasValue || row.Completed.HasValue || row.Delivered.HasValue) return null;
        if (row.Channel == Panel || row.Due > ReminderNow) throw new InvalidData("O lembrete ainda não está disponível para envio.");
        await audit.ResolveBranchAutomationAsync(row.AuthorId, job.CompanyId, job.BranchId, ct, requireFinance: row.Financial);
        if (row.AutomaticOn.HasValue)
        {
            if (!await DailyStillValidAsync(row, ct))
            {
                ExpireDaily(row, "O vencimento, o destinatário ou a programação deixou de estar válido para o envio.");
                await db.SaveChangesAsync(ct);
                return null;
            }
        }
        else
        {
            var source = await ResolveSourceAsync(row.ClientUnitId, row.OrderId, row.ReceivableId, ct);
            if (source.Order?.Archived == true) throw new InvalidData("A ordem de origem foi arquivada.");
            await CheckDocumentsAsync(source, row.AttachmentId, row.IssuedId, ct);
            var recipient = await RecipientAsync(source.Client, row.Channel, row.ContactId, ct);
            if (!string.Equals(recipient, row.Recipient, StringComparison.OrdinalIgnoreCase))
                throw new InvalidData("O destinatário foi alterado. Confira o lembrete e reagende o envio.");
        }
        await transport(new(job.Id, row.BranchId, row.Channel, row.Recipient, row.Subject, row.Note), ct);
        row.Delivered = ReminderNow;
        row.Version++;
        await RecordAsync(row.Id, "locacao.lembrete_enviar", ct);
        return row.Id;
    }

    private async Task<Prepared> PrepareAsync(RentalReminderInput input, bool newFile, CancellationToken ct)
    {
        if (input.Operation == Guid.Empty || input.Day.Year is < 1000 or > 9998 || input.Channel is null)
            throw new InvalidData("Informe a data, o horário e o canal do lembrete.");
        var due = ClimateAgenda.At(input.Day, input.Time);
        var source = await ResolveSourceAsync(input.ClientId, input.OrderId, input.ReceivableId, ct);
        if (source.Order?.Archived == true) throw new InvalidData("Restaure a ordem para agendar um lembrete.");
        if ((input.AttachmentId.HasValue ? 1 : 0) + (input.IssuedId.HasValue ? 1 : 0) + (newFile ? 1 : 0) > 1)
            throw new InvalidData("Selecione um documento da biblioteca ou anexe um novo arquivo.");
        var category = newFile ? DocumentKind(input.FileKind) : null;
        var restricted = await CheckDocumentsAsync(source, input.AttachmentId, input.IssuedId, ct);
        var recipient = await RecipientAsync(source.Client, input.Channel, input.ContactId, ct);
        var subject = CompanyService.Text(input.Subject, "Assunto", 150);
        if (subject.Any(char.IsControl)) throw new InvalidData("Informe o assunto em uma linha.");
        var note = CompanyService.Text(input.Note, "Mensagem", 1500, input.Channel != Panel);
        var preview = new RentalReminderPreview(subject, note, due, input.Channel, recipient, source.Client, await ClientNameAsync(source.Client, ct),
            source.Order?.Id, source.Order?.Number);
        return new(preview, input.ReceivableId.HasValue || restricted || category is not null && IsFinancial(category), category);
    }

    private async Task<Source> ResolveSourceAsync(Guid? client, Guid? order, Guid? receivable, CancellationToken ct)
    {
        if (receivable.HasValue)
        {
            access.Require(Permission.Finance);
            var charge = await Local(db.WorkshopReceivables).AsNoTracking().Where(row => row.Id == receivable)
                .Select(row => new { row.ClientUnitId, row.OrderId, row.CancelledAt, row.Amount, row.Received }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            if (charge.CancelledAt.HasValue || charge.Received >= charge.Amount)
                throw new InvalidData("A cobrança já está encerrada. Confira o saldo antes de agendar.");
            if (client.HasValue && client != charge.ClientUnitId || order.HasValue && order != charge.OrderId)
                throw new InvalidData("Mantenha o cliente e o contrato da cobrança vinculada.");
            client = charge.ClientUnitId;
            order = charge.OrderId;
        }
        WorkOrder? contract = null;
        if (order.HasValue)
        {
            contract = await Orders.AsNoTracking().SingleOrDefaultAsync(row => row.Id == order, ct) ?? throw new MissingRecord();
            if (client.HasValue && client != contract.ClientUnitId) throw new InvalidData("Escolha o cliente da ordem vinculada.");
            client = contract.ClientUnitId;
        }
        else access.Require(Permission.Clients);
        if (client is not Guid key || !await Units.AnyAsync(row => row.Id == key && row.Active, ct))
            throw new InvalidData("Selecione um cliente ativo ou um contrato da filial.");
        return new(key, contract);
    }

    private async Task<bool> CheckDocumentsAsync(Source source, Guid? attachment, Guid? issued, CancellationToken ct)
    {
        if (attachment.HasValue)
        {
            var order = source.Order?.Id;
            return await Attachments.AsNoTracking().Where(row => row.Id == attachment && !row.Archived
                && row.ClientUnitId == source.Client && (row.OrderId == null || row.OrderId == order))
                .Select(row => (bool?)row.Financial).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        }
        if (issued.HasValue)
        {
            var order = source.Order?.Id ?? throw new InvalidData("Selecione a ordem do documento emitido.");
            var kind = await Local(db.IssuedStageDocuments).AsNoTracking().Where(row => row.Id == issued && row.OrderId == order)
                .Select(row => row.Kind).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
            var definition = StageDocumentCatalog.For(product).Single(item => item.Key == kind);
            if (!StageDocuments.CanView(access.Unit, product, definition)) throw new AccessDenied();
            return definition.Finance;
        }
        return false;
    }

    private async Task<string> RecipientAsync(Guid client, string channel, Guid? contactId, CancellationToken ct)
    {
        if (!channels.Supports(Branch, channel)) throw new InvalidData("O canal escolhido precisa estar configurado para esta filial.");
        if (channel == Panel) return "";
        access.Require(Permission.Clients);
        var contact = contactId.HasValue ? await Local(db.ClientContacts).AsNoTracking().Where(row => row.Id == contactId
            && row.ClientUnitId == client && row.Active).Select(row => new { row.Email, row.Phone }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord() : null;
        if (channel == Email)
        {
            var address = contact?.Email ?? await Units.Where(row => row.Id == client).Select(row => row.Email).SingleAsync(ct);
            if (!MailAddress.TryCreate(address, out var valid) || !string.Equals(address, valid.Address, StringComparison.OrdinalIgnoreCase))
                throw new InvalidData("Cadastre um e-mail válido na ficha ou no contato do cliente.");
            return valid.Address;
        }
        return WhatsAppWebhook.BrazilianPhone(contact?.Phone)
            ?? throw new InvalidData("Selecione um contato ativo com telefone brasileiro e DDD.");
    }

    private async Task<RentalReminder> FindReminderAsync(Guid id, bool tracked, CancellationToken ct) =>
        await (tracked ? Visible : Visible.AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void CheckEditable(RentalReminder row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.AutomaticOn.HasValue) throw new InvalidData("Edite o horário e o canal na programação dos avisos diários.");
        if (row.Delivered.HasValue || row.Completed.HasValue || row.Cancelled.HasValue)
            throw new InvalidData("Edite lembretes em aberto. Os demais ficam no histórico.");
    }

    private static RentalReminderRow View(RentalReminder row, string client, string status) =>
        new(row.Id, RecordCode.Format(row.SequenceNumber, "LM"), row.Subject, client, row.ClientUnitId,
            row.OrderId, row.ReceivableId, row.Due, row.Channel, status, row.Version, row.AutomaticOn.HasValue);
}
