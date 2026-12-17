using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstProjectDirectoryModel(SstRelationships service) : SstProjectPageModel(service)
{
    public static IReadOnlyList<(string Key, string Label)> Statuses { get; } =
    [ ("propostas", "Propostas"), ("ativos", "Ativos"), ("futuros", "Vigência futura"), ("vencendo", "Vencem em até 60 dias"),
        ("vencidos", "Vencidos"), ("encerrados", "Encerrados"), ("cancelados", "Cancelados") ];
    public SstProjectDetail? Detail { get; private set; }
    public SstProjectPage? Results { get; private set; }
    public string? Reason { get; private set; }
    public SstNegotiationInput? PendingNegotiation { get; private set; }
    public string AgendaLink(SstProjectRow row, bool create = false) => QueryHelpers.AddQueryString(
        $"{Request.PathBase}/agenda" + (create ? "/nova" : ""), new Dictionary<string, string?>
        { ["empregador"] = row.EmployerId.ToString("D"), ["pai"] = row.Site?.ToString("D"), ["modo"] = create ? null : "lista" });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (Request.Path == "/contratos/negociacoes") ViewName = "negociacoes";
        if (!ModelState.IsValid || ViewName is not (null or "negociacoes")) throw new Tonni.Application.InvalidData("Confira os filtros dos contratos.");
        if (NegotiationsView) Service.RequireNegotiation();
        if (id.HasValue) Detail = await Service.ProjectAsync(id.Value, ct);
        else
        {
            Employers = await Service.EmployersAsync(false, ct);
            Results = await Service.ProjectsAsync(Search, Employer, State, Index, ct, PageSize ?? SstRelationships.PageSize, NegotiationsView, NegotiationStage);
            HasNext = Results.HasNext;
        }
        return Page();
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromQuery] Guid arquivo, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o arquivo selecionado.");
        var file = await Service.ProjectFileAsync(id, arquivo, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Bytes, file.MediaType, file.Name);
    }

    public async Task<IActionResult> OnGetFotoAsync([FromRoute] Guid id, [FromQuery] Guid arquivo, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a foto selecionada.");
        var file = await Service.ProjectFileAsync(id, arquivo, ct, photoOnly: true);
        Response.Headers.CacheControl = "no-store";
        return File(file.Bytes, file.MediaType);
    }

    public async Task<IActionResult> OnPostNegociacaoAsync([FromRoute] Guid id, SstNegotiationInput input, CancellationToken ct)
    {
        PendingNegotiation = input;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da negociação.");
            await Service.RecordNegotiationAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Negociação registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Service.ProjectAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Service.ProjectAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, SstProjectTransition input, CancellationToken ct)
    {
        Reason = input.Reason;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e o motivo.");
            await Service.ChangeProjectAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Situação do contrato atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Service.ProjectAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Service.ProjectAsync(id, ct); return FormError(error.Message, 409); }
    }
}
