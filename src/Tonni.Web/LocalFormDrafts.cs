using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Tonni.Application;

namespace Tonni.Web;

internal sealed record WaterOrderDraft(Guid Order, int Version, Guid Operation, Dictionary<string, string?> Values, Dictionary<string, StageUpload> Files);

internal sealed record OrderClientDraft(string Form, string? Subject, Guid? Client, Guid? Assigned, string? Due, Guid? Procedure,
    string? SecurityKind = null, Guid? SecurityAssetId = null, Pages.SecurityPlanningForm? SecurityPlanning = null, SecurityOrderContentInput? SecurityItems = null,
    Guid[]? SecurityAdditionalAssets = null, string? SecurityInitialStatus = null, ClimateIntakeForm? ClimateOpening = null,
    Pages.ExtinguisherOpeningForm? WorkshopOpening = null, string? WaterDay = null, string? WaterTime = null)
{
    internal string Return(Guid token, Guid? created = null) => QueryHelpers.AddQueryString(Form, new Dictionary<string, string?>
    {
        ["rascunhoOrdem"] = token.ToString("D"),
        ["clienteCriado"] = created?.ToString("D")
    });
}

public sealed class LocalFormDrafts : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 64 * 1024 * 1024 });

    private sealed record Key(Guid User, Guid Company, Guid Branch, Type Form, Guid Id);

    private static Key Scope<T>(Access access, Guid id) =>
        new(access.User.Id, access.CompanyId, access.BranchId, typeof(T), id);

    internal Guid Save<T>(Access access, T draft, long size) where T : class
    {
        var id = Guid.NewGuid();
        cache.Set(Scope<T>(access, id), draft, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(20), Size = size
        });
        return id;
    }

    internal T? Read<T>(Access access, Guid? id) where T : class =>
        id.HasValue ? cache.Get<T>(Scope<T>(access, id.Value)) : null;

    public void Dispose() => cache.Dispose();
}
