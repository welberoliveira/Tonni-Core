using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ClimateServiceVisitPageModel(ClimateServiceVisits visits, Access access) : RecordForm
{
    public sealed class ClosingFields
    {
        public int Version { get; set; }
        public string? Signer { get; set; }
        public string? Conclusion { get; set; }
        public string? Signature { get; set; }
    }

    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; } = ClimateServiceVisits.OpenState;
    [BindProperty(SupportsGet = true, Name = "tamanho")] public int Size { get; set; } = ClimateServiceVisits.DefaultSize;
    [BindProperty] public ClosingFields Closing { get; set; } = new();
    public ClimateServiceVisitDetail? Detail { get; private set; }
    public ClimateServiceVisitList? Listing { get; private set; }
    public bool Manage => visits.Manage;
    public bool MayPlan => visits.MayPlan;
    public bool MayEdit => visits.MayEdit;
    public bool MayReadOrder => ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
    public string Link(string suffix = "") => $"{Request.PathBase}{ClimateServiceVisits.Path}{suffix}";
    public string Filter(string state, int page = 1) => QueryHelpers.AddQueryString(Link(), new Dictionary<string, string?>
    {
        ["situacao"] = state, ["q"] = Search, ["p"] = page.ToString(), ["tamanho"] = Size.ToString()
    });

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id is Guid key) { Detail = await visits.DetailAsync(key, ct); Closing.Version = Detail.Visit.Version; }
        else
        {
            try { Listing = await visits.ListAsync(new(State, Search, PageNumber ?? 1, Size), ct); }
            catch (InvalidData error) { return FormError(error.Message); }
        }
        return Page();
    }

    public async Task<IActionResult> OnGetRelatorioAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var report = await visits.DownloadAsync(id, ct);
        return File(report.Content, "application/pdf", report.Name);
    }

    public Task<IActionResult> OnPostChegadaAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ActAsync(id, () => visits.ArriveAsync(id, version, ct), "Chegada registrada.", ct);
    public Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ActAsync(id, () => visits.CancelAsync(id, version, ct), "Visita cancelada. As ordens podem ser reagendadas.", ct);
    public Task<IActionResult> OnPostConcluirAsync([FromRoute] Guid id, CancellationToken ct) =>
        ActAsync(id, () => visits.FinishAsync(id, new(Closing.Version, Closing.Signer, Closing.Conclusion, Closing.Signature), ct),
            "Visita concluída e relatório disponível.", ct);

    private async Task<IActionResult> ActAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados enviados.");
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { Detail = await visits.DetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await visits.DetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public static string Window(ClimateServiceVisitHeader visit) => visit.Starts is DateTimeOffset starts && visit.Ends is DateTimeOffset ends
        ? $"{ClimateAgenda.LocalTime(starts):HH:mm}–{ClimateAgenda.LocalTime(ends):HH:mm}" : "Horário a combinar";
    public static string Stamp(DateTimeOffset at) => $"{ClimateAgenda.LocalDay(at):dd/MM/yyyy} {ClimateAgenda.LocalTime(at):HH:mm}";
}
