using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal sealed record SstPpeReceivingDraft(Guid Purchase, Guid Item, string Form, SstPpePurchaseReceiveModel.Fields Fields);

public sealed class SstPpePurchaseReceiveModel(SstPpe service, Access access, LocalFormDrafts drafts) : SstPpePurchasePage
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public DateOnly? Day { get; set; } = SstPpe.Today;
        public string? Reference { get; set; }
        public List<ItemFields> Items { get; set; } = [];
    }
    public sealed class ItemFields
    {
        public Guid Item { get; set; }
        public Guid? Lot { get; set; }
        public int? Quantity { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public SstPpeReceivingForm View { get; private set; } = null!;
    public string Back => Link($"/{View.Purchase.Header.Id:D}");
    public string FormPath => Link($"/{View.Purchase.Header.Id:D}/receber");
    public bool CanReceive => SstPpe.AcceptsReceipt(View.Purchase.Header.Status);
    public string NewLot(Guid item) => QueryHelpers.AddQueryString(FormPath, new Dictionary<string, string?> { ["handler"] = "NovoLote", ["item"] = item.ToString("D") });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, Guid? rascunhoRecebimento, Guid? loteCriado, CancellationToken ct)
    {
        View = await service.ReceivingFormAsync(id, ct);
        if (!CanReceive) return LocalRedirect(Back);
        if (rascunhoRecebimento.HasValue)
        {
            var draft = FindDraft(drafts, access, rascunhoRecebimento);
            if (draft.Purchase != id) throw new MissingRecord();
            if (draft.Fields.Version != View.Purchase.Version) throw new ConcurrentEdit("A compra mudou enquanto o lote era cadastrado.");
            Input = new() { Operation = draft.Fields.Operation, Version = draft.Fields.Version, Day = draft.Fields.Day,
                Reference = draft.Fields.Reference, Items = draft.Fields.Items.Select(row => new ItemFields
                { Item = row.Item, Lot = row.Item == draft.Item && loteCriado.HasValue ? loteCriado : row.Lot, Quantity = row.Quantity }).ToList() };
            if (loteCriado.HasValue && !View.Choices.GetValueOrDefault(draft.Item, []).Any(row => row.Id == loteCriado))
                throw new MissingRecord();
        }
        RebuildRows();
        return Page();
    }

    public async Task<IActionResult> OnPostNovoLoteAsync([FromRoute] Guid id, Guid item, CancellationToken ct)
    {
        if (Input.Items.Count > SstPpe.MaximumPurchaseLines || Input.Reference?.Length > 100) throw new Tonni.Application.InvalidData("Confira os dados do recebimento.");
        await service.PurchaseLotSourceAsync(id, item, Input.Version, false, ct);
        View = await service.ReceivingFormAsync(id, ct);
        if (Input.Version != View.Purchase.Version) throw new ConcurrentEdit("A compra mudou. Atualize a página antes de cadastrar o lote.");
        RebuildRows();
        var token = drafts.Save(access, new SstPpeReceivingDraft(id, item, FormPath, Input), 4096 + 160 * Input.Items.Count);
        return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/epis/estoque/novo", "rascunhoRecebimento", token.ToString("D")));
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        service.RequirePurchases();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o documento, a data e as quantidades do recebimento.");
            var items = Input.Items.Where(item => item.Quantity.GetValueOrDefault() != 0 || item.Lot.HasValue)
                .Select(item => new SstPpeReceiptLineInput(item.Item, item.Lot.GetValueOrDefault(), item.Quantity.GetValueOrDefault())).ToArray();
            var receipt = await service.ReceivePurchaseAsync(id, new(Input.Operation, Input.Version, Input.Day, Input.Reference, items), ct);
            TempData["RegistroSalvo"] = "Recebimento registrado e estoque atualizado.";
            return LocalRedirect(Link($"/{id:D}/recebimentos/{receipt:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            View = await service.ReceivingFormAsync(id, ct);
            RebuildRows();
            return FormError(error.Message);
        }
    }

    private void RebuildRows()
    {
        Input.Version = View.Purchase.Version;
        var posted = Input.Items.GroupBy(row => row.Item).ToDictionary(group => group.Key, group => group.First());
        Input.Items = View.Purchase.Items.Where(row => row.Received < row.Quantity)
            .Select(row => posted.GetValueOrDefault(row.Id) ?? new ItemFields { Item = row.Id }).ToList();
    }

    internal static SstPpeReceivingDraft FindDraft(LocalFormDrafts drafts, Access access, Guid? id) =>
        drafts.Read<SstPpeReceivingDraft>(access, id) ?? throw new Tonni.Application.InvalidData("O rascunho do recebimento expirou. Abra a compra e tente novamente.");

    internal static string ResumeDraft(SstPpeReceivingDraft draft, Guid token, Guid? created = null) => QueryHelpers.AddQueryString(draft.Form,
        new Dictionary<string, string?> { ["rascunhoRecebimento"] = token.ToString("D"), ["loteCriado"] = created?.ToString("D") });
}
