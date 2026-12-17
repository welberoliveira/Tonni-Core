using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

internal static class FiscalApi
{
    private sealed record Simulation(Guid Operation, int Version);
    private sealed record Archive(int Version, bool Archived, string? Reason);
    private sealed record FiscalQuery(Guid Submission, int Version);
    private sealed record AccountantConfirmation(string? Confirmation);

    public static void MapFiscalApi(this WebApplication app)
    {
        var group = app.MapGroup("/api/v1/fiscal").RequireAuthorization();
        MapNfse(group);
        if (Nfe.Supports(app.Services.GetRequiredService<Product>().Slug)) MapNfe(group);
        if (app.Services.GetRequiredService<Product>().Slug == "agua-e-gas") MapAccountant(group);
        if (app.Services.GetRequiredService<Product>().Slug == "climatizacao")
        {
            group.MapGet("/notas", (FiscalDocuments fiscal, string? q, DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) =>
                fiscal.ClimateInvoicesAsync(q, inicio, fim, p ?? 1, ct));
            group.MapGet("/configuracao", (FiscalDocuments fiscal, CancellationToken ct) => fiscal.ClimateConfigurationAsync(ct));
            group.MapPut("/configuracao", async (FiscalDocuments fiscal, ClimateFiscalInput input, CancellationToken ct) =>
            {
                await fiscal.SaveClimateConfigurationAsync(input, ct);
                return Results.NoContent();
            });
        }
        if (app.Services.GetRequiredService<Product>().Slug == "extintores")
        {
            MapInvalidations(group);
            group.MapGet("/emitidas/{tipo}", (FiscalDocuments fiscal, HttpResponse response, string tipo, string? q,
                DateOnly? inicio, DateOnly? fim, int? p, CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return fiscal.WorkshopIssuedAsync(tipo, q, inicio, fim, p ?? 1, ct);
            });
        }
        MapShared(group);
    }

    private static void MapInvalidations(RouteGroupBuilder group)
    {
        var requests = group.MapGroup("/inutilizacoes");
        requests.MapGet("", (NfeInvalidations service, int? ano, string? situacao, int? p, CancellationToken ct) =>
            service.ListAsync(ano, situacao, p ?? 1, ct));
        requests.MapGet("/{id:guid}", (NfeInvalidations service, Guid id, CancellationToken ct) => service.GetAsync(id, ct));
        requests.MapPost("/previa", (NfeInvalidations service, NfeInvalidationInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        requests.MapPost("", async (NfeInvalidations service, NfeInvalidationInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.QueueAsync(input, ct);
            return Results.Accepted($"{request.PathBase}/api/v1/fiscal/inutilizacoes/{id:D}", new { id });
        });
        requests.MapPost("/{id:guid}/reenviar", async (NfeInvalidations service, Guid id, RetryInvalidation input, CancellationToken ct) =>
        {
            await service.RetryAsync(id, input.Version, ct);
            return Results.Accepted();
        });
        requests.MapGet("/{id:guid}/xml/{arquivo}", async (NfeInvalidations service, Guid id, string arquivo, HttpResponse response, CancellationToken ct) =>
        {
            if (arquivo is not ("pedido" or "retorno")) throw new MissingRecord();
            var file = await service.XmlAsync(id, arquivo == "retorno", ct);
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Content, "application/xml", file.Name);
        });
    }

    private sealed record RetryInvalidation(int Version);

    private static void MapAccountant(RouteGroupBuilder group)
    {
        var accountant = group.MapGroup("/enviar-contador");
        accountant.MapGet("", (WaterFiscalAccountant service, CancellationToken ct) => service.HistoryAsync(ct));
        accountant.MapPost("/previa", (WaterFiscalAccountant service, FiscalAccountantInput input, CancellationToken ct) => service.PreviewAsync(input, ct));
        accountant.MapPost("", async (WaterFiscalAccountant service, AccountantConfirmation input, CancellationToken ct) =>
            Results.Accepted(value: new { id = await service.QueueAsync(input.Confirmation, ct) }));
    }

    private static void MapNfe(RouteGroupBuilder group)
    {
        group.MapGet("/{id:guid}/nfe", (Nfe nfe, Guid id, CancellationToken ct) => nfe.RowsAsync(id, ct));
        group.MapPost("/{id:guid}/nfe", async (Nfe nfe, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie o XML da NF-e em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (!int.TryParse(form["version"], out var version) || !Guid.TryParse(form["operation"], out var operation))
                throw new Tonni.Application.InvalidData("Informe a versão do documento e o identificador do envio.");
            var sent = await nfe.QueueAsync(id, version, operation, await ReadNfeAsync(form.Files.GetFile("xml"), ct), ct);
            return Results.Accepted(value: new { id = sent });
        });
        group.MapPost("/{id:guid}/nfe/consultar", async (Nfe nfe, Guid id, FiscalQuery request, CancellationToken ct) =>
        {
            await nfe.QueryAsync(id, request.Submission, request.Version, ct);
            return Results.Accepted();
        });
        group.MapGet("/{id:guid}/nfe/{envio:guid}/xml", async (Nfe nfe, Guid id, Guid envio, HttpResponse response, CancellationToken ct) =>
        {
            var file = await nfe.InvoiceAsync(id, envio, ct);
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Content, "application/xml", file.Name);
        });
    }

    private static void MapNfse(RouteGroupBuilder group)
    {
        group.MapGet("/emitente", (FiscalDocuments fiscal, CancellationToken ct) => fiscal.IssuerAsync(ct));
        group.MapPut("/emitente", async (FiscalDocuments fiscal, FiscalIssuerInput input, CancellationToken ct) =>
        {
            await fiscal.SaveIssuerAsync(input, ct);
            return Results.NoContent();
        });
        group.MapGet("/{id:guid}/nfse", (Nfse nfse, Guid id, CancellationToken ct) => nfse.RowsAsync(id, ct));
        group.MapPost("/{id:guid}/nfse", async (Nfse nfse, FiscalDocuments fiscal, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            fiscal.RequireIssue();
            if (!request.HasFormContentType) throw new Tonni.Application.InvalidData("Envie a DPS em um formulário com o arquivo XML.");
            var form = await request.ReadFormAsync(ct);
            if (!int.TryParse(form["version"], out var version) || !Guid.TryParse(form["operation"], out var operation))
                throw new Tonni.Application.InvalidData("Informe a versão do documento e o identificador do envio.");
            var sent = await nfse.QueueAsync(id, version, operation, await ReadDpsAsync(form.Files.GetFile("dps"), ct), ct);
            return Results.Accepted(value: new { id = sent });
        });
        group.MapPost("/{id:guid}/nfse/consultar", async (Nfse nfse, Guid id, FiscalQuery request, CancellationToken ct) =>
        {
            await nfse.QueryAsync(id, request.Submission, request.Version, ct);
            return Results.Accepted();
        });
        group.MapGet("/{id:guid}/nfse/{envio:guid}/xml", async (Nfse nfse, Guid id, Guid envio, HttpResponse response, CancellationToken ct) =>
        {
            var file = await nfse.InvoiceAsync(id, envio, ct);
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Content, "application/xml", file.Name);
        });
    }

    private static void MapShared(RouteGroupBuilder group)
    {
        group.MapGet("", (FiscalDocuments fiscal, string? q, string? ambiente, string? situacao, int? p, CancellationToken ct) =>
            fiscal.ListAsync(q, ambiente, situacao, p ?? 1, ct));
        group.MapGet("/origens", (FiscalDocuments fiscal, string? q, CancellationToken ct) => fiscal.SourcesAsync(q, null, ct));
        group.MapGet("/{id:guid}", (FiscalDocuments fiscal, Guid id, int? p, CancellationToken ct) => fiscal.GetAsync(id, p ?? 1, ct));
        group.MapPost("/previa", (FiscalDocuments fiscal, FiscalInput input, CancellationToken ct) => fiscal.PreviewAsync(null, input, ct));
        group.MapPost("/{id:guid}/previa", (FiscalDocuments fiscal, Guid id, FiscalInput input, CancellationToken ct) => fiscal.PreviewAsync(id, input, ct));
        group.MapPost("", async (FiscalDocuments fiscal, FiscalInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await fiscal.SaveAsync(null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1/fiscal/{id:D}", new { id });
        });
        group.MapPut("/{id:guid}", async (FiscalDocuments fiscal, Guid id, FiscalInput input, CancellationToken ct) =>
        {
            await fiscal.SaveAsync(id, input, ct);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/simular", (FiscalDocuments fiscal, Guid id, Simulation input, CancellationToken ct) =>
            fiscal.SimulateAsync(id, input.Operation, input.Version, ct));
        group.MapPost("/{id:guid}/situacao", async (FiscalDocuments fiscal, Guid id, Archive input, CancellationToken ct) =>
        {
            await fiscal.SetArchivedAsync(id, input.Version, input.Archived, input.Reason, ct);
            return Results.NoContent();
        });
        group.MapGet("/{id:guid}/pdf", async (FiscalDocuments fiscal, Guid id, int? tentativa, CancellationToken ct) =>
        {
            var doc = await fiscal.DocumentAsync(id, tentativa, ct);
            return Results.File(doc.Bytes, "application/pdf", doc.Name);
        });
    }

    internal static Task<byte[]> ReadDpsAsync(IFormFile? file, CancellationToken ct) => ReadFiscalXmlAsync(file, NfseXml.Limit,
        "Selecione o XML da DPS assinada, com até 1 MB.", ct);

    internal static Task<byte[]> ReadNfeAsync(IFormFile? file, CancellationToken ct) => ReadFiscalXmlAsync(file, NfeXml.Limit,
        "Selecione o XML da NF-e assinada, com até 500 kB.", ct);

    private static async Task<byte[]> ReadFiscalXmlAsync(IFormFile? file, int limit, string error, CancellationToken ct)
    {
        if (file is null || file.Length <= 0 || file.Length > limit) throw new Tonni.Application.InvalidData(error);
        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, ct);
        return content.ToArray();
    }
}
