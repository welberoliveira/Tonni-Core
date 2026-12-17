using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstPpeSignatureFormModel(SstPpeSignatures service, ProductSession session) : RecordForm
{
    [BindProperty] public DateOnly? ExpiresOn { get; set; } = SstPpe.Today.AddDays(7);
    public SstPpeSigningHistory History { get; private set; } = null!;
    public string? ShareLink { get; private set; }
    public string FormPath { get; private set; } = "";
    public string Back { get; private set; } = "";
    public bool IsTerm { get; private set; }
    public string ContactPath => QueryHelpers.AddQueryString($"{Request.PathBase}/trabalhadores/{History.Worker:D}/contato-convocacao", "voltar", FormPath);

    public async Task OnGetAsync([FromRoute] string tipo, [FromRoute] Guid id, CancellationToken ct) => await LoadAsync(tipo, id, ct);

    public async Task<IActionResult> OnPostAsync([FromRoute] string tipo, [FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !ExpiresOn.HasValue) throw new Tonni.Application.InvalidData("Informe a validade do convite.");
            ShareLink = Address(session, Request, await service.CreateAsync(Kind(tipo), id, ExpiresOn.Value, ct));
            await LoadAsync(tipo, id, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(tipo, id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(tipo, id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] string tipo, [FromRoute] Guid id, Guid convite, int version, CancellationToken ct)
    {
        var kind = Kind(tipo);
        await service.RevokeAsync(kind, id, convite, version, ct);
        TempData["RegistroSalvo"] = "Convite revogado.";
        return LocalRedirect(kind == SstPpeSigningKind.WorkerTerm ? QueryHelpers.AddQueryString(Path(tipo, id), "voltar", WorkerBack(id)) : Path(tipo, id));
    }

    public async Task<IActionResult> OnGetDocumentoAsync([FromRoute] string tipo, [FromRoute] Guid id, CancellationToken ct)
    {
        if (Kind(tipo) != SstPpeSigningKind.WorkerTerm) throw new MissingRecord();
        var file = await service.PreviewWorkerTermAsync(id, ct);
        return File(file.Content, file.MediaType, file.Name);
    }

    internal static SstPpeSigningKind Kind(string type) => type switch
    {
        "kit" => SstPpeSigningKind.Kit,
        "entrega" => SstPpeSigningKind.Delivery,
        "termo" => SstPpeSigningKind.WorkerTerm,
        _ => throw new MissingRecord()
    };
    internal static string Address(ProductSession session, HttpRequest request, string secret) =>
        $"{session.PublicOrigin?.TrimEnd('/')}{request.PathBase}{SstPpeSignatures.PublicPath}#acesso={secret}";

    private string Path(string tipo, Guid id) => $"{Request.PathBase}/epis/assinaturas/{tipo}/{id:D}";
    private async Task LoadAsync(string type, Guid id, CancellationToken ct)
    {
        var kind = Kind(type);
        IsTerm = kind == SstPpeSigningKind.WorkerTerm;
        FormPath = Path(type, id);
        var prefix = kind switch { SstPpeSigningKind.WorkerTerm => "/trabalhadores", SstPpeSigningKind.Kit => "/epis/kits/entregas", _ => "/epis" };
        Back = IsTerm ? WorkerBack(id) : $"{Request.PathBase}{prefix}/{id:D}";
        if (IsTerm) FormPath = QueryHelpers.AddQueryString(FormPath, "voltar", Back);
        History = await service.HistoryAsync(kind, id, ct);
    }

    public string Handler(string handler) => QueryHelpers.AddQueryString(FormPath, "handler", handler);
    private string WorkerBack(Guid id) => LocalReturn(Request.Query["voltar"], "/trabalhadores") ?? $"{Request.PathBase}/trabalhadores/{id:D}";
}
