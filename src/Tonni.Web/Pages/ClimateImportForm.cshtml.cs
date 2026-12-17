using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestFormLimits(MultipartBodyLengthLimit = ClimateMediaReader.UploadLimit, ValueLengthLimit = 2_000_000, ValueCountLimit = 2300)]
public sealed class ClimateImportFormModel(ClimateAssets assets, ClimateAssetImports imports) : RecordForm
{
    [BindProperty(SupportsGet = true)] public Guid? Cliente { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? Local { get; set; }
    [BindProperty(SupportsGet = true)] public Guid? Ambiente { get; set; }
    [BindProperty] public string? Tipo { get; set; } = ClimateAssetImports.Text;
    [BindProperty] public string? Origem { get; set; }
    [BindProperty] public string? Texto { get; set; }
    [BindProperty] public IFormFile? Arquivo { get; set; }
    [BindProperty] public string?[] Campos { get; set; } = [];
    [BindProperty] public int[] Linhas { get; set; } = [];
    [BindProperty] public string? Token { get; set; }
    [BindProperty] public bool Confirmado { get; set; }
    public ClimateImportPreview? Preview { get; private set; }
    public IReadOnlyList<ClimateChoice> Clients { get; private set; } = [];
    public string Root => Request.PathBase + ClimateAssetImports.Path;
    public bool IsAvailable(string kind) => imports.MediaReady(kind);
    private ClimateImportContext Contexto => new(Cliente, Local, Ambiente);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        return Page();
    }
    public IActionResult OnGetModelo()
    {
        assets.Require(manage: true);
        return File(ClimateAssetImports.Template(), "text/csv; charset=utf-8", "modelo-climatizacao.csv");
    }
    public Task<IActionResult> OnPostPreviaAsync(CancellationToken ct) => PrepareAsync(false, ct);
    public Task<IActionResult> OnPostRevisarAsync(CancellationToken ct) => PrepareAsync(true, ct);

    public async Task<IActionResult> OnPostConfirmarAsync(CancellationToken ct)
    {
        try
        {
            if (!Confirmado) throw new Tonni.Application.InvalidData("Confira e confirme a importação.");
            var result = await imports.ConfirmAsync(Token, ct);
            return LocalRedirect($"{Root}/historico/{result.Id:D}");
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadAsync(ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }
    private async Task<IActionResult> PrepareAsync(bool revision, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do material.");
            await using var stream = Arquivo?.OpenReadStream();
            var upload = Arquivo is { Length: > 0 } file && stream is not null ? new Upload(file.FileName, stream, file.Length) : null;
            Preview = revision ? await imports.PreviewFieldsAsync(Contexto, Tipo, Origem, Campos, Linhas, ct)
                : await imports.PreviewAsync(Contexto, Tipo, Origem, Texto, upload, false, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ExternalUnavailable error) { return FormError(error.Message, 503); }
    }
    private async Task LoadAsync(CancellationToken ct)
    {
        assets.Require(manage: true);
        Clients = await assets.ParentsAsync("locais", ct);
    }
}
