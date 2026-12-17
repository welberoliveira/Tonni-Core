using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAmendmentFormModel(RentalAmendments service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Order { get; set; }
        public string? Kind { get; set; }
        public DateOnly? NewEnd { get; set; }
        public string? Reason { get; set; }
        public string? Extra { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public RentalAmendmentDetail? Existing { get; private set; }
    public RentalAmendmentPreview? Preview { get; private set; }
    public IReadOnlyList<RentalAmendmentContract> Contracts { get; private set; } = [];
    public bool CanExtend => service.CanExtend;
    public string Base => $"{Request.PathBase}/prorrogacoes";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo", "voltar", Back);
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? selected, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        Existing = id.HasValue ? await service.ReadAsync(id.Value, ct) : null;
        if (Existing?.Row.Kind == RentalAmendments.Extension && !CanExtend) throw new AccessDenied();
        var order = Existing?.Row.Contract.Order ?? selected;
        Contracts = await service.EligibleAsync(order, ct);
        if (order.HasValue && order != Guid.Empty && Contracts.All(row => row.Order != order)) throw new MissingRecord();
        Back = LocalReturn(voltar, "/prorrogacoes", "/operacao/contratos", "/reservas")
            ?? (id.HasValue ? $"{Base}/{id:D}" : Base);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? contrato, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, contrato, voltar, ct);
        if (Existing is { } row)
        {
            if (row.Row.Status != RentalAmendments.Draft) return LocalRedirect(Back);
            Input = new() { Order = row.Row.Contract.Order, Kind = row.Row.Kind, NewEnd = row.Row.NewEnd, Reason = row.Reason,
                Extra = RentalQuoteFormModel.Format(row.Extra), Version = row.Version };
        }
        else Input.Order = contrato ?? Guid.Empty;
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct) => SubmitAsync(id, voltar, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, string? voltar, CancellationToken ct) => SubmitAsync(id, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, Input.Order, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da alteração.");
            var data = new RentalAmendmentInput(Input.Operation, Input.Order, Input.Kind, Input.NewEnd, Input.Reason, Input.Extra, Input.Version);
            if (preview)
            {
                if (Existing is { } row && (row.Row.Status != RentalAmendments.Draft || data.Order != row.Row.Contract.Order))
                    throw new InvalidData("Edite apenas um rascunho do mesmo contrato.");
                Preview = await service.PreviewDraftAsync(data, ct);
                return Page();
            }
            var key = await service.SaveAsync(id, data, ct);
            TempData["RegistroSalvo"] = "Rascunho da alteração salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
