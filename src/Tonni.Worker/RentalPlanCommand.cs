using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class RentalPlanCommand
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private sealed record Command(string? Action, Guid Company, RentalPlanTerms? Plan, RentalPlanIssue? Invoice, RentalPlanReceipt? Payment,
        Guid? InvoiceId, Guid? PaymentId, int Version, string? Reason);

    internal static async Task RunAsync(CancellationToken ct)
    {
        var file = new FileInfo(Need("TONNI_PLAN_INPUT"));
        if (file.Length > 65_536) throw new InvalidOperationException("O arquivo de instrução deve ter até 64 KB.");
        await using var input = file.OpenRead();
        var request = await JsonSerializer.DeserializeAsync<Command>(input, Json, ct);
        if (request is null || request.Company == Guid.Empty) throw new InvalidOperationException("Informe a empresa de Locação no arquivo.");
        var product = Products.Find("locacao")!;
        var directory = Need("TONNI_KEY_DIRECTORY");
        var protection = DataProtectionProvider.Create(new DirectoryInfo(Path.GetFullPath(directory)),
            builder => builder.UseTonniIdentityKeys(product, directory));
        await using var db = LocalBootstrap.Connect(Need("TONNI_PLAN_DATABASE"), product);
        var service = new RentalPlanBilling(db, protection);
        var company = request.Company;
        var actor = Need("TONNI_PLAN_OPERATOR");
        object response = request.Action switch
        {
            "consultar-fatura" when request.InvoiceId is Guid invoice => await service.InvoiceAsync(company, invoice, ct),
            "configurar" when request.Plan is { } plan => new { version = await service.ConfigureAsync(company, plan, actor, ct) },
            "emitir" when request.Invoice is { } invoice => new { id = await service.IssueAsync(company, invoice, Recipient(), actor, ct) },
            "receber" when request.InvoiceId is Guid invoice && request.Payment is { } payment =>
                new { id = await service.ReceiveAsync(company, invoice, payment, actor, ct) },
            "estornar" when request.InvoiceId is Guid invoice && request.PaymentId is Guid payment =>
                new { version = await service.ReverseAsync(company, invoice, payment, request.Version, request.Reason, actor, ct) },
            "cancelar" when request.InvoiceId is Guid invoice =>
                new { version = await service.CancelAsync(company, invoice, request.Version, request.Reason, actor, ct) },
            _ => throw new InvalidOperationException("Confira a ação solicitada e os dados exigidos para o plano.")
        };
        Console.WriteLine(JsonSerializer.Serialize(response));
    }

    private static RentalPlanPixRecipient? Recipient()
    {
        var names = new[] { "TONNI_PLAN_PIX_TYPE", "TONNI_PLAN_PIX_KEY", "TONNI_PLAN_PIX_RECEIVER", "TONNI_PLAN_PIX_CITY" };
        if (names.All(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))) return null;
        return new(Need(names[0]), Need(names[1]), Need(names[2]), Need(names[3]));
    }

    private static string Need(string name) => Environment.GetEnvironmentVariable(name) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value : throw new InvalidOperationException($"Configure {name}.");
}
