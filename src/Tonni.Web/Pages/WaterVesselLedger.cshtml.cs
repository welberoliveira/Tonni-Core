using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class WaterVesselPage : RecordForm
{
    protected virtual string Resource => "vasilhames";
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    [BindProperty(SupportsGet = true, Name = "vasilhame")] public Guid? Vessel { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "comodato")] public Guid? Loan { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/{Resource}";
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
    {
        ["cliente"] = Client?.ToString("D"), ["vasilhame"] = Vessel?.ToString("D"), ["ordem"] = Order?.ToString("D"),
        ["comodato"] = Loan?.ToString("D"), ["tipo"] = Kind, ["q"] = Search, ["situacao"] = Status,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler
    });
}

public sealed class WaterVesselLedgerModel(WaterVessels vessels) : WaterVesselPage
{
    public bool MayManage => vessels.MayManage;
    public bool MayOpenLoan => vessels.MayOpenLoan;
    public VesselLedger? Results { get; private set; }
    public VesselMovementView? Detail { get; private set; }
    public IReadOnlyList<VesselBalance> Balances { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Types { get; private set; } = [];
    public IReadOnlyList<VesselChoice> Clients { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos vasilhames.");
        if (id.HasValue)
        {
            Detail = (await vessels.LedgerAsync(id, null, null, null, null, null, 1, ct)).Items.SingleOrDefault() ?? throw new MissingRecord();
            return;
        }
        Results = await vessels.LedgerAsync(null, Client, Order, Loan, Vessel, Kind, Index, ct);
        Types = await vessels.TypesAsync(ct);
        if (MayManage)
        {
            Clients = await vessels.ClientsAsync(ct);
            if (!Order.HasValue && !Loan.HasValue) Balances = await vessels.BalancesAsync(Client, Vessel, Index, ct);
        }
    }
}
