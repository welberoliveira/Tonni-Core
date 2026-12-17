using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherRechargePlanFormModel(ExtinguisherRechargePlans plans, ExtinguisherSchedule schedule, TeamAdministration team) : RecordForm
{
    [BindProperty] public RechargePlanInput Input { get; set; } = new(Guid.NewGuid(), Guid.Empty, Guid.Empty, Guid.Empty, null, 12,
        ExtinguisherAgendaModelDate.Today, null, null);
    [BindProperty] public string? PriceText { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? ListStatus { get; set; }
    public RechargePlanRow? Detail { get; private set; }
    public ExtinguisherScheduleSource? Source { get; private set; }
    public IReadOnlyList<TeamMember> Technicians { get; private set; } = [];
    public bool ShowPrice => plans.ShowPrice;
    public string? SerialSearch { get; private set; }
    public string? Serial => Detail?.Serial ?? Source?.Serial;
    public string? Client => Detail?.Client ?? Source?.Client;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? origem, Guid? equipamento, Guid? inspecao, string? serie, CancellationToken ct)
    {
        plans.Require();
        if (!ModelState.IsValid) return FormError("Confira os dados de origem do plano.");
        if (id is Guid existing)
        {
            Detail = await plans.GetAsync(existing, ct);
            if (!Detail.Active) return RedirectToPage("/ExtinguisherRechargePlans", new { id, q = Search, situacao = ListStatus, p = PageNumber });
            Input = new(Detail.Id, Detail.SourceOrderId, Detail.AssetId, Detail.InspectionEventId, Detail.TechnicianId, Detail.Months,
                Detail.NextDay, Detail.Price, Detail.Note, Detail.Version);
            PriceText = Detail.Price?.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR"));
        }
        else if (origem.HasValue || equipamento.HasValue || inspecao.HasValue)
        {
            if (origem is not Guid order || equipamento is not Guid asset || inspecao is not Guid entry) throw new MissingRecord();
            Source = await schedule.SourceAsync(order, asset, entry, ct, reuseOpenOrder: false);
        }
        else if (!string.IsNullOrWhiteSpace(serie))
        {
            SerialSearch = serie;
            try { Source = await plans.FindSourceAsync(serie, ct); }
            catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        }
        if (Source is { } source) Input = Input with { SourceOrderId = source.OrderId, AssetId = source.AssetId,
            InspectionEventId = source.EventId, NextDay = source.NextReview ?? Input.NextDay };
        if (Serial is not null) Technicians = await team.AssigneesAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        plans.Require();
        if (id.HasValue) Detail = await plans.GetAsync(id.Value, ct);
        else Source = await schedule.SourceAsync(Input.SourceOrderId, Input.AssetId, Input.InspectionEventId, ct, reuseOpenOrder: false);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados do plano de recarga.");
            decimal? price = null;
            if (!string.IsNullOrWhiteSpace(PriceText))
            {
                if (!decimal.TryParse(PriceText.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out var value)) throw new Tonni.Application.InvalidData("Informe um valor válido em reais.");
                price = value;
            }
            var saved = await plans.SaveAsync(id, Input with { Price = price }, ct);
            TempData["RegistroSalvo"] = "Plano de recarga salvo.";
            return RedirectToPage("/ExtinguisherRechargePlans", new { id = saved, q = Search, situacao = ListStatus, p = PageNumber });
        }
        catch (Tonni.Application.InvalidData error) { Technicians = await team.AssigneesAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Technicians = await team.AssigneesAsync(ct); return FormError(error.Message, 409); }
    }
}
