using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class OpticalTrackingModel(Product product,TonniDb db) : PageModel
{
    public OpticalProgress? Order { get; private set; }
    public bool Unavailable { get; private set; }

    public IActionResult OnGet() => product.Slug=="oticas" ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if(product.Slug!="oticas") return NotFound();
        var form=await Request.ReadFormAsync(ct);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,ct);
        Order=await OpticalTracking.VisitAsync(db,form["pedido"].ToString(),ct);
        if(Order==null)
        {
            Unavailable=true;
            Response.StatusCode=404;
        }
        else await tx.CommitAsync(ct);
        return Page();
    }
}
