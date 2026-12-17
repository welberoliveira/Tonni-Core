using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarCommercialModel(SolarEngineering service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public SolarPage<SolarCommercialView> Materials { get; private set; } = new([], false);
    public SolarCommercialDetail? Detail { get; private set; }
    public SolarCommercialPreview? Preview { get; private set; }
    public bool Manage => service.Manage;
    public bool MayReportMeta => SolarMetaConnections.CanReport(access.Unit);
    public bool MayManageMetaInbox => SolarMetaConnections.CanManageInbox(access.Unit);
    public bool Finance => service.Finance;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Base => $"{Request.PathBase}/marketing";
    public string Back { get; private set; } = "";
    public string List(int? page = null) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["tipo"] = Kind, ["situacao"] = State, ["p"] = page?.ToString() });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Index) : Back);
    public string New(Guid? source = null) => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["voltar"] = source.HasValue ? Open(source.Value) : List(Index), ["revisao"] = source?.ToString("D") });
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, bool previa, string? exemplo, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de materiais comerciais.");
            if (id is Guid key)
            {
                await LoadDetailAsync(key, voltar, ct);
                if (previa && Detail is { Revision: var row }) Preview = new(row.Name, row.Kind, row.Channel, row.Body, row.ReviewOn);
            }
            else
            {
                Materials = await service.ListCommercialAsync(Search, Kind, State, Index, ct);
                if (!string.IsNullOrEmpty(exemplo)) Preview = SolarEngineering.CommercialExample(exemplo);
            }
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadDetailAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.ReadCommercialAsync(id, ct);
        Back = LocalReturn(voltar, "/marketing") ?? Base;
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? acao, string? voltar, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a revisão do material.");
            await service.ChangeCommercialAsync(id, version, acao, ct);
            TempData["RegistroSalvo"] = acao switch { "publicar" => "Revisão publicada.", "arquivar" => "Revisão arquivada.", _ => "Revisão restaurada." };
            return LocalRedirect(QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", LocalReturn(voltar, "/marketing") ?? Base));
        }
        catch (InvalidData error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
