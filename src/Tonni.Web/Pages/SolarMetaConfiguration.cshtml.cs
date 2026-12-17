using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarMetaConfigurationModel(SolarMetaConnections connections, Access access) : RecordForm
{
    [BindProperty] public int Version { get; set; }
    [BindProperty] public string? Credential { get; set; }
    [BindProperty] public string? Ticket { get; set; }
    [BindProperty] public string[] Accounts { get; set; } = [];
    [BindProperty] public string? FacebookPage { get; set; }
    [BindProperty] public string? ManualAccounts { get; set; }
    [BindProperty] public string? ManualPage { get; set; }

    public SolarMetaConnectionView Connection { get; private set; } = null!;
    public SolarMetaCatalog? Catalog { get; private set; }
    public bool MayReport => SolarMetaConnections.CanReport(access.Unit);
    public bool MayManageInbox => SolarMetaConnections.CanManageInbox(access.Unit);
    public string FormAddress => Request.PathBase + SolarMetaConnections.Path;

    public IEnumerable<SolarMetaAsset> AccountChoices => Catalog?.Accounts
        ?? Connection.Selection.Accounts.Concat(Accounts.Select(id => new SolarMetaAsset(id, id))).DistinctBy(row => row.Id);
    public IEnumerable<SolarMetaAsset> PageChoices => Catalog?.Pages
        ?? new[] { Connection.Selection.Page, FacebookPage is { Length: > 0 } id ? new SolarMetaAsset(id, id) : null }
            .OfType<SolarMetaAsset>().DistinctBy(row => row.Id);

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        UseConnectedSelection();
    }

    public Task<IActionResult> OnPostVerificarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        var result = await connections.VerifyAsync(new(Credential, Version, ManualAccounts, ManualPage), ct);
        Ticket = result.Ticket;
        Catalog = result.Catalog;
        return Page();
    }, ct);

    public Task<IActionResult> OnPostConectarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        if (!string.IsNullOrWhiteSpace(Credential)) throw new InvalidData("Verifique o novo código de acesso antes de conectar.");
        await connections.ConnectAsync(new(Ticket, Version, Accounts, FacebookPage, ManualAccounts, ManualPage), ct);
        TempData["RegistroSalvo"] = "Conexão Meta salva nesta filial.";
        return LocalRedirect(FormAddress);
    }, ct);

    public Task<IActionResult> OnPostDesconectarAsync(CancellationToken ct) => RunAsync(async () =>
    {
        await connections.DisconnectAsync(Version, ct);
        TempData["RegistroSalvo"] = "Conexão Meta removida desta filial.";
        return LocalRedirect(FormAddress);
    }, ct);

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action, CancellationToken ct)
    {
        await LoadAsync(ct);
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os dados da conexão.");
            return await action();
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error)
        {
            await LoadAsync(ct);
            Ticket = null;
            UseConnectedSelection();
            return FormError(error.Message, 409);
        }
        finally
        {
            Credential = null;
            ModelState.Remove(nameof(Credential));
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Connection = await connections.ReadAsync(ct);
    }

    private void UseConnectedSelection()
    {
        Version = Connection.Version;
        Accounts = Connection.Selection.Accounts.Select(row => row.Id).ToArray();
        FacebookPage = Connection.Selection.Page?.Id;
        ManualAccounts = null;
        ManualPage = null;
    }
}
