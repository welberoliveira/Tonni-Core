using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestConversationsModel(PestCommercial commercial) : RecordForm
{
    public PestOpportunityView Opportunity { get; private set; } = null!;
    public PestConversationList Conversations { get; private set; } = null!;
    public bool ShowArchived { get; private set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 3000);
    public string OpportunityLink => $"{Request.PathBase}/oportunidades/{Opportunity.Record.Id:D}";
    public string Root => OpportunityLink + "/conversas";

    public async Task OnGetAsync([FromRoute] Guid id, bool arquivadas, CancellationToken ct) => await LoadAsync(id, arquivadas, ct);

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, Guid conversa, int version, bool arquivadas, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o registro da conversa.");
            await commercial.SetConversationArchivedAsync(id, conversa, !arquivadas, version, ct);
            TempData["RegistroSalvo"] = arquivadas ? "Conversa restaurada." : "Conversa arquivada.";
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, arquivadas, ct);
            return FormError(error.Message, 409);
        }
        return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/oportunidades/{id:D}/conversas", "arquivadas", arquivadas ? "true" : "false"));
    }

    private async Task LoadAsync(Guid id, bool archived, CancellationToken ct)
    {
        ShowArchived = archived;
        Opportunity = await commercial.OpportunityAsync(id, ct);
        Conversations = await commercial.ConversationsAsync(id, archived, Index, ct);
    }
}
