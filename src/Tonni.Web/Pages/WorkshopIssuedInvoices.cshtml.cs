using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopIssuedInvoicesModel(FiscalDocuments fiscal) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Through { get; set; }
    public WorkshopIssuedInvoicePage Results { get; private set; } = null!;

    public bool IsGoods => Results.Type == "nfe";
    public string Title => IsGoods ? FiscalDocuments.WorkshopNfeTitle : FiscalDocuments.WorkshopNfseTitle;
    public string FiscalRoot => Request.PathBase + "/fiscal";
    public string Root => Request.PathBase + (IsGoods ? FiscalDocuments.WorkshopNfePath : FiscalDocuments.WorkshopNfsePath);
    public string GoodsPath => Request.PathBase + FiscalDocuments.WorkshopNfePath;
    public string ServicesPath => Request.PathBase + FiscalDocuments.WorkshopNfsePath;
    public string NewDocument => QueryHelpers.AddQueryString(FiscalRoot + "/novo", "tipo", IsGoods ? FiscalDocuments.Goods : FiscalDocuments.Services);
    public bool MayIssue => fiscal.MayIssue;
    public static string? DateInput(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Link(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["q"] = Search, ["inicio"] = DateInput(From), ["fim"] = DateInput(Through),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });

    public string Document(WorkshopIssuedInvoice note) => QueryHelpers.AddQueryString($"{FiscalRoot}/{note.Draft:D}", "voltarNotas", Link(Results.Page));
    public string Xml(WorkshopIssuedInvoice note) => $"{FiscalRoot}/{note.Draft:D}?handler={(IsGoods ? "XmlNfe" : "Xml")}&envio={note.Submission:D}";

    public async Task OnGetAsync([FromRoute] string? tipo, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o período das notas fiscais.");
        Response.Headers.CacheControl = "no-store";
        Results = await fiscal.WorkshopIssuedAsync(tipo, Search, From, Through, PageNumber ?? 1, ct);
    }
}
