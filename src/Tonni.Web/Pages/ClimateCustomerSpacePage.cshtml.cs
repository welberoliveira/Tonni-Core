using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCustomerSpacePageModel(ClimateCustomerSpace space, ProductSession session) : RecordForm
{
    public ClimateCustomerHeader Customer { get; private set; } = null!;
    public ClimateCustomerDashboard? Dashboard { get; private set; }
    public ClimateCustomerAccessList? Members { get; private set; }
    public string Area { get; private set; } = ClimateCustomerSpace.Overview;
    public string Root => $"{Request.PathBase}/clientes/{Customer.ClientId:D}/espaco";
    public string Login => (session.PublicOrigin ?? "") + Request.PathBase + ClimateCustomerSpace.LoginPath(Customer.ClientId);
    public string View(string area, int? page = null) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["aba"] = area,
        ["p"] = page is > 1 ? page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
    });

    public async Task OnGetAsync([FromRoute] Guid cliente, string? aba, Guid? local, string? situacao, Guid? equipamento, CancellationToken ct)
    {
        if (aba == ClimateCustomerSpace.Members && !equipamento.HasValue)
        {
            await LoadMembersAsync(cliente, ct);
            return;
        }
        ClimateCustomerBrowserSession.Protect(Response);
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do Espaço do Cliente.");
        Dashboard = await space.PreviewAsync(cliente, aba, local, situacao, PageNumber ?? 1, ct, equipamento);
        Customer = Dashboard.Header;
        Area = Dashboard.Area;
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid cliente, Guid acesso, int version, bool renovar, bool enviar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a ação e a versão do acesso.");
            await space.SetAsync(cliente, acesso, version, renovar, enviar, session.PublicOrigin, ct);
            TempData["RegistroSalvo"] = renovar ? (enviar ? "Convite renovado e incluído na fila de e-mail." : "Convite renovado.") : "Acesso revogado.";
            Customer = await space.CustomerAsync(cliente, ct);
            return LocalRedirect(View(ClimateCustomerSpace.Members, PageNumber));
        }
        catch (Tonni.Application.InvalidData error) { await LoadMembersAsync(cliente, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadMembersAsync(cliente, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadMembersAsync(Guid client, CancellationToken ct)
    {
        Members = await space.MembersAsync(client, PageNumber ?? 1, ct);
        Customer = Members.Header;
        Area = ClimateCustomerSpace.Members;
    }
}
