using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalCatalogAdminModel(RentalPublicCatalog catalog, ProductSession session) : RecordForm
{
    public RentalListingPage Listings { get; private set; } = new(new(null, false, 0), [], 1, false);
    public RentalListingRow? Detail { get; private set; }
    public string Base => $"{Request.PathBase}{RentalPublicCatalog.Path}";
    public string Back { get; private set; } = "";
    public string List(int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Listings.Page) : Back);
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", "voltar", List(Listings.Page));
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));
    public string Storefront(Guid key) => new Uri(new Uri(session.PublicOrigin ?? $"{Request.Scheme}://{Request.Host}"),
        $"{Request.PathBase}{RentalPublicCatalog.StorefrontPath}/{key:D}").AbsoluteUri;

    private async Task LoadAsync(Guid? id, string? voltar, CancellationToken ct)
    {
        Back = LocalReturn(voltar, RentalPublicCatalog.Path, "/cadastros") ?? Base;
        if (id.HasValue) Detail = await catalog.ReadAsync(id.Value, ct);
        else Listings = await catalog.ListAsync(Search, Archived, PageNumber ?? 1, ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct)
    {
        try { await LoadAsync(id, voltar, ct); return Page(); }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostPublicarAsync(int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão do catálogo.");
            await catalog.SetPublishedAsync(version, active, ct);
            TempData["RegistroSalvo"] = active ? "Catálogo publicado. Use o endereço público para compartilhar." : "Catálogo retirado do ar.";
            return LocalRedirect(List(PageNumber ?? 1));
        }
        catch (InvalidData error) { await LoadAsync(null, null, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(null, null, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostArquivarAsync([FromRoute] Guid id, int version, bool archived, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da ficha.");
            await catalog.SetArchivedAsync(id, version, archived, ct);
            TempData["RegistroSalvo"] = archived ? "Ficha arquivada." : "Ficha restaurada. Edite e marque como visível para publicar novamente.";
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
