using System.Text.Json;
using Tonni.Application;
using Tonni.Web.Pages;

namespace Tonni.Web;

internal static class SolarInstallationApi
{
    private sealed record TaskStatus(int Version, string Action, string? Reason);

    internal static void MapSolarInstallationApi(this WebApplication app)
    {
        var agenda = app.MapGroup("/api/v1/instalacao").RequireAuthorization();
        agenda.MapGet("", (SolarEngineering service, Guid? projeto, DateOnly? inicio, DateOnly? fim, string? situacao, int? p, CancellationToken ct) =>
            service.ListInstallationAsync(projeto, inicio, fim, situacao, p ?? 1, ct));
        agenda.MapGet("/{id:guid}", (SolarEngineering service, Guid id, CancellationToken ct) => service.ReadInstallationTaskAsync(id, ct));
        agenda.MapPost("", async (SolarEngineering service, HttpRequest request, CancellationToken ct) =>
        {
            var (input, photos) = await ReadTaskAsync(request, ct);
            var id = await service.SaveInstallationTaskAsync(null, input, photos, ct);
            return Results.Created($"{request.PathBase}/api/v1/instalacao/{id:D}", new { id });
        }).Accepts<SolarTaskInput>("application/json", "multipart/form-data");
        agenda.MapPut("/{id:guid}", async (SolarEngineering service, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            var (input, photos) = await ReadTaskAsync(request, ct);
            await service.SaveInstallationTaskAsync(id, input, photos, ct);
            return Results.NoContent();
        }).Accepts<SolarTaskInput>("application/json", "multipart/form-data");
        agenda.MapPost("/{id:guid}/situacao", async (SolarEngineering service, Guid id, TaskStatus input, CancellationToken ct) =>
        {
            if (input.Action is not ("concluir" or "cancelar")) throw new InvalidData("Selecione uma ação para a tarefa.");
            await service.ChangeInstallationTaskAsync(id, input.Version, input.Action == "concluir", input.Reason, ct);
            return Results.NoContent();
        });
        agenda.MapGet("/{id:guid}/fotos/{foto:guid}", async (SolarEngineering service, Guid id, Guid foto, CancellationToken ct) =>
        {
            var file = await service.DownloadInstallationPhotoAsync(id, foto, ct);
            return Results.File(file.Content, file.Media, file.Name);
        });
    }

    private static async Task<(SolarTaskInput, IReadOnlyList<SolarFileInput>)> ReadTaskAsync(HttpRequest request, CancellationToken ct)
    {
        try
        {
            if (request.HasJsonContentType()) return (await request.ReadFromJsonAsync<SolarTaskInput>(ct)
                ?? throw new InvalidData("Informe os dados da tarefa."), []);
            if (!request.HasFormContentType) throw new InvalidData("Envie os dados em JSON ou formulário com fotos.");
            var form = await request.ReadFormAsync(ct);
            var data = form["dados"].ToString();
            if (data.Length is 0 or > 8192) throw new InvalidData("Informe os dados da tarefa.");
            var input = JsonSerializer.Deserialize<SolarTaskInput>(data, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new InvalidData("Informe os dados da tarefa.");
            return (input, await ReadPhotosAsync(form.Files, ct));
        }
        catch (JsonException) { throw new InvalidData("Confira o formato JSON da tarefa."); }
    }

    internal static async Task<IReadOnlyList<SolarFileInput>> ReadPhotosAsync(IReadOnlyList<IFormFile> files, CancellationToken ct)
    {
        if (files.Count > 5 || files.Sum(file => file.Length) > SolarSales.FileLimit)
            throw new InvalidData("Envie até cinco fotos, com no máximo 3 MB no total.");
        var photos = new List<SolarFileInput>();
        foreach (var file in files)
            photos.Add(await SolarUnitFormModel.ReadAttachmentAsync(file, ct) ?? throw new InvalidData("Selecione uma foto que contenha dados."));
        return photos;
    }
}
