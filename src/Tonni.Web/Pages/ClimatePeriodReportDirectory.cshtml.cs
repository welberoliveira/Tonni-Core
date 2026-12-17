using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimatePeriodReportDirectoryModel(ClimatePeriodReports reports, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int PageSize { get; set; } = ClimatePeriodReports.DefaultSize;
    public ClimatePeriodReportList Listing { get; private set; } = new([], 0, 1, ClimatePeriodReports.DefaultSize);
    public string ListingPath => Request.PathBase + ClimatePeriodReports.Path;
    public bool MaySettings => access.CanReadSettings("climatizacao", companyOnly: true);
    public bool MayRegister => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    public string Link(bool archived, int page = 1) => QueryHelpers.AddQueryString(ListingPath, new Dictionary<string, string?>
    {
        ["q"] = Search, ["arquivados"] = archived ? "true" : null,
        ["p"] = page > 1 ? page.ToString() : null, ["tamanho"] = PageSize.ToString()
    });

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos relatórios.");
            await LoadAsync(ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnGetExemploAsync(CancellationToken ct)
    {
        Response.Headers.ContentDisposition = "inline";
        return File(await reports.ExampleAsync(ct), "application/pdf");
    }

    public async Task<IActionResult> OnPostArquivarAsync(string[] selecionados, CancellationToken ct)
    {
        try
        {
            var selection = selecionados.Select(Parse).ToArray();
            await reports.ArchiveAsync(new(selection, !Archived), ct);
            TempData["RegistroSalvo"] = Archived ? "Relatórios restaurados." : "Relatórios arquivados.";
            return LocalRedirect(Link(Archived, PageNumber ?? 1));
        }
        catch (InvalidData error)
        {
            await LoadAsync(ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }

    private async Task LoadAsync(CancellationToken ct) => Listing = await reports.ListAsync(Search, Archived, PageNumber ?? 1, PageSize, ct);

    private static ClimatePeriodReportSelection Parse(string text)
    {
        var parts = text.Split(':');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var key) || !int.TryParse(parts[1], out var version))
            throw new InvalidData("Confira os relatórios selecionados.");
        return new(key, version);
    }
}
