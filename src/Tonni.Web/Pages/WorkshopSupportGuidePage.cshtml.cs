using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class WorkshopSupportGuidePageModel(SupportService support, Product product) : PageModel
{
    public IActionResult OnGet()
    {
        support.RequireWorkshopHelp();
        Response.Headers.CacheControl = "private, no-store";
        var guide = WorkshopSupportGuide.CreatePdf(product.Slug);
        return File(guide.Content, "application/pdf", guide.Name);
    }
}
