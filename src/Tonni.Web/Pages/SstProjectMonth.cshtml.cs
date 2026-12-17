using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SstProjectMonthModel(SstProjectProduction service) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "competencia")] public string? Month { get; set; }
    [BindProperty(SupportsGet = true, Name = "pendentes")] public bool Pending { get; set; }
    [BindProperty] public SstProjectProductionInput Production { get; set; } = new(Guid.Empty, 0, default);
    [BindProperty] public SstProjectBillingInput Billing { get; set; } = new(Guid.Empty, default, 0);
    [BindProperty] public string? Fingerprint { get; set; }

    public SstProjectMonthList? Results { get; private set; }
    public SstProjectMonthView? Record { get; private set; }
    public SstProductionPreview? Preview { get; private set; }
    public SstProductionSnapshot? Snapshot => Preview?.Snapshot ?? Record?.Production;
    public DateOnly Selected { get; private set; }
    public bool Closing => Request.Path.Value?.EndsWith("/fechamento", StringComparison.Ordinal) == true;
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string ContractAddress => Request.PathBase + "/contratos";

    public string Link(Guid? project = null, string? handler = null, int? page = null)
    {
        var root = ContractAddress + (project.HasValue ? $"/{project:D}" : "") + (Closing ? "/fechamento" : "/producao");
        var number = page ?? Index;
        return QueryHelpers.AddQueryString(root, new Dictionary<string, string?>
        {
            ["competencia"] = Selected.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            ["q"] = Search, ["pendentes"] = Pending ? "true" : null,
            ["handler"] = handler, ["p"] = number > 1 ? number.ToString(CultureInfo.InvariantCulture) : null
        });
    }

    public async Task OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Prepare();
        if (!id.HasValue)
        {
            Results = await service.ListAsync(Selected, Search, Pending, Closing, Index, ct);
            return;
        }
        await ReadAsync(id.Value, ct);
        Production = new(Guid.NewGuid(), Record!.Version, Selected);
        Billing = new(Guid.NewGuid(), SstTrainings.Today.AddDays(10), Record.MonthlyFee ?? 0);
    }

    public Task<IActionResult> OnPostPreviaAsync([FromRoute] Guid id, CancellationToken ct) =>
        ActionAsync(id, async () =>
        {
            ValidateProduction();
            Preview = await service.PreviewAsync(id, Production, ct);
            Fingerprint = Preview.Fingerprint;
            ModelState.Remove(nameof(Fingerprint));
            await ReadAsync(id, ct);
            return Page();
        }, ct);

    public Task<IActionResult> OnPostConferirAsync([FromRoute] Guid id, CancellationToken ct) =>
        ActionAsync(id, async () =>
        {
            ValidateProduction();
            await service.RecordAsync(id, new(Production, Fingerprint), ct);
            return Return(id, "Produção conferida e registrada.");
        }, ct);

    public Task<IActionResult> OnPostGerarAsync([FromRoute] Guid id, CancellationToken ct) =>
        ActionAsync(id, async () =>
        {
            if (!Closing || !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o vencimento da mensalidade.");
            await service.IssueAsync(id, Selected, Billing, ct);
            return Return(id, "Mensalidade vinculada à conta a receber.");
        }, ct);

    public Task<IActionResult> OnPostPublicarAsync([FromRoute] Guid id, CancellationToken ct) =>
        ActionAsync(id, async () =>
        {
            if (Closing || !ModelState.IsValid) throw new Tonni.Application.InvalidData("Selecione a competência da produção.");
            await service.PublishAsync(id, Selected, ct);
            return Return(id, "Relatório publicado no Arquivo digital SST.");
        }, ct);

    private void Prepare()
    {
        service.Require(production: !Closing);
        if (Closing && !service.CanViewFinance) throw new AccessDenied();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros e os dados da competência.");
        if (Month is null) Selected = SstProjectProduction.CurrentPeriod;
        else if (Month.Length == 7 && DateOnly.TryParseExact(Month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                     DateTimeStyles.None, out var selected)) Selected = selected;
        else throw new Tonni.Application.InvalidData("Selecione o mês e o ano da competência.");
    }

    private void ValidateProduction()
    {
        if (Closing || Production.Period != Selected) throw new Tonni.Application.InvalidData("Confira a competência da produção.");
    }

    private async Task ReadAsync(Guid id, CancellationToken ct) => Record = await service.ReadAsync(id, Selected, ct);

    private IActionResult Return(Guid id, string message)
    {
        TempData["RegistroSalvo"] = message;
        return LocalRedirect(Link(id));
    }

    private async Task<IActionResult> ActionAsync(Guid id, Func<Task<IActionResult>> operation, CancellationToken ct)
    {
        Prepare();
        try { return await operation(); }
        catch (Tonni.Application.InvalidData error) { await ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
