using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SstTrainingPage(SstTrainings service) : RecordForm
{
    protected SstTrainings Training { get; } = service;
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "solicitacoes")] public bool Requests { get; set; }
    [BindProperty(SupportsGet = true, Name = "mes")] public string? MonthInput { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string BasePath => $"{Request.PathBase}/treinamentos";
    public bool Administrator => Training.Administrator;
    public bool MayReport => Training.CanReport;
    protected SstTrainingFilter Filter => new(Site, Worker, Search, Status, From, To, Requests);
    public static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Display(DateOnly? day) => day?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null, Guid? person = null, string? state = null) =>
        QueryHelpers.AddQueryString(BasePath + suffix, new Dictionary<string, string?>
        {
            ["pai"] = Site?.ToString("D"), ["trabalhador"] = Worker?.ToString("D"), ["situacao"] = state ?? Status, ["q"] = Search,
            ["de"] = Iso(From), ["ate"] = Iso(To), ["solicitacoes"] = Requests ? "true" : null, ["mes"] = MonthInput,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["arquivo"] = file?.ToString("D"), ["pessoa"] = person?.ToString("D")
        });
}

public sealed class SstTrainingDirectoryModel(SstTrainings service, SstStructure structure) : SstTrainingPage(service)
{
    public string ViewKind { get; private set; } = "";
    public SstTrainingDetail? Detail { get; private set; }
    public IReadOnlyList<SstTraining> Rows { get; private set; } = [];
    public IReadOnlyList<SstTrainingPerson> People { get; private set; } = [];
    public SstTrainingTotals Totals { get; private set; } = new(0, 0, 0, 0);
    public IReadOnlyList<SstChoice> Sites { get; private set; } = [];
    public DateOnly Month { get; private set; }
    public string? ClosingNote { get; private set; }
    public Guid[] Present { get; private set; } = [];
    public bool MayEdit => Detail is { } item && Training.MayEdit(item.Record);
    public bool MaySchedule => MayEdit && Administrator && Detail?.Record.Status == SstTrainings.Requested;
    public bool MayComplete => MayEdit && Detail?.Record.Status == SstTrainings.Planned && Detail.Record.Day <= SstTrainings.Today;
    public string Directory => Requests ? "/solicitacoes" : "";
    public string Title => ViewKind switch
    {
        "calendario" => "Calendário de treinamentos",
        "pessoas" => "Participantes de treinamentos",
        "painel" => Requests ? "Painel de solicitações de treinamento" : "Painel de treinamentos",
        _ => Requests && Detail is null ? "Solicitações de treinamento" : "Treinamentos"
    };

    public async Task<IActionResult> OnGetAsync([FromRoute] string? visao, [FromRoute] Guid? id, CancellationToken ct)
    {
        Training.Require();
        ViewKind = visao?.ToLowerInvariant() ?? "";
        if (ViewKind == "painel") Training.RequireReport();
        if (ViewKind == "solicitacoes") Requests = true;
        if (id is Guid training)
        {
            Detail = await Training.ReadAsync(training, ct);
            return Page();
        }
        Sites = await structure.OptionsAsync(SstStructure.Groups, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de treinamento.");
            if (ViewKind == "painel") Totals = await Training.TotalsAsync(Filter, ct);
            else if (ViewKind == "pessoas") People = await Training.PeopleAsync(Filter, Index, ct);
            else if (ViewKind == "calendario")
            {
                var now = SstTrainings.Today;
                Month = new(now.Year, now.Month, 1);
                if (!string.IsNullOrWhiteSpace(MonthInput))
                {
                    if (!DateOnly.TryParseExact(MonthInput + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
                        || month.Year < 1000) throw new Tonni.Application.InvalidData("Informe um mês válido.");
                    Month = month;
                }
                Rows = await Training.CalendarAsync(Filter, Month, ct);
            }
            else Rows = await Training.ListAsync(Filter, Index, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostPresencaAsync([FromRoute] Guid id, int version, Guid[] present, CancellationToken ct)
    {
        Present = present;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a lista de presença.");
            await Training.CompleteAsync(id, new(version, present), ct);
            TempData["RegistroSalvo"] = "Presenças registradas. Turma realizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Training.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Training.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostCancelarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct)
    {
        ClosingNote = reason;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o motivo do cancelamento.");
            await Training.CancelAsync(id, new(version, reason), ct);
            TempData["RegistroSalvo"] = "Treinamento cancelado.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Training.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Training.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetCertificadoAsync([FromRoute] Guid id, Guid pessoa, CancellationToken ct)
    {
        var file = await Training.CertificateAsync(id, pessoa, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, Guid arquivo, CancellationToken ct)
    {
        var file = await Training.FileAsync(id, arquivo, ct);
        return File(file.Content, file.MediaType, file.Name);
    }
}
