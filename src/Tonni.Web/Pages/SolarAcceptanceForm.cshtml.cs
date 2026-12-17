using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarAcceptanceFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Revision { get; set; }
        public string? Responsible { get; set; }
        public DateOnly? Day { get; set; }
        public string? Notes { get; set; }
        public int Version { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Proof { get; set; }
    public Guid? Id { get; private set; }
    public Guid? Proposal { get; private set; }
    public SolarAcceptanceView? Existing { get; private set; }
    public SolarAcceptanceBasis? Basis { get; private set; }
    public IReadOnlyList<SolarEngineeringOption> Choices { get; private set; } = [];
    public bool Preview { get; private set; }
    public string Base => $"{Request.PathBase}/aceite";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : Basis is { } offer ? $"{Base}?ordem={offer.Order:D}&proposta={offer.Revision:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Base}/{Id:D}/editar" : QueryHelpers.AddQueryString($"{Base}/novo",
        new Dictionary<string, string?> { ["proposta"] = Proposal?.ToString("D") });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? proposal, CancellationToken ct)
    {
        Id = id;
        if (id.HasValue) Existing = await service.ReadAcceptanceAsync(id.Value, ct);
        Proposal = Existing?.Revision ?? proposal;
        if (Proposal.HasValue) Basis = await service.AcceptanceBasisAsync(Proposal.Value, ct);
        else Choices = await service.AcceptanceChoicesAsync(ct);
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? proposta, CancellationToken ct)
    {
        if (id.HasValue)
        {
            var saved = await service.ReadAcceptanceAsync(id.Value, ct);
            if (saved.Confirmed || saved.Pending || !saved.Current) return LocalRedirect($"{Base}/{id:D}");
        }
        try { await LoadAsync(id, proposta, ct); }
        catch (InvalidData error) { return FormError(error.Message); }
        if (Basis is { CanEdit: false }) return FormError("A operação precisa estar disponível para o aceite.");
        if (Existing is { } record)
            Input = new() { Operation = record.Id, Revision = record.Revision, Responsible = record.Responsible, Day = record.Day,
                Notes = record.Notes, Version = record.Version };
        else if (Basis is { } basis)
        {
            Input.Revision = basis.Revision;
            Input.Day = basis.PriorAcceptance ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? proposta, CancellationToken ct) => SubmitAsync(id, proposta, false, ct);
    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? proposta, CancellationToken ct) => SubmitAsync(id, proposta, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? proposta, bool preview, CancellationToken ct)
    {
        try
        {
            await LoadAsync(id, proposta, ct);
            if (!ModelState.IsValid || Basis is null || Input.Revision != Proposal)
                throw new InvalidData("Confira os dados do aceite e a revisão da proposta.");
            var input = new SolarAcceptanceInput(Input.Operation, Input.Revision, Input.Responsible, Input.Day, Input.Notes, Input.Version);
            if (preview)
            {
                await service.PreviewAcceptanceAsync(input, ct);
                Preview = true;
                return Page();
            }
            var file = await SolarUnitFormModel.ReadAttachmentAsync(Proof, ct);
            return Saved("/SolarAcceptances", await service.SaveAcceptanceAsync(id, input, file, ct), "Dados do aceite salvos.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
