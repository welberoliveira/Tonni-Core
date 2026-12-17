using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record DirectoryItem(IClientDirectoryEntry Entry, string Client, bool ClientActive)
{
    public string Status => !ClientActive ? "Cliente arquivado" : Entry.Active ? "Ativo" : "Arquivado";
    public static DirectoryItem From<T>(DirectoryRow<T> row) where T : IClientDirectoryEntry => new(row.Entry, row.Client, row.ClientActive);
}

public sealed class ClientDirectoryPageModel(ClientDirectory records) : PageModel
{
    public const int PageSize = 25;
    public string Directory { get; private set; } = "";
    public bool Contacts => Directory == "contatos";
    public bool MayManage => records.MayManage;
    public bool SstContacts => Contacts && records.SstContacts;
    public bool HasNext { get; private set; }
    public DirectoryItem? Detail { get; private set; }
    public IReadOnlyList<DirectoryItem> Rows { get; private set; } = [];
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public string? Error { get; private set; }

    [BindProperty(SupportsGet = true, Name = "cliente")] public Guid? ClientFilter { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "arquivados")] public bool Archived { get; set; }
    [BindProperty(SupportsGet = true, Name = "tipo")] public string? ContactType { get; set; }
    [BindProperty(SupportsGet = true, Name = "marcador")] public string? Tag { get; set; }
    [BindProperty(SupportsGet = true, Name = "favoritos")] public bool FavoritesOnly { get; set; }

    public async Task OnGetAsync([FromRoute] string directory, Guid? id, CancellationToken ct)
    {
        Directory = directory.ToLowerInvariant();
        if (id.HasValue)
        {
            await LoadDetailAsync(id.Value, ct);
            return;
        }
        PageNumber = Math.Clamp(PageNumber, 1, 10000);
        var offset = (PageNumber - 1) * PageSize;
        Clients = await records.OptionsAsync(Archived, ct);
        var rows = Contacts
            ? (await records.ContactsAsync(ClientFilter, Search, Archived, offset, PageSize + 1, new(ContactType, Tag, FavoritesOnly), ct))
                .Select(DirectoryItem.From).ToArray()
            : (await records.ListAsync<ClientAddress>(ClientFilter, Search, Archived, offset, PageSize + 1, ct)).Select(DirectoryItem.From).ToArray();
        HasNext = rows.Length > PageSize;
        Rows = rows.Take(PageSize).ToArray();
    }

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] string directory, Guid id, int version, bool active, CancellationToken ct)
    {
        Directory = directory.ToLowerInvariant();
        try
        {
            if (Contacts) await records.SetActiveAsync<ClientContact>(id, active, version, ct);
            else await records.SetActiveAsync<ClientAddress>(id, active, version, ct);
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await LoadDetailAsync(id, ct);
            Error = error.Message;
            Response.StatusCode = error is ConcurrentEdit ? 409 : 400;
            return Page();
        }
        TempData["RegistroSalvo"] = active ? "Registro restaurado." : "Registro arquivado.";
        return RedirectToPage(new { directory, id, cliente = ClientFilter, q = Search, p = PageNumber, arquivados = Archived,
            tipo = ContactType, marcador = Tag, favoritos = FavoritesOnly ? true : (bool?)null });
    }

    public async Task<IActionResult> OnPostArquivarSelecaoAsync([FromRoute] string directory, string[]? selected, CancellationToken ct)
    {
        if (directory != "contatos" || !records.SstContacts) throw new MissingRecord();
        try
        {
            var items = (selected ?? []).Select(selection =>
            {
                var parts = selection.Split(':', 2);
                if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var id) || !int.TryParse(parts[1], out var version))
                    throw new Tonni.Application.InvalidData("Confira a seleção de contatos.");
                return new ContactArchiveTarget(id, version);
            }).ToArray();
            var count = await records.ArchiveContactsAsync(items, ct);
            TempData["RegistroSalvo"] = count == 1 ? "Um contato arquivado." : $"{count} contatos arquivados.";
            return RedirectToPage(new { directory, cliente = ClientFilter, q = Search, p = PageNumber, arquivados = Archived,
                tipo = ContactType, marcador = Tag, favoritos = FavoritesOnly ? true : (bool?)null });
        }
        catch (Exception error) when (error is Tonni.Application.InvalidData or ConcurrentEdit)
        {
            await OnGetAsync(directory, null, ct);
            Error = error.Message;
            Response.StatusCode = error is ConcurrentEdit ? 409 : 400;
            return Page();
        }
    }

    public string FormAddress(Guid? id) => PreserveContactFilters(
        RecordForm.Address(Request, Directory, id, Search, PageNumber, Archived, client: ClientFilter), ContactType, Tag, FavoritesOnly);

    internal static string PreserveContactFilters(string url, string? type, string? tag, bool favoritesOnly) =>
        QueryHelpers.AddQueryString(url, new Dictionary<string, string?> { ["tipo"] = type, ["marcador"] = tag,
            ["favoritos"] = favoritesOnly ? "true" : null });

    private async Task LoadDetailAsync(Guid id, CancellationToken ct) => Detail = Contacts
        ? DirectoryItem.From(await records.GetAsync<ClientContact>(id, ct))
        : DirectoryItem.From(await records.GetAsync<ClientAddress>(id, ct));
}
