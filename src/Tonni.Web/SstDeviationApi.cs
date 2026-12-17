using Tonni.Application;

namespace Tonni.Web;

internal static class SstDeviationApi
{
    private sealed record Status(bool Active, int Version);
    private sealed record Filters(DateOnly? De, DateOnly? Ate, Guid? Estabelecimento, Guid? Auditor, Guid? Lider, string? Rota,
        string? Vinculo, Guid? Terceira, Guid? Categoria, bool? SemCategoria, bool? CategoriaExata, Guid? EstabelecimentoPrincipal, int? P)
    {
        public SstDeviationFilter Input => new(De, Ate, Estabelecimento, Auditor, Lider, Rota, Vinculo, Terceira, Categoria,
            SemCategoria == true, CategoriaExata == true, EstabelecimentoPrincipal);
    }

    public static void MapSstDeviationApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/desvios").RequireAuthorization();
        api.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });
        api.MapGet("", (SstDeviationReports reports, [AsParameters] Filters filter, CancellationToken ct) =>
            reports.ReadAsync(filter.Input, filter.P ?? 1, ct));
        api.MapGet("/exportar", async (SstDeviationReports reports, [AsParameters] Filters filter, string? secao, CancellationToken ct) =>
        {
            var file = await reports.ExportAsync(filter.Input, secao ?? "tudo", ct);
            return Results.File(file.Content, file.MediaType, file.Name);
        });
        api.MapGet("/classificacoes", (SstDeviationConfiguration service, CancellationToken ct) => service.CategoryOptionsAsync(null, ct));
        var categories = api.MapGroup("/categorias");
        categories.MapGet("", (SstDeviationConfiguration service, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.CategoryListAsync(q, arquivados == true, p ?? 1, ct));
        categories.MapGet("/{id:guid}", (SstDeviationConfiguration service, Guid id, CancellationToken ct) => service.CategoryAsync(id, ct));
        categories.MapPost("", async (SstDeviationConfiguration service, HttpRequest request, SstDeviationCategoryInput input, CancellationToken ct) =>
        {
            var id = await service.SaveCategoryAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/desvios/categorias/{id:D}", new { id });
        });
        categories.MapPut("/{id:guid}", async (SstDeviationConfiguration service, Guid id, SstDeviationCategoryInput input, CancellationToken ct) =>
        {
            await service.SaveCategoryAsync(id, input, ct);
            return Results.NoContent();
        });
        categories.MapPost("/{id:guid}/situacao", async (SstDeviationConfiguration service, Guid id, Status input, CancellationToken ct) =>
        {
            await service.SetCategoryActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
        var goals = api.MapGroup("/metas");
        goals.MapGet("", (SstDeviationConfiguration service, int? ano, string? q, bool? arquivados, int? p, CancellationToken ct) =>
            service.GoalListAsync(ano ?? SstTrainings.Today.Year, q, arquivados == true, p ?? 1, ct));
        goals.MapGet("/{id:guid}", (SstDeviationConfiguration service, Guid id, CancellationToken ct) => service.GoalAsync(id, ct));
        goals.MapPost("", async (SstDeviationConfiguration service, HttpRequest request, SstDeviationGoalInput input, CancellationToken ct) =>
        {
            var id = await service.SaveGoalAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/desvios/metas/{id:D}", new { id });
        });
        goals.MapPut("/{id:guid}", async (SstDeviationConfiguration service, Guid id, SstDeviationGoalInput input, CancellationToken ct) =>
        {
            await service.SaveGoalAsync(id, input, ct);
            return Results.NoContent();
        });
        goals.MapPost("/{id:guid}/situacao", async (SstDeviationConfiguration service, Guid id, Status input, CancellationToken ct) =>
        {
            await service.SetGoalActiveAsync(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }
}
