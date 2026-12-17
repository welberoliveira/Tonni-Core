using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstExamPageModel(SstExams service) : RecordForm
{
    protected SstExams Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "ghe")] public Guid? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "origem-realizados")] public bool ActivityOrigin { get; set; }
    public string BasePath => $"{Request.PathBase}/exames";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    public string Link(string suffix = "", int? page = null, string? handler = null, string? state = null) => ExamLink(BasePath + suffix, page, handler, state, ActivityOrigin);
    public string ActivityLink(int? page = null, string? state = null) => ExamLink(BasePath + "/realizados", page, null, state, false);
    public string ActivityDetails(Guid id) => ExamLink($"{BasePath}/{id:D}", null, null, null, true);
    public string DetailsLink(Guid id) => Link($"/{id:D}");

    private string ExamLink(string address, int? page, string? handler, string? state, bool activityOrigin) => QueryHelpers.AddQueryString(address,
        new Dictionary<string, string?> { ["q"] = Search, ["trabalhador"] = Worker?.ToString("D"), ["ordem"] = Order?.ToString("D"),
            ["pai"] = Site?.ToString("D"), ["ghe"] = Group?.ToString("D"), ["tipo"] = Kind, ["situacao"] = state ?? State,
            ["de"] = SstAgendaPage.Iso(From), ["ate"] = SstAgendaPage.Iso(To), ["handler"] = handler,
            ["origem-realizados"] = activityOrigin ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });
}

public sealed record SstExamListTable(IReadOnlyList<SstExamRow> Rows, Func<Guid, string> Details);

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SstExamDirectoryModel(SstExams service, SstAgenda agenda, SstInspections inspections, SstExamNotices notices) : SstExamPageModel(service)
{
    public SstExamDetail? Detail { get; private set; }
    public SstHearingResult? Hearing { get; private set; }
    public SstExamClassificationView? Classification { get; private set; }
    public SstExamPage? Results { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public IReadOnlyList<SstChoice> Groups { get; private set; } = [];
    public bool MayRecord => Service.MayRecord;
    public bool MayPrint => Service.MayPrint;
    public bool MayFinance => Service.MayFinance;
    public DateOnly? PerformedOn { get; private set; } = SstTrainings.Today;
    public string? Reason { get; private set; }
    public string? ClinicalNote { get; private set; }
    public string? Readings { get; private set; }
    public SstExamNoticePanel? Notices { get; private set; }
    public bool MayManageNotices => notices.MayManage;
    public Guid NoticeOperation { get; private set; } = Guid.NewGuid();
    public TimeOnly? NoticeTime { get; private set; }
    public string? NoticePlace { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros de exames.");
        if (id.HasValue) await LoadAsync(id.Value, ct);
        else
        {
            Sites = await agenda.SitesAsync(false, ct);
            Groups = await inspections.GroupOptionsAsync(ct);
            Results = await Service.ListAsync(new(Worker, Order, Site, Group, Search, Kind, State, From, To), Index, ct);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, int version, string? destino, DateOnly? dia,
        string? motivo, string? medicoes, string? anotacoes, CancellationToken ct)
    {
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a data do exame.");
            if ((destino == SstExams.Performed || !string.IsNullOrWhiteSpace(medicoes) || !string.IsNullOrWhiteSpace(anotacoes)) && !MayRecord)
                throw new AccessDenied();
            await Service.ChangeAsync(id, new(version, destino, dia, motivo, ReadHearingRows(medicoes), anotacoes), ct);
            TempData["RegistroSalvo"] = "Situação do exame atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            Reason = motivo;
            PerformedOn = dia ?? SstTrainings.Today;
            ClinicalNote = anotacoes;
            Readings = medicoes;
            await LoadAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnGetConvocacaoAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var pdf = await Service.InvitationAsync(id, ct);
        return File(pdf.Content, pdf.MediaType, pdf.Name);
    }

    public async Task<IActionResult> OnPostClassificarAsync([FromRoute] Guid id, int version, string? natureza,
        string? procedimento, string? resultado, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da classificação.");
            await Service.ClassifyAsync(id, new(version, natureza, procedimento, resultado), ct);
            TempData["RegistroSalvo"] = "Classificação registrada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadAsync(id, ct);
            if (Classification is { } selected && selected.Version == version)
                Classification = selected with { Nature = natureza ?? SstExams.UnknownNature, Procedure = procedimento ?? "", Outcome = resultado };
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(id, ct);
            return FormError(error.Message, 409);
        }
    }

    public async Task<IActionResult> OnPostEnviarConvocacaoAsync([FromRoute] Guid id, int version, Guid operation, TimeOnly? horario, string? local,
        CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o horário e o local de comparecimento.");
            await notices.QueueAsync(id, new(version, operation, horario, local), ct);
            TempData["RegistroSalvo"] = "Convocação na fila de envio.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            if (operation != Guid.Empty) NoticeOperation = operation;
            NoticeTime = horario;
            NoticePlace = local;
            await LoadAsync(id, ct);
            return FormError(error.Message, error is ConcurrentEdit ? 409 : 400);
        }
    }

    private async Task LoadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Service.ReadAsync(id, ct);
        Notices = await notices.ReadAsync(id, ct);
        if (MayRecord && Detail.Record.Status == SstExams.Performed)
        {
            Classification = await Service.ClassificationAsync(id, ct);
            if (Detail.Record.Kind == SstExams.Audiometry) Hearing = await Service.HearingAsync(id, ct);
        }
    }

    private static SstHearingReading[]? ReadHearingRows(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Length > 1800) throw new Tonni.Application.InvalidData("Informe até 30 linhas de audiometria.");
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line =>
        {
            var fields = line.Split('|', StringSplitOptions.TrimEntries);
            if (fields.Length != 3 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var frequency))
                throw new Tonni.Application.InvalidData("Use o formato frequência em Hz | orelha direita em dB | orelha esquerda em dB.");
            decimal? Reading(string value) => value.Length == 0 ? null : decimal.TryParse(value,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out var parsed) ? parsed
                : throw new Tonni.Application.InvalidData("Informe medições numéricas em dB. Use vírgula para casas decimais.");
            return new SstHearingReading(frequency, Reading(fields[1]), Reading(fields[2]));
        }).ToArray();
    }
}
