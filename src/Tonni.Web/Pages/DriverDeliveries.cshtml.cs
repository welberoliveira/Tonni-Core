using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class DriverDeliveriesModel(Product product) : PageModel
{
    public bool IsDriver=>Request.Path.Value?.TrimEnd('/').Equals("/motorista",StringComparison.OrdinalIgnoreCase)==true;
    public IActionResult OnGet()
    {
        Response.Headers["Referrer-Policy"]="no-referrer";
        if(product.Slug!="logistica" || !(IsDriver || Request.Path.Value?.TrimEnd('/').Equals("/acompanhar-entrega",StringComparison.OrdinalIgnoreCase)==true))
            return NotFound();
        return Page();
    }
}
