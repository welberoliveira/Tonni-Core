using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateCommissionsModel(ClimateCosts costs) : ClimateCostPage(costs)
{
    [BindProperty(SupportsGet = true, Name = "tecnico")] public Guid? Technician { get; set; }
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int? Size { get; set; }
    public ClimateCommissionPage Ledger { get; private set; } = null!;
    public bool CanOpenOrder => Costs.MayLinkOrders;
    public bool HasClient => Client is Guid id && Clients.Any(option => option.Id == id);
    public int FirstItem => Ledger.Rows.Count > 0 ? (Ledger.Page - 1) * Ledger.Size + 1 : 0;
    public int LastItem => Ledger.Rows.Count > 0 ? FirstItem + Ledger.Rows.Count - 1 : 0;
    public bool HasNext => Ledger.Page * Ledger.Size < Ledger.Total;
    public string BasePath => $"{Request.PathBase}/custos/comissoes";
    public string PageLink(int page, bool removeClient = false) => QueryHelpers.AddQueryString(BasePath, new Dictionary<string, string?>
    {
        ["inicio"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["fim"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["tecnico"] = Technician?.ToString("D"), ["cliente"] = removeClient ? null : Client?.ToString("D"), ["situacao"] = Status,
        ["tamanho"] = Ledger.Size.ToString(CultureInfo.InvariantCulture), ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public string DetailLink(Guid id) => QueryHelpers.AddQueryString($"{Request.PathBase}/custos/{id:D}", "voltarComissoes", PageLink(Index));

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das comissões.");
        Ledger = await Costs.CommissionLedgerAsync(new(From, To, Technician, Client, Status, Index, Size), ct);
        From = Ledger.From;
        To = Ledger.To;
        Technicians = await Costs.CommissionRecipientsAsync(ct);
        Clients = await Costs.CommissionClientsAsync(ct);
    }

    public static string RateLabel(string mode, decimal rate) => mode == ClimateCosts.CommissionPercent
        ? DisplayQuantity(rate) + "%" : Ui.Money(rate);
}
