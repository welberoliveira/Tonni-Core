using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SstRiskMatrixRevisionsStayWithEvaluationsAndIssuedPrograms()
    {
        await using var db = Open("sst");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var product = Products.Find("sst")!;
        var store = new ArchiveTestStore();
        var prevention = new SstPrevention(db, admin, audit, product, store, new(null, 0, false));
        var structure = new SstStructure(db, admin, audit, product);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var employer = await new CompanyService(db, admin, audit).AddClientAsync(new("Empregador " + tag, null, "Rua fictícia", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null,
            new() { Parent = employer, Name = "Unidade fictícia", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Função", Sector = "Testes" }, ct);
        var group = await Group("GHE de origem");
        var target = await Group("GHE de destino");
        var cells = SstPrevention.StandardRiskMatrixCells.Select(value => value - '0').ToArray();
        cells[4] = 4;
        var input = new SstRiskMatrixInput("Matriz ficticia " + tag, cells);
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveRiskMatrixAsync(null, input with { Cells = [1, 2] }, ct));
        var invalidCells = cells.ToArray();
        invalidCells[4] = 8;
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveRiskMatrixAsync(null, input with { Cells = invalidCells }, ct));
        var matrix = await prevention.SaveRiskMatrixAsync(null, input, ct);
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveRiskMatrixAsync(null, input, ct));
        var first = (await prevention.RiskMatrixAsync(matrix, ct)).Matrix;

        var riskInput = new SstPreventionInput { Source = group, Name = "Risco com matriz " + tag, Category = "Físico",
            Probability = 2, Severity = 2, MatrixRevision = first.RevisionId };
        var custom = await prevention.SaveAsync(SstPrevention.Risks, null, riskInput, ct);
        var standard = await prevention.SaveAsync(SstPrevention.Risks, null,
            riskInput with { Name = "Risco padrão " + tag, MatrixRevision = null }, ct);
        var customRow = await prevention.ReadAsync(SstPrevention.Risks, custom, ct);
        Assert.Equal("Crítico", customRow.Evaluation);
        Assert.Equal("Moderado", (await prevention.ReadAsync(SstPrevention.Risks, standard, ct)).Evaluation);

        var pgr = await prevention.SaveAsync(SstPrevention.Programs, null, new() { Source = group, Responsible = "Pessoa fictícia" }, ct);
        var preview = await prevention.PreviewAsync(pgr, ct);
        Assert.Equal("Matrizes identificadas por avaliação", preview.Matrix);
        Assert.Contains(first.Name, Encoding.Latin1.GetString(SstPrevention.PreviewPdf(preview).Content));
        var document = await prevention.IssueAsync(pgr, Guid.NewGuid(), preview.Fingerprint, ct);
        var original = await prevention.IssuedFileAsync(pgr, document, false, ct);

        var changed = cells.ToArray();
        changed[4] = 1;
        await prevention.SaveRiskMatrixAsync(matrix, new("Matriz revisada " + tag, changed, first.Version), ct);
        var current = await prevention.RiskMatrixAsync(matrix, ct);
        Assert.Equal(2, current.History.Count);
        Assert.Equal('4', current.History.Single(row => row.Revision == 1).Cells[4]);
        Assert.Equal('1', current.History.Single(row => row.Revision == 2).Cells[4]);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => prevention.SaveRiskMatrixAsync(matrix, input with { Version = first.Version }, ct));
        Assert.Equal(customRow.Matrix, (await prevention.ReadAsync(SstPrevention.Risks, custom, ct)).Matrix);
        Assert.Equal(preview.Fingerprint, (await prevention.PreviewAsync(pgr, ct)).Fingerprint);
        var choices = await prevention.RiskMatrixChoicesAsync(first.RevisionId, ct);
        Assert.Contains(choices, option => option.Id == first.RevisionId);
        Assert.Contains(choices, option => option.Id == current.Matrix.RevisionId);
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Risks, null,
            riskInput with { Name = "Revisão obsoleta" }, ct));

        await prevention.SetRiskMatrixActiveAsync(matrix, false, current.Matrix.Version, ct);
        Assert.DoesNotContain(await prevention.RiskMatrixChoicesAsync(null, ct), row => row.Id == current.Matrix.RevisionId);
        Assert.Contains(await prevention.RiskMatricesAsync(true, 1, ct), row => row.Id == matrix);
        var batches = new SstGroupBatches(db, structure, prevention, admin, audit, new EphemeralDataProtectionProvider());
        var copy = await batches.PreviewAsync(new(SstGroupBatches.AddRisks, [target], [custom]), ct);
        await batches.ConfirmAsync(copy.Token, ct);
        var duplicate = Assert.Single(await prevention.MatrixAsync(new(Group: target), ct));
        Assert.Equal("Crítico", duplicate.Evaluation);
        Assert.Equal(first.RevisionId, duplicate.Form.MatrixRevision);
        await prevention.SetRiskMatrixActiveAsync(matrix, true, current.Matrix.Version + 1, ct);

        await prevention.SaveAsync(SstPrevention.Risks, custom, customRow.Form with { MatrixRevision = current.Matrix.RevisionId }, ct);
        var currentRow = await prevention.ReadAsync(SstPrevention.Risks, custom, ct);
        Assert.Equal("Baixo", currentRow.Evaluation);
        Assert.Equal(2, currentRow.Matrix!.Revision);
        var panels = await prevention.RiskMatrixPanelsAsync(await prevention.MatrixAsync(new(Group: group), ct), ct);
        Assert.Equal(2, panels.Count);
        Assert.Equal('1', Assert.Single(panels, panel => panel.Risks.Any(row => row.Id == custom)).Cells[4]);
        var updated = await prevention.PreviewAsync(pgr, ct);
        Assert.NotEqual(preview.Fingerprint, updated.Fingerprint);
        Assert.Contains("Matriz revisada", Encoding.Latin1.GetString(SstPrevention.PreviewPdf(updated).Content));
        Assert.Equal(original.Content, (await prevention.IssuedFileAsync(pgr, document, false, ct)).Content);
        await prevention.SaveAsync(SstPrevention.Risks, custom, currentRow.Form with { MatrixRevision = Guid.Empty }, ct);
        Assert.Equal("Moderado", (await prevention.ReadAsync(SstPrevention.Risks, custom, ct)).Evaluation);

        var branch = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", branch.CompanyId, branch.BranchId);
        var outside = new SstPrevention(db, outsider, new(db, outsider), product, store, new(null, 0, false));
        Assert.DoesNotContain(await outside.RiskMatrixChoicesAsync(first.RevisionId, ct), row => row.Id == first.RevisionId);
        await Assert.ThrowsAsync<MissingRecord>(() => outside.RiskMatrixAsync(matrix, ct));
        await tx.RollbackAsync(ct);

        Task<Guid> Group(string name) => structure.SaveAsync(SstStructure.Groups, null,
            new() { Parent = site, Name = name, Environment = "Ambiente fictício", Roles = [role] }, ct);
    }
}
