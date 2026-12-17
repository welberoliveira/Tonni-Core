using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarMetaLeadInboxModel(SolarMetaConnections service) : RecordForm
{
    public string ListAddress => Request.PathBase + SolarMetaConnections.InboxPath;
    public SolarPage<SolarMetaLeadListRow> List { get; private set; } = new([], false);
    public SolarMetaLeadDetail? Detail { get; private set; }
    public SolarMetaFormChoices? Forms { get; private set; }
    public SolarMetaLeadPreview? Preview { get; private set; }
    public string? FormTicket { get; private set; }
    public string? Status { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 2000);
    public string Lead(Guid id) => ListAddress + "/" + id.ToString("D");
    public string ListPage(int index) => QueryHelpers.AddQueryString(ListAddress, new Dictionary<string, string?>
        { ["q"] = Search, ["situacao"] = Status, ["p"] = index.ToString(System.Globalization.CultureInfo.InvariantCulture) });
    public string MetaPage(string? form, string? cursor) => QueryHelpers.AddQueryString(ListAddress, new Dictionary<string, string?>
        { ["consultar"] = "true", ["formulario"] = form, ["depois"] = cursor });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? situacao, bool consultar, string? formulario,
        string? depois, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Status = situacao;
        if (id.HasValue)
        {
            Detail = await service.ReadLeadAsync(id.Value, ct);
            return Page();
        }
        try
        {
            if (consultar && formulario is { Length: > 0 })
            {
                FormTicket = formulario;
                Preview = await service.PreviewLeadsAsync(formulario, depois, ct);
            }
            else if (consultar) Forms = await service.FormsAsync(depois, ct);
            else List = await service.ListInboxAsync(Search, situacao, Index, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostImportarAsync(string[] selection, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            var imported = await service.ImportAsync(new(selection), ct);
            TempData["RegistroSalvo"] = imported.Length == 1 ? $"Contato {imported[0].Code} disponível na caixa."
                : $"{imported.Length} contatos disponíveis na caixa.";
            return LocalRedirect(imported.Length == 1 ? Lead(imported[0].Id) : ListAddress);
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, bool archived, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            await service.SetLeadArchivedAsync(id, version, archived, ct);
            TempData["RegistroSalvo"] = archived ? "Contato arquivado." : "Contato restaurado para triagem.";
            return LocalRedirect(Lead(id));
        }
        catch (InvalidData error) { Detail = await service.ReadLeadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await service.ReadLeadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
