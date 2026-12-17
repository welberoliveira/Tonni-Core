using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class DirectoryImportHistoryModel(DirectoryCsvImports imports, Access access) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<DirectoryImportKind> Options { get; private set; } = [];
    public DirectoryImportHistory Entries { get; private set; } = new([], false);
    public DirectoryImportReceipt? Detail { get; private set; }
    public string Branch => access.Unit.Branch;
    public bool AcceptsWorkbook => imports.AcceptsWorkbook;
    public string Label(string kind) => Options.Single(option => option.Key == kind).Title;

    public string HistoryLink(Guid? id = null, int? page = null)
    {
        var number = page ?? PageNumber;
        var path = $"{Request.PathBase}{imports.Path}/historico";
        if (id.HasValue) path += $"/{id:D}";
        return QueryHelpers.AddQueryString(path, new Dictionary<string, string?>
        {
            ["tipo"] = Kind,
            ["p"] = number > 1 ? number.ToString(System.Globalization.CultureInfo.InvariantCulture) : null
        });
    }

    public string RecordLink(string kind, Guid id) => kind switch
    {
        DirectoryCsvImports.Equipment => Url.Page("/Catalog", new { id })!,
        DirectoryCsvImports.Clients => Url.Page("/Clients", new { id })!,
        DirectoryCsvImports.Suppliers => Url.Page("/WorkshopSuppliers", new { id })!,
        _ => throw new MissingRecord()
    };

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Options = imports.Options();
        PageNumber = Math.Clamp(PageNumber, 1, 10000);
        if (id.HasValue) Detail = await imports.ReadAsync(id.Value, ct);
        else Entries = await imports.ListAsync(string.IsNullOrEmpty(Kind) ? null : Kind, PageNumber, ct);
    }
}
