using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

public abstract class SecurityScheduleForm : SecurityRecordForm
{
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Technicians { get; private set; } = [];
    public IReadOnlyList<SecurityChecklist> Checklists { get; private set; } = [];
    public IReadOnlyList<SecurityAssetOption> Assets { get; protected set; } = [];
    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true, Name = "equipamento")]
    public Guid? AssetFilter { get; set; }

    protected async Task LoadOptionsAsync(SecurityOperations security, SecurityChecklists checklists, CancellationToken ct)
    {
        security.Require(admin: true);
        Sites = await security.SiteOptionsAsync(ct);
        Systems = await security.SystemOptionsAsync(ct);
        Technicians = await security.TechniciansAsync(ct);
        Checklists = await checklists.OptionsAsync(ct);
    }
}
