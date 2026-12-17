using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class IntegrationPage(CompanyIntegrations integrations) : RecordForm
{
    protected CompanyIntegrations Integrations { get; } = integrations;
    [BindProperty(SupportsGet = true, Name = "filial")] public Guid? Branch { get; set; }
    public string Root => $"{Request.PathBase}/integracoes";
    public AllowedUnit[] Units { get; private set; } = [];
    public bool CanUseTools => Integrations.CanUseTools(Branch);
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);

    protected void LoadUnits() => Units = Integrations.Units();

    public string Link(string suffix = "", string? handler = null, string? connector = null, Guid? check = null, int? page = null) =>
        QueryHelpers.AddQueryString(Root + suffix, new Dictionary<string, string?>
        {
            ["filial"] = Branch?.ToString("D"), ["handler"] = handler, ["conector"] = connector, ["verificacao"] = check?.ToString("D"),
            ["p"] = page is > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null
        });
}

public sealed class IntegrationDirectoryModel(CompanyIntegrations integrations) : IntegrationPage(integrations)
{
    public IntegrationDirectory? Directory { get; private set; }
    public IntegrationDetail? Detail { get; private set; }
    public IntegrationHistory? History { get; private set; }
    public bool CanCheck => Detail is { Item.Record.Active: true } && (Detail.Item.Latest is null || Detail.Item.Latest.Finished.HasValue);
    public bool CanRetry => CanCheck && History is { Check.Finished: not null } history
        && history.Check.Version == Detail!.Item.Record.Version && IntegrationCatalog.CanRetry(history.Check.Result);

    public async Task OnGetAsync([FromRoute] Guid? id, Guid? verificacao, CancellationToken ct)
    {
        LoadUnits();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a unidade e a verificação informadas.");
        if (id.HasValue) await LoadAsync(id.Value, verificacao, ct);
        else Directory = await Integrations.ListAsync(Branch, ct);
    }

    public Task<IActionResult> OnPostVerificarAsync([FromRoute] Guid id, Guid operation, int version, Guid? previous, CancellationToken ct) =>
        ProcessAsync(id, previous, async () => await Integrations.QueueAsync(id, Branch, new(operation, version, previous), ct),
            previous.HasValue ? "Retentativa solicitada." : "Verificação solicitada.", ct);

    public Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, bool active, int version, CancellationToken ct) =>
        ProcessAsync(id, null, async () =>
        {
            await Integrations.SetActiveAsync(id, Branch, active, version, ct);
            return null;
        }, active ? "Conector restaurado." : "Conector arquivado.", ct);

    private async Task<IActionResult> ProcessAsync(Guid id, Guid? previous, Func<Task<Guid?>> action, string message, CancellationToken ct)
    {
        _ = Integrations.Units();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos da verificação.");
            var check = await action();
            TempData["RegistroSalvo"] = message;
            return LocalRedirect(Link($"/{id:D}", check: check));
        }
        catch (ConcurrentEdit error) { await LoadAsync(id, previous, ct); return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (Tonni.Application.InvalidData error) { await LoadAsync(id, previous, ct); return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, Guid? check, CancellationToken ct)
    {
        Detail = await Integrations.DetailAsync(id, Branch, ct, Index);
        check ??= Detail.Item.Latest?.Id;
        if (check.HasValue) History = await Integrations.HistoryAsync(id, check.Value, Branch, ct);
    }
}
