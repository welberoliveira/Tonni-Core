using Tonni.Application;
using Tonni.Web.Pages;

namespace Tonni.Web;

internal sealed record OrderClientSearch(string? Q, int? Page, Guid? FormCompany = null, Guid? FormBranch = null)
{
    public void RequireFormContext(Access access)
    {
        if (FormCompany.HasValue || FormBranch.HasValue)
            RecordForm.RequireFormContext(access, FormCompany ?? Guid.Empty, FormBranch ?? Guid.Empty);
    }
}

internal static class ClimateOrderIntakeApi
{
    internal static void MapClimateOrderIntakeApi(this WebApplication app)
    {
        app.MapPost("/api/v1/ordens/clientes/pesquisar", (CompanyService service, Access access, OrderClientSearch input, CancellationToken ct) =>
        {
            input.RequireFormContext(access);
            return service.SearchClimateOrderClientsAsync(input.Q, input.Page ?? 1, ct);
        }).RequireAuthorization().WithName("PesquisarClientesDaOrdemClimatizacao");
        var intake = app.MapGroup("/api/v1/ordens/abertura").RequireAuthorization();
        intake.MapGet("/opcoes", (ClimateOrderIntake service, CancellationToken ct) => service.OptionsAsync(ct));
        intake.MapGet("/itens", (ClimateOrderIntake service, CancellationToken ct) => service.ItemChoicesAsync(ct));
        intake.MapGet("/enderecos", (Guid cliente, Guid? local, ClimateOrderIntake service, CancellationToken ct) =>
            service.AddressOptionsAsync(cliente, local, ct));
        var drafts = app.MapGroup("/api/v1/ordens/rascunhos").RequireAuthorization();
        drafts.MapGet("", (int? p, ClimateOrderDrafts service, CancellationToken ct) => service.ListAsync(p ?? 1, ct));
        drafts.MapGet("/{id:guid}", (Guid id, ClimateOrderDrafts service, CancellationToken ct) => service.ReadAsync(id, ct));
        drafts.MapPost("", async (ClimateOrderDraftData data, ClimateOrderDrafts service, CancellationToken ct) =>
        {
            await service.SaveAsync(data, ct);
            return Results.NoContent();
        });
        drafts.MapPost("/{id:guid}/servicos", async (Guid id, ClimateDraftServiceRegistration input,
            ClimateOrderCatalogRegistration service, CancellationToken ct) =>
            Results.Ok(new { id = await service.RegisterServiceAsync(id, input, ct) }));
        drafts.MapPost("/{id:guid}/produtos", async (Guid id, ClimateDraftProductRegistration input,
            ClimateOrderCatalogRegistration service, CancellationToken ct) =>
            Results.Ok(new { id = await service.RegisterProductAsync(id, input, ct) }));
        drafts.MapDelete("/{id:guid}", async (Guid id, int version, ClimateOrderDrafts service, CancellationToken ct) =>
        {
            await service.DiscardAsync(id, version, ct);
            return Results.NoContent();
        });
        intake.MapPost("", async (ClimateOrderIntake service, ClimateOrderIntakeInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.CreateAsync(input, ct);
            return Results.Created($"{request.PathBase}/api/v1/ordens/{id:D}", new { id });
        });
    }
}
