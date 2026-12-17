using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstWorkScheduleInput(Guid Operation, Guid? Worker = null, DateOnly? From = null, DateOnly? Through = null,
    int[]? Weekdays = null, string? DaysOff = null, string? ExtraDays = null, int Version = 0);
public sealed record SstWorkScheduleRow(Guid Id, Guid Worker, string Name, string Site, Guid Establishment,
    DateOnly From, DateOnly Through, bool Active, int Version);
public sealed record SstWorkScheduleDetail(SstWorkScheduleRow Row, SstWorkScheduleInput Input);

public sealed partial class SstWorkSchedules(TonniDb db, Access access, AccessService audit, SstStructure structure)
{
    public static IReadOnlyList<(int Day, string Label)> Days { get; } =
        [(1, "Segunda-feira"), (2, "Terça-feira"), (3, "Quarta-feira"), (4, "Quinta-feira"),
         (5, "Sexta-feira"), (6, "Sábado"), (0, "Domingo")];
    private const int Size = 25;
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private Guid Company => access.CompanyId;
    private Guid Branch => access.BranchId;
    private IQueryable<SstWorkSchedule> Records => Local(db.SstWorkSchedules);

    public void Require()
    {
        structure.Require();
        access.RequireAdmin();
    }

    public Task<IReadOnlyList<SstChoice>> WorkersAsync(CancellationToken ct)
    {
        Require();
        return structure.WorkerChoicesAsync(null, ct, activeOnly: false);
    }

    public async Task<(IReadOnlyList<SstWorkScheduleRow> Rows, bool HasNext)> ListAsync(string? search, Guid? site, bool archived, int page,
        CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var rows = Directory();
        if (!archived) rows = rows.Where(item => item.Active);
        if (site.HasValue) rows = rows.Where(item => item.EstablishmentId == site);
        if (term.Length > 0) rows = rows.Where(item => item.WorkerName.Contains(term) || item.Site.Contains(term));
        var items = await rows.OrderBy(item => item.WorkerName).ThenByDescending(item => item.From).ThenBy(item => item.Id)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * Size).Take(Size + 1)
            .Select(item => new SstWorkScheduleRow(item.Id, item.WorkerId, item.WorkerName, item.Site, item.EstablishmentId,
                item.From, item.Through, item.Active, item.Version)).ToArrayAsync(ct);
        audit.Log(Branch, "sst.jornada_listar");
        await db.SaveChangesAsync(ct);
        return (items.Take(Size).ToArray(), items.Length > Size);
    }

    public async Task<SstWorkScheduleDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var item = await Directory().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var exceptions = ReadExceptions(item.Exceptions);
        audit.Log(id, "sst.jornada_consultar");
        await db.SaveChangesAsync(ct);
        return new(new(id, item.WorkerId, item.WorkerName, item.Site, item.EstablishmentId, item.From, item.Through, item.Active, item.Version),
            new(Guid.NewGuid(), item.WorkerId, item.From, item.Through,
            Days.Select(day => day.Day).Where(day => (item.Weekdays & (1 << day)) != 0).ToArray(),
            JoinDays(exceptions.Off), JoinDays(exceptions.Extra), item.Version));
    }

    public async Task<Guid> SaveAsync(Guid? id, SstWorkScheduleInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Atualize o formulário antes de gravar a jornada.");
        if (id is null && await Records.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct) is { } saved)
            return saved.Id;
        if (input.Worker is not Guid person || input.From is not { Year: >= 1000 } from || input.Through is not { Year: >= 1000 } through
            || through < from || through.DayNumber - from.DayNumber > 365)
            throw new InvalidData("Informe o trabalhador e um período de até 366 dias, com fim igual ou posterior ao início.");
        var worker = await Local(db.SstWorkers).AsNoTracking().SingleOrDefaultAsync(row => row.Id == person, ct) ?? throw new MissingRecord();
        if (worker.AdmittedOn > from) throw new InvalidData("A jornada deve começar na data de admissão ou depois dela.");
        var row = id is Guid existing ? await FindAsync(existing, ct) : new SstWorkSchedule
        {
            CompanyId = Company, BranchId = Branch, WorkerId = worker.Id, EstablishmentId = worker.EstablishmentId, OperationId = input.Operation
        };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (row.WorkerId != worker.Id) throw new InvalidData("Crie outra jornada para definir um trabalhador diferente.");
        if (!row.Active) throw new InvalidData("Restaure a jornada arquivada antes de editá-la.");
        var weekdays = input.Weekdays ?? [];
        if (weekdays.Any(day => day is < 0 or > 6)) throw new InvalidData("Selecione dias válidos da semana.");
        var off = ParseDays(input.DaysOff, from, through);
        var extra = ParseDays(input.ExtraDays, from, through);
        if (off.Intersect(extra).Any()) throw new InvalidData("Retire as datas informadas ao mesmo tempo como folga e expediente extra.");
        if (weekdays.Length == 0 && extra.Length == 0) throw new InvalidData("Selecione um dia regular da semana ou informe datas extras de expediente.");
        await EnsureNoOverlapAsync(row.WorkerId, row.Id, from, through, ct);
        row.StartsOn = from;
        row.EndsOn = through;
        row.Weekdays = (byte)weekdays.Aggregate(0, (mask, day) => mask | (1 << day));
        row.Exceptions = JsonSerializer.Serialize(new ScheduleExceptions(off, extra));
        if (id.HasValue) row.Version++;
        else db.SstWorkSchedules.Add(row);
        audit.Log(row.Id, id.HasValue ? "sst.jornada_editar" : "sst.jornada_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetArchivedAsync(Guid id, int version, bool archive, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Active == !archive) return;
        if (row.Version != version) throw new ConcurrentEdit();
        if (!archive) await EnsureNoOverlapAsync(row.WorkerId, row.Id, row.StartsOn, row.EndsOn, ct);
        row.Active = !archive;
        row.Version++;
        audit.Log(id, archive ? "sst.jornada_arquivar" : "sst.jornada_restaurar");
        await db.SaveChangesAsync(ct);
    }

    private async Task<SstWorkSchedule> FindAsync(Guid id, CancellationToken ct) =>
        await Records.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, Company, Branch, ct)) throw new MissingRecord();
        if (!await DbScope.BranchAdministratorAsync(db, Company, Branch, access.User.Id, ct)) throw new AccessDenied();
    }

    private async Task EnsureNoOverlapAsync(Guid worker, Guid id, DateOnly from, DateOnly through, CancellationToken ct)
    {
        if (await Records.AnyAsync(row => row.WorkerId == worker && row.Id != id && row.Active && row.StartsOn <= through && row.EndsOn >= from, ct))
            throw new ConcurrentEdit("Já existe uma jornada ativa para este trabalhador em parte do período informado.");
    }

    private IQueryable<DirectoryItem> Directory() =>
        from entry in Records.AsNoTracking()
        join item in Local(db.Catalog).AsNoTracking() on entry.WorkerId equals item.Id
        join site in Local(db.SstEstablishments).AsNoTracking() on entry.EstablishmentId equals site.Id
        select new DirectoryItem
        {
            Id = entry.Id, WorkerId = entry.WorkerId, WorkerName = item.Code + " · " + item.Name,
            Site = site.Name, EstablishmentId = site.Id, From = entry.StartsOn, Through = entry.EndsOn,
            Active = entry.Active, Version = entry.Version, Weekdays = entry.Weekdays, Exceptions = entry.Exceptions
        };

    private sealed class DirectoryItem
    {
        public Guid Id { get; init; }
        public Guid WorkerId { get; init; }
        public required string WorkerName { get; init; }
        public required string Site { get; init; }
        public Guid EstablishmentId { get; init; }
        public DateOnly From { get; init; }
        public DateOnly Through { get; init; }
        public bool Active { get; init; }
        public int Version { get; init; }
        public byte Weekdays { get; init; }
        public required string Exceptions { get; init; }
    }
    internal sealed record ScheduleExceptions(DateOnly[] Off, DateOnly[] Extra);
    private static ScheduleExceptions ReadExceptions(string value) => JsonSerializer.Deserialize<ScheduleExceptions>(value) ?? new([], []);
    private static string JoinDays(DateOnly[] days) => string.Join("\n", days.Select(day => day.ToString("dd/MM/yyyy", Portuguese)));

    private static DateOnly[] ParseDays(string? input, DateOnly from, DateOnly through)
    {
        if (string.IsNullOrWhiteSpace(input)) return [];
        if (input.Length > 4500) throw new InvalidData("Informe até 366 datas, uma por linha.");
        var days = new HashSet<DateOnly>();
        foreach (var line in input.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!DateOnly.TryParseExact(line, ["dd/MM/yyyy", "yyyy-MM-dd"], Portuguese, DateTimeStyles.None, out var day)
                || day < from || day > through) throw new InvalidData("Informe uma data dentro da vigência por linha, no formato DD/MM/AAAA.");
            days.Add(day);
        }
        return days.Order().ToArray();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : IBranchRecord =>
        rows.Where(row => row.CompanyId == Company && row.BranchId == Branch);
}
