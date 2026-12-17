using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record TeamPermissionFields(string[] Options, string[]? Selected);

internal static class TeamApi
{
    public static void MapTeamApi(this WebApplication app, Product product)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet("/equipe/unidades", (TeamAdministration team) => team.Units());
        api.MapGet("/equipe", (TeamAdministration team, Guid? unidade, string? q, string? perfil, bool? ativo, int? page, int? size, string? login, CancellationToken ct) =>
            team.MembersAsync(unidade, q, perfil, ativo, Offset(page, size), Size(size), ct, login));
        api.MapGet("/equipe/{id:guid}", (TeamAdministration team, Guid id, CancellationToken ct) => team.MemberAsync(id, ct));
        api.MapPut("/equipe/{id:guid}", async (TeamAdministration team, Guid id, TeamChange change, CancellationToken ct) =>
        {
            await team.UpdateMemberAsync(id, change, ct);
            return Results.NoContent();
        });
        api.MapGet("/equipe/convites", (TeamAdministration team, Guid? unidade, string? q, string? situacao, int? page, int? size, CancellationToken ct) =>
            team.InvitesAsync(unidade, q, situacao, Offset(page, size), Size(size), ct));
        api.MapPost("/equipe/convites", async (TeamAdministration team, ProductSession session, HttpRequest request, TeamInviteInput input, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(input.Name) || input.Operation is null) throw new InvalidData("Informe o nome e identifique o envio do convite.");
            var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública dos convites.");
            var id = await team.InviteAsync(input with { Branches = input.Branches ?? [] }, origin + request.PathBase + "/ativar", ct);
            return Results.Created($"{request.PathBase}/equipe?aba=convites", new { id });
        });
        api.MapPost("/equipe/convites/{id:guid}/revogar", async (TeamAdministration team, Guid id, CancellationToken ct) =>
        {
            await team.RevokeAsync(id, ct);
            return Results.NoContent();
        });
        if (product.Slug == "energia-solar")
        {
            var solar = api.MapGroup(TeamAdministration.SolarTeamPath);
            solar.MapGet("/{id:guid}", (TeamAdministration team, Guid id, CancellationToken ct) => team.SolarMemberAsync(id, ct));
            solar.MapPost("", async (TeamAdministration team, ProductSession session, Tonni.Infrastructure.FileVerification files,
                HttpRequest request, SolarTeamCreate input, CancellationToken ct) =>
            {
                var origin = session.PublicOrigin ?? throw new InvalidOperationException("Configure a origem pública dos convites.");
                var id = await team.InviteSolarAsync(input, origin + request.PathBase + "/ativar", null, files, ct);
                return Results.Created($"{request.PathBase}/equipe?aba=convites", new { id });
            });
            solar.MapPut("/{id:guid}", async (TeamAdministration team, Tonni.Infrastructure.FileVerification files, Guid id,
                SolarTeamChange input, CancellationToken ct) =>
            {
                await team.UpdateSolarMemberAsync(id, input, null, files, ct);
                return Results.NoContent();
            });
            solar.MapGet("/{id:guid}/foto", async (TeamAdministration team, Guid id, HttpResponse response, CancellationToken ct) =>
            {
                response.Headers.XContentTypeOptions = "nosniff";
                return Results.File(await team.SolarAvatarAsync(id, ct), "image/jpeg");
            });
        }
        if (product.Slug == "seguranca")
        {
            api.MapGet("/equipe/tecnicos", (TeamAdministration team, Guid? unidade, string? q, bool? ativo, int? page, int? size, CancellationToken ct) =>
                team.SecurityTechniciansAsync(unidade, q, ativo, Offset(page, size), Size(size), ct));
            api.MapGet("/equipe/tecnicos/{id:guid}", (TeamAdministration team, Guid id, CancellationToken ct) => team.SecurityTechnicianAsync(id, ct));
            api.MapPut("/equipe/tecnicos/{id:guid}", async (TeamAdministration team, Guid id, SecurityTechnicianChange input, CancellationToken ct) =>
            {
                await team.UpdateSecurityTechnicianAsync(id, input, ct);
                return Results.NoContent();
            });
        }
        if (product.Slug == "agua-e-gas")
        {
            api.MapGet("/equipe/usuarios", (TeamAdministration team, Guid? unidade, string? q, string? perfil, bool? ativo,
                int? page, int? size, string? login, HttpResponse response, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return team.WaterUsersAsync(unidade, q, perfil, ativo, page, size, ct, login);
            });
        }
        if (product.Slug == "climatizacao")
        {
            api.MapGet("/equipe/usuarios", (TeamAdministration team, Guid? unidade, string? q, string? perfil,
                bool? ativo, int? page, int? size, HttpResponse response, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return team.ClimateUsersAsync(unidade, q, perfil, ativo, page, size, ct);
            });
        }
        if (product.Slug == "sst")
        {
            api.MapGet("/equipe/usuarios", (TeamAdministration team, Guid? unidade, string? q, string? login, string? nome,
                string? empregador, string? perfil, bool? ativo, string? ordem, int? page, int? size, CancellationToken ct) =>
                team.SstUsersAsync(new(unidade, q, login, nome, empregador, perfil, ativo, ordem, page, size), ct));
            api.MapPost("/equipe/convites/revogar-selecao", async (TeamAdministration team, Guid[] ids, CancellationToken ct) =>
                Results.Ok(new { revogados = await team.RevokeBatchAsync(ids, ct) }));
        }
        if (TeamAdministration.SupportsAccessModels(product.Slug))
        {
            var models = api.MapGroup(TeamAdministration.AccessModelsPath);
            models.MapGet("", (TeamAdministration team, Guid? unidade, string? q, bool? ativo, int? p, CancellationToken ct) =>
                team.AccessModelsAsync(unidade ?? team.CurrentBranch, q, ativo, p ?? 1, ct));
            models.MapGet("/{id:guid}", (TeamAdministration team, Guid id, CancellationToken ct) => team.AccessModelAsync(id, ct));
            models.MapPost("", async (TeamAdministration team, TeamAccessModelInput input, HttpRequest request, CancellationToken ct) =>
            {
                var id = await team.SaveAccessModelAsync(null, input, ct);
                return Results.Created($"{request.PathBase}/api/v1{TeamAdministration.AccessModelsPath}/{id:D}", new { id });
            });
            models.MapPut("/{id:guid}", async (TeamAdministration team, Guid id, TeamAccessModelInput input, CancellationToken ct) =>
            {
                await team.SaveAccessModelAsync(id, input, ct);
                return Results.NoContent();
            });
        }
        api.MapGet("/perfis/{branch:guid}/{role}", (TeamAdministration team, Guid branch, string role, CancellationToken ct) => team.ProfileAsync(branch, role, ct));
        api.MapPut("/perfis/{branch:guid}/{role}", async (TeamAdministration team, Guid branch, string role, TeamProfileChange input, CancellationToken ct) =>
        {
            await team.SaveProfileAsync(branch, role, input, ct);
            return Results.NoContent();
        });
    }

    private static int Size(int? size) => Math.Clamp(size ?? 25, 1, 100);
    private static int Offset(int? page, int? size) => (Math.Clamp(page ?? 1, 1, 10000) - 1) * Size(size);
}
