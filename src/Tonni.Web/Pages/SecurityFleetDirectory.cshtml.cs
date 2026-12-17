using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityFleetDirectoryModel(SecurityFleet service, Access access) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "inicio")] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true, Name = "fim")] public DateOnly? To { get; set; }
    public SecurityFleetDirectory? Directory { get; private set; }
    public SecurityFleetHistory? History { get; private set; }
    public SecurityFleetState State => History?.State ?? Directory!.State;
    public string Branch => access.Unit.Branch;
    public bool MayOpenPlan => SecuritySubscriptionPortal.CanRead(access.Unit);
    public string List(int? page = null) => DirectoryAddress(Request, SecurityFleet.Path, null, Search, page ?? PageNumber, Archived);
    public string Detail(Guid id, int? page = null) => QueryHelpers.AddQueryString(
        DirectoryAddress(Request, SecurityFleet.Path, id, Search, page, Archived),
        new Dictionary<string, string?> { ["inicio"] = From?.ToString("yyyy-MM-dd"), ["fim"] = To?.ToString("yyyy-MM-dd") });
    public string StartUse(Guid? vehicle = null)
    {
        var path = Request.PathBase + SecurityFleet.Path + "/usos/novo";
        return vehicle is Guid id ? QueryHelpers.AddQueryString(path,
            new Dictionary<string, string?> { ["veiculo"] = id.ToString("D"), ["voltar"] = Detail(id) }) : path;
    }
    public string AddService(Guid vehicle) => QueryHelpers.AddQueryString(Request.PathBase + "/frota/registros/novo",
        new Dictionary<string, string?> { ["veiculo"] = vehicle.ToString("D"), ["voltar"] = Detail(vehicle) });

    public string EditService(Guid vehicle, Guid entry) => QueryHelpers.AddQueryString(
        Request.PathBase + SecurityFleet.Path + $"/registros/{entry:D}/editar", "voltar", Detail(vehicle));

    public async Task OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new InvalidData("Confira o período e os filtros da Frota.");
        await LoadAsync(id, ct);
    }

    public Task<IActionResult> OnPostConfiguracaoAsync(Guid? id, bool enabled, int version, CancellationToken ct) =>
        ChangeAsync(id, async () =>
        {
            await service.SetEnabledAsync(new(enabled, version), ct);
            return id.HasValue ? Detail(id.Value) : List();
        }, "Configuração da Frota salva.", ct);

    public Task<IActionResult> OnPostSituacaoAsync(Guid id, bool active, int version, CancellationToken ct) =>
        ChangeAsync(id, async () =>
        {
            await service.SetActiveAsync(id, active, version, ct);
            Archived = !active;
            return Detail(id);
        }, active ? "Veículo restaurado." : "Veículo arquivado.", ct);

    private async Task<IActionResult> ChangeAsync(Guid? id, Func<Task<string>> action, string notice, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados enviados.");
            var target = await action();
            TempData["RegistroSalvo"] = notice;
            return LocalRedirect(target);
        }
        catch (InvalidData error) { await LoadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, ct); return FormError(error.Message, 409); }
    }

    private async Task LoadAsync(Guid? id, CancellationToken ct)
    {
        if (id.HasValue) History = await service.HistoryAsync(id.Value, From, To, PageNumber ?? 1, ct);
        else Directory = await service.DirectoryAsync(Search, Archived, PageNumber ?? 1, ct);
    }
}
