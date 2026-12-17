using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed class SstCipaDirectoryModel(SstCipa service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public string? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "empregador")] public Guid? Employer { get; set; }
    [BindProperty(SupportsGet = true, Name = "estabelecimento")] public Guid? Establishment { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnToCandidates { get; set; }
    public string? CandidatesBack => LocalReturn(ReturnToCandidates, SstCipa.CandidatePath);
    public string Root => $"{Request.PathBase}/cipa";
    public string PathFor(Guid id) => $"{Root}/{id:D}";
    public bool MayManage => service.IsAdministrator;
    public bool MayExport => service.MayExport;
    public DateOnly Today => service.Today;
    public int CurrentPage => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public SstCipaRead? Detail { get; private set; }
    public SstCipaResult? Preview { get; private set; }
    public SstCipaRow[] Rows { get; private set; } = [];
    public SstCipaSite[] Sites { get; private set; } = [];
    public bool HasNext { get; private set; }

    public string LinkPage(int page) => QueryHelpers.AddQueryString(Root, new Dictionary<string, string?> { ["q"] = Search, ["trabalhador"] = Worker,
        ["empregador"] = Employer?.ToString("D"), ["estabelecimento"] = Establishment?.ToString("D"), ["situacao"] = Status,
        ["arquivados"] = Archived ? "true" : null, ["p"] = page.ToString(CultureInfo.InvariantCulture) });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        RequireInput();
        if (id is Guid current) Detail = await service.DetailAsync(current, ct);
        else
        {
            Sites = await service.SitesAsync(true, ct);
            (Rows, HasNext) = await service.ListAsync(new(Search, Worker, Employer, Establishment, Status, Archived), CurrentPage, ct);
        }
        return Page();
    }

    public Task<IActionResult> OnGetApurarAsync([FromRoute] Guid id, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        Preview = await service.PreviewCountAsync(id, ct);
        Detail = await service.DetailAsync(id, ct);
        return Page();
    }, ct);

    public async Task<IActionResult> OnGetDocumentoAsync([FromRoute] Guid id, string tipo, Guid? candidato, bool previa, CancellationToken ct)
    {
        RequireInput();
        return Download(await service.ExportAsync(id, tipo, candidato, previa, ct));
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct) =>
        Download(await service.FileAsync(id, arquivo, ct));

    public Task<IActionResult> OnPostAbrirAsync([FromRoute] Guid id, SstCipaAction input, CancellationToken ct) =>
        PostAsync(id, () => service.OpenRegistrationAsync(id, input, ct), "Inscrições abertas.", ct);
    public Task<IActionResult> OnPostInscreverAsync([FromRoute] Guid id, SstCipaRegistration input, CancellationToken ct) =>
        PostAsync(id, () => service.RegisterAsync(id, input, ct), "Candidatura registrada.", ct);
    public Task<IActionResult> OnPostRetirarAsync([FromRoute] Guid id, Guid candidato, SstCipaAction input, CancellationToken ct) =>
        PostAsync(id, () => service.WithdrawAsync(id, candidato, input, ct), "Candidatura retirada.", ct);
    public Task<IActionResult> OnPostPrepararAsync([FromRoute] Guid id, SstCipaAction input, CancellationToken ct) =>
        PostAsync(id, () => service.PrepareVotingAsync(id, input, ct), "Votação preparada.", ct);
    public Task<IActionResult> OnPostProximaAsync([FromRoute] Guid id, SstCipaAction input, CancellationToken ct) =>
        PostAsync(id, () => service.FinishRoundAsync(id, input, ct), "Dia de votação conferido.", ct);
    public Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, SstCipaCountInput input, CancellationToken ct) =>
        PostAsync(id, () => service.PublishCountAsync(id, input, ct), "Resultado publicado.", ct);
    public Task<IActionResult> OnPostMandatoAsync([FromRoute] Guid id, SstCipaTermInput input, CancellationToken ct) =>
        PostAsync(id, () => service.SetMandateAsync(id, input, ct), "Mandato registrado.", ct);
    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, SstCipaAction input, CancellationToken ct) =>
        PostAsync(id, () => service.CancelAsync(id, input, ct), "Ciclo cancelado.", ct);
    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool active, CancellationToken ct) =>
        PostAsync(id, () => service.SetActiveAsync(id, version, active, ct), active ? "Ciclo restaurado." : "Ciclo arquivado.", ct);
    public Task<IActionResult> OnPostCodigosAsync([FromRoute] Guid id, SstCipaAction input, CancellationToken ct) => ApplyAsync(id, async () =>
        Download(await service.IssueCodesAsync(id, input, ct)), ct);
    public Task<IActionResult> OnPostAnexarAsync([FromRoute] Guid id, Guid operacao, string? tipo, IFormFile? arquivo, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        if (arquivo is not { Length: > 0 }) throw new Tonni.Application.InvalidData("Selecione um documento para anexar.");
        await using var stream = arquivo.OpenReadStream();
        await service.AddFileAsync(id, operacao, tipo, new(arquivo.FileName, stream, arquivo.Length), ct);
        return Saved(id, "Documento anexado.");
    }, ct);

    private Task<IActionResult> PostAsync(Guid id, Func<Task> task, string message, CancellationToken ct) => ApplyAsync(id, async () =>
    {
        await task();
        return Saved(id, message);
    }, ct);

    private async Task<IActionResult> ApplyAsync(Guid id, Func<Task<IActionResult>> task, CancellationToken ct)
    {
        try
        {
            RequireInput();
            return await task();
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            Detail ??= await service.DetailAsync(id, ct);
            if (MayManage && Detail.Cycle.Active && Detail.Cycle.Status == SstCipa.Ready && Request.Query["handler"] == "Publicar")
                Preview = await service.PreviewCountAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private void RequireInput()
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da operação.");
    }

    private IActionResult Saved(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(PathFor(id));
    }

    private FileContentResult Download(SstPreventionFile file) => File(file.Content, file.MediaType, file.Name);
}
