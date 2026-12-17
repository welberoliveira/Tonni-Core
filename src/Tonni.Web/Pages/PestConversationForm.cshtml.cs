using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class PestConversationFormModel(PestCommercial commercial) : RecordForm
{
    [BindProperty] public PestConversationInput Input { get; set; } = new(Guid.Empty, null, null, null, null);
    public PestOpportunityView Opportunity { get; private set; } = null!;
    public Guid? Conversation { get; private set; }
    public string Back => $"{Request.PathBase}/oportunidades/{Opportunity.Record.Id:D}/conversas";
    public string FormAddress => Back + (Conversation is Guid id ? $"/{id:D}/editar" : "/novo");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, [FromRoute] Guid? conversa, CancellationToken ct)
    {
        Opportunity = await commercial.OpportunityAsync(id, ct);
        Conversation = conversa;
        var now = DateTimeOffset.UtcNow;
        if (conversa.HasValue)
        {
            var row = await commercial.ConversationAsync(id, conversa.Value, ct);
            if (row.Archived.HasValue) return LocalRedirect(Back + "?arquivadas=true");
            Input = new(Guid.NewGuid(), ClimateAgenda.LocalDay(row.Occurred), ClimateAgenda.LocalTime(row.Occurred), row.Channel, row.Summary, row.Version);
        }
        else Input = new(Guid.NewGuid(), ClimateAgenda.LocalDay(now), ClimateAgenda.LocalTime(now), null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, [FromRoute] Guid? conversa, CancellationToken ct)
    {
        Opportunity = await commercial.OpportunityAsync(id, ct);
        Conversation = conversa;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da conversa.");
            await commercial.SaveConversationAsync(id, conversa, Input, ct);
            TempData["RegistroSalvo"] = conversa.HasValue ? "Conversa atualizada." : "Conversa registrada.";
            return LocalRedirect(Back);
        }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }
}
