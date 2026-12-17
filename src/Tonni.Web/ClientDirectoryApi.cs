using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

internal static class ClientDirectoryApi
{
    public static void MapClientDirectoryApi(this WebApplication app, Product product)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        if (product.Slug == "locacao")
            api.MapGet("/clientes/carteira", (CompanyService company, string? q, string? situacao, string? indicador, int? p, CancellationToken ct) =>
                company.RentalClientsAsync(new(q, situacao, indicador, p), ct));
        if (product.Slug == "climatizacao")
        {
            api.MapGet("/clientes/carteira", (CompanyService company, string? q, string? situacao, int? p, int? tamanho, bool? portal, CancellationToken ct) =>
                company.ClimateClientsAsync(new(q, situacao, p, tamanho, portal == true), ct));
            api.MapPost("/clientes/cadastro-inicial/previa", (ClimateClientRegistration service, ClimateInitialClientInput input, CancellationToken ct) =>
                service.PreviewAsync(input, ct));
            api.MapPost("/clientes/cadastro-inicial", async (ClimateClientRegistration service, ClimateInitialClientConfirmation input, HttpRequest request, CancellationToken ct) =>
            {
                var created = await service.SaveAsync(input, ct);
                return Results.Created($"{request.PathBase}/clientes?id={created.ClientId:D}", created);
            });
            api.MapPost("/clientes/situacao-em-lote", async (CompanyService company, ClimateClientStatusInput input, CancellationToken ct) =>
                new { alterados = await company.SetClimateClientStatusesAsync(input, ct) });
        }
        var contacts = api.MapGroup("/contatos");
        var addresses = api.MapGroup("/enderecos");
        MapRecords<ClientContact>(contacts, includeList: false);
        MapRecords<ClientAddress>(addresses);
        contacts.MapGet("", (ClientDirectory directory, Guid? cliente, string? q, bool? arquivados, int? page, int? size,
            string? tipo, string? marcador, bool? favoritos, CancellationToken ct) =>
        {
            var count = Math.Clamp(size ?? 25, 1, 100);
            return directory.ContactsAsync(cliente, q, arquivados == true, (Math.Clamp(page ?? 1, 1, 10000) - 1) * count,
                count, new(tipo, marcador, favoritos == true), ct);
        });
        if (product.Slug == "sst")
            contacts.MapPost("/arquivar-selecao", async (ClientDirectory directory, ContactArchiveTarget[] items, CancellationToken ct) =>
                Results.Ok(new { arquivados = await directory.ArchiveContactsAsync(items, ct) }));
        contacts.MapPost("", async (ClientDirectory directory, ContactInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await directory.SaveContactAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/contatos/{id:D}", new { id });
        });
        contacts.MapPut("/{id:guid}", async (ClientDirectory directory, Guid id, ContactInput input, CancellationToken ct) =>
        {
            await directory.SaveContactAsync(id, input, ct);
            return Results.NoContent();
        });
        addresses.MapPost("", async (ClientDirectory directory, AddressInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await directory.SaveAddressAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/enderecos/{id:D}", new { id });
        });
        addresses.MapPut("/{id:guid}", async (ClientDirectory directory, Guid id, AddressInput input, CancellationToken ct) =>
        {
            await directory.SaveAddressAsync(id, input, ct);
            return Results.NoContent();
        });
    }

    private static void MapRecords<T>(RouteGroupBuilder group, bool includeList = true) where T : class, IClientDirectoryEntry
    {
        if (includeList) group.MapGet("", (ClientDirectory directory, Guid? cliente, string? q, bool? arquivados, int? page, int? size, CancellationToken ct) =>
        {
            var count = Math.Clamp(size ?? 25, 1, 100);
            return directory.ListAsync<T>(cliente, q, arquivados == true, (Math.Clamp(page ?? 1, 1, 10000) - 1) * count, count, ct);
        });
        group.MapGet("/{id:guid}", (ClientDirectory directory, Guid id, CancellationToken ct) => directory.GetAsync<T>(id, ct));
        group.MapPost("/{id:guid}/situacao", async (ClientDirectory directory, Guid id, DirectoryState input, CancellationToken ct) =>
        {
            await directory.SetActiveAsync<T>(id, input.Active, input.Version, ct);
            return Results.NoContent();
        });
    }

    internal sealed record DirectoryState(bool Active, int Version);
}
