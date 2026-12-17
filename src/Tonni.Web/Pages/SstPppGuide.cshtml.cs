using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPppGuideModel(SstTechnicalReports reports) : PageModel
{
    public IActionResult OnGet()
    {
        reports.Require();
        return Page();
    }
}
