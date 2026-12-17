using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class SolarMetaPublicationsModel(SolarMetaConnections service, Access access) : RecordForm
{
    public SolarMetaPublications? Results { get; private set; }
    public bool CanConfigure => SolarMetaConnections.CanManage(access.Unit);
    public string ListAddress => Request.PathBase + SolarMetaConnections.PostsPath;
    public string Next(string cursor) => QueryHelpers.AddQueryString(ListAddress, "depois", cursor);

    public async Task<IActionResult> OnGetAsync(string? depois, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            Results = await service.PublicationsAsync(depois, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }
}
