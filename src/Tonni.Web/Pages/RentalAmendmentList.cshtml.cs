using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalAmendmentListModel(RentalAmendments service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "contrato")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public RentalAmendmentPage Results { get; private set; } = new([], 1, false);
    public RentalAmendmentDetail? Detail { get; private set; }
    public RentalAmendmentPreview? Preview { get; private set; }
    public bool CanCreate => service.CanManage;
    public bool CanChange => service.CanManage && (Detail?.Row.Kind != RentalAmendments.Extension || service.CanExtend);
    public string Base => $"{Request.PathBase}/prorrogacoes";
    public string Back { get; private set; } = "";

    public string List(int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["contrato"] = Order?.ToString("D"), ["q"] = Search, ["situacao"] = State, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is not null ? Back : List(Results.Page));
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["contrato"] = Order?.ToString("D"), ["voltar"] = List(Results.Page) });
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.ReadAsync(id, ct);
        Back = LocalReturn(voltar, "/prorrogacoes", "/operacao/contratos", "/reservas") ?? Base;
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, bool previa, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros das alterações.");
            if (id.HasValue)
            {
                await LoadAsync(id.Value, voltar, ct);
                if (previa) Preview = await service.PreviewSavedAsync(id.Value, ct);
            }
            else Results = await service.ListAsync(Order, Search, State, PageNumber ?? 1, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, string? voltar, int version, string? acao, CancellationToken ct)
    {
        await LoadAsync(id, voltar, ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão da alteração.");
            switch (acao)
            {
                case "confirmar":
                    await service.ApplyAsync(id, version, ct);
                    TempData["RegistroSalvo"] = Detail!.Row.Kind == RentalAmendments.Extension
                        ? "Prorrogação confirmada. O calendário já usa a nova data."
                        : "Contrato cancelado. Os equipamentos foram liberados no calendário.";
                    break;
                case "arquivar":
                case "restaurar":
                    await service.SetArchivedAsync(id, version, acao == "arquivar", ct);
                    TempData["RegistroSalvo"] = acao == "arquivar" ? "Rascunho arquivado." : "Rascunho restaurado.";
                    break;
                default: throw new InvalidData("Selecione uma ação da alteração.");
            }
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { await LoadAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
