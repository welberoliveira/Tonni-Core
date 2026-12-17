using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class OrderAttachmentsApi
{
    public static void MapOrderAttachmentsApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1" + OrderAttachments.Path).RequireAuthorization();
        api.MapGet("", (OrderAttachments service, string? q, string? origem, Guid? ordem, bool? arquivados, int? p, CancellationToken ct) =>
            service.BrowseAsync(q, origem, ordem, arquivados == true, p ?? 1, ct));
        api.MapGet("/ordens", (OrderAttachments service, string? q, CancellationToken ct) => service.FindOrdersAsync(q, ct));
        api.MapGet("/ordens/{ordem:guid}", (OrderAttachments service, Guid ordem, CancellationToken ct) => service.SourcesAsync(ordem, ct));
        api.MapGet("/{id:guid}", (OrderAttachments service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapGet("/{id:guid}/arquivo", async (OrderAttachments service, Guid id, bool? miniatura, HttpResponse response, CancellationToken ct) =>
        {
            var preview = miniatura == true;
            var file = await service.DownloadAsync(id, preview, ct);
            response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(file.Data, file.MediaType, preview ? null : file.FileName);
        });
        api.MapPost("", async (OrderAttachments service, HttpRequest request, CancellationToken ct) =>
        {
            service.Require();
            if (!request.HasFormContentType) throw new InvalidData("Informe a ordem e um arquivo.");
            var form = await request.ReadFormAsync(ct);
            if (!Guid.TryParse(form["operation"], out var operation) || !Guid.TryParse(form["order"], out var order))
                throw new InvalidData("Informe a ordem e identifique o envio.");
            Guid? appointment = null;
            if (form["appointment"].ToString() is { Length: > 0 } value)
            {
                if (!Guid.TryParse(value, out var id)) throw new InvalidData("Selecione um compromisso válido.");
                appointment = id;
            }
            Guid? deliveryStop = null;
            if (form["deliveryStop"].ToString() is { Length: > 0 } rawStop)
            {
                if (!Guid.TryParse(rawStop, out var id)) throw new InvalidData("Selecione uma parada válida.");
                deliveryStop = id;
            }
            var file = form.Files.GetFile("arquivo");
            if (file is null || form.Files.Count != 1) throw new InvalidData("Envie um arquivo por registro.");
            await using var stream = file.OpenReadStream();
            var saved = await service.CreateAsync(new(operation, order, appointment, form["description"].ToString(), deliveryStop),
                new(file.FileName, stream, file.Length), ct);
            return Results.Created($"{request.PathBase}/api/v1{OrderAttachments.Path}/{saved:D}", new { id = saved });
        }).WithMetadata(new RequestSizeLimitAttribute(OrderAttachments.Limit + 32 * 1024));
        api.MapPut("/{id:guid}", async (OrderAttachments service, Guid id, WorkshopAttachmentChange change, CancellationToken ct) =>
        {
            await service.EditAsync(id, change, ct);
            return Results.NoContent();
        });
    }
}
