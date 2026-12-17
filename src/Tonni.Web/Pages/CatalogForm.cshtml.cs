using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class CatalogFormModel(CatalogService catalog, Access access, Product product, RentalAssets rental, ExtinguisherAssets extinguishers,
    CompanyService company) : RecordForm
{
    public CatalogDefinition Definition => catalog.Definition;
    public CatalogRow? Item { get; private set; }
    public int Version { get; private set; }
    public string? Code { get; private set; }
    public string? Name { get; private set; }
    public string? Detail { get; private set; }
    public string? Balance { get; private set; }
    public string? Price { get; private set; }
    public bool IsRental => product.Slug == "locacao";
    public bool IsExtinguisher => product.Slug == "extintores";
    public bool IsWaterProduct => product.Slug == "agua-e-gas";
    [BindProperty] public string? ProductCategory { get; set; }
    [BindProperty] public string? Packaging { get; set; }
    [BindProperty] public string? ProductCapacity { get; set; }
    [BindProperty] public int? MinimumStock { get; set; }
    public IReadOnlyList<ClientOption> AssetClients { get; private set; } = [];
    public ExtinguisherAssetRow? Extinguisher { get; private set; }
    [BindProperty] public Guid? AssetClient { get; set; }
    [BindProperty] public string? Agent { get; set; }
    [BindProperty] public string? FireClass { get; set; }
    [BindProperty] public string? SealNumber { get; set; }
    [BindProperty] public string? Capacity { get; set; }
    [BindProperty] public string? Manufacturer { get; set; }
    [BindProperty] public DateOnly? InitialReview { get; set; }
    [BindProperty] public string? QrReference { get; set; }
    [BindProperty] public string? TechnicalNotes { get; set; }
    public bool MayEditFees => IsRental && rental.MayEditFees;
    public IReadOnlyList<string> RentalCategories { get; private set; } = [];
    public bool HasPhoto { get; private set; }
    [BindProperty] public string? AssetCategory { get; set; }
    [BindProperty] public int Quantity { get; set; } = 1;
    [BindProperty] public string? AdditionalCodes { get; set; }
    [BindProperty] public IFormFile? Photo { get; set; }
    [BindProperty] public bool RemovePhoto { get; set; }
    [BindProperty] public string? DamageFee { get; set; }
    [BindProperty] public string? CleaningFee { get; set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Require();
        if (product.Slug == "energia-solar")
            return LocalRedirect(Request.PathBase + (id.HasValue ? $"/unidades/{id.Value:D}/editar" : "/unidades/novo"));
        if (IsExtinguisher) AssetClients = await company.OperationClientsAsync(ct);
        if (IsRental) RentalCategories = await rental.CategoriesAsync(ct);
        if (id is null) return Page();
        await LoadAsync(id.Value, ct);
        var item = Item!;
        if (!item.Active) return RedirectToPage("/Catalog", new { id, q = Search, p = PageNumber, arquivados = true });
        Version = item.Version;
        Code = item.Code;
        Name = item.Name;
        Detail = item.Detail;
        Balance = item.Balance?.ToString(CultureInfo.InvariantCulture);
        Price = item.Price?.ToString(CultureInfo.InvariantCulture);
        if (IsWaterProduct)
        {
            Price = item.Price?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            ProductCategory = item.Category;
            Packaging = item.Packaging;
            ProductCapacity = item.Capacity;
            MinimumStock = item.MinimumStock;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, int version, string? code, string? name,
        string? detail, string? balance, string? price, CancellationToken ct)
    {
        Require();
        if (IsExtinguisher) AssetClients = await company.OperationClientsAsync(ct);
        if (IsRental) RentalCategories = await rental.CategoriesAsync(ct);
        if (id.HasValue) await LoadAsync(id.Value, ct);
        Version = version;
        Code = Item?.Code ?? code;
        Name = name;
        Detail = detail;
        Balance = balance;
        Price = price;
        int? units = int.TryParse(balance, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : null;
        var amount = CatalogModel.ParsePrice(price);
        try
        {
            if (IsExtinguisher && Request.Form.ContainsKey(nameof(AssetClient)))
            {
                if (!ModelState.IsValid) return FormError("Confira os campos do extintor, incluindo a data da próxima revisão.");
                var key = await extinguishers.SaveAsync(id, new(Code ?? "", AssetClient ?? Guid.Empty, Detail, Agent, Capacity, Manufacturer,
                    InitialReview, QrReference, TechnicalNotes, Version,
                    Request.Form.ContainsKey(nameof(FireClass)) ? FireClass ?? "" : null,
                    Request.Form.ContainsKey(nameof(SealNumber)) ? SealNumber ?? "" : null), ct);
                return Saved("/Catalog", key, id.HasValue ? "Ficha do extintor atualizada." : "Extintor cadastrado.");
            }
            if (IsRental)
            {
                if (!ModelState.IsValid) return FormError("Confira a quantidade e os campos informados.");
                await using var stream = Photo?.OpenReadStream();
                var image = Photo is null || stream is null ? null : new Upload(Photo.FileName, stream, Photo.Length);
                var hasFees = Request.Form.ContainsKey(nameof(DamageFee)) || Request.Form.ContainsKey(nameof(CleaningFee));
                var fees = hasFees ? new RentalFeeSchedule(ParseFee(DamageFee), ParseFee(CleaningFee)) : null;
                var ids = await rental.SaveAsync(id, new(Code ?? "", Name ?? "", AssetCategory, Detail, Quantity, Version,
                    AdditionalCodes, RemovePhoto, fees), image, ct);
                var notice = ids.Length > 1 ? $"{ids.Length} unidades cadastradas." : id.HasValue ? "Alterações salvas." : "Equipamento cadastrado.";
                return Saved("/Catalog", ids[0], notice);
            }
            WaterProductInput? waterProduct = null;
            if (IsWaterProduct)
            {
                if (!ModelState.IsValid) return FormError("Confira o estoque mínimo e os campos do produto.");
                waterProduct = new(ProductCategory, Packaging, ProductCapacity, MinimumStock);
            }
            if (id is null)
            {
                var key = await catalog.CreateAsync(new(code ?? "", name ?? "", detail, units, amount, waterProduct), ct);
                return Saved("/Catalog", key, IsWaterProduct ? "Produto cadastrado." : "Cadastro salvo.");
            }
            await catalog.EditAsync(id.Value, new(name ?? "", detail, units, amount, Version, waterProduct), ct);
            return Saved("/Catalog", id.Value, IsWaterProduct ? "Ficha do produto atualizada." : "Alterações salvas.");
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        if (IsRental)
        {
            var asset = await rental.GetAsync(id, ct);
            Item = asset.Item;
            HasPhoto = asset.HasPhoto;
            if (HttpMethods.IsGet(Request.Method))
            {
                AssetCategory = asset.Category;
                DamageFee = asset.Fees?.Damage.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
                CleaningFee = asset.Fees?.Cleaning.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
            }
        }
        else if (IsExtinguisher)
        {
            var asset = await extinguishers.FindAsync(id, ct);
            Extinguisher = asset;
            Item = CatalogModel.AsCatalog(asset);
            if (HttpMethods.IsGet(Request.Method))
            {
                AssetClient = asset.ClientUnitId;
                Agent = asset.Agent;
                Capacity = asset.Capacity;
                FireClass = asset.FireClass;
                SealNumber = asset.SealNumber;
                Manufacturer = asset.Manufacturer;
                InitialReview = asset.InitialReview;
                QrReference = asset.QrReference;
                TechnicalNotes = asset.Notes;
            }
        }
        else Item = await catalog.GetAsync(id, ct);
    }

    private static decimal ParseFee(string? value) => string.IsNullOrWhiteSpace(value) ? 0
        : CatalogModel.ParsePrice(value.Trim()) ?? throw new Tonni.Application.InvalidData("Informe um valor válido para cada indenização.");

    private void Require()
    {
        if (product.Slug == "climatizacao") ClimatePermissions.RequireAssets(access.Unit, manage: true);
        else access.Require(Permission.Operations);
        if (Definition.Stock) access.Require(Permission.Finance);
    }
}
