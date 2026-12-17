using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record IntegrationInput(Guid Operation, string? Connector, string? Environment, string? Reference, int Version = 0);
public sealed record IntegrationVerificationInput(Guid Operation, int Version, Guid? Previous = null);
public sealed record IntegrationPreview(string Company, string Branch, IntegrationConnector Connector, string Environment, string Reference, string Verification);
public sealed record IntegrationRow(CompanyIntegration Record, IntegrationConnector Connector, IntegrationCheck? Latest)
{
    public string Status => !Record.Active ? "Arquivada" : Latest?.Result ?? "Aguardando verificação";
}
public sealed record IntegrationDirectory(AllowedUnit Unit, IReadOnlyList<IntegrationConnector> Catalog, IReadOnlyList<IntegrationRow> Rows);
public sealed record IntegrationDetail(IntegrationRow Item, AllowedUnit Unit, IReadOnlyList<IntegrationCheck> Checks, bool HasNext);
public sealed record IntegrationHistory(IntegrationCheck Check, IReadOnlyList<IntegrationAttempt> Attempts);

public sealed class CompanyIntegrations(TonniDb db, Access access, AccessService audit, Product product)
{
    public IReadOnlyList<IntegrationConnector> Catalog => IntegrationCatalog.For(product);
    public bool CanUseTools(Guid? branch) => access.Unit.Can(Permission.Operations) && (branch is null || branch == access.BranchId);

    public AllowedUnit[] Units()
    {
        access.RequireAdmin();
        return access.Units.Where(row => row.CompanyId == access.CompanyId && row.Administrator && row.Active)
            .OrderByDescending(row => row.IsHeadquarters).ThenBy(row => row.Branch).ToArray();
    }

    private AllowedUnit Unit(Guid? branch) => Units().SingleOrDefault(row => row.BranchId == (branch ?? access.BranchId)) ?? throw new MissingRecord();

    private IQueryable<T> Local<T>(IQueryable<T> rows, Guid branch) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == branch);

    public async Task<IntegrationDirectory> ListAsync(Guid? branch, CancellationToken ct)
    {
        var unit = Unit(branch);
        var rows = await Local(db.Integrations, unit.BranchId).AsNoTracking().OrderBy(row => row.Connector).ToArrayAsync(ct);
        var checks = Local(db.IntegrationChecks, unit.BranchId).AsNoTracking();
        var latest = await (from row in Local(db.Integrations, unit.BranchId).AsNoTracking()
            select checks.Where(check => check.IntegrationId == row.Id && check.Version == row.Version)
                .OrderByDescending(check => check.Requested).ThenByDescending(check => check.Id).FirstOrDefault()).ToArrayAsync(ct);
        var byIntegration = latest.OfType<IntegrationCheck>().ToDictionary(check => check.IntegrationId);
        var catalog = Catalog;
        return new(unit, catalog, rows.Select(row => new IntegrationRow(row, Connector(row.Connector), byIntegration.GetValueOrDefault(row.Id))).ToArray());
    }

    public async Task<IntegrationDetail> DetailAsync(Guid id, Guid? branch, CancellationToken ct, int page = 1)
    {
        var unit = Unit(branch);
        var row = await FindAsync(id, unit.BranchId, ct);
        var checks = Local(db.IntegrationChecks, unit.BranchId).AsNoTracking().Where(check => check.IntegrationId == id)
            .OrderByDescending(check => check.Requested).ThenByDescending(check => check.Id);
        var latest = await checks.FirstOrDefaultAsync(check => check.Version == row.Version, ct);
        var history = await checks.Skip((Math.Clamp(page, 1, 10000) - 1) * 25).Take(26).ToArrayAsync(ct);
        return new(new(row, Connector(row.Connector), latest), unit, history.Take(25).ToArray(), history.Length > 25);
    }

    public async Task<IntegrationHistory> HistoryAsync(Guid integration, Guid check, Guid? branch, CancellationToken ct)
    {
        var unit = Unit(branch);
        var row = await Local(db.IntegrationChecks, unit.BranchId).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == check && row.IntegrationId == integration, ct) ?? throw new MissingRecord();
        var attempts = await Local(db.IntegrationAttempts, unit.BranchId).AsNoTracking().Where(item => item.IntegrationId == integration && item.CheckId == check)
            .OrderBy(item => item.Number).ToArrayAsync(ct);
        return new(row, attempts);
    }

    public async Task<IntegrationPreview> PreviewAsync(Guid? id, Guid? branch, IntegrationInput input, CancellationToken ct)
    {
        var unit = Unit(branch);
        var preview = Prepare(unit, input);
        if (id.HasValue) CheckEdit(await FindAsync(id.Value, unit.BranchId, ct), input);
        else if (await Local(db.Integrations, unit.BranchId).AnyAsync(row => row.Connector == preview.Connector.Key, ct))
            throw new ConcurrentEdit("O conector já tem um cadastro nesta unidade. Abra a ficha para editar ou restaurar.");
        return preview;
    }

    public async Task<Guid> SaveAsync(Guid? id, Guid? branch, IntegrationInput input, CancellationToken ct)
    {
        var unit = Unit(branch);
        var preview = Prepare(unit, input);
        RequireOperation(input.Operation);
        await LockAsync(unit, ct);
        var rows = Local(db.Integrations, unit.BranchId);
        if (id is null && await rows.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id && row.CreateOperation == input.Operation, ct)
            is { } replay)
        {
            if (replay.Connector != preview.Connector.Key) throw new ConcurrentEdit("Este envio já foi usado para outro conector.");
            return replay.Id;
        }
        var row = id.HasValue ? await FindAsync(id.Value, unit.BranchId, ct) : new CompanyIntegration
        {
            CompanyId = access.CompanyId, BranchId = unit.BranchId, CreatedBy = access.User.Id, CreateOperation = input.Operation, Connector = preview.Connector.Key
        };
        if (id.HasValue)
        {
            CheckEdit(row, input);
            row.Version++;
        }
        else
        {
            if (await rows.AnyAsync(item => item.Connector == row.Connector, ct))
                throw new ConcurrentEdit("O conector já tem um cadastro nesta unidade.");
            db.Integrations.Add(row);
        }
        row.Environment = preview.Environment;
        row.Reference = preview.Reference;
        row.Updated = DateTimeOffset.UtcNow;
        Log(row, id.HasValue ? "integracao.editar" : "integracao.cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, Guid? branch, bool active, int version, CancellationToken ct)
    {
        var unit = Unit(branch);
        await LockAsync(unit, ct);
        var row = await FindAsync(id, unit.BranchId, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) throw new InvalidData("O conector já está nesta situação.");
        row.Active = active;
        row.Version++;
        row.Updated = DateTimeOffset.UtcNow;
        Log(row, active ? "integracao.restaurar" : "integracao.arquivar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> QueueAsync(Guid id, Guid? branch, IntegrationVerificationInput input, CancellationToken ct)
    {
        var unit = Unit(branch);
        RequireOperation(input.Operation);
        await LockAsync(unit, ct);
        var row = await FindAsync(id, unit.BranchId, ct);
        var checks = Local(db.IntegrationChecks, unit.BranchId).AsNoTracking();
        if (await checks.SingleOrDefaultAsync(check => check.ActorId == access.User.Id && check.OperationId == input.Operation, ct) is { } replay)
        {
            if (replay.IntegrationId != id || replay.Version != input.Version || replay.PreviousId != input.Previous)
                throw new ConcurrentEdit("Este envio já foi usado em outra verificação.");
            return replay.Id;
        }
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o conector antes de solicitar a verificação.");
        if (await checks.AnyAsync(check => check.IntegrationId == id && check.Version == row.Version && check.Finished == null, ct))
            throw new ConcurrentEdit("Já existe uma verificação em andamento para esta versão.");
        if (input.Previous is Guid previous)
        {
            var prior = await checks.SingleOrDefaultAsync(check => check.Id == previous && check.IntegrationId == id, ct) ?? throw new MissingRecord();
            if (prior.Version != row.Version || prior.Finished is null || !IntegrationCatalog.CanRetry(prior.Result))
                throw new InvalidData("Selecione uma falha da versão atual para solicitar uma retentativa.");
        }
        var now = DateTimeOffset.UtcNow;
        var request = new IntegrationCheck
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, IntegrationId = row.Id, PreviousId = input.Previous,
            ActorId = access.User.Id, Actor = access.User.Name, OperationId = input.Operation, Environment = row.Environment,
            Version = row.Version, Result = IntegrationCatalog.Queued, Requested = now, NextAttempt = now
        };
        db.IntegrationChecks.Add(request);
        db.Jobs.Add(new QueuedJob { Id = request.Id, CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = IntegrationCatalog.JobKind, Available = now });
        Log(row, input.Previous.HasValue ? "integracao.repetir" : "integracao.solicitar");
        await db.SaveChangesAsync(ct);
        return request.Id;
    }

    private IntegrationPreview Prepare(AllowedUnit unit, IntegrationInput input)
    {
        var connector = Connector(input.Connector);
        if (input.Environment is null || !IntegrationCatalog.Environments.Contains(input.Environment))
            throw new InvalidData("Selecione o ambiente da integração.");
        var reference = CompanyService.Text(input.Reference, "Referência de configuração", 48, false);
        if (reference.Length > 0 && (!reference.StartsWith("ref-", StringComparison.Ordinal) || reference.Length == 4
            || reference.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))))
            throw new InvalidData("Informe um identificador de referência no formato ref-exemplo, com letras, números, pontos, hífens ou sublinhados.");
        var note = input.Environment == IntegrationCatalog.Demo ? "Verificação local com dados sintéticos."
            : connector.Key == IntegrationCatalog.Esocial ? "O eSocial disponível usa a produção restrita no ambiente de homologação."
            : "O diagnóstico usa a configuração do servidor e registra o retorno do conector.";
        return new(unit.Company, unit.Branch, connector, input.Environment, reference, note);
    }

    private IntegrationConnector Connector(string? key) => Catalog.SingleOrDefault(item => item.Key == key)
        ?? throw new InvalidData("Selecione um conector disponível para o segmento.");

    private async Task<CompanyIntegration> FindAsync(Guid id, Guid branch, CancellationToken ct) =>
        await Local(db.Integrations, branch).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void CheckEdit(CompanyIntegration row, IntegrationInput input)
    {
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active || row.Connector != input.Connector) throw new InvalidData("Restaure o cadastro e mantenha o conector original ao editar.");
    }

    private static void RequireOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio antes de continuar.");
    }

    private async Task LockAsync(AllowedUnit unit, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, unit.CompanyId, unit.BranchId, ct)) throw new MissingRecord();
    }

    private void Log(CompanyIntegration row, string action) => audit.Log(row.Id, action, company: row.CompanyId, branch: row.BranchId);
}
