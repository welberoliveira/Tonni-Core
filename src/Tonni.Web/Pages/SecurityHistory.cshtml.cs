using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SecurityHistoryModel(SecurityAnalytics analytics, SecurityAssets assets) : PageModel
{
    public IReadOnlyList<SecurityOption> Sites { get; private set; } = [];
    public IReadOnlyList<SecurityOption> Systems { get; private set; } = [];
    public IReadOnlyList<SecurityAssetOption> Assets { get; private set; } = [];
    public IReadOnlyList<SecurityTimelineRow> Rows { get; private set; } = [];
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }
    public Guid? Site { get; private set; }
    public Guid? System { get; private set; }
    public Guid? Asset { get; private set; }
    public string Type { get; private set; } = "todos";
    public int PageNumber { get; private set; }
    public const int PageSize = 25;

    public async Task OnGetAsync(Guid? unidade, Guid? sistema, Guid? equipamento, DateOnly? inicio, DateOnly? fim, int? p, string? tipo, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a unidade, o sistema e o período.");
        End = fim ?? SecurityScheduling.LocalDate(DateTimeOffset.UtcNow);
        if (End.Year < 2000) throw new Tonni.Application.InvalidData("Informe um período a partir de 2000.");
        Start = inicio ?? End.AddDays(-29);
        Site = unidade;
        System = sistema;
        Asset = equipamento;
        Type = string.IsNullOrEmpty(tipo) ? "todos" : tipo;
        PageNumber = Math.Clamp(p ?? 1, 1, 10000);
        Sites = await analytics.SiteOptionsAsync(ct);
        Systems = await analytics.SystemOptionsAsync(ct);
        Assets = await assets.OptionsAsync(ct, archived: true);
        if (Asset.HasValue && Assets.FirstOrDefault(row => row.Id == Asset) is { } item)
        {
            Site ??= item.SiteId;
            System ??= item.SystemId;
        }
        if (System.HasValue && Systems.FirstOrDefault(row => row.Id == System) is { } system && !Site.HasValue) Site = system.ParentId;
        Rows = await analytics.HistoryAsync(Site, System, Start, End, (PageNumber - 1) * PageSize, PageSize, ct, Type, Asset);
    }
}
