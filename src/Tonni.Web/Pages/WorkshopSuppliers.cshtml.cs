using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkshopSuppliersModel(WorkshopSuppliers suppliers, RentalPurchasing purchasing, Access access) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int? ListPage { get; set; }
    [BindProperty(SupportsGet = true, Name = "arquivados")] public bool Archived { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int PageNumber => Math.Clamp(ListPage ?? 1, 1, 10000);
    public const int PageSize = 25;
    public bool MayManage => suppliers.MayManage;
    public bool IsRental => suppliers.IsRental;
    public bool ShowRentalImport => IsRental && access.RentalModuleEnabled(RentalModules.Imports);
    public bool MayViewRentalPurchases => access.RentalModuleEnabled(RentalModules.Purchasing) && purchasing.MayRead;
    public bool MayCreateRentalPurchase => MayViewRentalPurchases && purchasing.MayManage;
    public string Selection => string.IsNullOrEmpty(Status) ? (Archived ? WorkshopSuppliers.Inactive : WorkshopSuppliers.Active) : Status;
    public RentalSupplierCounts? Counts { get; private set; }
    public bool HasNext { get; private set; }
    public bool HasOpenPurchase { get; private set; }
    public IReadOnlyList<WorkshopSupplier> Rows { get; private set; } = [];
    public WorkshopSupplier? Detail { get; private set; }
    public string? Error { get; private set; }

    public static string Address(HttpRequest request, Guid? id, string? search, int? page, bool archived, string? status = null)
    {
        var path = $"{request.PathBase}/fornecedores";
        if (id.HasValue) path += $"/{id.Value:D}";
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["q"] = search, ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null,
            ["arquivados"] = archived ? "true" : null, ["situacao"] = status
        });
    }

    public string Link(Guid? id = null, int? page = null) => Address(Request, id, Search, page ?? ListPage, Archived, IsRental ? Selection : null);
    public string Filter(string status) => Address(Request, null, Search, null, false, status);
    public string ClearSearch => Address(Request, null, null, null, false, Selection);
    public string Form(Guid? id = null) => RecordForm.Address(Request, "fornecedores", id, Search, ListPage, Archived, status: IsRental ? Selection : null);
    public string OpenPurchases(Guid id) => QueryHelpers.AddQueryString($"{Request.PathBase}/compras", new Dictionary<string, string?>
        { ["fornecedor"] = id.ToString("D"), ["situacao"] = RentalPurchasing.OpenStatus });

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        suppliers.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de fornecedores.");
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else if (IsRental)
        {
            var directory = await suppliers.RentalDirectoryAsync(Search, Selection, PageNumber, PageSize, ct);
            Rows = directory.Items;
            Counts = directory.Counts;
            HasNext = directory.More;
        }
        else
        {
            Rows = await suppliers.ListAsync(Search, Archived, PageNumber, PageSize, ct);
            HasNext = Rows.Count == PageSize;
        }
    }

    public async Task<IActionResult> OnPostSituacaoAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            await suppliers.SetActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Fornecedor restaurado." : "Fornecedor arquivado.";
            return LocalRedirect(Link(id));
        }
        catch (Tonni.Application.InvalidData error) { return await RetryAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await RetryAsync(id, error.Message, 409, ct); }
    }

    private async Task<IActionResult> RetryAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadDetailAsync(id, ct);
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await suppliers.GetAsync(id, ct);
        HasOpenPurchase = await suppliers.HasOpenPurchaseAsync(id, ct);
    }
}
