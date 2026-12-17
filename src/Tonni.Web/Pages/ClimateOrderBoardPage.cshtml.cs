using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateOrderBoardPageModel(ClimateOrderBoard board, ClimatePlans plans, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "tecnico")] public Guid? Technician { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "abertas")] public int OpenPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "agendadas")] public int ScheduledPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "atendimento")] public int ActivePage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pecas")] public int PartsPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "concluidas")] public int ClosedPage { get; set; } = 1;
    public ClimateOrderBoardView? Board { get; private set; }
    public bool Manage => access.Unit.Administrator;
    public bool MayCreate => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersCreate);
    public bool MayViewAgenda => ClimatePermissions.CanReadAgenda(access.Unit);
    public bool MaySchedule => ClimatePermissions.CanPlanAgenda(access.Unit) && ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];

    private ClimateOrderBoardFilter Filter => new(Search, Technician, From, To, OpenPage, ScheduledPage, ActivePage, PartsPage, ClosedPage);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Manage) Technicians = await plans.TechniciansAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do quadro.");
            Board = await board.ReadAsync(Filter, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public string Link(ClimateOrderBoardState state, int page)
    {
        var query = new Dictionary<string, string?> { ["q"] = Search, ["tecnico"] = Technician?.ToString("D"),
            ["inicio"] = From?.ToString("yyyy-MM-dd"), ["fim"] = To?.ToString("yyyy-MM-dd") };
        foreach (var column in ClimateOrderBoard.States)
        {
            var current = column.Id == state.Id ? page : Filter.Page(column.Id);
            if (current > 1) query[column.Key] = current.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return QueryHelpers.AddQueryString($"{Request.PathBase}{ClimateOrderBoard.Path}", query) + "#" + state.Key;
    }
}
