using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateFiscalInvoicesPageModel(FiscalDocuments fiscal) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? Through { get; set; }

    public ClimateFiscalInvoicePage Results { get; private set; } = new([], 0, 1, 1);
    public string Root => Request.PathBase + FiscalDocuments.ClimateInvoicesPath;
    public string FiscalRoot => Request.PathBase + "/fiscal";

    public string Link(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?>
    {
        ["q"] = Search,
        ["inicio"] = DateInput(From),
        ["fim"] = DateInput(Through),
        ["p"] = page > 1 ? page.ToString(CultureInfo.InvariantCulture) : null
    });
    public string Document(ClimateFiscalInvoice note) => QueryHelpers.AddQueryString($"{FiscalRoot}/{note.Draft:D}",
        "voltarNotas", Link(Results.Page));
    public string Xml(ClimateFiscalInvoice note) => $"{FiscalRoot}/{note.Draft:D}?handler=Xml&envio={note.Submission:D}";
    public static string? DateInput(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o período das notas fiscais.");
        Results = await fiscal.ClimateInvoicesAsync(Search, From, Through, PageNumber ?? 1, ct);
    }
}
