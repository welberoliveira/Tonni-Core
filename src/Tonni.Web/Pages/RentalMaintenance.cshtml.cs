using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalMaintenanceModel(RentalMaintenanceService service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "equipamento")] public Guid? Asset { get; set; }
    [BindProperty(SupportsGet = true, Name = "vistoria")] public Guid? Inspection { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public RentalMaintenancePage Entries { get; private set; } = new([], 1, false);
    public RentalMaintenanceCounts? Counts { get; private set; }
    public RentalMaintenanceView? Detail { get; private set; }
    public RentalAvailabilityBlock? Preview { get; private set; }
    public int AffectedReservations { get; private set; }
    public string? Resolution { get; private set; }
    public bool Manage => service.Manage;
    public string Base => $"{Request.PathBase}/manutencao";
    public string Back { get; private set; } = "";
    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrWhiteSpace(Status)
        || Asset.HasValue || Inspection.HasValue || From.HasValue || To.HasValue || PageNumber > 1;

    public string List(int? page = null) => DirectoryLink(Status, page);
    public string Metric(string? status) => DirectoryLink(status, 1);
    private string DirectoryLink(string? status, int? page) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["situacao"] = status, ["equipamento"] = Asset?.ToString("D"), ["vistoria"] = Inspection?.ToString("D"),
        ["inicio"] = WorkshopReceivablePage.Iso(From), ["fim"] = WorkshopReceivablePage.Iso(To),
        ["p"] = page is > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Entries.Page) : Back);
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));
    public string New() => QueryHelpers.AddQueryString($"{Base}/novo", new Dictionary<string, string?>
    { ["equipamento"] = Asset?.ToString("D"), ["vistoria"] = Inspection?.ToString("D"), ["voltar"] = List(Entries.Page) });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, bool previa, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros de manutenção.");
            if (id is Guid key)
            {
                await LoadAsync(key, voltar, ct);
                if (previa) Preview = await service.PreviewReleaseAsync(key, ct);
            }
            else
            {
                var directory = await service.DirectoryAsync(new(Asset, Search, Status, PageNumber ?? 1, Inspection, From, To), ct);
                Entries = new(directory.Rows, directory.Page, directory.More);
                Counts = directory.Counts;
            }
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await service.ReadAsync(id, ct);
        Back = LocalReturn(voltar, "/manutencao", "/disponibilidade", "/cadastros", "/operacao/vistorias") ?? Base;
        AffectedReservations = await service.AffectedReservationsAsync(Detail, ct);
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, string? voltar, int version, string? acao, string? resultado, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a situação e a versão da manutenção.");
            await service.ChangeAsync(id, version, acao, resultado, ct);
            TempData["RegistroSalvo"] = acao == "liberar" ? "Manutenção liberada." : "Manutenção cancelada.";
            return LocalRedirect(QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", LocalReturn(voltar, "/manutencao", "/disponibilidade", "/cadastros", "/operacao/vistorias") ?? Base));
        }
        catch (InvalidData error) { await LoadRetryAsync(); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadRetryAsync(); return FormError(error.Message, 409); }

        async Task LoadRetryAsync()
        {
            await LoadAsync(id, voltar, ct);
            Resolution = resultado;
            if (acao == "liberar" && Detail?.Status == RentalMaintenanceService.InProgress)
                Preview = await service.PreviewReleaseAsync(id, ct);
        }
    }
}
