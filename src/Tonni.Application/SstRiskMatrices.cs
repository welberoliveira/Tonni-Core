using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstRiskMatrixInput(string? Name, int[]? Cells, int Version = 0);
public sealed record SstRiskMatrixReference(ushort Number, string Name, int Revision)
{
    public string Label => $"{RecordCode.Format(Number, SstPrevention.RiskMatrixPrefix)} · {Name} · revisão {Revision}";
}
public sealed record SstRiskMatrixEntry
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public string Name { get; init; } = "";
    public int Revision { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
    public Guid RevisionId { get; init; }
    public string Code => RecordCode.Format(Number, SstPrevention.RiskMatrixPrefix);
}
public sealed record SstRiskMatrixDetail(SstRiskMatrixEntry Matrix, IReadOnlyList<SstRiskMatrixRevision> History);
public sealed record SstRiskMatrixPanel(string Label, string Cells, IReadOnlyList<SstPreventionRow> Risks);

public sealed partial class SstPrevention
{
    public const string RiskMatricesPath = "/matrizes-de-risco";
    public const string RiskMatrixPrefix = "MR";
    public const string StandardRiskMatrixCells = "112123234";
    public static IReadOnlyList<string> RiskBands { get; } = ["Baixo", "Moderado", "Alto", "Crítico"];

    public static string RiskBandLabel(int band) => RiskBands[band - 1];

    public static int RiskMatrixCell(string cells, int probability, int severity) =>
        cells[(probability - 1) * 3 + severity - 1] - '0';

    private IQueryable<SstRiskMatrixEntry> RiskMatrixEntries() =>
        from matrix in Local(db.SstRiskMatrices).AsNoTracking()
        join revision in Local(db.SstRiskMatrixRevisions).AsNoTracking()
            on new { MatrixId = matrix.Id, Revision = matrix.CurrentRevision } equals new { revision.MatrixId, revision.Revision }
        select new SstRiskMatrixEntry
        {
            Id = matrix.Id, Number = matrix.Number, Name = matrix.Name, Revision = matrix.CurrentRevision,
            Active = matrix.Active, Version = matrix.Version, RevisionId = revision.Id
        };

    public async Task<IReadOnlyList<SstRiskMatrixEntry>> RiskMatricesAsync(bool archived, int page, CancellationToken ct)
    {
        Require(Risks);
        return await RiskMatrixEntries().Where(row => row.Active != archived).OrderByDescending(row => row.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize).ToArrayAsync(ct);
    }

    public async Task<SstRiskMatrixDetail> RiskMatrixAsync(Guid id, CancellationToken ct)
    {
        Require(Risks);
        var matrix = await RiskMatrixEntries().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var history = await Local(db.SstRiskMatrixRevisions).AsNoTracking().Where(row => row.MatrixId == id)
            .OrderByDescending(row => row.Revision).ToArrayAsync(ct);
        return new(matrix, history);
    }

    public async Task<Guid> SaveRiskMatrixAsync(Guid? id, SstRiskMatrixInput input, CancellationToken ct)
    {
        Require(Risks);
        access.RequireAdmin();
        var name = CompanyService.Text(input.Name, "Nome da matriz", 100);
        if (input.Cells is not { Length: 9 } cells || cells.Any(value => value is < 1 or > 4))
            throw new InvalidData("Informe uma classificação válida em cada uma das nove células.");
        var encodedCells = new string(cells.Select(value => (char)('0' + value)).ToArray());
        await LockAsync(ct);
        var matrices = Local(db.SstRiskMatrices);
        var matrix = id is Guid current ? await FindAsync(matrices, current, ct) : new SstRiskMatrix { CompanyId = Company, BranchId = Branch };
        if (matrix.Version != (id.HasValue ? input.Version : 1)) throw new ConcurrentEdit();
        if (!matrix.Active) throw new InvalidData("Restaure a matriz antes de editar.");
        if (await matrices.AnyAsync(row => row.Id != matrix.Id && row.Name == name, ct))
            throw new InvalidData("Já existe uma matriz com esse nome nesta filial.");

        if (id.HasValue)
        {
            var currentCells = await Local(db.SstRiskMatrixRevisions).Where(row => row.MatrixId == matrix.Id && row.Revision == matrix.CurrentRevision)
                .Select(row => row.Cells).SingleAsync(ct);
            if (name == matrix.Name && encodedCells == currentCells) return matrix.Id;
            matrix.CurrentRevision++;
            matrix.Version++;
        }
        else
        {
            matrix.Number = await NextAsync(matrices.Select(row => (int?)row.Number), ct);
            db.SstRiskMatrices.Add(matrix);
        }
        matrix.Name = name;
        db.SstRiskMatrixRevisions.Add(new SstRiskMatrixRevision
        {
            CompanyId = Company, BranchId = Branch, MatrixId = matrix.Id, MatrixNumber = matrix.Number,
            Name = name, Revision = matrix.CurrentRevision, Cells = encodedCells
        });
        await AuditAsync(matrix.Id, id.HasValue ? "sst.matriz_risco_revisar" : "sst.matriz_risco_cadastrar", RiskMatricesPath, ct);
        return matrix.Id;
    }

    public async Task SetRiskMatrixActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require(Risks);
        access.RequireAdmin();
        await LockAsync(ct);
        var matrix = await FindAsync(Local(db.SstRiskMatrices), id, ct);
        if (matrix.Version != version) throw new ConcurrentEdit();
        if (matrix.Active == active) return;
        matrix.Active = active;
        matrix.Version++;
        await AuditAsync(matrix.Id, active ? "sst.matriz_risco_restaurar" : "sst.matriz_risco_arquivar", RiskMatricesPath, ct);
    }

    public async Task<IReadOnlyList<SstChoice>> RiskMatrixChoicesAsync(Guid? current, CancellationToken ct)
    {
        Require(Risks);
        var available = RiskMatrixEntries().Where(row => row.Active).Select(row => row.RevisionId);
        var choices = await Local(db.SstRiskMatrixRevisions).AsNoTracking()
            .Where(row => row.Id == current || available.Contains(row.Id))
            .OrderBy(row => row.Name).ThenByDescending(row => row.Revision).ToArrayAsync(ct);
        return choices.Select(row => new SstChoice(row.Id, MatrixReference(row).Label)).ToArray();
    }

    private static SstRiskMatrixReference MatrixReference(SstRiskMatrixRevision revision) =>
        new(revision.MatrixNumber, revision.Name, revision.Revision);

    private async Task<SstRiskMatrixRevision?> ResolveRiskMatrixAsync(Guid? selected, Guid? previous, bool copy, CancellationToken ct)
    {
        var id = selected ?? previous;
        if (!id.HasValue || id == Guid.Empty) return null;
        var query = Local(db.SstRiskMatrixRevisions).AsNoTracking();
        if (id != previous && !copy)
            query = query.Where(row => RiskMatrixEntries().Any(matrix => matrix.Active && matrix.RevisionId == row.Id));
        return await query.SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new InvalidData("Selecione uma revisão atual de matriz ativa da filial.");
    }

    public async Task<IReadOnlyList<SstRiskMatrixPanel>> RiskMatrixPanelsAsync(IReadOnlyList<SstPreventionRow> risks, CancellationToken ct)
    {
        Require(Risks);
        var ids = risks.Select(row => row.Form.MatrixRevision).OfType<Guid>().Distinct().ToArray();
        var revisions = await Local(db.SstRiskMatrixRevisions).AsNoTracking()
            .Where(row => ids.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (risks.Count == 0) return [new(ProgramRiskMatrix, StandardRiskMatrixCells, [])];
        return risks.GroupBy(row => row.Form.MatrixRevision).Select(rows => rows.Key is Guid id && revisions.TryGetValue(id, out var revision)
            ? new SstRiskMatrixPanel(MatrixReference(revision).Label, revision.Cells, rows.ToArray())
            : new SstRiskMatrixPanel(ProgramRiskMatrix, StandardRiskMatrixCells, rows.ToArray())).ToArray();
    }

    internal async Task<Guid> CopyRiskAsync(Guid group, SstRisk source, CancellationToken ct)
    {
        Require(Risks);
        if (source.CompanyId != Company || source.BranchId != Branch) throw new MissingRecord();
        await LockAsync(ct);
        var id = await SaveRiskAsync(null, Guid.NewGuid(), new()
        {
            Source = group, Name = source.Hazard, Category = source.Category, Exposure = source.Exposure, Probability = source.Probability,
            Severity = source.Severity, Control = source.Control, Monitoring = source.Monitoring, RiskPriority = source.RiskPriority,
            MatrixRevision = source.MatrixRevisionId
        }, ct, copy: true);
        await AuditAsync(id, "sst.prevencao_cadastrar", Risks, ct);
        return id;
    }
}
