using Tonni.Application;

namespace Tonni.Web;

internal static class WorkshopCompanyAccountApi
{
    public static void MapWorkshopCompanyAccountApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + WorkshopCompanyAccount.Path).RequireAuthorization();
        api.MapGet("", (WorkshopCompanyAccount account, CancellationToken ct) => account.ReadAsync(ct));
        api.MapGet("/logotipo/{empresa:guid}/{version:int}", async (WorkshopCompanyAccount account, Guid empresa, int version,
            HttpContext http, CancellationToken ct) =>
        {
            var image = await account.LogoAsync(empresa, version, ct);
            http.Response.Headers.CacheControl = "private, no-store";
            http.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            return Results.File(image, "image/png");
        });
        api.MapPut("/logotipo", async (WorkshopCompanyAccount account, int version, HttpRequest request, CancellationToken ct) =>
        {
            account.RequireEditor();
            if (!request.HasFormContentType) throw new InvalidData("Envie o logotipo pelo formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new InvalidData("Envie um arquivo de logotipo.");
            using var uploads = new UploadedFiles(form.Files);
            await account.SaveLogoAsync(version, uploads.Items[0], ct);
            return Results.NoContent();
        });
        api.MapDelete("/logotipo", async (WorkshopCompanyAccount account, int version, CancellationToken ct) =>
        {
            await account.RemoveLogoAsync(version, ct);
            return Results.NoContent();
        });
    }
}
