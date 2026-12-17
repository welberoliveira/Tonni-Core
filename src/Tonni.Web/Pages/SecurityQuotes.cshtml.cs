using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SecurityQuotePageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "unidade")] public Guid? SiteFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public string Root => $"{Request.PathBase}/orcamentos";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root + suffix,
        new Dictionary<string, string?> { ["unidade"] = SiteFilter?.ToString("D"), ["situacao"] = Status, ["q"] = Search,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null, ["handler"] = handler });
}

public sealed class SecurityQuotesModel(SecurityQuotes service, SecurityOperations operations) : SecurityQuotePageModel
{
    [BindProperty] public SecurityQuoteConversion Conversion { get; set; } = new(Guid.Empty, 0, null, default);
    [BindProperty] public string? DecisionNote { get; set; }
    public SecurityQuotePage? Results { get; private set; }
    public SecurityQuoteView? Detail { get; private set; }
    public SecurityQuoteConversionPreview? Preview { get; private set; }
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros dos orçamentos.");
        if (id.HasValue)
        {
            await LoadAsync(id.Value, ct);
            Conversion = new(Guid.NewGuid(), Detail!.Quote.Version, null, SecurityQuotes.Today);
        }
        else
        {
            Results = await service.ListAsync(Search, SiteFilter, Status, Index, ct);
            Sites = await operations.SiteOptionsAsync(ct);
        }
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var file = await service.PdfAsync(id, ct);
        return File(file.Bytes, "application/pdf", file.Name);
    }

    public Task<IActionResult> OnPostDecidirAsync([FromRoute] Guid id, int version, string? decision, CancellationToken ct) =>
        ApplyAsync(id, async () =>
        {
            await service.DecideAsync(id, new(version, decision, DecisionNote), ct);
            TempData["RegistroSalvo"] = "Decisão registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }, ct);

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await LoadAsync(id, ct);
        Preview = await service.PreviewConversionAsync(id, Conversion, ct);
        return Page();
    }, ct);

    public Task<IActionResult> OnPostConverterAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        var order = await service.ConvertAsync(id, Conversion, ct);
        TempData["RegistroSalvo"] = "Ordem gerada a partir do orçamento.";
        return LocalRedirect($"{Request.PathBase}/ordens/{order:D}");
    }, ct);

    private async Task<IActionResult> ApplyAsync(Guid id, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da operação.");
            return await action();
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(id, ct);
            if (Conversion.Operation == Guid.Empty) Conversion = new(Guid.NewGuid(), Detail!.Quote.Version, null, SecurityQuotes.Today);
            return FormError(error.Message);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await service.GetAsync(id, ct);
        if (Detail.Quote.Status == SecurityQuotes.Approved) Technicians = await service.TechniciansAsync(ct);
    }
}
