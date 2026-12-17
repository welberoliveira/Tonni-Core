using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Worker;

internal static class SstClinicalBootstrap
{
    private sealed record Request(Guid Company, Guid Branch, Guid Validator, Guid Account, Guid Professional, string? Scope, DateOnly? ExpiresOn);

    internal static async Task RunAsync(TonniDb db, CancellationToken ct)
    {
        if (db.ProductSlug != "sst") throw new InvalidOperationException("Selecione o segmento SST.");
        var path = Environment.GetEnvironmentVariable("TONNI_SST_INITIAL_GRANT_FILE")
            ?? throw new InvalidOperationException("Configure o arquivo de validação da autorização inicial.");
        await using var stream = File.OpenRead(path);
        var input = await JsonSerializer.DeserializeAsync<Request>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct)
            ?? throw new InvalidOperationException("Confira os dados da autorização inicial.");
        if (new[] { input.Company, input.Branch, input.Validator, input.Account, input.Professional }.Contains(Guid.Empty))
            throw new Tonni.Application.InvalidData("Informe a empresa, a filial, o validador, a conta e o profissional.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var access = new Access();
        var audit = new AccessService(db, access);
        await audit.ResolveLocalAsync(input.Validator, true, input.Company, input.Branch, ct);
        var service = new SstClinicalAuthorizations(db, access, audit, new EphemeralDataProtectionProvider());
        var id = await service.BootstrapAsync(new(input.Account, input.Professional, input.Scope, input.ExpiresOn), ct);
        await transaction.CommitAsync(ct);
        Console.WriteLine($"Autorização clínica provisionada. Identificador {id:D}");
    }
}
