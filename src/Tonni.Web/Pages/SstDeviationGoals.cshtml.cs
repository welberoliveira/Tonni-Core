using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstDeviationGoalsModel(SstDeviationConfiguration service, SstPrevention prevention, SstStructure structure) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ano")] public int? Year { get; set; }
    [BindProperty] public SstDeviationGoalInput Input { get; set; } = new();
    public SstDeviationGoalRow? Item { get; private set; }
    public SstDeviationGoalRow[] Rows { get; private set; } = [];
    public IReadOnlyList<SstChoice> People { get; private set; } = [];
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public string[] Months { get; } = CultureInfo.GetCultureInfo("pt-BR").DateTimeFormat.MonthNames.Take(12).ToArray();
    public bool IsForm => Item is not null || Request.Path.Value?.EndsWith("/novo", StringComparison.OrdinalIgnoreCase) == true;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public int SelectedYear => Year ?? SstTrainings.Today.Year;
    public string BasePath => $"{Request.PathBase}{SstDeviationConfiguration.GoalsPath}";
    public string Address(string suffix = "", int? page = null) => QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
    {
        ["ano"] = SelectedYear.ToString(CultureInfo.InvariantCulture), ["q"] = Search, ["arquivados"] = Archived ? "true" : null,
        ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null
    });
    public string FormPath => Item is null ? Address("/novo") : Address($"/{Item.Record.Id:D}/editar");

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        Response.Headers.CacheControl = "no-store";
        if (!ModelState.IsValid) return FormError("Confira o ano e os filtros das metas.");
        await LoadAsync(id, ct);
        try
        {
            if (IsForm) Input = Item?.Input(Guid.NewGuid()) ?? new() { Operation = Guid.NewGuid(), Year = SelectedYear };
            else Rows = await service.GoalListAsync(SelectedYear, Search, Archived, Index, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        service.RequireAdmin();
        await LoadAsync(id, ct);
        try
        {
            if (!IsForm || !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos das metas mensais.");
            var saved = await service.SaveGoalAsync(id, Input, ct);
            TempData["RegistroSalvo"] = id.HasValue ? "Metas atualizadas." : "Metas cadastradas.";
            return LocalRedirect(Address($"/{saved:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { NormalizeMonths(); return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação das metas.");
            await service.SetGoalActiveAsync(id, active, version, ct);
            TempData["RegistroSalvo"] = active ? "Metas restauradas." : "Metas arquivadas.";
            return LocalRedirect(Address($"/{id:D}/editar"));
        }
        catch (Tonni.Application.InvalidData error) { return await ShowErrorAsync(id, error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await ShowErrorAsync(id, error.Message, 409, ct); }
    }

    private void NormalizeMonths() => Input = Input with
    {
        Inspections = Enumerable.Range(0, 12).Select(i => Input.Inspections?.ElementAtOrDefault(i)).ToArray(),
        Deviations = Enumerable.Range(0, 12).Select(i => Input.Deviations?.ElementAtOrDefault(i)).ToArray()
    };

    private async Task<IActionResult> ShowErrorAsync(Guid id, string message, int status, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        Input = Item!.Input(Guid.NewGuid());
        return FormError(message, status);
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue) Item = await service.GoalAsync(id.Value, ct);
        if (!IsForm) return;
        People = await prevention.AssigneesAsync(ct);
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        if (Item is { } row)
        {
            if (!People.Any(person => person.Id == row.Record.AuditorId)) People = [..People, new(row.Record.AuditorId, row.Auditor)];
            if (row.Record.LeaderId is Guid leader && !People.Any(person => person.Id == leader)) People = [..People, new(leader, row.Leader ?? "Líder anterior")];
            if (row.Record.EstablishmentId is Guid site && !Sites.Any(option => option.Id == site))
                Sites = [..Sites, new(site, row.Establishment ?? "Estabelecimento anterior")];
        }
    }
}
