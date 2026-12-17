using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateCostCenterPage : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "centro")] public Guid? Center { get; set; }
    public string Root => Request.PathBase + ClimateCostCenters.Path;

    public string Link(string suffix = "", Guid? center = null, int page = 1, bool csv = false) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["inicio"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["fim"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["centro"] = (center ?? Center)?.ToString("D"),
            ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null,
            ["formato"] = csv ? "csv" : null
        });
}

public sealed class ClimateCostCenterDirectoryModel(ClimateCostCenters centers) : ClimateCostCenterPage
{
    public Guid? Id { get; private set; }
    public ClimateCostCenterRow? Detail { get; private set; }
    public ClimateCostCenterReport Report { get; private set; } = null!;
    public bool MayManage => centers.MayManage;
    public string CurrentPath => Id is Guid id ? $"{Root}/{id:D}" : Root;
    public string Suffix => Id is Guid id ? $"/{id:D}" : "";

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? formato, CancellationToken ct)
    {
        centers.Require();
        if (!ModelState.IsValid) throw new InvalidData("Confira as datas e o centro de custo.");
        if (formato is not null and not "csv") return BadRequest();
        await LoadAsync(id, formato == "csv", ct);
        return formato == "csv" ? Csv(Report) : Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão do centro de custo.");
            await centers.SetActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Centro de custo restaurado." : "Centro de custo arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, false, ct);
            return FormError(error.Message, 409);
        }
    }

    private async Task LoadAsync(Guid? id, bool export, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new MissingRecord();
        Id = id;
        Report = await centers.ReportAsync(new(From, To, id ?? Center, PageNumber ?? 1), export, ct);
        if (id is Guid key) Detail = Report.Centers.Single(row => row.Id == key);
        From = Report.From;
        To = Report.To;
    }

    private FileContentResult Csv(ClimateCostCenterReport data)
    {
        var body = new StringBuilder("\uFEFFCentro de custo;Data da baixa;Movimento;Lançamento;Descrição;Natureza;Forma;Valor;Efeito no caixa\r\n");
        foreach (var row in data.Movements)
        {
            body.AppendJoin(';', new[] { row.Center, row.Date.ToString("dd/MM/yyyy"), row.Code, row.BillCode, row.Description,
                row.Kind + (row.ReversesId.HasValue ? " · Estorno" : ""), row.Method }.Select(Ui.CsvCell))
                .Append(';').Append(row.Amount.ToString("0.00", ClimateBillPage.Pt))
                .Append(';').AppendLine(row.Effect.ToString("0.00", ClimateBillPage.Pt));
        }
        return File(Encoding.UTF8.GetBytes(body.ToString()), "text/csv; charset=utf-8", "resultado-centros-climatizacao.csv");
    }
}
