using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class PestAssetPageModel(PestMonitoring service) : RecordForm
{
    protected PestMonitoring Service { get; } = service;
    [BindProperty(Name = "cliente", SupportsGet = true)] public Guid? Client { get; set; }
    [BindProperty(Name = "area", SupportsGet = true)] public Guid? Area { get; set; }
    [BindProperty(Name = "categoria", SupportsGet = true)] public string? Category { get; set; }
    public string BasePath => $"{Request.PathBase}/areas-pragas";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayManage => Service.MayManage;

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? area = null, Guid? client = null,
        string? category = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        { ["q"] = Search, ["cliente"] = (client ?? Client)?.ToString("D"), ["area"] = (area ?? Area)?.ToString("D"), ["categoria"] = category ?? Category,
            ["handler"] = handler, ["arquivados"] = Archived ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });
}

public sealed class PestAssetDirectoryModel(PestMonitoring service) : PestAssetPageModel(service)
{
    public PestAssetDetail? Detail { get; private set; }
    public PestAssetPage? Results { get; private set; }
    public IReadOnlyList<PestChoice> Clients { get; private set; } = [];
    public IReadOnlyList<PestChoice> Areas { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de manejo.");
        if (id.HasValue) Detail = await Service.AssetAsync(id.Value, ct);
        else
        {
            Clients = await Service.ClientsAsync(ct);
            Areas = await Service.ChoicesAsync(PestMonitoring.Area, Client, ct);
            Results = await Service.ListAssetsAsync(new(Client, Area, Category, Search, Archived), Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        Service.Require(true);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação do cadastro.");
            await Service.ActivateAssetAsync(id, new(active, version), ct);
            TempData["RegistroSalvo"] = active ? "Cadastro restaurado." : "Cadastro arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return await ExplainAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ExplainAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> ExplainAsync(Guid id, string message, int status, CancellationToken ct)
    {
        Detail = await Service.AssetAsync(id, ct);
        return FormError(message, status);
    }
}
