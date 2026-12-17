using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePortalDirectoryModel(ClimatePortal service, ProductSession session) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientId { get; set; }
    [BindProperty(SupportsGet = true, Name = "local")] public Guid? PlaceId { get; set; }
    public ClimatePortalRow? Detail { get; private set; }
    public ClimateCommercialPage<ClimatePortalRow> Rows { get; private set; } = new([], false);
    public string? NewAddress { get; private set; }
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public bool MayChange => Detail is { } row && (!row.QuoteId.HasValue || service.MayManageQuoteLinks);
    public bool MayEdit => MayChange && Detail?.Status == ClimatePortal.Active;
    public string ListAddress(int? page = null) => QueryHelpers.AddQueryString($"{Request.PathBase}{ClimatePortal.Path}", new Dictionary<string, string?>
    {
        ["q"] = Search, ["situacao"] = Status, ["cliente"] = ClientId?.ToString("D"), ["local"] = PlaceId?.ToString("D"), ["p"] = page?.ToString()
    });

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) Detail = await service.ReadAsync(key, ct);
        else Rows = await service.ListAsync(Search, Status, ClientId, PlaceId, CurrentPage, ct);
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        try
        {
            await service.RevokeAsync(id, version, ct);
            return Saved("/ClimatePortalDirectory", id, "Link revogado.");
        }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRenovarAsync([FromRoute] Guid id, int version, CancellationToken ct)
    {
        try
        {
            var result = await service.RotateAsync(id, version, ct);
            NewAddress = ClimatePortalFormModel.Address(session, Request, result.Secret);
            await OnGetAsync(id, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await OnGetAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OnGetAsync(id, ct); return FormError(error.Message, 409); }
    }
}
