using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstErgonomicDirectoryModel(SstErgonomics service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    public string? FromValue => From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string? ToValue => To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Root => $"{Request.PathBase}/ergonomia";
    public bool Administrator => service.Administrator;
    public bool MayExport => service.MayExport;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 5000);
    public SstErgonomicPage? Results { get; private set; }
    public SstErgonomicDetail? Detail { get; private set; }
    public SstErgonomicPreview? Preview { get; private set; }
    public IReadOnlyList<SstErgonomicScope> Scopes { get; private set; } = [];

    public string ListLink(string? status = null, int? page = null, string? handler = null) => QueryHelpers.AddQueryString(Root,
        new Dictionary<string, string?> { ["q"] = Search, ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Site?.ToString("D"),
            ["ghe"] = Group?.ToString("D"), ["tipo"] = Kind, ["situacao"] = status ?? Status, ["de"] = FromValue, ["ate"] = ToValue,
            ["p"] = page?.ToString(CultureInfo.InvariantCulture), ["handler"] = handler });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid current) Detail = await service.DetailAsync(current, ct);
        else
        {
            var filter = Filter();
            Scopes = await service.ScopeOptionsAsync(Group, ct);
            Results = await service.ListAsync(filter, CurrentPage, ct);
        }
        return Page();
    }

    public Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        Detail = await service.DetailAsync(id, ct);
        Preview = await service.PreviewAsync(id, ct);
        return Page();
    }, ct);

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromQuery] int? revisao, [FromQuery] bool? word, string? fingerprint, CancellationToken ct) =>
        Download(await service.ExportAsync(id, revisao, word == true, ct, fingerprint));

    public async Task<IActionResult> OnGetRelatorioAsync(CancellationToken ct) => Download(await service.DashboardPdfAsync(Filter(), ct));

    public Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, SstErgonomicPublication input, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await service.PublishAsync(id, input, ct);
        return Saved(id, "Revisão publicada.");
    }, ct);

    public Task<IActionResult> OnPostVincularAsync([FromRoute] Guid id, SstErgonomicRiskAction input, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await service.LinkRiskAsync(id, input, ct);
        return Saved(id, "Fator vinculado ao inventário.", "#inventario-acoes");
    }, ct);

    public Task<IActionResult> OnPostRegistrarArquivoAsync([FromRoute] Guid id, int revisao, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await service.RegisterArchiveAsync(id, revisao, ct);
        return Saved(id, "Revisão registrada no Arquivo Digital.", "#historico-revisoes");
    }, ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await service.SetActiveAsync(id, version, active, ct);
        return Saved(id, active ? "Avaliação restaurada." : "Avaliação arquivada.");
    }, ct);

    private IActionResult Saved(Guid id, string message, string suffix = "")
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect($"{Root}/{id:D}{suffix}");
    }

    private async Task<IActionResult> ApplyAsync(Guid id, Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da operação.");
            return await action();
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail ??= await service.DetailAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private SstErgonomicFilter Filter()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros e as datas do período.");
        return new(Search, Employer, Site, Group, Kind, Status, From, To);
    }

    private FileContentResult Download(SstPreventionFile file) => File(file.Content, file.MediaType, file.Name);
}
