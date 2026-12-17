using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSitradDirectoryModel(ClimateSitradConnections service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inativas")] public bool Inactive { get; set; }
    public ClimateSitradPage? List { get; private set; }
    public ClimateSitradDetail? Detail { get; private set; }
    public string? Key { get; private set; }
    public bool Pair => service.May(ClimatePermissions.ModulesPair);
    public bool Configure => service.May(ClimatePermissions.ModulesConfigure);
    public bool Retire => service.May(ClimatePermissions.DevicesRetire);
    public bool ReadDevices => ClimatePermissions.CanMonitor(access.Unit, ClimatePermissions.DevicesRead);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => Request.PathBase + ClimateSitradConnections.Path;

    public string Link(string suffix = "", int? page = null, string? handler = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["q"] = Search, ["inativas"] = Inactive ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
        });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das conexões.");
        if (id is Guid key) Detail = await service.ReadAsync(key, ct);
        else List = await service.ListAsync(Search, Inactive, Index, ct);
    }

    public async Task<IActionResult> OnPostCredencialAsync([FromRoute] Guid id, int version, bool issue, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Reabra o cadastro da conexão.");
            var key = await service.ChangeKeyAsync(id, version, issue, ct);
            if (key is null)
            {
                TempData["RegistroSalvo"] = "Credencial do coletor revogada.";
                return LocalRedirect(Link($"/{id:D}"));
            }
            Key = key;
            Detail = await service.ReadAsync(id, ct);
            Response.Headers.CacheControl = "no-store";
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool? active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || active is not bool state) throw new Tonni.Application.InvalidData("Confira a situação e a versão da conexão.");
            await service.SetActiveAsync(id, state, version, ct);
            TempData["RegistroSalvo"] = state ? "Conexão reativada." : "Conexão desativada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostDesvincularAsync([FromRoute] Guid id, Guid sensor, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Reabra o cadastro da conexão.");
            await service.RemovePointAsync(id, sensor, version, ct);
            TempData["RegistroSalvo"] = "Sensor desvinculado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
