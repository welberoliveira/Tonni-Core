using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateSitradFormModel(ClimateSitradConnections service) : RecordForm
{
    [BindProperty] public ClimateSitradInput Input { get; set; } = new(null, null, null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "inativas")] public bool Inactive { get; set; }
    [BindProperty(SupportsGet = true, Name = "clienteBusca")] public string? ClientSearch { get; set; }
    public Guid? Id { get; private set; }
    public bool MayRetire => service.May(ClimatePermissions.DevicesRetire);
    public IReadOnlyList<ClimateSitradChoice> Clients { get; private set; } = [];
    private string Root => Request.PathBase + ClimateSitradConnections.Path;
    private string Address(string suffix) => QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
    {
        ["q"] = Search, ["p"] = PageNumber is > 1 ? PageNumber.Value.ToString(CultureInfo.InvariantCulture) : null,
        ["inativas"] = Inactive ? "true" : null
    });
    public string Back => Address(Id is Guid id ? $"/{id:D}" : "");
    public string Action => Address(Id is Guid id ? $"/{id:D}/editar" : "/nova");

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!service.May(id.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair)) throw new AccessDenied();
        Id = id;
        if (id.HasValue)
        {
            var row = (await service.ReadAsync(id.Value, ct)).Connection;
            Input = new(row.Name, row.Client, row.Server, row.Username, null, row.CertificateSha256, row.Active, row.Version);
        }
        Clients = await service.ClientsAsync(ClientSearch, Input.Client, ct);
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!service.May(id.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair)) throw new AccessDenied();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da conexão Sitrad.");
            var saved = await service.SaveAsync(id, Input, ct);
            TempData["RegistroSalvo"] = "Conexão Sitrad salva.";
            return LocalRedirect(Address($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await ReloadAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await ReloadAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        Input = Input with { Password = null };
        ModelState.Remove("Input.Password");
        Clients = await service.ClientsAsync(ClientSearch, Input.Client, ct);
    }
}
