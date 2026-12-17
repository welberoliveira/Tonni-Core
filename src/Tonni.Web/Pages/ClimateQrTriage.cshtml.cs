using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateQrTriageModel(ClimateQrRequests requests) : RecordForm
{
    [BindProperty] public DateOnly? Due { get; set; }
    [BindProperty] public string? Reason { get; set; }
    [BindProperty] public int Version { get; set; }
    public ClimateQrDetail RequestDetail { get; private set; } = null!;
    public string Root => $"{Request.PathBase}{ClimateQrRequests.Path}";
    public string FormPath => $"{Root}/{RequestDetail.Row.Id:D}";

    public async Task OnGetAsync(Guid id, CancellationToken ct) => RequestDetail = await requests.DetailAsync(id, ct);

    public async Task<IActionResult> OnPostConverterAsync(Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid || Due is not DateOnly due) return await InvalidAsync(id, "Informe o prazo de atendimento.", ct);
        try
        {
            var order = await requests.AcceptAsync(id, Version, due, ct);
            TempData["RegistroSalvo"] = "Solicitação convertida em ordem de serviço.";
            return LocalRedirect($"{Request.PathBase}/ordens/{order:D}");
        }
        catch (Tonni.Application.InvalidData error) { return await InvalidAsync(id, error.Message, ct); }
        catch (MissingRecord) { return await InvalidAsync(id, "O equipamento ou seu vínculo está indisponível para abrir uma ordem.", ct); }
    }

    public async Task<IActionResult> OnPostRecusarAsync(Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await InvalidAsync(id, "Confira o motivo informado.", ct);
        try
        {
            await requests.RejectAsync(id, Version, Reason, ct);
            return Saved("/ClimateQrTriage", id, "Solicitação recusada.");
        }
        catch (Tonni.Application.InvalidData error) { return await InvalidAsync(id, error.Message, ct); }
    }

    private async Task<IActionResult> InvalidAsync(Guid id, string message, CancellationToken ct)
    {
        RequestDetail = await requests.DetailAsync(id, ct);
        return FormError(message);
    }
}
