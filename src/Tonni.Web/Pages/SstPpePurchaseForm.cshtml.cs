using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpePurchaseFormModel(SstPpe service) : SstPpePurchasePage
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public string? Supplier { get; set; }
        public string? Reference { get; set; }
        public DateOnly? OrderedOn { get; set; }
        public DateOnly? ExpectedOn { get; set; }
        public string? Notes { get; set; }
        public List<ItemFields> Items { get; set; } = [];
    }
    public sealed class ItemFields
    {
        public string? Equipment { get; set; }
        public string? Approval { get; set; }
        public int Quantity { get; set; } = 1;
        public string? UnitPrice { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public string Back => Link(Id.HasValue ? $"/{Id:D}" : "");
    public string FormPath => Link(Id.HasValue ? $"/{Id:D}/editar" : "/nova");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequirePurchases();
        Id = id;
        if (id is Guid key)
        {
            var row = await service.PurchaseAsync(key, ct);
            if (row.Header.Status != SstPpe.PurchaseOpen) return LocalRedirect(Back);
            Input = new() { Supplier = row.Header.Supplier, Reference = row.Header.Reference, OrderedOn = row.Header.OrderedOn,
                ExpectedOn = row.Header.ExpectedOn, Notes = row.Notes, Version = row.Version,
                Items = row.Items.Select(item => new ItemFields { Equipment = item.Equipment, Approval = item.Approval,
                    Quantity = item.Quantity, UnitPrice = WorkshopPayableFormModel.UiAmount(item.UnitPrice) }).ToList() };
        }
        else Input = new() { OrderedOn = SstPpe.Today, Items = [new()] };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequirePurchases();
        Id = id;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira as datas, valores e itens da compra.");
            var lines = Input.Items.Select(item => new SstPpePurchaseLineInput(item.Equipment, item.Approval, item.Quantity, Amount(item.UnitPrice))).ToArray();
            var saved = await service.SavePurchaseAsync(id, new(Input.Operation, Input.Version, Input.Supplier, Input.Reference,
                Input.OrderedOn, Input.ExpectedOn, Input.Notes, lines), ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Compra atualizada." : "Compra cadastrada.";
            return LocalRedirect(Link($"/{saved:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            if (Input.Items.Count == 0) Input.Items.Add(new());
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    private static decimal Amount(string? value) => decimal.TryParse(value?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
        CultureInfo.InvariantCulture, out var amount) ? amount : throw new Tonni.Application.InvalidData("Informe o preço unitário de cada item.");
}
