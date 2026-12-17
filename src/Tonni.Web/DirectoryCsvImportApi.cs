using Tonni.Application;

namespace Tonni.Web;

internal static class DirectoryCsvImportApi
{
    public static void MapDirectoryCsvImportApi(this WebApplication app, string segment)
    {
        var api = app.MapGroup("/api/v1" + DirectoryCsvImports.PathFor(segment)).RequireAuthorization();
        api.MapGet("/tipos", (DirectoryCsvImports imports) => imports.Options());
        api.MapGet("/modelo/{kind}", (DirectoryCsvImports imports, string kind, string? formato) =>
        {
            var (bytes, type, name) = Template(imports, kind, formato);
            return Results.File(bytes, type, name);
        });
        api.MapPost("/previa/{kind}", async (DirectoryCsvImports imports, string kind, HttpRequest request, CancellationToken ct) =>
        {
            imports.Require(kind);
            if (!request.HasFormContentType) throw new InvalidData("Envie a planilha como arquivo de formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1) throw new InvalidData("Selecione um único arquivo.");
            var file = form.Files[0];
            await using var source = file.OpenReadStream();
            return await imports.PreviewAsync(kind, new(file.FileName, source, file.Length), ct);
        });
        api.MapPost("/confirmar", (DirectoryCsvImports imports, ConfirmImport input, CancellationToken ct) => imports.ConfirmAsync(input.Token, ct));
        api.MapGet("/historico", (DirectoryCsvImports imports, string? tipo, int? p, CancellationToken ct) => imports.ListAsync(tipo, p ?? 1, ct));
        api.MapGet("/historico/{id:guid}", (DirectoryCsvImports imports, Guid id, CancellationToken ct) => imports.ReadAsync(id, ct));
    }

    internal static (byte[] Bytes, string Type, string Name) Template(DirectoryCsvImports imports, string kind, string? format)
    {
        if (format is null or "" or "csv") return (imports.Template(kind), "text/csv; charset=utf-8", imports.ModelName(kind, "csv"));
        if (format == "xlsx" && imports.AcceptsWorkbook)
        {
            var columns = imports.TemplateColumns(kind);
            var bytes = SpreadsheetExport.Write("Clientes", columns, [35, 45, 20, 35, 35], []);
            return (bytes, SpreadsheetExport.ContentType, imports.ModelName(kind, "xlsx"));
        }
        throw new InvalidData("Selecione um formato disponível para o modelo.");
    }

    private sealed record ConfirmImport(string? Token);
}
