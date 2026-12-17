using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarComparisonOptionInput(Guid Scenario, decimal? Investment, decimal? AnnualCost);
public sealed record SolarComparisonInput(Guid Operation, Guid Order, string? Name, int Years, decimal? TariffOverride,
    decimal TariffChange, decimal Degradation, string? Note, SolarComparisonOptionInput[]? Options, int Version = 0);
public sealed record SolarComparisonAssumptions(string Unit, string Premise, int PremiseRevision, decimal AnnualUsage, int Years,
    decimal Tariff, decimal? TariffOverride, decimal TariffChange, decimal Degradation, string Note);
public sealed record SolarComparisonOption(Guid Id, string Code, int Revision, string Name, decimal Power, decimal AnnualGeneration,
    decimal FirstYearCompensated, decimal Investment, decimal AnnualCost, decimal MonthlyEconomy, decimal NetFirstYear,
    decimal TotalBalance, int? ReturnYear);
public sealed record SolarComparisonSnapshot(SolarComparisonAssumptions Basis, IReadOnlyList<SolarComparisonOption> Options);
public sealed record SolarComparisonView(Guid Id, Guid Order, string OrderCode, string OrderTitle, ushort Number, string Name, int Version,
    bool Active, bool Confirmed, bool Selected, Guid? Chosen, SolarComparisonSnapshot Snapshot)
{
    public string Code => RecordCode.Format(Number, "CS");
    public string Status => !Active ? "Arquivado" : Selected ? "Vinculado à proposta" : Confirmed ? "Conferido" : "Em revisão";
}
public sealed record SolarStageComparison(Guid Id, string Code, int Version, string Scenario, decimal Investment,
    decimal MonthlyEconomy, int Years);

public sealed partial class SolarEngineering
{
    public const int MaxCompared = 4;
    private IQueryable<SolarComparison> Comparisons => Within(db.SolarComparisons);
    private IQueryable<SolarSizingScenario> ComparableSizing => Within(db.SolarSizingScenarios).AsNoTracking()
        .Where(row => row.Active && row.Confirmed != null);

    private void RequireComparison()
    {
        Require();
        access.Require(Permission.Finance);
    }

    private void RequireComparisonModule()
    {
        RequireComparison();
        SolarPlanModules.Require(access, SolarPlanModules.Comparison);
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ComparisonOrdersAsync(CancellationToken ct)
    {
        RequireComparisonModule();
        var choices = await VisibleOrders.Where(order => !order.Archived && order.Closed == null
                && ComparableSizing.Count(row => row.OrderId == order.Id) >= 2)
            .OrderByDescending(order => order.Created).Select(order => new { order.Id, order.Title, order.SequenceNumber }).ToListAsync(ct);
        return choices.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.SequenceNumber, "OP")} · {row.Title}")).ToArray();
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ComparisonScenariosAsync(Guid order, CancellationToken ct)
    {
        RequireComparisonModule();
        if (!await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var choices = await ComparableSizing.Where(row => row.OrderId == order).OrderBy(row => row.Number)
            .Select(row => new { row.Id, row.Name, row.Number }).ToListAsync(ct);
        return choices.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "DM")} · {row.Name}")).ToArray();
    }

    private sealed class ComparisonRow
    {
        public required SolarComparison Record { get; init; }
        public required string OrderTitle { get; init; }
        public ushort OrderNumber { get; init; }
    }

    private IQueryable<ComparisonRow> ComparisonRows() =>
        from row in Comparisons.AsNoTracking()
        join order in VisibleOrders on row.OrderId equals order.Id
        select new ComparisonRow { Record = row, OrderTitle = order.Title, OrderNumber = order.SequenceNumber };

    private static SolarComparisonView View(ComparisonRow found)
    {
        var row = found.Record;
        return new(row.Id, row.OrderId, RecordCode.Format(found.OrderNumber, "OP"), found.OrderTitle, row.Number, row.Name, row.Version,
            row.Active, row.Confirmed.HasValue, row.Selected, row.ChosenSizingId, JsonSerializer.Deserialize<SolarComparisonSnapshot>(row.Snapshot)!);
    }

    public async Task<SolarPage<SolarComparisonView>> ListComparisonsAsync(Guid? order, string? search, bool archived, int page, CancellationToken ct)
    {
        RequireComparisonModule();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = ComparisonRows().Where(row => row.Record.Active != archived);
        if (order.HasValue) rows = rows.Where(row => row.Record.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var code = RecordCode.Parse(term, "CS");
            rows = rows.Where(row => row.Record.Number == code || row.Record.Name.Contains(term) || row.OrderTitle.Contains(term));
        }
        var results = await PageAsync(rows.OrderByDescending(row => row.Record.Number), page, ct);
        return new(results.Rows.Select(View).ToArray(), results.More);
    }

    public async Task<SolarComparisonView> ReadComparisonAsync(Guid id, CancellationToken ct)
    {
        RequireComparisonModule();
        return View(await ComparisonRows().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord());
    }

    private static SolarComparisonInput ComparisonInputs(Guid? id, SolarComparisonInput input)
    {
        if (input.Years is < 1 or > 35) throw new InvalidData("Informe um horizonte de 1 a 35 anos.");
        if (input.Options is not { Length: >= 2 and <= MaxCompared } || input.Options.Any(row => row is null || row.Scenario == Guid.Empty)
            || input.Options.Select(row => row.Scenario).Distinct().Count() != input.Options.Length)
            throw new InvalidData("Escolha de dois a quatro cenários diferentes da operação.");
        return input with
        {
            Operation = Key(id ?? input.Operation),
            Name = CompanyService.Text(input.Name, "Nome do comparativo", 120),
            TariffOverride = input.TariffOverride.HasValue ? Measure(input.TariffOverride, 0.00001m, 100, 5, "a tarifa simulada") : null,
            TariffChange = Measure(input.TariffChange, -20, 30, 2, "a variação anual da tarifa"),
            Degradation = Measure(input.Degradation, 0, 10, 2, "a redução anual da geração"),
            Note = CompanyService.Text(input.Note, "Premissas adicionais", 800, false),
            Options = input.Options.Select(row => row with
            {
                Investment = Measure(row.Investment, .01m, 999_999_999m, 2, "o investimento de cada cenário"),
                AnnualCost = Measure(row.AnnualCost ?? 0, 0, 99_999_999m, 2, "o custo anual de cada cenário")
            }).ToArray()
        };
    }

    private async Task<SolarComparisonSnapshot> CalculateComparisonAsync(SolarComparisonInput input, CancellationToken ct)
    {
        if (!await VisibleOrders.AnyAsync(row => row.Id == input.Order && !row.Archived && row.Closed == null, ct)) throw new MissingRecord();
        var (intake, premise) = await SizingBasisAsync(input.Order, ct);
        var basis = new SolarComparisonAssumptions(intake.Code, premise.Code, premise.Version, premise.Values.MonthlyUsage * 12,
            input.Years, input.TariffOverride ?? premise.Values.Tariff, input.TariffOverride, input.TariffChange, input.Degradation, input.Note!);
        var ids = input.Options!.Select(row => row.Scenario).ToArray();
        var scenarios = await ComparableSizing.Where(row => row.OrderId == input.Order && ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (scenarios.Count != ids.Length) throw new InvalidData("Use apenas cenários ativos e conferidos da operação selecionada.");
        var alternatives = new List<SolarComparisonOption>(ids.Length);
        foreach (var option in input.Options!)
        {
            var row = scenarios[option.Scenario];
            var sizing = JsonSerializer.Deserialize<SolarSizingSnapshot>(row.Snapshot)!;
            if (sizing.Unit != intake.Unit || sizing.PremiseCode != premise.Code || sizing.PremiseRevision != premise.Version)
                throw new InvalidData("Compare cenários com a mesma revisão de consumo registrada na operação.");
            alternatives.Add(ProjectComparison(basis, row, sizing, option.Investment!.Value, option.AnnualCost!.Value));
        }
        return new(basis, alternatives);
    }

    private static SolarComparisonOption ProjectComparison(SolarComparisonAssumptions basis, SolarSizingScenario row,
        SolarSizingSnapshot sizing, decimal investment, decimal annualCost)
    {
        var generation = sizing.AnnualKwh;
        var tariff = basis.Tariff;
        var compensated = Math.Min(generation, basis.AnnualUsage);
        var firstYear = compensated * tariff;
        var balance = -investment;
        int? returnYear = null;
        for (var year = 1; year <= basis.Years; year++)
        {
            balance += Math.Min(generation, basis.AnnualUsage) * tariff - annualCost;
            if (!returnYear.HasValue && balance >= 0) returnYear = year;
            tariff *= 1 + basis.TariffChange / 100;
            generation *= 1 - basis.Degradation / 100;
        }
        return new(row.Id, RecordCode.Format(row.Number, "DM"), row.Version, row.Name, sizing.PowerKwp, sizing.AnnualKwh, compensated,
            investment, annualCost, decimal.Round(firstYear / 12, 2), decimal.Round(firstYear - annualCost, 2), decimal.Round(balance, 2), returnYear);
    }

    private static void CheckComparisonDraft(SolarComparisonView row, SolarComparisonInput input)
    {
        CheckVersion(row.Version, input.Version);
        if (!row.Active || row.Confirmed || row.Order != input.Order)
            throw new InvalidData("Edite um comparativo em revisão e preserve a operação de origem.");
    }

    public async Task<SolarComparisonSnapshot> PreviewComparisonAsync(Guid? id, SolarComparisonInput input, CancellationToken ct)
    {
        RequireComparisonModule();
        var clean = ComparisonInputs(id, input);
        if (id.HasValue) CheckComparisonDraft(await ReadComparisonAsync(id.Value, ct), clean);
        return await CalculateComparisonAsync(clean, ct);
    }

    public async Task<Guid> SaveComparisonAsync(Guid? id, SolarComparisonInput input, CancellationToken ct)
    {
        RequireComparisonModule();
        await LockAsync(ct);
        var clean = ComparisonInputs(id, input);
        if (!await VisibleOrders.AnyAsync(row => row.Id == clean.Order, ct)) throw new MissingRecord();
        var current = await ComparisonRows().SingleOrDefaultAsync(row => row.Record.Id == clean.Operation && row.Record.OrderId == clean.Order, ct);
        if (id.HasValue && current is null) throw new MissingRecord();
        var hash = Fingerprint(clean);
        if (current is not null && !id.HasValue) return Replay(clean.Operation, hash, current.Record.CreateHash);
        if (current is not null) CheckComparisonDraft(View(current), clean);
        var data = await CalculateComparisonAsync(clean, ct);
        var record = current is null ? new SolarComparison { Id = clean.Operation, CompanyId = Company, BranchId = Branch,
            OrderId = clean.Order, CreateHash = hash } : await Comparisons.SingleAsync(row => row.Id == clean.Operation, ct);
        if (current is null) db.SolarComparisons.Add(record);
        else record.Version++;
        record.Name = clean.Name!;
        record.Snapshot = JsonSerializer.Serialize(data);
        audit.Log(record.Id, id.HasValue ? "solar.comparativo_editar" : "solar.comparativo_cadastrar");
        await db.SaveChangesAsync(ct);
        return record.Id;
    }

    private async Task<WorkView?> ProposalBeforeRegistrationAsync(Guid order, CancellationToken ct)
    {
        var detail = await work.GetAsync(order, false, ct);
        return detail.Order.Archived || detail.Order.Closed.HasValue
            || detail.History.Any(entry => entry.Stage == "propostas" && !entry.Held)
            || detail.Approvals?.Any(item => item.Stage == "propostas" && item.Pending) == true ? null : detail;
    }

    public async Task<IReadOnlyList<Guid>> LinkableComparisonScenariosAsync(SolarComparisonView comparison, CancellationToken ct)
    {
        RequireComparisonModule();
        if (!comparison.Active || !comparison.Confirmed || comparison.Selected) return [];
        var view = await ProposalBeforeRegistrationAsync(comparison.Order, ct);
        if (view is null) return [];
        var ids = comparison.Snapshot.Options.Select(row => row.Id).ToArray();
        if (!await CanSelectSizingAsync(comparison.Order, ct))
        {
            if (view.SolarSource?.Sizing is not { } current) return [];
            ids = ids.Where(id => id == current.Id).ToArray();
        }
        return await ComparableSizing.Where(row => ids.Contains(row.Id) && row.OrderId == comparison.Order).Select(row => row.Id).ToArrayAsync(ct);
    }

    public async Task UpdateComparisonAsync(Guid id, int version, string action, Guid? scenario, CancellationToken ct)
    {
        RequireComparisonModule();
        await LockAsync(ct);
        var found = await ReadComparisonAsync(id, ct);
        CheckVersion(found.Version, version);
        var row = await Comparisons.SingleAsync(item => item.Id == id, ct);
        switch (action)
        {
            case "conferir" when row.Active && !row.Confirmed.HasValue:
                var snapshot = found.Snapshot;
                var basis = snapshot.Basis;
                var refreshed = await CalculateComparisonAsync(new(row.Id, row.OrderId, row.Name, basis.Years, basis.TariffOverride,
                    basis.TariffChange, basis.Degradation, basis.Note, snapshot.Options.Select(option =>
                        new SolarComparisonOptionInput(option.Id, option.Investment, option.AnnualCost)).ToArray(), row.Version), ct);
                if (refreshed.Basis != basis || !refreshed.Options.SequenceEqual(snapshot.Options))
                    throw new ConcurrentEdit("Os cenários ou as premissas mudaram. Edite e revise o comparativo.");
                row.Confirmed = DateTimeOffset.UtcNow;
                break;
            case "vincular" when row.Active && row.Confirmed.HasValue && !row.Selected:
                if (scenario is not Guid choice || !(await LinkableComparisonScenariosAsync(found, ct)).Contains(choice))
                    throw new InvalidData("Escolha um cenário disponível antes de registrar a proposta. Se já registrou o dimensionamento, use o cenário da operação.");
                var current = await ReadSizingAsync(choice, ct);
                if (!current.Selected) await UpdateSizingAsync(choice, current.Version, "selecionar", ct);
                await ClearComparisonSelectionAsync(row.OrderId, ct);
                row.ChosenSizingId = choice;
                row.Selected = true;
                break;
            case "arquivar" when row.Active && !row.Selected: row.Active = false; break;
            case "restaurar" when !row.Active: row.Active = true; break;
            default: throw new InvalidData("A ação não está disponível neste comparativo.");
        }
        row.Version++;
        audit.Log(id, "solar.comparativo_" + action);
        await db.SaveChangesAsync(ct);
    }

    private async Task ClearComparisonSelectionAsync(Guid order, CancellationToken ct)
    {
        var selected = await Comparisons.SingleOrDefaultAsync(row => row.OrderId == order && row.Selected, ct);
        if (selected is null) return;
        selected.Selected = false;
        selected.Version++;
        audit.Log(selected.Id, "solar.comparativo_desvincular");
        await db.SaveChangesAsync(ct);
    }

    public async Task<SolarFile> ComparisonPdfAsync(Guid id, CancellationToken ct)
    {
        var row = await ReadComparisonAsync(id, ct);
        var basis = row.Snapshot.Basis;
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        string Money(decimal number) => number.ToString("C", culture);
        var lines = new List<string>
        {
            $"{row.Code} · revisão {row.Version} · {row.Name}",
            $"{access.Unit.Company} · {access.Unit.Branch} · {row.OrderCode} · {row.OrderTitle}",
            $"Unidade {basis.Unit} · premissas {basis.Premise}, revisão {basis.PremiseRevision}",
            $"Horizonte: {basis.Years} anos · tarifa inicial: {basis.Tariff.ToString("0.#####", culture)} R$/kWh",
            $"Variação anual da tarifa: {basis.TariffChange.ToString(culture)}% · redução anual da geração: {basis.Degradation.ToString(culture)}%",
            "Projeção nominal. A economia considera a energia compensada até o consumo anual."
        };
        if (basis.Note.Length > 0) lines.Add(basis.Note);
        foreach (var option in row.Snapshot.Options)
        {
            lines.Add("");
            lines.Add($"{option.Code} · revisão {option.Revision} · {option.Name}" + (row.Selected && row.Chosen == option.Id ? " · Cenário vinculado" : ""));
            lines.Add($"{option.Power.ToString(culture)} kWp · {option.AnnualGeneration.ToString("0.##", culture)} kWh/ano");
            lines.Add($"Média mensal bruta no primeiro ano: {Money(option.MonthlyEconomy)} · Investimento: {Money(option.Investment)}");
            lines.Add($"Economia líquida no primeiro ano: {Money(option.NetFirstYear)} · Saldo no horizonte: {Money(option.TotalBalance)}");
            lines.Add(option.ReturnYear is int year ? $"Retorno estimado no ano {year}" : "Investimento sem retorno no horizonte");
        }
        audit.Log(id, "solar.comparativo_exportar");
        await db.SaveChangesAsync(ct);
        return new($"{row.Code}-rev{row.Version}.pdf", "application/pdf", PdfReport.Create("Comparação de cenários fotovoltaicos", lines));
    }
}
