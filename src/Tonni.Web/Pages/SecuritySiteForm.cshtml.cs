using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SecuritySiteFormModel(SecurityOperations service, CompanyService company, ClientDirectory addresses) : SecurityRecordForm
{
    [BindProperty] public SecuritySiteInput Input { get; set; } = new(Guid.Empty, "", "", null, null, null, AddressDetails: new());
    public SiteRow? Detail { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<ClientAddress> AddressOptions { get; private set; } = [];
    public Guid? CopiedAddress { get; private set; }
    public string CopyAddressUrl => QueryHelpers.AddQueryString(ContinueClient("unidades"), "handler", "CopiarEndereco");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (Detail is { } row)
        {
            if (!row.Site.Active) return RedirectToPage("/SecuritySites", new { id });
            var unit = row.Site;
            Input = new(unit.ClientUnitId, unit.Name, unit.Address, unit.Reference, unit.Contact, unit.BusinessHours, unit.Version,
                unit.AddressDetails ?? new SecuritySiteAddress());
        }
        else if (ClientOrigin is { } client) Input = Input with { ClientUnitId = client.LocalId, Address = client.Address };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        if (ClientOrigin is { } client && Input.ClientUnitId != client.LocalId)
            return FormError("Confira o cliente de origem da unidade.");
        return await PersistAsync(() => service.SaveSiteAsync(id, Input, ct), "/SecuritySites", "Unidade salva.",
            ClientOrigin is null ? null : saved => LocalRedirect(ContinueClient("equipamentos", saved)));
    }

    public async Task<IActionResult> OnPostCopiarEnderecoAsync([FromRoute] Guid? id, Guid? endereco, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        var client = ClientOrigin ?? throw new MissingRecord();
        if (Input.ClientUnitId != client.LocalId) return FormError("Confira o cliente de origem da unidade.");
        var entry = AddressOptions.FirstOrDefault(row => row.Id == endereco);
        if ((ModelState.TryGetValue(nameof(endereco), out var selection) && selection.Errors.Count > 0) ||
            (endereco.HasValue && entry is null))
            return FormError("Escolha um endereço ativo deste cliente na filial atual.");

        CopiedAddress = entry?.Id;
        foreach (var key in ModelState.Keys.Where(key => key == "Input.Address" || key.StartsWith("Input.AddressDetails.", StringComparison.Ordinal)).ToArray())
            ModelState.Remove(key);
        Input = Input with
        {
            Address = entry is null ? client.Address : "",
            AddressDetails = entry is null ? new() : new(entry.PostalCode, entry.Street, entry.Number,
                entry.Complement, entry.District, entry.City, entry.State)
        };
        return Page();
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        service.Require();
        await LoadClientOriginAsync(id, company, ct);
        if (id.HasValue) Detail = await service.SiteAsync(id.Value, ct);
        else if (ClientOrigin is { } client) AddressOptions = await addresses.ActiveAddressesAsync(client.LocalId, ct);
        else Clients = await company.OperationClientsAsync(ct);
    }
}
