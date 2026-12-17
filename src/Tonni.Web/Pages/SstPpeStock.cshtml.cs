using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstPpeStockPage(SstPpe service) : RecordForm
{
    protected SstPpe Ppe { get; } = service;
    public SstPpeLotDetail? Detail { get; protected set; }
    public string BasePath => $"{Request.PathBase}/epis";
    [BindProperty(SupportsGet = true, Name = "material")] public string? Material { get; set; }
    public bool MayManagePurchases => Ppe.MayManagePurchases;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(
        $"{BasePath}/estoque{suffix}", new Dictionary<string, string?> { ["q"] = Search, ["arquivados"] = Archived ? "true" : null, ["material"] = Material,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler });
}

public sealed class SstPpeStockModel(SstPpe service) : SstPpeStockPage(service)
{
    public IReadOnlyList<SstPpeLot> Rows { get; private set; } = [];
    public bool Administrator => Ppe.Administrator;
    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Ppe.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do estoque.");
        if (id.HasValue) Detail = await Ppe.LotAsync(id.Value, ct);
        else Rows = await Ppe.LotsAsync(Search, Archived, Index, ct, Material);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do lote.");
            await Ppe.SetLotActiveAsync(id, version, active, ct);
            TempData["RegistroSalvo"] = active ? "Lote restaurado." : "Lote arquivado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Ppe.LotAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Ppe.LotAsync(id, ct); return FormError(error.Message, 409); }
    }
}

public sealed class SstPpeLotFormModel(SstPpe service, Access access, LocalFormDrafts drafts) : SstPpeStockPage(service)
{
    [BindProperty] public SstPpeLotInput Input { get; set; } = new(null, null, null, null);
    [BindProperty(SupportsGet = true, Name = "rascunhoRecebimento")] public Guid? ReceiptDraft { get; set; }
    public SstPpePurchaseItem? SourceItem { get; private set; }
    private SstPpeReceivingDraft? SourceDraft { get; set; }
    public string FormAddress => Detail is { } lot ? Link($"/{lot.Record.Id:D}/editar") : SourceDraft is not null && ReceiptDraft is Guid token
        ? QueryHelpers.AddQueryString(Link("/novo"), "rascunhoRecebimento", token.ToString("D")) : Link("/novo");
    public string Back => Detail is { } lot ? Link($"/{lot.Record.Id:D}") : SourceDraft is not null && ReceiptDraft is Guid token
        ? SstPpePurchaseReceiveModel.ResumeDraft(SourceDraft, token) : Link();

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Ppe.RequireAdmin();
        await ReadPurchaseSourceAsync(id, false, ct);
        if (id.HasValue)
        {
            Detail = await Ppe.LotAsync(id.Value, ct);
            var row = Detail.Record;
            if (!row.Active) return LocalRedirect(Back);
            Input = new(row.Name, row.Approval, row.Batch, row.Expiry, row.Version, row.IsPpe);
        }
        else if (SourceItem is { } source) Input = new(source.Equipment, source.Approval, null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Ppe.RequireAdmin();
        await ReadPurchaseSourceAsync(id, true, ct);
        if (id.HasValue) Detail = await Ppe.LotAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do lote.");
            var input = SourceItem is { } source ? Input with { Name = source.Equipment, Approval = source.Approval } : Input;
            var saved = await Ppe.SaveLotAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Lote salvo.";
            if (SourceDraft is not null && ReceiptDraft is Guid token)
                return LocalRedirect(SstPpePurchaseReceiveModel.ResumeDraft(SourceDraft, token, saved));
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private async Task ReadPurchaseSourceAsync(Guid? id, bool saving, CancellationToken ct)
    {
        if (!ReceiptDraft.HasValue) return;
        if (id.HasValue) throw new MissingRecord();
        SourceDraft = SstPpePurchaseReceiveModel.FindDraft(drafts, access, ReceiptDraft);
        SourceItem = await Ppe.PurchaseLotSourceAsync(SourceDraft.Purchase, SourceDraft.Item, SourceDraft.Fields.Version, saving, ct);
    }
}

public sealed class SstPpeStockMoveModel(SstPpe service) : SstPpeStockPage(service)
{
    [BindProperty] public SstPpeEntry Input { get; set; } = new(1, null, 0, Guid.Empty);
    [BindProperty] public bool Outgoing { get; set; }
    public string Back => Link($"/{Detail!.Record.Id:D}");
    public string FormAddress => Link($"/{Detail!.Record.Id:D}/movimentar");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Ppe.RequireAdmin();
        Detail = await Ppe.LotAsync(id, ct);
        if (!Detail.Record.Active) return LocalRedirect(Back);
        Input = new(1, null, Detail.Record.Version, Guid.NewGuid());
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        Ppe.RequireAdmin();
        Detail = await Ppe.LotAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Input.Quantity < 1) throw new Tonni.Application.InvalidData("Informe o tipo e a quantidade do movimento.");
            await Ppe.MoveStockAsync(id, Input with { Quantity = Outgoing ? -Input.Quantity : Input.Quantity }, ct);
            TempData["RegistroSalvo"] = "Movimento de estoque registrado.";
            return LocalRedirect(Back);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
