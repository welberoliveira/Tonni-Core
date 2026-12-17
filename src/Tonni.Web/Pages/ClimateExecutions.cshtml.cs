using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateExecutionsModel(ClimateAftercare service, ClimateVisitRegistration registration, Access access) : PageModel
{
    public bool History { get; private set; }
    public bool Manage => service.Manage;
    public bool MayRegister => ClimateVisitRegistration.CanRegister(access.Unit);
    public bool MayPlan => ClimatePermissions.CanManageAgenda(access.Unit)
        && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate)
        && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersAssign);
    public string Resource => History ? "historico" : "visitas";
    public string? Search { get; private set; }
    public DateOnly? Start { get; private set; }
    public DateOnly? End { get; private set; }
    public Guid? Equipment { get; private set; }
    public int Index { get; private set; }
    public ClimateMaintenanceFilter Filter { get; private set; } = new();
    public ClimateMaintenanceResult? Maintenance { get; private set; }
    public ClimateMaintenanceOptions Options { get; private set; } = new([], [], []);
    public bool More => History ? Rows.Count > ClimateAftercare.PageSize : Maintenance?.More == true;
    public ClimateExecution? Detail { get; private set; }
    public RecordedVisitDetail? Record { get; private set; }
    public IReadOnlyList<ClimateExecution> Rows { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] string recurso, [FromRoute] Guid? id, string? q, Guid? equipamento, DateOnly? inicio, DateOnly? fim, int? p, string? voltar,
        Guid? cliente, Guid? local, string? origem, string? situacao, bool? antigas, int? tamanho, CancellationToken ct)
    {
        if (recurso is not ("visitas" or "historico")) return NotFound();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da execução.");
        History = recurso == "historico";
        Search = q;
        Start = inicio;
        End = fim;
        Equipment = equipamento;
        Index = Math.Clamp(p ?? 1, 1, 10000);
        if (id.HasValue)
        {
            Detail = await service.DetailAsync(id.Value, ct, maintenance: !History);
            if (Detail.Recorded) Record = await registration.DetailAsync(id.Value, ct);
        }
        else if (History) Rows = await service.ListAsync(q, Equipment, inicio, fim, Index, ct);
        else
        {
            Filter = new(q, cliente, local, equipamento, origem, situacao, inicio, fim, antigas == true, Index, tamanho ?? ClimateAftercare.PageSize);
            Maintenance = await service.MaintenanceAsync(Filter, ct);
            Rows = Maintenance.Rows;
            Options = await service.MaintenanceOptionsAsync(ct);
        }
        var fallback = Link();
        Back = voltar is not null && Url.IsLocalUrl(voltar) && voltar.Split('?', 2)[0] == $"{Request.PathBase}/{Resource}" ? voltar : fallback;
        return Page();
    }

    public string Back { get; private set; } = "";

    public string Link(Guid? id = null, int? page = null, string? status = null)
    {
        var path = $"{Request.PathBase}/{Resource}";
        if (id.HasValue) return QueryHelpers.AddQueryString($"{path}/{id:D}", "voltar", Link());
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["q"] = Search, ["equipamento"] = Equipment?.ToString("D"), ["inicio"] = Start?.ToString("yyyy-MM-dd"),
            ["fim"] = End?.ToString("yyyy-MM-dd"), ["cliente"] = Filter.Client?.ToString("D"), ["local"] = Filter.Place?.ToString("D"),
            ["origem"] = Filter.Origin, ["situacao"] = status ?? Filter.Status, ["antigas"] = Filter.OldestFirst ? "true" : null,
            ["tamanho"] = Filter.Size != ClimateAftercare.PageSize ? Filter.Size.ToString(CultureInfo.InvariantCulture) : null,
            ["p"] = (page ?? Index) is > 1 and var index ? index.ToString(CultureInfo.InvariantCulture) : null
        });
    }

    public string NewWarranty(Guid order) => QueryHelpers.AddQueryString($"{Request.PathBase}/garantias/nova",
        new Dictionary<string, string?> { ["ordem"] = order.ToString("D"), ["voltar"] = Link(order) });

    public string RegistrationLink(Guid? order = null, bool sheet = false, bool repair = false) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/visitas/{(order.HasValue ? $"{order:D}/editar" : "nova")}",
        new Dictionary<string, string?> { ["voltar"] = History ? null : Back, ["equipamento"] = order.HasValue ? null : Equipment?.ToString("D"),
            ["folha"] = sheet ? "true" : null, ["conserto"] = repair ? "true" : null });

    public static string Date(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"))
        .ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR"));

    public static string Performed(ClimateExecution row) => row.TimeKnown ? Date(row.Performed) :
        ClimateAgenda.LocalDay(row.Performed).ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
}
