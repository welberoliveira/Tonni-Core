using Tonni.Application;

namespace Tonni.Web;

internal static class ExtinguisherReadyNoticeApi
{
    public static void MapExtinguisherReadyNoticeApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ordens/{id:guid}" + ExtinguisherReadyNotices.Suffix).RequireAuthorization();
        api.MapGet("", (ExtinguisherReadyNotices service, Guid id, CancellationToken ct) => service.PreviewAsync(id, ct));
        api.MapPost("", (ExtinguisherReadyNotices service, Guid id, ExtinguisherReadyNoticeInput input, CancellationToken ct) =>
            service.PrepareLinkAsync(id, input, ct));
    }
}
