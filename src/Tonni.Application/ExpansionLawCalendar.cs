using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record LawCalendarFilter(string? Category = null, string? Owner = null, string? Process = null,
    string? Type = null, string? Client = null, string? Search = null, string? Period = null, string? Month = null, string? Day = null);
public sealed record LawCalendarEntry(Guid Id, string Resource, string Name, string Type, string Owner,
    string Process, string Client, DateOnly Due, string Time, string Place, string State, decimal? OpenAmount, string Period);
public sealed record LawPeriod(string Key, string Title, int Count, decimal Total);
public sealed record LawCalendarView(LawCalendarFilter Filter, DateOnly Today, DateOnly Month, DateOnly? Day,
    Dictionary<string,string> Categories, Dictionary<string,string> Processes, Dictionary<string,string> Clients,
    string[] Owners, string[] Types, LawPeriod[] Periods, LawCalendarEntry[] Schedule, LawCalendarEntry[] Results);
public sealed record LawRecordLink(string Resource, Guid Id, string Name, string State, string Date, decimal? Amount);
public sealed record LawCashLine(Guid Id, string Name, string Date, string Type, string State, decimal Amount, decimal Balance,
    string Source, string Owner, bool Contract);
public sealed record LawFinancialSummary(string Label, decimal Receipts, decimal Payouts);
public sealed record LawOutstanding(string Client, int Count, decimal Due, decimal Late);
public sealed record LawFinanceReport(DateOnly Month, LawFinancialSummary[] History, LawFinancialSummary[] Owners, LawOutstanding[] Pending);

public static class ExpansionLawCalendar
{
    private static readonly Dictionary<string,string> Periods = new()
    {
        ["atrasados"] = "Em atraso", ["hoje"] = "Hoje", ["semana"] = "Em 1 a 7 dias",
        ["proximos"] = "Em 8 a 30 dias", ["futuros"] = "Após 30 dias", ["todos"] = "Todos em aberto"
    };
    private static string Period(int days) => days switch
    {
        < 0 => "atrasados", 0 => "hoje", <= 7 => "semana", <= 30 => "proximos", _ => "futuros"
    };

    public static async Task<LawCalendarView> ReadAsync(ExpansionDirectory directory, LawCalendarFilter filter, CancellationToken ct)
    {
        if (directory.Slug != "advocacia") throw new MissingRecord();
        directory.Resolve("painel-prazos");
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var month = new DateOnly(today.Year, today.Month, 1);
        if (!string.IsNullOrWhiteSpace(filter.Month) &&
            (!DateOnly.TryParseExact(filter.Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month)
            || month.Year is < 2 or > 9998)) throw new InvalidData("Escolha um mês válido.");
        DateOnly? day = null;
        if (!string.IsNullOrWhiteSpace(filter.Day))
        {
            if (!DateOnly.TryParseExact(filter.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var chosen)
                || chosen.Year != month.Year || chosen.Month != month.Month) throw new InvalidData("Escolha um dia do mês em exibição.");
            day = chosen;
        }
        if (filter.Search?.Length > 120) throw new InvalidData("A pesquisa aceita até 120 caracteres.");
        var categories = new Dictionary<string,string> { ["agenda"] = "Prazos e audiências", ["ordens-atendimento"] = "Atendimentos" };
        var finance = directory.Access.Unit.Can(Permission.Finance);
        if (finance)
        {
            categories["honorarios"] = "Honorários";
            categories["receber"] = "Outras contas a receber";
            categories["cobrancas"] = "Cobranças";
        }
        var canReadClient = directory.Access.Unit.Can(Permission.Clients);
        if (!string.IsNullOrEmpty(filter.Category) && !categories.ContainsKey(filter.Category) ||
            !canReadClient && !string.IsNullOrEmpty(filter.Client)) throw new AccessDenied();
        var processes = await directory.Scope("processos").AsNoTracking().Where(x => !x.Archived)
            .OrderBy(x => x.Name).ToDictionaryAsync(x => x.Id.ToString(), ct);
        var names = processes.ToDictionary(x => x.Key, x => x.Value.Name);
        var details = processes.ToDictionary(x => x.Key, x => ExpansionDirectory.Read(x.Value));
        var clients = canReadClient ? await directory.Scope("clientes").AsNoTracking().Where(x => !x.Archived)
            .OrderBy(x => x.Name).ToDictionaryAsync(x => x.Id.ToString(), x => x.Name, ct) : new Dictionary<string,string>();
        var rows = new List<LawCalendarEntry>();
        foreach (var kind in categories.Keys)
        {
            directory.Resolve(kind);
            var source = await directory.Scope(kind).AsNoTracking().Where(x => !x.Archived &&
                (x.State == "Pendente" || x.State == "Ativo" || x.State == "Agendada" || x.State == "Em execução"
                || x.State == "Aberto" || x.State == "Parcial")).ToListAsync(ct);
            foreach (var row in source)
            {
                var data = ExpansionDirectory.Read(row);
                // Após o parcelamento, os vencimentos vêm dos títulos em aberto, sem somar o contrato novamente.
                if (kind == "honorarios" && row.State == "Parcial") continue;
                if (!DateOnly.TryParseExact(data.GetValueOrDefault("data"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var due)) continue;
                var parent = data.GetValueOrDefault("processo", "");
                var sourceCase = details.GetValueOrDefault(parent);
                var owner = data.GetValueOrDefault("responsavel") ?? sourceCase?.GetValueOrDefault("responsavel") ?? "";
                var client = canReadClient ? data.GetValueOrDefault("cliente") ?? sourceCase?.GetValueOrDefault("cliente") ?? "" : "";
                var category = kind == "receber" && data.ContainsKey("honorario") ? "honorarios" : kind;
                var type = data.GetValueOrDefault("tipo") ?? (kind == "agenda" ? "Prazo processual" : categories[category]);
                var amount = kind is "honorarios" or "receber" or "cobrancas" ? Amount(data, data.ContainsKey("saldo") ? "saldo" : "valor") : (decimal?)null;
                if (!string.IsNullOrEmpty(filter.Category) && filter.Category != category) continue;
                rows.Add(new(row.Id, kind, row.Name, type, owner, parent, client, due, data.GetValueOrDefault("hora",""),
                    data.GetValueOrDefault("local",""), row.State, amount, Period(due.DayNumber - today.DayNumber)));
            }
        }
        var matched = rows.Where(item =>
            (string.IsNullOrEmpty(filter.Owner) || item.Owner == filter.Owner) &&
            (string.IsNullOrEmpty(filter.Process) || item.Process == filter.Process) &&
            (string.IsNullOrEmpty(filter.Type) || item.Type == filter.Type) &&
            (string.IsNullOrEmpty(filter.Client) || item.Client == filter.Client) &&
            (string.IsNullOrWhiteSpace(filter.Search) || string.Join(" ", item.Name, item.Owner, item.Type, item.Place,
                names.GetValueOrDefault(item.Process), clients.GetValueOrDefault(item.Client))
                .Contains(filter.Search.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.Due).ThenBy(item => item.Time).ThenBy(item => item.Name).ToArray();
        var totals = Periods.Select(period =>
        {
            var entries = matched.Where(x => period.Key == "todos" || x.Period == period.Key).ToList();
            return new LawPeriod(period.Key, period.Value, entries.Count, entries.Sum(x => x.OpenAmount ?? 0));
        }).ToArray();
        var period = string.IsNullOrEmpty(filter.Period) ? "todos" : filter.Period;
        if (!Periods.ContainsKey(period)) throw new InvalidData("Selecione uma faixa válida de vencimento.");
        var schedule = matched.Where(x => x.Due.Year == month.Year && x.Due.Month == month.Month).ToArray();
        var results = matched.Where(x => day.HasValue ? x.Due == day : period == "todos" || x.Period == period).ToArray();
        return new(filter with { Period = period }, today, month, day, categories, names, clients,
            rows.Select(x => x.Owner).Where(x => x.Length > 0).Distinct().Order().ToArray(),
            rows.Select(x => x.Type).Distinct().Order().ToArray(), totals, schedule, results);
    }

    private static decimal Amount(Dictionary<string,string> data, string key) =>
        decimal.TryParse(data.GetValueOrDefault(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0;

    public static async Task<IReadOnlyList<LawCashLine>> CashAsync(ExpansionDirectory directory, CancellationToken ct)
    {
        if (directory.Slug != "advocacia") throw new MissingRecord();
        directory.Resolve("extrato-financeiro");
        var source = await directory.Scope("caixa").AsNoTracking().Where(x => !x.Archived &&
            (x.State == "Confirmado" || x.State == "Estornado" || x.State == "Contrapartida")).ToListAsync(ct);
        var lines = new List<LawCashLine>();
        decimal balance = 0;
        foreach (var (row, values) in source.Select(x => (Row: x, Data: ExpansionDirectory.Read(x)))
            .OrderBy(x => x.Data["data"]).ThenBy(x => x.Data.GetValueOrDefault("lancadoEm")).ThenBy(x => x.Row.Id))
        {
            var change = Amount(values,"valor") * (values["tipo"] == "Entrada" ? 1 : -1);
            balance += change;
            lines.Add(new(row.Id, row.Name, values["data"], values["tipo"], row.State, change, balance,
                values.GetValueOrDefault("origemTipo",""),values.GetValueOrDefault("responsavel","Sem responsável"),values.ContainsKey("honorario")));
        }
        return lines;
    }

    public static async Task<LawFinanceReport> FinanceAsync(ExpansionDirectory directory, string? period, CancellationToken ct)
    {
        if (directory.Slug != "advocacia") throw new MissingRecord();
        directory.Resolve("financeiro");
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var month = new DateOnly(today.Year, today.Month, 1);
        if (!string.IsNullOrEmpty(period) && (!DateOnly.TryParseExact(period + "-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
            DateTimeStyles.None,out month) || month.Year < 2)) throw new InvalidData("Informe um mês válido.");
        var cash = (await CashAsync(directory, ct)).Where(x => x.Contract).ToArray();
        static LawFinancialSummary Totals(string label, IEnumerable<LawCashLine> entries) => new(label,
            entries.Where(x => x.Source == "receber").Sum(x => x.Amount),
            -entries.Where(x => x.Source == "pagar").Sum(x => x.Amount));
        var monthly = cash.ToLookup(x => x.Date[..7]);
        var series = Enumerable.Range(0,12).Select(i => month.AddMonths(-i).ToString("yyyy-MM", CultureInfo.InvariantCulture))
            .Select(key => Totals(key, monthly[key])).ToArray();
        var owners = monthly[series[0].Label].GroupBy(x => x.Owner, StringComparer.OrdinalIgnoreCase)
            .Select(g => Totals(g.Key, g)).OrderBy(x => x.Label).ToArray();
        var showClients = directory.Access.Unit.Can(Permission.Clients);
        var clients = showClients ? await directory.Scope("clientes").Where(x => !x.Archived).AsNoTracking()
            .ToDictionaryAsync(x => x.Id.ToString(), x => x.Name, ct) : new Dictionary<string,string>();
        var pending = new List<(string Client, decimal Amount, bool Late)>();
        foreach (var kind in new[]{"receber","cobrancas"})
        {
            var titles = await directory.Scope(kind).AsNoTracking().Where(x => !x.Archived &&
                (x.State == "Aberto" || x.State == "Parcial")).ToListAsync(ct);
            foreach (var title in titles)
            {
                var data = ExpansionDirectory.Read(title);
                pending.Add((showClients ? data.GetValueOrDefault("cliente","") : "", Amount(data,"saldo"),
                    string.CompareOrdinal(data["data"],today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)) < 0));
            }
        }
        var groups = pending.GroupBy(x => x.Client).Select(g => new LawOutstanding(showClients
            ? clients.GetValueOrDefault(g.Key,"Sem cliente") : "Clientes da filial", g.Count(), g.Sum(x => x.Amount),
            g.Where(x => x.Late).Sum(x => x.Amount))).OrderByDescending(x => x.Due).ToArray();
        return new(month, series, owners, groups);
    }

    public static async Task<List<LawRecordLink>> LinksAsync(ExpansionDirectory directory, string resource, ExpansionDetail detail, CancellationToken ct)
    {
        if (directory.Slug != "advocacia") throw new MissingRecord();
        directory.Resolve(resource);
        var links = new List<LawRecordLink>();
        var fields = detail.Fields;
        var id = detail.Record.Id.ToString();
        async Task Include(string kind, string field, bool reverse = false)
        {
            if (directory.Module.Resource(kind) is not { } target || !ExpansionDirectory.MayRead(target, directory.Slug, directory.Access.Unit)) return;
            var query = directory.Scope(kind).AsNoTracking().Where(x => !x.Archived);
            if (reverse) query = query.Where(x => x.Data.Contains(id));
            else if (Guid.TryParse(fields.GetValueOrDefault(field), out var value)) query = query.Where(x => x.Id == value);
            else return;
            foreach (var row in await query.ToListAsync(ct))
            {
                var data = ExpansionDirectory.Read(row);
                if (reverse && data.GetValueOrDefault(field) != id) continue;
                links.Add(new(kind, row.Id, row.Name, row.State, data.GetValueOrDefault("data",""),
                    kind is "receber" or "pagar" or "caixa" or "honorarios" ? Amount(data,"valor") : null));
            }
        }
        switch (resource)
        {
            case "clientes":
                await Include("projetos","cliente",true);
                await Include("processos","cliente",true);
                await Include("monitoramentos","cliente",true);
                break;
            case "advogados": await Include("monitoramentos","advogado",true); break;
            case "monitoramentos":
                await Include("processos","processo");
                await Include("advogados","advogado");
                await Include("clientes","cliente");
                break;
            case "projetos":
                await Include("processos","processo");
                await Include("clientes","cliente");
                await Include("tarefas","projeto",true);
                await Include("conversas","projeto",true);
                break;
            case "conversas":
                await Include("projetos","projeto");
                await Include("conversas","origem");
                await Include("conversas","origem",true);
                break;
            case "processos":
                await Include("monitoramentos","processo",true);
                await Include("projetos","processo",true);
                await Include("agenda","processo",true);
                await Include("publicacoes","processo",true);
                await Include("honorarios","processo",true);
                break;
            case "publicacoes": await Include("agenda", "prazoVinculado"); break;
            case "agenda": await Include("publicacoes", "publicacao"); break;
            case "honorarios":
                await Include("receber", "honorario", true);
                await Include("pagar", "honorario", true);
                break;
            case "pagar" or "receber" or "cobrancas":
                await Include("honorarios", "honorario");
                await Include("caixa", "origem", true);
                break;
            case "caixa":
                if (fields.GetValueOrDefault("origemTipo") is "receber" or "pagar" or "cobrancas")
                    await Include(fields["origemTipo"], "origem");
                await Include("caixa","estorno");
                await Include("caixa","estornoDe");
                break;
        }
        return links.OrderBy(x => x.Date).ThenBy(x => x.Name).ToList();
    }
}
