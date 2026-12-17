using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCommercialFormModel(SolarEngineering service) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public string? Name { get; set; }
        public string? Kind { get; set; }
        public string? Channel { get; set; }
        public string? Body { get; set; }
        public DateOnly? ReviewOn { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    public Guid? Id { get; private set; }
    public SolarCommercialView? Source { get; private set; }
    public SolarCommercialPreview? Preview { get; private set; }
    public string Base => $"{Request.PathBase}/marketing";
    public string Back { get; private set; } = "";
    public string FormAddress => QueryHelpers.AddQueryString(Id is Guid id ? $"{Base}/{id:D}/editar" : $"{Base}/novo",
        new Dictionary<string, string?> { ["voltar"] = Back, ["revisao"] = Id is null ? Source?.Id.ToString("D") : null });
    public string PreviewAddress => QueryHelpers.AddQueryString(FormAddress, "handler", "Prever");

    private async Task LoadAsync(Guid? id, Guid? revisao, string? voltar, CancellationToken ct)
    {
        service.Require(manage: true);
        Id = id;
        var key = id ?? revisao;
        Back = LocalReturn(voltar, "/marketing") ?? (key.HasValue ? $"{Base}/{key:D}" : Base);
        if (key.HasValue) Source = (await service.ReadCommercialAsync(key.Value, ct)).Revision;
        if (Source is not null) Input.Kind = Source.Kind;
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? revisao, string? voltar, CancellationToken ct)
    {
        await LoadAsync(id, revisao, voltar, ct);
        if (Source is { } row)
        {
            if (id.HasValue && (row.Published.HasValue || row.Archived) || id is null && !row.Current) return LocalRedirect(Back);
            Input = new() { Name = row.Name, Kind = row.Kind, Channel = row.Channel, Body = row.Body, ReviewOn = row.ReviewOn,
                Version = id.HasValue ? row.Version : 0 };
        }
        return Page();
    }

    public Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? revisao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, revisao, voltar, false, ct);

    public Task<IActionResult> OnPostPreverAsync([FromRoute] Guid? id, Guid? revisao, string? voltar, CancellationToken ct) =>
        SubmitAsync(id, revisao, voltar, true, ct);

    private async Task<IActionResult> SubmitAsync(Guid? id, Guid? revisao, string? voltar, bool preview, CancellationToken ct)
    {
        await LoadAsync(id, revisao, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos do material comercial.");
            var input = new SolarCommercialInput(Input.Operation, id is null ? Source?.Id : null, Input.Name, Source?.Kind ?? Input.Kind,
                Input.Channel, Input.Body, Input.ReviewOn, Input.Version);
            if (preview) { Preview = SolarEngineering.PreviewCommercial(input); return Page(); }
            var key = await service.SaveCommercialAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Rascunho salvo.";
            return LocalRedirect(id.HasValue ? Back : QueryHelpers.AddQueryString($"{Base}/{key:D}", "voltar", Back));
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }
}
