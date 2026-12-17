using Tonni.Application;

namespace Tonni.Web;

internal static class RentalRemindersApi
{
    private sealed record State(int Version, bool Complete);
    private sealed record Archive(int Version, bool Active);
    private sealed record Attachment(RentalDocumentInput Metadata, string Name, string Base64);
    public static void MapRentalRemindersApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/lembretes").RequireAuthorization();
        api.MapGet("", (RentalReminders service, string? q, string? situacao, Guid? cliente, Guid? ordem, int? page, string? canal,
            DateOnly? inicio, DateOnly? fim, CancellationToken ct) => service.ListAsync(new(q, situacao, cliente, ordem, page ?? 1, canal, inicio, fim), ct));
        api.MapGet("/resumo", (RentalReminders service, string? q, string? situacao, Guid? cliente, Guid? ordem, int? page, string? canal,
            DateOnly? inicio, DateOnly? fim, CancellationToken ct) => service.DirectoryAsync(new(q, situacao, cliente, ordem, page ?? 1, canal, inicio, fim), ct));
        api.MapGet("/canais", (RentalReminders service) => service.ChannelStatus());
        api.MapGet("/avisos-diarios", (RentalReminders service, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.DailySettingsAsync(ct);
        });
        api.MapPut("/avisos-diarios", async (RentalReminders service, RentalDailyReminderInput input, CancellationToken ct) =>
        {
            await service.SaveDailySettingsAsync(input, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}", (RentalReminders service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        api.MapGet("/vinculos", (RentalReminders service, Guid? cliente, Guid? ordem, Guid? cobranca, CancellationToken ct) =>
            service.OptionsAsync(cliente, ordem, cobranca, ct));
        api.MapPost("/previa", (RentalReminders service, Guid? id, RentalReminderInput input, CancellationToken ct) => service.PreviewAsync(id, input, false, ct));
        api.MapPost("", async (RentalReminders service, RentalReminderInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/lembretes/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (RentalReminders service, Guid id, RentalReminderInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (RentalReminders service, Guid id, State input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input.Version, input.Complete, ct);
            return Results.NoContent();
        });
        api.MapGet("/documentos", (RentalReminders service, string? q, Guid? cliente, Guid? ordem, bool? arquivados, int? page, CancellationToken ct) =>
            service.LibraryAsync(q, cliente, ordem, arquivados ?? false, page ?? 1, ct));
        api.MapGet("/documentos/{id:guid}", (RentalReminders service, Guid id, CancellationToken ct) => service.AttachmentAsync(id, ct));
        api.MapGet("/documentos/{id:guid}/arquivo", async (RentalReminders service, Guid id, CancellationToken ct) =>
        {
            var file = await service.DownloadAsync(id, ct);
            return Results.File(file.Bytes, file.Media, file.Name);
        });
        api.MapPost("/documentos", async (RentalReminders service, Attachment input, HttpRequest request, CancellationToken ct) =>
        {
            if (input.Base64 is null || input.Base64.Length > 4 * 1024 * 1024) throw new InvalidData("Anexe um arquivo de até 3 MB.");
            byte[] data;
            try { data = Convert.FromBase64String(input.Base64); }
            catch (FormatException) { throw new InvalidData("Confira o formato do arquivo."); }
            using var buffer = new MemoryStream(data);
            var id = await service.SaveAttachmentAsync(null, input.Metadata, new(input.Name, buffer, data.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1/lembretes/documentos/{id:D}", new { id });
        });
        api.MapPut("/documentos/{id:guid}", async (RentalReminders service, Guid id, RentalDocumentInput input, CancellationToken ct) =>
        {
            await service.SaveAttachmentAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/documentos/{id:guid}/situacao", async (RentalReminders service, Guid id, Archive input, CancellationToken ct) =>
        {
            await service.ArchiveAttachmentAsync(id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
    }
}
