using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class RecordForm : PageModel
{
    public static string DirectoryAddress(HttpRequest request, string path, Guid? id, string? search, int? page, bool archived) =>
        QueryHelpers.AddQueryString(request.PathBase + path + (id is Guid key ? $"/{key:D}" : ""),
            new Dictionary<string, string?>
            {
                ["q"] = string.IsNullOrWhiteSpace(search) ? null : search,
                ["p"] = page is > 1 ? page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
                ["arquivados"] = archived ? "true" : null
            });

    public static string Address(HttpRequest request, string resource, Guid? id, string? search, int? page, bool archived, Guid? site = null, Guid? client = null, string? status = null)
    {
        var query = new QueryString();
        if (!string.IsNullOrEmpty(search)) query = query.Add("q", search);
        if (page is > 1) query = query.Add("p", page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (archived) query = query.Add("arquivados", "true");
        if (site.HasValue) query = query.Add("unidade", site.Value.ToString("D"));
        if (client.HasValue) query = query.Add("cliente", client.Value.ToString("D"));
        if (!string.IsNullOrEmpty(status)) query = query.Add("situacao", status);
        var suffix = id.HasValue ? $"{id.Value:D}/editar" : "novo";
        return $"{request.PathBase}/{resource}/{suffix}{query}";
    }

    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true, Name = "p")]
    public int? PageNumber { get; set; }

    [BindProperty(SupportsGet = true, Name = "arquivados")]
    public bool Archived { get; set; }

    public string? Error { get; private set; }

    protected internal static void RequireFormContext(Access access, Guid company, Guid branch)
    {
        if (company != access.CompanyId || branch != access.BranchId)
            throw new ConcurrentEdit("A empresa ou a filial mudou. Reabra o formulário no contexto correto.");
    }

    protected IActionResult FormError(string message, int status = StatusCodes.Status400BadRequest)
    {
        Error = message;
        Response.StatusCode = status;
        return Page();
    }

    protected string? LocalReturn(string? address, params string[] productPaths)
    {
        if (address is not { Length: > 0 } || address[0] != '/' || !Url.IsLocalUrl(address)) return null;
        var path = new PathString(address.Split('?', 2)[0]);
        return productPaths.Any(productPath => path.StartsWithSegments(Request.PathBase.Add(new PathString(productPath)))) ? address : null;
    }

    protected IActionResult Saved(string page, Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return RedirectToPage(page, new { id, q = Search, p = PageNumber, arquivados = Archived });
    }
}
