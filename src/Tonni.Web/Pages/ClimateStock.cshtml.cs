using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class ClimateStockPage(ClimateInventory inventory) : RecordForm
{
    protected ClimateInventory Inventory => inventory;
    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? Client { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    public bool Manage => inventory.Manage;
    public bool MayWithdraw => inventory.MayWithdraw;
    public bool Finance => inventory.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, int? moves = null) => QueryHelpers.AddQueryString($"{Request.PathBase}/estoque{suffix}",
        new Dictionary<string, string?> { ["q"] = Search, ["cliente"] = Client?.ToString("D"), ["ordem"] = Order?.ToString("D"),
            ["arquivados"] = Archived ? "true" : null, ["p"] = (page ?? Index) is > 1 and var n ? n.ToString(CultureInfo.InvariantCulture) : null,
            ["m"] = moves is > 1 ? moves.Value.ToString(CultureInfo.InvariantCulture) : null });

    protected static decimal? ReadDecimal(string? raw, string label)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw.Length <= 20 && decimal.TryParse(raw.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var value)) return value;
        throw new Tonni.Application.InvalidData($"Confira o número informado em {label}.");
    }
}

public sealed class ClimateStockModel(ClimateInventory inventory, ClimateAgenda agenda) : ClimateStockPage(inventory)
{
    public ClimatePartView? Part { get; private set; }
    public IReadOnlyList<ClimatePartView> Parts { get; private set; } = [];
    public IReadOnlyList<ClimateMovementView> Movements { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public int MovementPage { get; private set; } = 1;
    public Guid Operation { get; } = Guid.NewGuid();
    public bool CanWithdraw => MayWithdraw && !Order.HasValue && (Part is null ? Client.HasValue && !Archived
        : Part is { Active: true, ClientId: Guid client } && (Client is null || Client == client));
    public string WithdrawalLink()
    {
        var link = Link("/baixar");
        if (!Client.HasValue && Part?.ClientId is Guid client) link = QueryHelpers.AddQueryString(link, "cliente", client.ToString("D"));
        return Part is null ? link : QueryHelpers.AddQueryString(link, "peca", Part.Id.ToString("D"));
    }
    public static string Quantity(decimal value) => value.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, int? m, CancellationToken ct)
    {
        Inventory.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do estoque.");
        MovementPage = Math.Clamp(m ?? 1, 1, 10000);
        if (id.HasValue) await DetailAsync(id.Value, ct);
        else
        {
            Parts = await Inventory.ListAsync(Search, Client, Order, Archived, Index, ct);
            if (Order.HasValue || Client.HasValue)
                Movements = await Inventory.HistoryAsync(null, Order, MovementPage, ct, Client);
            if (MayWithdraw) Clients = await agenda.ClientsAsync(ct);
        }
        return Page();
    }

    public Task<IActionResult> OnPostMovimentarAsync([FromRoute] Guid id, Guid operation, string kind, string? quantity, string? reason, int version, Guid? returnOf, CancellationToken ct) =>
        UpdateAsync(id, "Movimentação registrada.", async () =>
        {
            Inventory.RequireMovement(kind);
            var value = ReadDecimal(quantity, "Quantidade") ?? throw new Tonni.Application.InvalidData("Informe a quantidade.");
            await Inventory.MoveAsync(id, new(operation, kind, value, reason, version, returnOf), ct);
        }, ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) =>
        UpdateAsync(id, active ? "Peça restaurada." : "Peça arquivada.", () => Inventory.SetActiveAsync(id, active, version, ct), ct);

    private async Task<IActionResult> UpdateAsync(Guid id, string notice, Func<Task> update, CancellationToken ct)
    {
        Inventory.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da movimentação.");
            await update();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task DetailAsync(Guid id, CancellationToken ct)
    {
        Part = await Inventory.GetAsync(id, ct);
        Movements = await Inventory.HistoryAsync(id, null, MovementPage, ct);
    }
}
