using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web;

internal static class SstStructureApi
{
    private sealed record Change(bool Active, int Version);
    private sealed record ImportRequest(string? Previa);
    private sealed record WorkerCpfSearch(string? Cpf);
    private sealed record TransferConfirmation(string? Previa);

    public static void MapSstStructureApi(this WebApplication app)
    {
        app.MapGet("/api/v1/estrutura-ocupacional", (SstStructure service, string? grupo, Guid? empregador, Guid? estabelecimento, Guid? ambienteExterno,
            CancellationToken ct) => service.OccupationalViewAsync(new(grupo, empregador, estabelecimento, ambienteExterno), export: true, ct)).RequireAuthorization();
        var api = app.MapGroup("/api/v1/estrutura/{recurso}").RequireAuthorization();
        app.MapGet("/api/v1/estrutura/empregadores/carteira", (SstStructure service, string? q, Guid? pai, string? nome,
            string? inscricao, string? empregador, string? responsavel, bool? arquivados, string? ordem, int? page, int? size,
            CancellationToken ct) => service.EstablishmentPageAsync(new(q, pai, nome, inscricao, empregador, responsavel,
                arquivados == true, ordem, page, size), ct)).RequireAuthorization();
        app.MapGet("/api/v1/estrutura/setores/carteira", (SstStructure service, string? q, Guid? pai, string? estabelecimento,
            string? cbo, string? funcao, string? situacao, string? ordem, int? page, int? size, CancellationToken ct) =>
            service.RoleDirectoryAsync(new(q, pai, estabelecimento, cbo, funcao, situacao, ordem, page, size), ct)).RequireAuthorization();
        var workers = app.MapGroup("/api/v1/estrutura/trabalhadores/carteira").RequireAuthorization();
        workers.MapGet("", (SstStructure service, string? q, Guid? pai, Guid? funcaoId, Guid? ghe, string? nome, string? matricula, string? estabelecimento,
            string? funcao, string? situacao, string? ordem, int? page, int? size, [FromQuery(Name = "afastados-hoje")] bool? absentToday,
            [FromQuery(Name = "exames-pendentes")] bool? pendingExams, string? vinculo,
            [FromQuery(Name = "s2240-desatualizado")] bool? exposureReview, string? ambiente, string? buscaCpf, bool? encarregados, Guid? terceiro,
            string? biometria, CancellationToken ct) =>
            service.WorkerDirectoryAsync(new(q, pai, funcaoId, ghe, nome, matricula, estabelecimento, funcao, situacao, ordem, page, size,
                absentToday == true, pendingExams == true, vinculo, exposureReview == true, ambiente, buscaCpf, encarregados == true, terceiro, biometria), ct));
        workers.MapPost("/busca-cpf", async (SstStructure service, WorkerCpfSearch input, CancellationToken ct) =>
            Results.Ok(new { filtro = await service.CreateWorkerCpfFilterAsync(input.Cpf, ct) }));
        var transfers = app.MapGroup("/api/v1/estrutura/trabalhadores/transferencias").RequireAuthorization();
        transfers.MapGet("", (SstWorkerTransfers service, int? page, CancellationToken ct) => service.ListAsync(page ?? 1, ct));
        transfers.MapGet("/{id:guid}", (SstWorkerTransfers service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        transfers.MapGet("/candidatos", (SstWorkerTransfers service, Guid origem, string? q, int? page, CancellationToken ct) =>
            service.CandidatesAsync(origem, q, page ?? 1, ct));
        transfers.MapPost("/previa", (SstWorkerTransfers service, SstTransferInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        transfers.MapPost("/confirmar", (SstWorkerTransfers service, TransferConfirmation input, CancellationToken ct) =>
            service.ConfirmAsync(input.Previa, ct));
        api.MapGet("", (SstStructure service, string recurso, string? q, Guid? pai, bool? arquivados, int? page,
            [FromQuery(Name = "afastados-hoje")] bool? absentToday, [FromQuery(Name = "exames-pendentes")] bool? pendingExams,
            string? vinculo, [FromQuery(Name = "s2240-desatualizado")] bool? exposureReview, string? ambiente, Guid? funcaoId, string? finalInscricao, CancellationToken ct) =>
            service.ListAsync(recurso, q, pai, arquivados ?? false, page ?? 1, ct, absentToday == true, pendingExams == true,
                vinculo, exposureReview == true, ambiente, funcaoId, finalInscricao));
        api.MapGet("/{id:guid}", (SstStructure service, string recurso, Guid id, CancellationToken ct) => service.GetAsync(recurso, id, ct));
        api.MapGet("/{id:guid}/s2240", (SstStructure service, string recurso, Guid id, string? ambiente, CancellationToken ct) =>
            service.ExposureReviewsAsync(recurso, id, ambiente, ct));
        api.MapPost("", async (SstStructure service, string recurso, SstStructureInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(recurso, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/estrutura/{recurso}/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstStructure service, string recurso, Guid id, SstStructureInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(recurso, id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/vincular", async (SstStructure service, string recurso, Guid id, SstStructureInput input, CancellationToken ct) =>
        {
            if (recurso != SstStructure.Workers) throw new MissingRecord();
            await service.SaveAsync(recurso, id, input, ct, linkLegacy: true);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstStructure service, string recurso, Guid id, Change input, CancellationToken ct) =>
        {
            await service.SetActiveAsync(recurso, id, input.Version, input.Active, ct);
            return Results.NoContent();
        });

        var uploads = app.MapGroup("/api/v1/estrutura/trabalhadores/importacoes").RequireAuthorization();
        uploads.MapGet("", (SstWorkerImports service, Guid? estabelecimento, int? page, CancellationToken ct) =>
            service.ListAsync(estabelecimento, page ?? 1, ct));
        uploads.MapGet("/{id:guid}", (SstWorkerImports service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        uploads.MapGet("/modelo", (SstStructure service) =>
        {
            service.Require(SstStructure.Workers);
            return Results.File(SstWorkerImports.Template(), "text/csv; charset=utf-8", "modelo-trabalhadores-sst.csv");
        });
        uploads.MapPost("/previa", async (SstWorkerImports service, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie o estabelecimento e a planilha em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (!Guid.TryParse(form["estabelecimento"], out var establishment) || establishment == Guid.Empty)
                throw new InvalidData("Selecione o estabelecimento do lote.");
            if (form.Files.Count != 1 || form.Files.GetFile("planilha") is not { } file) throw new InvalidData("Selecione uma planilha de trabalhadores.");
            await using var stream = file.OpenReadStream();
            return await service.PreviewAsync(establishment, new Upload(file.FileName, stream, file.Length), ct);
        });
        uploads.MapPost("/confirmar", async (SstWorkerImports service, ImportRequest input, HttpRequest request, CancellationToken ct) =>
        {
            var processing = await service.ConfirmAsync(input.Previa, ct);
            return Results.Created($"{request.PathBase}/api/v1/estrutura/trabalhadores/importacoes/{processing.Id:D}", processing);
        });

        var groupImports = app.MapGroup("/api/v1/estrutura/ghe/importacoes").RequireAuthorization();
        app.MapGet("/api/v1/estrutura/ghe/carteira", (SstStructure service, string? q, Guid? pai, string? nome, string? ambiente,
            string? funcao, string? projeto, bool? arquivados, string? ordem, int? page, int? size, CancellationToken ct) =>
            service.GroupDirectoryAsync(new(q, pai, nome, ambiente, funcao, projeto, arquivados == true, ordem, page, size), ct)).RequireAuthorization();
        groupImports.MapGet("", (SstGroupImports service, int? page, CancellationToken ct) => service.ListAsync(page ?? 1, ct));
        groupImports.MapGet("/{id:guid}", (SstGroupImports service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        groupImports.MapPost("/previa", async (SstGroupImports service, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new InvalidData("Envie os estabelecimentos e a planilha em um formulário.");
            var form = await request.ReadFormAsync(ct);
            var sites = form["estabelecimento"].Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty).ToArray();
            if (sites.Contains(Guid.Empty)) throw new InvalidData("Selecione estabelecimentos válidos.");
            if (form.Files.Count != 1 || form.Files.GetFile("planilha") is not { } file) throw new InvalidData("Selecione uma planilha de GHE.");
            if (file.Length > SstGroupSheet.MaxBytes) throw new InvalidData("Selecione uma planilha de até 2 MB.");
            await using var stream = file.OpenReadStream();
            return await service.PreviewAsync(sites, new Upload(file.FileName, stream, file.Length), ct);
        });
        groupImports.MapPost("/confirmar", async (SstGroupImports service, ImportRequest input, HttpRequest request, CancellationToken ct) =>
        {
            var receipt = await service.ConfirmAsync(input.Previa, ct);
            return Results.Created($"{request.PathBase}/api/v1/estrutura/ghe/importacoes/{receipt.Id:D}", receipt);
        });
        var batches = app.MapGroup("/api/v1/estrutura/ghe/acoes-em-massa").RequireAuthorization();
        batches.MapPost("/opcoes", (SstGroupBatches service, SstGroupBatchInput input, string? q, CancellationToken ct) =>
            service.OptionsAsync(input, q, ct));
        batches.MapPost("/previa", (SstGroupBatches service, SstGroupBatchInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        batches.MapPost("/confirmar", async (SstGroupBatches service, ImportRequest input, CancellationToken ct) =>
            Results.Ok(new { alteracoes = await service.ConfirmAsync(input.Previa, ct) }));
    }
}
