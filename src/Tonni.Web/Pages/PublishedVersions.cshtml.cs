using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public sealed record PublishedFlow(int Version, DateTimeOffset Published, string? Author, string DocumentTitle, DocumentOption? Template);

public sealed class PublishedVersionsModel(WorkService work, TonniDb db, Access access) : PageModel
{
    public IReadOnlyList<PublishedFlow> Versions { get; private set; } = [];
    public bool MayEdit => access.CanManageSettings(db.ProductSlug);
    public int Latest => Versions.FirstOrDefault()?.Version ?? 1;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var versions = await work.WorkflowVersionsAsync(ct);
        var authorized = access.Units.Where(unit => unit.CompanyId == access.CompanyId && (db.ProductSlug == "climatizacao"
            ? ClimatePermissions.CanReadSettings(unit) : unit.Administrator)).Select(unit => unit.BranchId).ToArray();
        var events = from entry in db.Audit.AsNoTracking()
                     where entry.CompanyId == access.CompanyId && authorized.Contains(entry.BranchId) && entry.Action == "fluxo.configurar"
                     join account in db.Accounts.AsNoTracking() on entry.ActorId equals account.Id into authors
                     from account in authors.DefaultIfEmpty()
                     select new { entry.EntityId, Name = account == null ? null : account.Name };
        var authorsByVersion = (await events.ToListAsync(ct)).ToLookup(item => item.EntityId, item => item.Name);
        var ids = versions.Select(item => item.DocumentRevisionId).OfType<Guid>().Distinct().ToArray();
        var documents = await db.DocumentRevisions.AsNoTracking().Where(item => ids.Contains(item.Id))
            .Select(item => new DocumentOption(item.Id, item.Name, item.Number, true)).ToDictionaryAsync(item => item.Id, ct);
        Versions = versions.Select(item => new PublishedFlow(item.Version, item.Created, authorsByVersion[item.Id].FirstOrDefault(),
            item.DocumentTitle, item.DocumentRevisionId is Guid id ? documents.GetValueOrDefault(id) : null)).ToArray();
    }

    public async Task<IActionResult> OnPostRestaurarAsync(int selection, int version, CancellationToken ct)
    {
        await work.RestoreSettingsAsync(selection, version, ct);
        return RedirectToPage();
    }
}
