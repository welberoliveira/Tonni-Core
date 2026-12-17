using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopQueryInput(string? Question, DateOnly? From = null, DateOnly? To = null, string? Search = null, int Page = 1);
public sealed record WorkshopQueryRow(string Code, string Description, string Client, DateOnly? Date, string Status, decimal? Amount,
    decimal? Balance, string? Path);
public sealed record WorkshopQuerySection(string Title, string ItemLabel, string DateLabel, DateOnly? From, DateOnly? To, int Count,
    IReadOnlyList<WorkshopQueryRow> Rows, string SourcePath, Dictionary<string, string?> SourceFilters, decimal? Total = null, decimal? Balance = null);
public sealed record WorkshopQueryResult(string Branch, int Page, bool More, IReadOnlyList<WorkshopQuerySection> Sections);

public sealed partial class WorkshopQueries(Product product, Access access, ExtinguisherValidity validity, WorkshopReceivables charges, WorkService work)
{
    private static readonly string[] Months = ["janeiro", "fevereiro", "marco", "abril", "maio", "junho", "julho", "agosto", "setembro",
        "outubro", "novembro", "dezembro"];
    private const int PageSize = 12;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static bool CanUse(AllowedUnit unit) => CanReview(unit) || CanReadCharges(unit);
    public static bool CanReview(AllowedUnit unit) => unit.Can(Permission.Reports);
    public static bool CanReadCharges(AllowedUnit unit) => unit.Can(Permission.Finance);
    public static bool CanReadQuotes(AllowedUnit unit) => unit.Can(Permission.Finance) && unit.Can(Permission.Operations);

    public void Require()
    {
        if (product.Slug != "extintores") throw new MissingRecord();
        if (!CanUse(access.Unit)) throw new AccessDenied();
    }

    public async Task<WorkshopQueryResult> RunAsync(WorkshopQueryInput input, CancellationToken ct)
    {
        Require();
        var question = CompanyService.Text(input.Question, "Pergunta", 300);
        var search = CompanyService.Text(input.Search, "Cliente, série ou código", 150, false);
        var normalized = Normalize(question);
        var requests = QuestionParts().Split(normalized).Select(ParsePart).ToArray();
        if (requests.Select(row => row.Topic).Distinct().Count() != requests.Length)
            throw new InvalidData("Combine assuntos diferentes em uma pergunta ou consulte cada situação separadamente.");
        if (requests.Any(row => row.Topic == Topic.Reviews && !CanReview(access.Unit)
            || row.Topic == Topic.Charges && !CanReadCharges(access.Unit)
            || row.Topic == Topic.Quotes && !CanReadQuotes(access.Unit))) throw new AccessDenied();
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var (from, to) = ReadPeriod(normalized, input.From, input.To, today);
        var page = Math.Clamp(input.Page, 1, 10000);
        var sections = new List<WorkshopQuerySection>(requests.Length);
        foreach (var request in requests)
        {
            sections.Add(request.Topic switch
            {
                Topic.Reviews => await ReviewsAsync(request, search, from, to, today, page, ct),
                Topic.Charges => await ChargesAsync(request, search, from, to, page, ct),
                Topic.Quotes => await work.ExtinguisherQuotesAsync(search, from, to, request.PendingQuotes, page, PageSize, ct),
                _ => throw new InvalidData("Selecione um assunto para consultar.")
            });
        }
        return new(access.Unit.Branch, page, sections.Any(row => row.Count > page * PageSize), sections);
    }

    private async Task<WorkshopQuerySection> ReviewsAsync(Query request, string search, DateOnly? from, DateOnly? to, DateOnly today, int page, CancellationToken ct)
    {
        if (request.Status == "sem-prazo" && (from.HasValue || to.HasValue))
            throw new InvalidData("Extintores sem prazo de revisão ficam fora de consultas por data. Limpe o período para consultar.");
        if (request.Upcoming && !from.HasValue && !to.HasValue)
        {
            from = today;
            to = today.AddDays(30);
        }
        var status = request.Status ?? "todos";
        var report = await validity.ReadAsync(new(access.BranchId, search, today, 30, status, From: from, To: to), page, PageSize, false, ct);
        var canOpen = access.Unit.Can(Permission.Operations);
        var rows = report.Rows.Select(row => new WorkshopQueryRow(row.Serial, row.Equipment, row.Client, row.NextReview,
            row.PendingRecharge ? "Recarga indicada" : row.StateOn(today), null, null,
            !canOpen ? null : row.OrderId is Guid order ? $"/operacao/{(row.PendingRecharge ? "recargas" : "inspecoes")}/{order:D}"
                : $"/cadastros?id={row.AssetId:D}")).ToArray();
        return new("Validades e revisões", "extintores", "Próxima revisão", from, to, report.Total, rows, "/validade",
            new() { ["q"] = search, ["data"] = Iso(today), ["dias"] = "30", ["situacao"] = status, ["inicio"] = Iso(from), ["fim"] = Iso(to) });
    }

    private async Task<WorkshopQuerySection> ChargesAsync(Query request, string search, DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        var filter = new WorkshopChargeFilter(request.Origin, request.ByIssueDate);
        var totals = await charges.WorkshopTotalsAsync(search, request.Status, from, to, filter, ct);
        var list = await charges.ListAsync(search, request.Status, from, to, page, PageSize, false, ct, byPart: true, workshop: filter);
        var rows = list.Select(row => new WorkshopQueryRow($"{row.Number} · {row.PartNumber}/{row.PartCount}", row.Description, row.Client,
            filter.ByIssueDate ? row.IssuedOn : row.DueOn, row.Status, row.Amount, row.Balance, $"/contas-a-receber/{row.Id:D}")).ToArray();
        var title = request.Origin switch
        {
            WorkshopReceivables.WorkshopOrder => "Cobranças de ordens da oficina",
            WorkshopReceivables.ManualCharge => "Cobranças avulsas",
            _ => "Cobranças"
        };
        if (request.Status is { } status) title += " · " + status;
        return new(title, "parcelas", filter.ByIssueDate ? "Emissão da cobrança" : "Vencimento da parcela", from, to,
            totals.Count, rows, "/contas-a-receber", new()
            {
                ["q"] = search, ["situacao"] = request.Status, ["inicio"] = Iso(from), ["fim"] = Iso(to), ["origem"] = request.Origin,
                ["emissao"] = filter.ByIssueDate ? "true" : null
            }, totals.Amount, totals.Balance);
    }

    private enum Topic { Reviews, Charges, Quotes }
    private sealed record Query(Topic Topic, string? Status = null, string? Origin = null, bool Upcoming = false,
        bool ByIssueDate = false, bool PendingQuotes = false);

    private static Query ParsePart(string text)
    {
        var words = Words().Matches(text).Select(match => match.Value).ToArray();
        bool Has(params string[] roots) => words.Any(word => roots.Any(root => word.StartsWith(root, StringComparison.Ordinal)));
        var reviews = Has("extintor", "validade", "revis", "recarga", "inspec");
        var charge = Has("cobranc", "recebive", "parcel", "receber");
        var quote = Has("orcamento");
        if ((reviews ? 1 : 0) + (charge ? 1 : 0) + (quote ? 1 : 0) != 1)
            throw new InvalidData("Pergunte sobre validades, cobranças ou orçamentos. Para combinar assuntos, escreva uma pergunta sobre cada um.");
        if (words.Any(word => word is "cancelar" or "cancele" or "alterar" or "altere" or "apagar" or "apague" or "excluir" or "exclua"
            or "emitir" or "emita" or "enviar" or "envie" or "registrar" or "registre"))
            throw new InvalidData("Use a consulta para localizar registros e abra a tela de origem para executar ações.");
        var late = Has("vencid", "atras");
        var pending = Has("abert", "pendent", "aguard");
        if (reviews)
        {
            var noDeadline = text.Contains("sem prazo", StringComparison.Ordinal) || text.Contains("sem data", StringComparison.Ordinal);
            var recharge = Has("recarga");
            var status = noDeadline ? "sem-prazo" : recharge ? "recargas" : late ? "vencidos" : Has("inspec") ? "inspecionados" : null;
            if ((noDeadline ? 1 : 0) + (recharge ? 1 : 0) + (late ? 1 : 0) > 1)
                throw new InvalidData("Consulte separadamente os extintores vencidos, os sem prazo e as indicações de recarga.");
            return new(Topic.Reviews, status, Upcoming: status is null && Has("vence", "vencim", "vencera", "proxim"));
        }
        if (charge)
        {
            var settled = Has("quitad", "recebid", "liquidad") || words.Contains("paga") || words.Contains("pagas");
            var cancelled = Has("cancelad");
            var partial = Has("parcia");
            if ((settled ? 1 : 0) + (cancelled ? 1 : 0) + (partial ? 1 : 0) + (late ? 1 : 0) > 1 || pending && (settled || cancelled))
                throw new InvalidData("Escolha uma situação de cobrança por pergunta.");
            var origin = Has("avuls") ? WorkshopReceivables.ManualCharge : Has("oficina", "ordem", "ordens") ? WorkshopReceivables.WorkshopOrder : null;
            if (Has("avuls") && Has("oficina", "ordem", "ordens"))
                throw new InvalidData("Escolha cobranças da oficina ou cobranças avulsas.");
            return new(Topic.Charges, late ? WorkshopPayables.Overdue : settled ? WorkshopPayables.Settled : cancelled ? WorkshopPayables.Cancelled
                : partial ? WorkshopPayables.Partial : pending ? WorkshopReceivables.WithBalance : null,
                origin, ByIssueDate: Has("emitid", "emissao", "gerad", "criadas", "criados"));
        }
        if (Has("rejeitad", "recusad", "cancelad"))
            throw new InvalidData("Consulte orçamentos registrados ou ordens que ainda estão na etapa de orçamento.");
        return new(Topic.Quotes, PendingQuotes: pending);
    }

    private static (DateOnly? From, DateOnly? To) ReadPeriod(string text, DateOnly? from, DateOnly? to, DateOnly today)
    {
        if (from.HasValue || to.HasValue) return CheckPeriod(from, to);
        var dates = WrittenDates().Matches(text);
        if (dates.Count > 0)
        {
            if (dates.Count > 2) throw new InvalidData("Informe um único período para a consulta.");
            DateOnly Parse(Match match) => DateOnly.TryParseExact(match.Value, ["d/M/yyyy", "yyyy-MM-dd"], Invariant, DateTimeStyles.None, out var day)
                ? day : throw new InvalidData("Confira as datas da pergunta.");
            var day = Parse(dates[0]);
            if (dates.Count == 2) return CheckPeriod(day, Parse(dates[1]));
            var prefix = text[..dates[0].Index].TrimEnd();
            if (prefix.EndsWith("ate", StringComparison.Ordinal)) return CheckPeriod(null, day);
            if (prefix.EndsWith("desde", StringComparison.Ordinal) || prefix.EndsWith("a partir de", StringComparison.Ordinal))
                return CheckPeriod(day, null);
            return CheckPeriod(day, day);
        }
        var monthNames = CalendarMonth().Matches(text);
        if (monthNames.Count > 1) throw new InvalidData("Use as datas inicial e final para consultar mais de um mês.");
        if (monthNames.Count == 1)
        {
            var month = Array.IndexOf(Months, monthNames[0].Groups["month"].Value) + 1;
            var year = monthNames[0].Groups["year"].Success ? int.Parse(monthNames[0].Groups["year"].Value, Invariant) : today.Year;
            return Month(year, month);
        }
        var yearMatch = CalendarYear().Match(text);
        if (yearMatch.Success)
        {
            var year = int.Parse(yearMatch.Groups[1].Value, Invariant);
            if (year < 1000) throw new InvalidData("Informe um ano válido.");
            return (new(year, 1, 1), new(year, 12, 31));
        }
        var relative = RollingDays().Match(text);
        if (relative.Success)
        {
            if (!int.TryParse(relative.Groups[2].Value, out var days) || days is < 1 or > 3660)
                throw new InvalidData("Informe de 1 a 3.660 dias para o período relativo.");
            return relative.Groups[1].Value == "proximos" ? (today, today.AddDays(days)) : (today.AddDays(-days), today);
        }
        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        if (text.Contains("mes passado", StringComparison.Ordinal)) return Month(currentMonth.AddMonths(-1));
        if (text.Contains("proximo mes", StringComparison.Ordinal)) return Month(currentMonth.AddMonths(1));
        if (text.Contains("este mes", StringComparison.Ordinal) || text.Contains("neste mes", StringComparison.Ordinal)) return Month(currentMonth);
        var week = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        if (text.Contains("semana passada", StringComparison.Ordinal)) return (week.AddDays(-7), week.AddDays(-1));
        if (text.Contains("proxima semana", StringComparison.Ordinal)) return (week.AddDays(7), week.AddDays(13));
        if (text.Contains("esta semana", StringComparison.Ordinal)) return (week, week.AddDays(6));
        if (text.Contains("este ano", StringComparison.Ordinal) || text.Contains("neste ano", StringComparison.Ordinal))
            return (new(today.Year, 1, 1), new(today.Year, 12, 31));
        if (TodayWords().Match(text) is { Success: true } shortDate)
        {
            var day = shortDate.Value == "ontem" ? today.AddDays(-1) : shortDate.Value == "amanha" ? today.AddDays(1) : today;
            return (day, day);
        }
        if (UnsupportedPeriod().IsMatch(text)) throw new InvalidData("Informe as datas inicial e final para esse período.");
        return (null, null);
    }

    private static (DateOnly? From, DateOnly? To) CheckPeriod(DateOnly? from, DateOnly? to)
    {
        if (from is { Year: < 1000 } || to is { Year: < 1000 } || from > to)
            throw new InvalidData("Confira a data inicial e a data final da consulta.");
        return (from, to);
    }

    private static (DateOnly From, DateOnly To) Month(int year, int month) => year < 1000
        ? throw new InvalidData("Informe um ano válido.") : Month(new DateOnly(year, month, 1));
    private static (DateOnly From, DateOnly To) Month(DateOnly day) =>
        (day, new(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month)));
    private static string Normalize(string value) => new string(value.ToLowerInvariant().Normalize(NormalizationForm.FormD)
        .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark).ToArray());
    private static string? Iso(DateOnly? value) => value?.ToString("yyyy-MM-dd", Invariant);

    [GeneratedRegex(@"\s+(?:e|tambem)\s+(?=(?:(?:quais|quantos|quantas|os|as|o|a|quanto)\s+)*(?:extintor|validade|revis|recarga|cobranc|recebive|parcela|orcamento))")]
    private static partial Regex QuestionParts();
    [GeneratedRegex(@"[a-z]+")]
    private static partial Regex Words();
    [GeneratedRegex(@"\b(?:\d{1,2}/\d{1,2}/\d{4}|\d{4}-\d{2}-\d{2})\b")]
    private static partial Regex WrittenDates();
    [GeneratedRegex(@"\b(?<month>janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)\b(?:\s+(?:de\s+)?(?<year>\d{4}))?")]
    private static partial Regex CalendarMonth();
    [GeneratedRegex(@"\b(?:em|no ano de)\s+(\d{4})\b")]
    private static partial Regex CalendarYear();
    [GeneratedRegex(@"\b(ultimos|proximos)\s+(\d+)\s+dias?\b")]
    private static partial Regex RollingDays();
    [GeneratedRegex(@"\b(ontem|hoje|amanha)\b")]
    private static partial Regex TodayWords();
    [GeneratedRegex(@"\b(?:bimestre|trimestre|semestre|dias|semanas|meses|anos)\b")]
    private static partial Regex UnsupportedPeriod();
}
