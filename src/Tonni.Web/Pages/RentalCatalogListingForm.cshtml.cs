using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCatalogListingFormModel(RentalPublicCatalog catalog, RentalAssets inventory) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Asset { get; set; }
        public bool Visible { get; set; }
        public string? Category { get; set; }
        public string? Description { get; set; }
        public string? Contact { get; set; }
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    public RentalListingRow? Existing { get; private set; }
    public IReadOnlyList<RentalOption> Assets { get; private set; } = [];
    public string Base => $"{Request.PathBase}{RentalPublicCatalog.Path}";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Existing is { } item ? $"{Base}/{item.Id:D}/editar" : $"{Base}/novo", "voltar", Back);

    private async Task LoadAsync(Guid? id, string? voltar, CancellationToken ct)
    {
        catalog.Require();
        Existing = id.HasValue ? await catalog.ReadAsync(id.Value, ct) : null;
        Assets = await catalog.AssetOptionsAsync(Existing?.Asset, ct);
        Back = LocalReturn(voltar, RentalPublicCatalog.Path, "/cadastros")
            ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? equipamento, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        if (Existing is { } row)
        {
            if (row.Archived) return LocalRedirect(Back);
            Input = new() { Asset = row.Asset, Visible = row.Visible && row.AssetActive, Category = row.Category, Description = row.Description,
                Contact = row.Contact, Version = row.Version };
        }
        else if (equipamento is Guid asset)
        {
            if (await catalog.FindAssetAsync(asset, ct) is Guid existing)
                return LocalRedirect(QueryHelpers.AddQueryString($"{Base}/{existing:D}", "voltar", Back));
            if (Assets.All(option => option.Id != asset)) throw new MissingRecord();
            Input.Asset = asset;
            Input.Category = (await inventory.GetAsync(asset, ct)).Category;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados do equipamento.");
            var key = await catalog.SaveAsync(id, new(Input.Operation, Input.Asset, Input.Visible, Input.Category, Input.Description, Input.Contact, Input.Version), ct);
            TempData["RegistroSalvo"] = "Ficha do catálogo salva.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
