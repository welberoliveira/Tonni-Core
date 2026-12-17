using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCashAccountDirectoryModel(ClimateCashAccounts accounts) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    private ClimateCashAccountFilter Filter => new(From, To, PageNumber ?? 1);
    public ClimateCashAccountStatement? Statement { get; private set; }
    public IReadOnlyList<ClimateCashAccountRow> Rows { get; private set; } = [];
    public bool MayManage => accounts.MayManage;
    public string DirectoryPath => Request.PathBase + ClimateCashAccounts.Path;

    public string Link(Guid id, int? page = null, bool csv = false) =>
        QueryHelpers.AddQueryString($"{DirectoryPath}/{id:D}", new Dictionary<string, string?>
        {
            ["inicio"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["p"] = page is > 1 and int index ? index.ToString(CultureInfo.InvariantCulture) : null,
            ["formato"] = csv ? "csv" : null
        });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        accounts.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do extrato.");
        if (id is Guid key)
        {
            if (formato is not null and not "csv") return BadRequest();
            Statement = await accounts.StatementAsync(key, Filter, formato == "csv", ct);
            if (formato == "csv") return Csv(Statement);
        }
        else
        {
            if (formato is not null) return BadRequest();
            Rows = (await accounts.ListAsync(ct)).Rows;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da conta.");
            await accounts.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Conta restaurada." : "Conta arquivada.";
            return LocalRedirect(Link(id));
        }
        catch (ConcurrentEdit error)
        {
            Statement = await accounts.StatementAsync(id, Filter, false, ct);
            return FormError(error.Message, 409);
        }
    }

    private FileContentResult Csv(ClimateCashAccountStatement data)
    {
        var csv = new StringBuilder("\uFEFFRegistro;Conta;Data;Código;Lançamento;Descrição;Forma;Responsável;Valor\r\n");
        void Row(string kind, DateOnly? day, string code, string bill, string description, string method, string actor, decimal amount)
        {
            csv.AppendJoin(';', new[] { kind, data.Account.Name, day?.ToString("dd/MM/yyyy") ?? "", code, bill, description, method, actor }
                .Select(Ui.CsvCell)).Append(';').AppendLine(amount.ToString("0.00", ClimateBillPage.Pt));
        }

        Row("Saldo anterior", data.Filter.From, "", "", "", "", "", data.Previous);
        if (data.Account.OpeningOn is DateOnly opening && data.OpeningInPeriod != 0)
            Row("Saldo inicial no período", opening, "", "", "", "", "", data.OpeningInPeriod);
        foreach (var entry in data.Rows)
            Row(entry.ReversesId.HasValue ? "Estorno" : "Baixa", entry.Date, entry.Number, entry.BillNumber, entry.Description,
                entry.Method, entry.Actor, entry.Amount);
        Row("Saldo no fim do período", data.Filter.To ?? ClimateAgenda.LocalDay(DateTimeOffset.UtcNow), "", "", "", "", "", data.Closing);
        return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv; charset=utf-8", "extrato-climatizacao.csv");
    }
}
