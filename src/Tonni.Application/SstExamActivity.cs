using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstExamActivityMoney(decimal Total, int Priced);
public sealed record SstExamActivity(DateOnly From, DateOnly To, int Launched, int Completed, int Ongoing, int Workers,
    SstExamPage Entries, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SstExamActivityMoney? Money);
public sealed record SstExamValueInput(Guid Operation, int Version, decimal? Amount, string? Reason = null);
public sealed record SstExamValueEntry(int Number, decimal? Amount, string Reason, string Author, DateTimeOffset Created);
public sealed record SstExamValue(Guid Exam, string Code, string Worker, string Procedure, int Version, decimal? Amount,
    IReadOnlyList<SstExamValueEntry> History);

public sealed partial class SstExams
{
    public const string ActivityPath = "/exames/realizados";
    public const string ActivityAll = "lancados";
    public const string ActivityOngoing = "andamento";
    public bool MayFinance => access.Unit.Can(Permission.Finance);
    private const decimal MaximumExamValue = 99_999_999.99m;

    private IQueryable<SstExamValueRevision> Values => db.SstExamValueRevisions.Where(row => row.CompanyId == Company && row.BranchId == Branch);

    public async Task<SstExamActivity> ActivityAsync(SstExamFilter filter, int page, CancellationToken ct)
    {
        Require();
        var to = filter.To ?? SstTrainings.Today;
        var from = filter.From ?? new DateOnly(to.Year, to.Month, 1);
        var all = Filtered(filter with { From = from, To = to, Status = null });
        var completed = all.Where(row => row.Status == Performed && row.PerformedOn != null);
        var selected = filter.Status switch
        {
            null or "" or ActivityAll => all,
            Performed => completed,
            ActivityOngoing => all.Where(row => row.Status == Scheduled || row.Status == Invited),
            _ => throw new InvalidData("Selecione lançados, realizados ou em andamento.")
        };
        var counts = await all.GroupBy(_ => 1).Select(rows => new { Launched = rows.Count(),
            Completed = rows.Count(row => row.Status == Performed && row.PerformedOn != null),
            Ongoing = rows.Count(row => row.Status == Scheduled || row.Status == Invited) }).SingleOrDefaultAsync(ct);
        var workers = await completed.Select(row => row.WorkerId).Distinct().CountAsync(ct);
        SstExamActivityMoney? money = null;
        if (MayFinance)
        {
            var latest = Values.AsNoTracking().Where(row => !Values.Any(next => next.ExamId == row.ExamId && next.Number > row.Number));
            var priced = from amount in latest join record in completed on amount.ExamId equals record.Id
                         where amount.Amount.HasValue select amount.Amount!.Value;
            money = await priced.GroupBy(_ => 1).Select(values => new SstExamActivityMoney(values.Sum(), values.Count())).SingleOrDefaultAsync(ct)
                ?? new(0, 0);
        }
        var result = await ReadPageAsync(selected, page, ct);
        audit.Log(Branch, "sst.exame_realizados_consultar");
        if (money is not null) audit.Log(Branch, "sst.exame_valores_consolidar");
        await db.SaveChangesAsync(ct);
        return new(from, to, counts?.Launched ?? 0, counts?.Completed ?? 0, counts?.Ongoing ?? 0, workers, result, money);
    }

    public async Task<SstExamValue> ReadValueAsync(Guid exam, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Finance);
        var row = await CompletedValueExamAsync(exam, ct);
        var history = await (from value in Values.AsNoTracking()
                             join author in db.Accounts.IgnoreQueryFilters().AsNoTracking() on value.AuthorId equals author.Id
                             where value.ExamId == exam
                             orderby value.Number descending
                             select new SstExamValueEntry(value.Number, value.Amount, value.Reason, author.Name, value.Created))
            .Take(50).ToArrayAsync(ct);
        var current = history.FirstOrDefault();
        audit.Log(exam, "sst.exame_valor_consultar");
        await db.SaveChangesAsync(ct);
        return new(exam, RecordCode.Format(row.Number, Prefix), row.Worker, row.Procedure, current?.Number ?? 0, current?.Amount, history);
    }

    public async Task<int> SaveValueAsync(Guid exam, SstExamValueInput input, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Finance);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique a operação de gravação do valor.");
        if (input.Amount is decimal amount && (amount < 0 || amount > MaximumExamValue || decimal.Round(amount, 2) != amount))
            throw new InvalidData("Informe um valor de R$ 0,00 a R$ 99.999.999,99 com até duas casas decimais.");
        var reason = CompanyService.Text(input.Reason, "Motivo", 300, false);
        await LockAsync(ct);
        await CompletedValueExamAsync(exam, ct);
        var values = Values.AsNoTracking().Where(row => row.ExamId == exam);
        var prior = await values.SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
        if (prior is not null)
        {
            if (prior.Number - 1 != input.Version || prior.Amount != input.Amount || prior.Reason != reason)
                throw new ConcurrentEdit("Este identificador já foi usado com outros dados.");
            return prior.Number;
        }
        var latest = await values.OrderByDescending(row => row.Number).FirstOrDefaultAsync(ct);
        if ((latest?.Number ?? 0) != input.Version) throw new ConcurrentEdit();
        if (latest?.Amount == input.Amount) return input.Version;
        if (latest is not null && reason.Length == 0) throw new InvalidData("Informe o motivo da atualização do valor.");
        var next = new SstExamValueRevision { CompanyId = Company, BranchId = Branch, ExamId = exam, AuthorId = Actor,
            OperationId = input.Operation, Number = input.Version + 1, Amount = input.Amount, Reason = reason, Created = DateTimeOffset.UtcNow };
        db.SstExamValueRevisions.Add(next);
        audit.Log(exam, "sst.exame_valor_registrar");
        await db.SaveChangesAsync(ct);
        return next.Number;
    }

    private async Task<SstExam> CompletedValueExamAsync(Guid exam, CancellationToken ct)
    {
        var row = await Visible.AsNoTracking().SingleOrDefaultAsync(item => item.Id == exam, ct) ?? throw new MissingRecord();
        if (row.Status != Performed || !row.PerformedOn.HasValue) throw new InvalidData("Registre o valor após concluir o exame.");
        return row;
    }
}
