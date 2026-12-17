using System.Text.Json;
using Tonni.Application;

namespace Tonni.Web;

internal static class PestExpensesApi
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private sealed record ExpenseCancellation(bool Cancel, int Version, string? Reason);
    private sealed record ReferenceStatus(int Version, bool Active);

    public static void MapPestExpensesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/financeiro").RequireAuthorization();
        api.MapGet("", (PestExpenses expenses, string? q, string? tipo, string? situacao, DateOnly? inicio, DateOnly? fim, Guid? ordem,
            Guid? cobranca, Guid? fornecedor, Guid? categoria, int? page, CancellationToken ct) =>
            expenses.ListAsync(new(q, tipo, situacao, inicio, fim, ordem, cobranca, fornecedor, categoria), page ?? 1, false, ct));
        var references = api.MapGroup("/{resource:regex(^(fornecedores|categorias)$)}");
        references.MapGet("", (PestExpenseCatalog catalog, string resource, string? q, bool? arquivados, int? page, CancellationToken ct) =>
            catalog.ListAsync(resource, q, arquivados == true, page ?? 1, ct));
        references.MapGet("/{id:guid}", (PestExpenseCatalog catalog, string resource, Guid id, CancellationToken ct) =>
            catalog.ReadAsync(resource, id, ct));
        references.MapPost("", async (PestExpenseCatalog catalog, HttpRequest request, string resource, PestExpenseReferenceInput input, CancellationToken ct) =>
        {
            var id = await catalog.SaveAsync(resource, null, input, ct);
            return Results.Created($"{request.PathBase}/api/v1{PestExpenseCatalog.Path(resource)}/{id:D}", new { id });
        });
        references.MapPut("/{id:guid}", async (PestExpenseCatalog catalog, string resource, Guid id, PestExpenseReferenceInput input, CancellationToken ct) =>
        {
            await catalog.SaveAsync(resource, id, input, ct);
            return Results.NoContent();
        });
        references.MapPost("/{id:guid}/situacao", async (PestExpenseCatalog catalog, string resource, Guid id, ReferenceStatus input, CancellationToken ct) =>
        {
            await catalog.SetActiveAsync(resource, id, input.Version, input.Active, ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}", (PestExpenses expenses, Guid id, CancellationToken ct) => expenses.DetailAsync(id, ct));
        api.MapPost("", async (PestExpenses expenses, HttpRequest request, CancellationToken ct) =>
        {
            var id = await SaveAsync(expenses, null, request, ct);
            return Results.Created($"{request.PathBase}/api/v1/financeiro/{id:D}", new { id });
        }).Accepts<PestExpenseInput>("application/json", "multipart/form-data");
        api.MapPut("/{id:guid}", async (PestExpenses expenses, Guid id, HttpRequest request, CancellationToken ct) =>
        {
            await SaveAsync(expenses, id, request, ct);
            return Results.NoContent();
        }).Accepts<PestExpenseInput>("application/json", "multipart/form-data");
        api.MapPost("/{id:guid}/situacao", async (PestExpenses expenses, Guid id, ExpenseCancellation data, CancellationToken ct) =>
        {
            await expenses.SetCancelledAsync(id, data.Cancel, data.Version, data.Reason, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/pagamentos", async (PestExpenses expenses, Guid id, int? parcela, PayablePaymentInput data, CancellationToken ct) =>
            Results.Ok(new { id = await expenses.PayAsync(id, data, ct, parcela) }));
        api.MapPost("/{id:guid}/pagamentos/{payment:guid}/estorno", async (PestExpenses expenses, Guid id, Guid payment,
            PayableReversalInput data, CancellationToken ct) => Results.Ok(new { id = await expenses.ReverseAsync(id, payment, data, ct) }));
        api.MapGet("/{id:guid}/comprovantes/{file:guid}", async (PestExpenses expenses, Guid id, Guid file, HttpResponse response, CancellationToken ct) =>
        {
            var download = await expenses.DownloadAsync(id, file, ct);
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(download.Bytes, download.Media, download.Name);
        });
    }

    private static async Task<Guid> SaveAsync(PestExpenses expenses, Guid? id, HttpRequest request, CancellationToken ct)
    {
        expenses.Require(true);
        try
        {
            if (!request.HasFormContentType)
            {
                if (!request.HasJsonContentType()) throw new InvalidData("Envie os dados da despesa em JSON ou junto com o comprovante.");
                var data = await request.ReadFromJsonAsync<PestExpenseInput>(ct) ?? throw new InvalidData("Informe os dados da despesa.");
                return await expenses.SaveAsync(id, data, null, ct);
            }
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files[0].Name != "comprovante" || form["dados"].Count != 1)
                throw new InvalidData("Envie os dados e um único comprovante.");
            var input = JsonSerializer.Deserialize<PestExpenseInput>(form["dados"].ToString(), JsonOptions)
                ?? throw new InvalidData("Informe os dados da despesa.");
            var file = form.Files[0];
            await using var stream = file.OpenReadStream();
            return await expenses.SaveAsync(id, input, new(file.FileName, stream, file.Length), ct);
        }
        catch (JsonException) { throw new InvalidData("Confira os dados enviados para a despesa."); }
        catch (System.IO.InvalidDataException) { throw new InvalidData("Confira o formato e o tamanho do comprovante."); }
    }
}
