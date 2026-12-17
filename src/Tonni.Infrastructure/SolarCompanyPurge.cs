using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public sealed class SolarCompanyPurge(TonniDb db, TimeProvider clock)
{
    public const string Procedure = "empresa_excluir_solar_v38";

    public async Task<Guid[]> FindExpiredAsync(CancellationToken ct)
    {
        RequireSolar();
        var cutoff = clock.GetUtcNow() - SolarCompanyRetention.Window;
        return await db.Companies.IgnoreQueryFilters().AsNoTracking().Where(row => row.SolarClosedAt <= cutoff)
            .OrderBy(row => row.SolarClosedAt).ThenBy(row => row.Id).Select(row => row.Id).ToArrayAsync(ct);
    }

    public async Task<bool> PurgeAsync(Guid company, Func<Guid, CancellationToken, Task> removeObjects, CancellationToken ct)
    {
        RequireSolar();
        if (company == Guid.Empty) throw new ArgumentException("Identifique a empresa a excluir.", nameof(company));

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await InvokeAsync(company, filesRemoved: false, ct)) return false;

        await removeObjects(company, ct);
        if (!await InvokeAsync(company, filesRemoved: true, ct))
            throw new InvalidOperationException("O encerramento da empresa mudou durante a exclusão.");
        if (transaction is not null) await transaction.CommitAsync(ct);
        return true;
    }

    private async Task<bool> InvokeAsync(Guid company, bool filesRemoved, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = $"CALL `{db.Table(Procedure)}`(@empresa, @arquivos)";
        var id = command.CreateParameter();
        id.ParameterName = "@empresa";
        id.Value = company.ToString("D");
        command.Parameters.Add(id);
        var confirmed = command.CreateParameter();
        confirmed.ParameterName = "@arquivos";
        confirmed.Value = filesRemoved;
        command.Parameters.Add(confirmed);
        return Convert.ToBoolean(await command.ExecuteScalarAsync(ct));
    }

    private void RequireSolar()
    {
        if (db.ProductSlug != "energia-solar") throw new InvalidOperationException("A exclusão de conta pertence a Energia Solar.");
    }
}
