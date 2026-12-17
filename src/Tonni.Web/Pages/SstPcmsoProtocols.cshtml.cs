using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPcmsoProtocolsModel(SstPcmso service, SstAgenda agenda, SstStructure structure) : SstPcmsoPageModel(service)
{
    [BindProperty(SupportsGet = true, Name = "funcao")] public Guid? Role { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Roles { get; private set; } = [];
    public SstPcmsoProtocolPage Results { get; private set; } = new([], false);
    public string At(int page) => QueryHelpers.AddQueryString(Link("/protocolos", page: page), new Dictionary<string, string?>
        { ["funcao"] = Role?.ToString("D"), ["tipo"] = Kind });

    public async Task OnGetAsync(CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de protocolos.");
        Sites = await agenda.SitesAsync(false, ct);
        Roles = await structure.RoleChoicesAsync(null, ct);
        Results = await Service.ProtocolListAsync(new(Site, Role, Kind, Search), Index, ct);
    }
}
