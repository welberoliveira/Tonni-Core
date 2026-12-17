using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePortalFields
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public Guid Client { get; set; }
    public Guid Place { get; set; }
    public string? Document { get; set; }
    public DateOnly? ExpiresOn { get; set; } = ClimatePortal.Today.AddDays(15);
    public int Version { get; set; }
}

public sealed class ClimatePortalFormModel(ClimatePortal service, ProductSession session) : RecordForm
{
    [BindProperty] public ClimatePortalFields Input { get; set; } = new();
    [BindProperty] public string? DocumentSearch { get; set; }
    [BindProperty] public string? SourceDocument { get; set; }
    public Guid? Id { get; private set; }
    public ClimatePortalRow? Detail { get; private set; }
    public ClimatePortalPreview? Preview { get; private set; }
    public string? Link { get; private set; }
    public Guid? CreatedId { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public IReadOnlyList<ClimatePortalPlace> Places { get; private set; } = [];
    public IReadOnlyList<ClimatePortalDocument> Documents { get; private set; } = [];
    public string Back => $"{Request.PathBase}{ClimatePortal.Path}" + (Id.HasValue ? $"/{Id:D}" : "");
    public string FormAddress => $"{Request.PathBase}{ClimatePortal.Path}" + (Id.HasValue ? $"/{Id:D}/editar" : "/novo");
    public string Minimum => ClimatePortal.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? cliente, Guid? local, string? origem, Guid? documento, CancellationToken ct)
    {
        service.Require();
        Id = id;
        if (id is Guid key)
        {
            var row = Detail = await service.ReadAsync(key, ct);
            if (row.Status != ClimatePortal.Active || row.QuoteId.HasValue && !service.MayManageQuoteLinks) return LocalRedirect(Back);
            Input = new() { Client = row.ClientId, Place = row.PlaceId, Document = Value(row.Origin, row.SourceId),
                Version = row.Version, ExpiresOn = row.ExpiresOn };
        }
        else
        {
            Input.Client = cliente.GetValueOrDefault();
            Input.Place = local.GetValueOrDefault();
            if (origem is not null && documento is Guid doc)
            {
                var source = await service.OriginAsync(origem, doc, ct);
                Input.Client = source.Client;
                Input.Place = source.Place.GetValueOrDefault();
                SourceDocument = Input.Document = Value(source.Origin, source.Document);
                if (source.MaximumExpiry is DateOnly expires && Input.ExpiresOn > expires) Input.ExpiresOn = expires;
            }
        }
        await LoadChoicesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostDocumentosAsync(CancellationToken ct)
    {
        service.Require();
        await LoadChoicesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            Preview = await service.PreviewAsync(id, FormInput(), ct);
            await OpenFormAsync(ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await OpenFormAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OpenFormAsync(ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Id = id;
        try
        {
            var result = await service.SaveAsync(id, FormInput(), ct);
            if (result is null) return Saved("/ClimatePortalDirectory", id!.Value, "Validade atualizada.");
            CreatedId = result.Id;
            Link = Address(session, Request, result.Secret);
            Preview = (await service.ReadAsync(result.Id, ct)).Preview;
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await OpenFormAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await OpenFormAsync(ct); return FormError(error.Message, 409); }
    }

    private ClimatePortalInput FormInput()
    {
        var doc = Parse(Input.Document);
        if (!ModelState.IsValid || doc.Id is not Guid id || !Input.ExpiresOn.HasValue)
            throw new Tonni.Application.InvalidData("Confira o cliente, o local, o documento e a validade.");
        return new(Input.Operation, Input.Client, Input.Place, doc.Origin, id, Input.ExpiresOn.Value, Input.Version);
    }

    private async Task OpenFormAsync(CancellationToken ct)
    {
        if (Id is Guid id) Detail = await service.ReadAsync(id, ct);
        else await LoadChoicesAsync(ct);
    }

    private async Task LoadChoicesAsync(CancellationToken ct)
    {
        if (Id.HasValue) return;
        Clients = await service.ClientsAsync(ct);
        if (Input.Client == Guid.Empty) return;
        Places = await service.PlacesAsync(Input.Client, ct);
        if (Input.Place == Guid.Empty) return;
        if (!Places.Any(place => place.Id == Input.Place))
        {
            Input.Place = Guid.Empty;
            ModelState.Remove("Input.Place");
            return;
        }
        var selected = string.IsNullOrEmpty(Input.Document) ? SourceDocument : Input.Document;
        var doc = Parse(selected);
        Documents = await service.DocumentsAsync(Input.Client, Input.Place, DocumentSearch, doc.Origin, doc.Id, ct);
        if (doc.Id.HasValue && Documents.Any(document => document.Id == doc.Id && document.Origin == doc.Origin))
        {
            Input.Document = selected;
            ModelState.Remove("Input.Document");
        }
    }

    public static string Value(string origin, Guid document) => $"{origin}:{document:D}";
    private static (string? Origin, Guid? Id) Parse(string? key)
    {
        var parts = key?.Split(':', 2);
        return parts is { Length: 2 } && parts[0] is ClimatePortal.StageOrigin or ClimatePortal.QuoteOrigin or ClimatePortal.WarrantyOrigin or ClimatePortal.SitePmocOrigin
            && Guid.TryParseExact(parts[1], "D", out var id)
            ? (parts[0], id) : (null, null);
    }

    internal static string Address(ProductSession session, HttpRequest request, string secret) =>
        $"{session.PublicOrigin?.TrimEnd('/')}{request.PathBase}{ClimatePortal.PublicPath}#acesso={secret}";
}
