using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestDocumentFormModel(PestDocuments documents) : PestDocumentPageModel(documents)
{
    [BindProperty] public PestDocumentInput Input { get; set; } = new(Guid.Empty, Guid.Empty, null, null, null, null, null, null, null, null);
    [BindProperty] public IFormFile? Attachment { get; set; }
    public PestDocumentDetail? Detail { get; private set; }
    public PestDocumentSource? Source { get; private set; }
    public IReadOnlyList<WorkSummary> Orders { get; private set; } = [];
    public IReadOnlyList<PestChoice> Technicians { get; private set; } = [];
    public IReadOnlyList<DocumentOption> Models { get; private set; } = [];
    public string Mode => Detail?.Record.Mode ?? (Origin == PestDocuments.Received ? PestDocuments.Received : PestDocuments.Generated);
    public bool FromOrder => Order.HasValue && Request.Query["voltar"] == "ordem";
    public string Back => Detail is { } detail ? Link($"/{detail.Record.Id:D}") : Link();
    public string FormAddress => Detail is { } detail ? Link($"/{detail.Record.Id:D}/editar") : Link("/novo", mode: Mode, returnToOrder: FromOrder);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? inspecao, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a ordem de origem do documento.");
        await LoadAsync(id, ct);
        if (Detail is { Record.Archived: true } or { Record.RegisteredAt: not null } || Source is { Archived: true }) return LocalRedirect(Back);
        if (Detail is { Record: var row })
            Input = new(Guid.NewGuid(), row.OrderId, row.Kind, row.Mode, row.ResponsibleId, row.Title, row.InspectionId, row.RevisionId, row.RevisionLabel, row.Notes, row.Version);
        else if (Source is { } source)
            Input = new(Guid.NewGuid(), source.Id, (Kind is PestDocuments.Report or PestDocuments.Statement || Kind == PestDocuments.Contract
                && Mode == PestDocuments.Received && MayViewContracts) ? Kind : PestDocuments.Report, Mode, source.Assigned, null,
                Mode == PestDocuments.Generated ? inspecao : null, null, null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        try
        {
            if (!ModelState.IsValid || Source is null || Input.Order != Source.Id || Input.Mode != Mode)
                throw new Tonni.Application.InvalidData("Confira os campos do documento e a ordem de origem.");
            if (Request.Form.Files.Count > 1) throw new Tonni.Application.InvalidData("Envie um arquivo por versão.");
            await using var stream = Attachment?.OpenReadStream();
            var upload = Attachment is null || stream is null ? null : new Upload(Attachment.FileName, stream, Attachment.Length);
            var saved = await Documents.SaveAsync(id, Input, ct, upload);
            TempData["RegistroSalvo"] = "Rascunho salvo. Confira a prévia e registre o documento quando estiver pronto.";
            return LocalRedirect(!id.HasValue && FromOrder && (Kind is null || Kind == Input.Kind) && State is null ? Link() : Link($"/{saved:D}"));
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        Documents.Require(write: true);
        if (id.HasValue) Detail = await Documents.DetailAsync(id.Value, ct);
        if ((Detail?.Record.OrderId ?? Order) is Guid order)
        {
            Source = await Documents.SourceAsync(order, ct);
            Technicians = await Documents.TechniciansAsync(ct);
            if (Mode == PestDocuments.Generated) Models = await Documents.ModelsAsync(Detail?.Record.RevisionId, ct);
        }
        else Orders = await Documents.SearchOrdersAsync(Search, ct);
    }
}
