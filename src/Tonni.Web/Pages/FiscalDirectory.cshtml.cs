using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class FiscalPageModel : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "ambiente")] public string? EnvironmentFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? Status { get; set; }
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Root => $"{Request.PathBase}/fiscal";

    public string Link(string suffix = "", int? page = null, string? handler = null, int? attempt = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?> { ["q"] = Search, ["ambiente"] = EnvironmentFilter,
            ["situacao"] = Status, ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["handler"] = handler, ["tentativa"] = attempt?.ToString(CultureInfo.InvariantCulture) });

    public string? SourceLink(string source)
    {
        var parts = source.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id)) return null;
        var path = parts[0] switch
        {
            FiscalDocuments.OrderSource or FiscalDocuments.ClimateOrderSource => "ordens",
            FiscalDocuments.SaleSource => "balcao",
            FiscalDocuments.SupplySource or FiscalDocuments.BillingSource => "contas-a-receber",
            FiscalDocuments.ClimateContractSource or FiscalDocuments.ClimateClosingSource => "recebimentos",
            _ => null
        };
        return path is null ? null : $"{Request.PathBase}/{path}/{id:D}";
    }
}

public sealed class FiscalDirectoryModel(FiscalDocuments fiscal, Access access, Nfse nfse, Nfe nfe) : FiscalPageModel
{
    [BindProperty(SupportsGet = true, Name = "retornos")] public int? ReturnsPage { get; set; }
    public int ReturnsIndex => Math.Clamp(ReturnsPage ?? 1, 1, 10000);
    public FiscalDetail? Detail { get; private set; }
    public FiscalPage? Results { get; private set; }
    public bool IsWorkshop => fiscal.IsWorkshop;
    public bool IsClimate => fiscal.IsClimate;
    public bool MaySendToAccountant => !IsWorkshop && !IsClimate;
    public IReadOnlyList<NfseRow> NfseRows { get; private set; } = [];
    public ClimateDpsNumber? NfseNumbering { get; private set; }
    public IReadOnlyList<NfeRow> NfeRows { get; private set; } = [];
    public bool MayIssue => fiscal.MayIssue;
    public bool MayConfigure => fiscal.MayConfigure;
    public bool MayEdit => MayIssue && !NfseRows.Any(row => Nfse.BlocksEdit(row.Status)) && !NfeRows.Any(row => Nfe.BlocksEdit(row.Status));
    public bool NfseConfigured => nfse.Configured;
    public bool NfeConfigured => nfe.Configured;
    public string IssuingBranch => access.Unit.Branch;
    public string? NotesBack
    {
        get
        {
            if (!IsClimate && !IsWorkshop) return null;
            var value = Request.Query["voltarNotas"].ToString();
            if (!Url.IsLocalUrl(value)) return null;
            var paths = IsClimate ? new[] { FiscalDocuments.ClimateInvoicesPath } : [FiscalDocuments.WorkshopNfePath, FiscalDocuments.WorkshopNfsePath];
            return paths.Select(path => Request.PathBase + path)
                .Any(notes => value == notes || value.StartsWith(notes + "?", StringComparison.Ordinal)) ? value : null;
        }
    }
    public Guid AttemptOperation { get; } = Guid.NewGuid();
    public string ReturnsLink(Guid id, int page) => QueryHelpers.AddQueryString(Link($"/{id:D}"), "retornos", page.ToString(CultureInfo.InvariantCulture));

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros da carteira fiscal.");
        if (id.HasValue) await LoadDetailAsync(id.Value, ct);
        else Results = await fiscal.ListAsync(Search, EnvironmentFilter, Status, Index, ct);
    }

    public async Task<IActionResult> OnGetPreviaAsync([FromRoute] Guid id, int? tentativa, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o número da tentativa.");
        var doc = await fiscal.DocumentAsync(id, tentativa, ct);
        return File(doc.Bytes, "application/pdf", doc.Name);
    }

    public Task<IActionResult> OnPostSimularAsync([FromRoute] Guid id, Guid operation, int version, CancellationToken ct) =>
        ApplyAsync(id, () => fiscal.SimulateAsync(id, operation, version, ct), "Retorno da simulação registrado.", ct);

    public Task<IActionResult> OnPostArquivarAsync([FromRoute] Guid id, int version, string? reason, CancellationToken ct) =>
        ApplyAsync(id, () => fiscal.SetArchivedAsync(id, version, true, reason, ct), "Rascunho arquivado.", ct);

    public Task<IActionResult> OnPostRestaurarAsync([FromRoute] Guid id, int version, CancellationToken ct) =>
        ApplyAsync(id, () => fiscal.SetArchivedAsync(id, version, false, null, ct), "Rascunho restaurado.", ct);

    public Task<IActionResult> OnPostEnviarDpsAsync([FromRoute] Guid id, int version, Guid operation, IFormFile? dps, CancellationToken ct) =>
        ApplyAsync(id, async () => await nfse.QueueAsync(id, version, operation, await FiscalApi.ReadDpsAsync(dps, ct), ct),
            "DPS de Homologação colocada na fila.", ct);

    public Task<IActionResult> OnPostConsultarDpsAsync([FromRoute] Guid id, Guid envio, int version, CancellationToken ct) =>
        ApplyAsync(id, () => nfse.QueryAsync(id, envio, version, ct), "Consulta do retorno colocada na fila.", ct);

    public Task<IActionResult> OnPostEnviarNfeAsync([FromRoute] Guid id, int version, Guid operation, IFormFile? xml, CancellationToken ct) =>
        ApplyAsync(id, async () => await nfe.QueueAsync(id, version, operation, await FiscalApi.ReadNfeAsync(xml, ct), ct),
            "NF-e de Homologação colocada na fila.", ct);

    public Task<IActionResult> OnPostConsultarNfeAsync([FromRoute] Guid id, Guid envio, int version, CancellationToken ct) =>
        ApplyAsync(id, () => nfe.QueryAsync(id, envio, version, ct), "Consulta pela chave colocada na fila.", ct);

    public async Task<IActionResult> OnGetXmlAsync([FromRoute] Guid id, Guid envio, CancellationToken ct)
    {
        var file = await nfse.InvoiceAsync(id, envio, ct);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, "application/xml", file.Name);
    }

    public async Task<IActionResult> OnGetXmlNfeAsync([FromRoute] Guid id, Guid envio, CancellationToken ct)
    {
        var file = await nfe.InvoiceAsync(id, envio, ct);
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, "application/xml", file.Name);
    }

    private async Task LoadDetailAsync(Guid id, CancellationToken ct)
    {
        Detail = await fiscal.GetAsync(id, ReturnsIndex, ct);
        if (Detail.Header.Kind == FiscalDocuments.Services)
        {
            NfseRows = await nfse.RowsAsync(id, ct);
            if (IsClimate && Detail.Header.Environment == FiscalDocuments.Sandbox && !Detail.Header.Archived
                && Detail.Snapshot.ClimateService?.Issuer is { } issuer)
            {
                var configuration = await fiscal.ClimateConfigurationAsync(ct);
                if (configuration.Issuer.Cnpj == issuer.Cnpj && configuration.Issuer.Municipality == issuer.Municipality)
                    NfseNumbering = configuration.Numbering;
            }
        }
        else if (Detail.Header.Kind == FiscalDocuments.Goods) NfeRows = await nfe.RowsAsync(id, ct);
    }

    private async Task<IActionResult> ApplyAsync(Guid id, Func<Task> action, string message, CancellationToken ct)
    {
        fiscal.RequireIssue();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da operação.");
            await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (ConcurrentEdit error)
        {
            await LoadDetailAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
        catch (Tonni.Application.InvalidData error)
        {
            await LoadDetailAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ExternalUnavailable error)
        {
            await LoadDetailAsync(id, ct);
            return FormError(error.Message, StatusCodes.Status503ServiceUnavailable);
        }
    }
}
