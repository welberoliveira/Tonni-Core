using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstEncounterPageModel(SstEncounters service) : RecordForm
{
    protected SstEncounters Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "trabalhador")] public Guid? Worker { get; set; }
    [BindProperty(SupportsGet = true, Name = "ordem")] public Guid? Order { get; set; }
    [BindProperty(SupportsGet = true, Name = "pai")] public Guid? Site { get; set; }
    [BindProperty(SupportsGet = true, Name = "de")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "ate")] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    [BindProperty(SupportsGet = true, Name = "nome")] public string? WorkerName { get; set; }
    [BindProperty(SupportsGet = true, Name = "etiqueta")] public string? Label { get; set; }
    [BindProperty(SupportsGet = true, Name = "buscaCpf")] public string? CpfFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "todoPeriodo")] public bool EntireHistory { get; set; }
    public string BasePath => $"{Request.PathBase}/clinica";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public bool MayExport => Service.Reports;

    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? file = null, string? state = null) => QueryHelpers.AddQueryString(
        BasePath + suffix, new Dictionary<string, string?> { ["q"] = Search, ["situacao"] = state ?? State, ["handler"] = handler,
            ["trabalhador"] = Worker?.ToString("D"), ["ordem"] = Order?.ToString("D"), ["pai"] = Site?.ToString("D"),
            ["de"] = SstAgendaPage.Iso(From), ["ate"] = SstAgendaPage.Iso(To), ["arquivo"] = file?.ToString("D"),
            ["nome"] = WorkerName, ["etiqueta"] = Label, ["buscaCpf"] = CpfFilter, ["todoPeriodo"] = EntireHistory ? "true" : null,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null });
}

public sealed class SstEncounterDirectoryModel(SstEncounters service, SstAgenda agenda) : SstEncounterPageModel(service)
{
    [BindProperty] public Guid ChargeOperation { get; set; }
    [BindProperty] public int ChargeVersion { get; set; }
    [BindProperty] public string? Amount { get; set; }
    [BindProperty] public DateOnly? Due { get; set; }
    [BindProperty] public string? Method { get; set; }
    public bool MayReadBilling => Service.MayReadBilling;
    public bool MayCreateBilling => Service.MayCreateBilling;
    public static string Money(decimal amount) => amount.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
    public SstEncounterDetail? Detail { get; private set; }
    public SstEncounterPage? Results { get; private set; }
    public IReadOnlyList<SstAgendaSite> Sites { get; private set; } = [];
    public string? Reason { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros do prontuário.");
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else
        {
            try { await LoadListAsync(ct); }
            catch (InvalidData error)
            {
                if (CpfFilter is { Length: > 0 }) CpfFilter = null;
                return FormError(error.Message);
            }
        }
        return Page();
    }

    public async Task<IActionResult> OnPostBuscarAsync(string? cpf, bool limparCpf, CancellationToken ct)
    {
        Service.Require();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros dos atendimentos.");
            if (limparCpf)
            {
                CpfFilter = null;
                if (!Worker.HasValue && string.IsNullOrWhiteSpace(WorkerName)) EntireHistory = false;
            }
            else if (!string.IsNullOrWhiteSpace(cpf)) CpfFilter = await Service.CreateCpfFilterAsync(cpf, ct);
            return LocalRedirect(Link(page: 1));
        }
        catch (InvalidData error) { Sites = await agenda.SitesAsync(false, ct); return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostLoteAsync(string[] selecionados, string? situacaoLote, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || selecionados.Length is < 1 or > SstEncounters.PageSize)
                throw new InvalidData("Selecione os atendimentos desta página.");
            var count = await Service.ChangeBatchAsync(new(selecionados.Select(ParseSelection).ToArray(), situacaoLote), ct);
            TempData["RegistroSalvo"] = count == 1 ? "1 atendimento atualizado." : $"{count} atendimentos atualizados.";
            return LocalRedirect(Link());
        }
        catch (InvalidData error) { await LoadListAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadListAsync(ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostCobrarAsync([FromRoute] Guid id, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || !decimal.TryParse(Amount?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.GetCultureInfo("pt-BR"), out var amount))
                throw new InvalidData("Informe o valor em reais, com vírgula para os centavos.");
            await Service.BillAsync(id, new(ChargeOperation, ChargeVersion, amount, Due, Method), ct);
            TempData["RegistroSalvo"] = "Cobrança registrada em Contas a receber.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (InvalidData error) { Detail = await Service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, SstEncounterTransition input, CancellationToken ct)
    {
        Reason = input.Reason;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a situação e a versão do atendimento.");
            await Service.ChangeAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Situação do atendimento atualizada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { await LoadDetailAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadDetailAsync(id, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnGetArquivoAsync([FromRoute] Guid id, [FromQuery] Guid arquivo, CancellationToken ct) =>
        AsFile(await Service.DownloadAsync(id, arquivo, ct));

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct) => AsFile(await Service.ReportAsync(id, ct));

    private FileContentResult AsFile(SstPreventionFile file) => File(file.Content, file.MediaType, file.Name);

    private async Task LoadListAsync(CancellationToken ct)
    {
        Sites = await agenda.SitesAsync(false, ct);
        Results = await Service.ListAsync(new(Worker, Order, Site, Search, State, From, To, WorkerName, Label, CpfFilter, EntireHistory), Index, ct);
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await Service.ReadAsync(id, ct);
        ChargeOperation = Guid.NewGuid();
        ChargeVersion = Detail.Record.Version;
        Due = WorkshopPayables.Today;
    }

    private static SstEncounterSelection ParseSelection(string value)
    {
        var pieces = value.Split(':', 2);
        if (pieces.Length != 2 || !Guid.TryParseExact(pieces[0], "D", out var id)
            || !int.TryParse(pieces[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            throw new InvalidData("Há um atendimento inválido na seleção.");
        return new(id, version);
    }
}
