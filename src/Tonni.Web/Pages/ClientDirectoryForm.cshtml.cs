using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class DirectoryFormInput
{
    public Guid ClientId { get; set; }
    public string? Name { get; set; }
    public string? JobTitle { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? PreferredChannel { get; set; }
    public string? ContactType { get; set; }
    public string? Tags { get; set; }
    public bool Favorite { get; set; }
    public string? PostalCode { get; set; }
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PestType { get; set; }
    public int Version { get; set; }
}

public sealed class ClientDirectoryFormModel(ClientDirectory records, WorkService work, Product product, Access access) : RecordForm
{
    public string Directory { get; private set; } = "";
    public bool Contacts => Directory == "contatos";
    public bool SstContacts => Contacts && records.SstContacts;
    public IReadOnlyList<string> Channels => records.ContactChannels;
    public bool PestLocation => product.Slug == "dedetizacao" && !Contacts;
    public bool ClimateAddress => product.Slug == "climatizacao" && !Contacts;
    public bool HasComplement => (product.Slug == "seguranca" || ClimateAddress) && !Contacts;
    public bool Editing { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    [BindProperty] public DirectoryFormInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? ContactType { get; set; }
    [BindProperty(SupportsGet = true, Name = "marcador")] public string? Tag { get; set; }
    [BindProperty(SupportsGet = true, Name = "favoritos")] public bool FavoritesOnly { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? WaterOrder { get; set; }
    [BindProperty(SupportsGet = true, Name = "rascunho")] public Guid? WaterDraft { get; set; }
    public Guid? RequiredClient { get; private set; }
    public string? OrderReturn => WaterOrder is Guid id ? Destination(id, null) : null;

    public async Task<IActionResult> OnGetAsync([FromRoute] string directory, [FromRoute] Guid? id, CancellationToken ct)
    {
        records.RequireManagement();
        await LoadAsync(directory, id.HasValue, false, ct);
        if (id.HasValue)
        {
            if (Contacts)
            {
                var row = await records.GetAsync<ClientContact>(id.Value, ct);
                if (!row.ClientActive || !row.Entry.Active) return Back(id.Value);
                var entry = row.Entry;
                Input = new() { ClientId = entry.ClientUnitId, Name = entry.Name, Version = entry.Version, JobTitle = entry.JobTitle,
                    Email = entry.Email, Phone = entry.Phone, PreferredChannel = entry.PreferredChannel,
                    ContactType = entry.ContactType, Tags = entry.Tags, Favorite = entry.Favorite };
            }
            else
            {
                var row = await records.GetAsync<ClientAddress>(id.Value, ct);
                if (!row.ClientActive || !row.Entry.Active) return Back(id.Value);
                var entry = row.Entry;
                Input = new() { ClientId = entry.ClientUnitId, Name = entry.Name, Version = entry.Version, PostalCode = entry.PostalCode,
                    Street = entry.Street, Number = entry.Number, Complement = entry.Complement,
                    District = entry.District, City = entry.City, State = entry.State, PestType = entry.PestType };
            }
        }
        else if (RequiredClient.HasValue) Input.ClientId = RequiredClient.Value;
        else if (ClientFilter.HasValue && Clients.Any(client => client.LocalId == ClientFilter.Value)) Input.ClientId = ClientFilter.Value;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] string directory, [FromRoute] Guid? id,
        [FromForm] Guid formCompany, [FromForm] Guid formBranch, CancellationToken ct)
    {
        records.RequireManagement();
        RequireFormContext(access, formCompany, formBranch);
        await LoadAsync(directory, id.HasValue, true, ct);
        if (!ModelState.IsValid) return FormError("Confira os campos indicados.");
        try
        {
            if (RequiredClient is Guid required)
            {
                if (Input.ClientId != required) throw new AccessDenied();
                CompanyService.Text(Input.District, "Bairro para a entrega", 100);
            }
            var saved = Contacts
                ? await records.SaveContactAsync(id, new(Input.ClientId, Input.Name, Input.JobTitle, Input.Email, Input.Phone, Input.PreferredChannel,
                    Input.Version, SstContacts ? Input.ContactType ?? "" : null, SstContacts ? Input.Tags ?? "" : null, SstContacts ? Input.Favorite : null), ct)
                : await records.SaveAddressAsync(id, new(Input.ClientId, Input.Name, Input.PostalCode, Input.Street, Input.Number, Input.District,
                    Input.City, Input.State, Input.Version, PestLocation ? Input.PestType ?? "" : null,
                    HasComplement && Request.Form.ContainsKey("Input.Complement") ? Input.Complement ?? "" : null), ct);
            TempData["RegistroSalvo"] = Contacts ? "Contato salvo." : "Endereço salvo.";
            if (WaterOrder is Guid order) return LocalRedirect(Destination(order, saved));
            return Back(saved);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) { return FormError(new ConcurrentEdit().Message, 409); }
    }

    private async Task LoadAsync(string directory, bool editing, bool submit, CancellationToken ct)
    {
        Directory = directory.ToLowerInvariant();
        Editing = editing;
        Clients = await records.OptionsAsync(false, ct);
        if (Request.Query.ContainsKey("ordem") && !WaterOrder.HasValue) throw new MissingRecord();
        if (WaterOrder is not Guid order) return;
        if (Editing || Contacts || product.Slug != "agua-e-gas") throw new MissingRecord();
        RequiredClient = await work.WaterAddressClientAsync(order, submit, ct);
        if (!Clients.Any(client => client.LocalId == RequiredClient)) throw new MissingRecord();
    }

    private IActionResult Back(Guid id) => RedirectToPage("/ClientDirectory", new { directory = Directory, id, cliente = ClientFilter,
        q = Search, p = PageNumber, arquivados = Archived, tipo = ContactType, marcador = Tag, favoritos = FavoritesOnly ? true : (bool?)null });

    private string Destination(Guid order, Guid? address) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/operacao/pedidos/{order:D}", new Dictionary<string, string?>
        {
            ["rascunho"] = WaterDraft?.ToString("D"), ["endereco"] = address?.ToString("D")
        });
}
