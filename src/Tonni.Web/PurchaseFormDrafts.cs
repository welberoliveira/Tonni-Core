using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web;

internal enum PurchaseDraftDestination { Supplier, Material }

internal sealed record PurchaseFormDraft(string Form, Guid? Purchase, int Version, PurchaseDraftDestination Destination, Guid Token,
    Dictionary<string, string> Values, int ItemCount)
{
    internal string Return(Guid? created = null) => QueryHelpers.AddQueryString(Form, new Dictionary<string, string?>
    {
        ["rascunhoCompra"] = Token.ToString("D"),
        [Destination == PurchaseDraftDestination.Supplier ? "fornecedorCriado" : "materialCriado"] = created?.ToString("D")
    });
}

public sealed class PurchaseFormDrafts(LocalFormDrafts store, Access access, Product product, TonniDb db, WaterPurchasing water,
    WorkshopPurchasing workshop, WorkshopInventory stock, RentalPurchasing rental)
{
    private const string MissingDraft = "O rascunho da compra expirou. Abra o formulário da compra e tente novamente.";
    private static readonly HashSet<string> WorkshopFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "SupplierId", "OrderedOn", "ExpectedOn", "Items", "Total", "Freight", "Payment", "Version"
    };

    internal string Start(HttpRequest request, string form, Guid? purchase, int version, IFormCollection fields, int itemCount = 0,
        PurchaseDraftDestination destination = PurchaseDraftDestination.Supplier)
    {
        var values = fields.Where(row => product.Slug == "extintores" ? WorkshopFields.Contains(row.Key)
            : row.Key.StartsWith("Input.", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(row => row.Key, row => row.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var size = values.Sum(row => (long)row.Key.Length + row.Value.Length) + form.Length;
        if (size > 24_000 || itemCount > RentalPurchasing.MaximumItems)
            throw new InvalidData("Confira o tamanho dos campos e a quantidade de itens da compra.");
        var path = (product.Slug, destination) switch
        {
            ("agua-e-gas", PurchaseDraftDestination.Supplier) => "/compras/fornecedores/novo",
            ("extintores" or "locacao", PurchaseDraftDestination.Supplier) => "/fornecedores/novo",
            ("extintores", PurchaseDraftDestination.Material) => "/estoque/novo",
            _ => throw new MissingRecord()
        };
        var token = store.Save(access, new PurchaseFormDraft(form, purchase, version, destination, Guid.Empty, values, itemCount), 4096 + 2 * size);
        return QueryHelpers.AddQueryString(request.PathBase + path, "rascunhoCompra", token.ToString("D"));
    }

    private PurchaseFormDraft Find(Guid token) =>
        store.Read<PurchaseFormDraft>(access, token) is { } draft ? draft with { Token = token } : throw new InvalidData(MissingDraft);

    internal PurchaseFormDraft Restore(ModelStateDictionary fields, Guid token, Guid? purchase, int currentVersion,
        Guid? supplier, string supplierField, bool supplierAvailable)
    {
        var draft = Find(token);
        if (draft.Purchase != purchase) throw new MissingRecord();
        if (draft.Version != currentVersion) throw new ConcurrentEdit();
        if (supplier.HasValue)
        {
            if (draft.Destination != PurchaseDraftDestination.Supplier) throw new MissingRecord();
            if (!supplierAvailable) throw new InvalidData("Selecione um fornecedor ativo da filial.");
        }
        foreach (var (field, value) in draft.Values) fields.SetModelValue(field, value, value);
        if (supplier.HasValue) fields.SetModelValue(supplierField, supplier.Value.ToString("D"), supplier.Value.ToString("D"));
        return draft;
    }

    internal async Task<PurchaseFormDraft> SourceAsync(Guid token, PurchaseDraftDestination destination, bool saving, CancellationToken ct)
    {
        var draft = Find(token);
        if (draft.Destination != destination) throw new MissingRecord();
        if (saving && draft.Purchase.HasValue && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct))
            throw new MissingRecord();
        var current = product.Slug switch
        {
            "agua-e-gas" => await WaterVersionAsync(draft.Purchase, ct),
            "extintores" => await WorkshopVersionAsync(draft.Purchase, ct),
            "locacao" => await RentalVersionAsync(draft.Purchase, ct),
            _ => throw new MissingRecord()
        };
        if (draft.Version != current) throw new ConcurrentEdit();
        return draft;
    }

    private async Task<int> WaterVersionAsync(Guid? purchase, CancellationToken ct)
    {
        water.Require(manage: true);
        if (purchase is not Guid id) return 0;
        var row = await water.PurchaseAsync(id, ct);
        if (row.Status != WaterPurchasing.Pending) throw new ConcurrentEdit();
        return row.Purchase.Version;
    }

    private async Task<int> WorkshopVersionAsync(Guid? purchase, CancellationToken ct)
    {
        stock.Require(manage: true);
        if (purchase is not Guid id) return 0;
        var row = await workshop.GetAsync(id, ct);
        if (row.Header.Status != WorkshopPurchasing.Pending) throw new ConcurrentEdit();
        return row.Header.Version;
    }

    private async Task<int> RentalVersionAsync(Guid? purchase, CancellationToken ct)
    {
        rental.Require(manage: true);
        if (purchase is not Guid id) return 0;
        var row = await rental.GetAsync(id, ct);
        if (row.Purchase.Status != RentalPurchasing.Draft) throw new ConcurrentEdit();
        return row.Purchase.Version;
    }
}
