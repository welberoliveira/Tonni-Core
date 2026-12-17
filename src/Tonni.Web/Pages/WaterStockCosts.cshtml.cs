using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WaterStockCostsModel(WaterStockCosts costs) : PageModel
{
    public bool MayManage => costs.MayManage;
    public WaterCostPage Listing { get; private set; } = new(0, 1, []);
    public string? Search { get; private set; }
    public bool Pending { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(string? q, bool? pendentes, int? p, CancellationToken ct)
    {
        Search = q;
        Pending = pendentes ?? true;
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros da consulta de custos.");
            Listing = await costs.ReadAsync(q, Pending, p ?? 1, ct);
        }
        catch (InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }
}
