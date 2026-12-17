using System.Data;
using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task PgrUsesTheExternalSiteAllocationsAndPreservesThePublishedScope()
    {
        await using var db = Open("sst");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var product = Products.Find("sst")!;
        var structure = new SstStructure(db, admin, audit, product);
        var prevention = new SstPrevention(db, admin, audit, product, new ArchiveTestStore(), new(null, 0, false));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Empresa fictícia " + stamp, null, "Endereço de teste", "", ""), ct);
        var site = await Site("Unidade do PGR");
        var otherSite = await Site("Unidade fora do recorte");
        var external = await Environment(site, "Obra Norte de teste");
        var otherExternal = await Environment(otherSite, "Obra de outra unidade");
        var emptyExternal = await Environment(site, "Obra sem riscos ativos");
        var role = await structure.SaveAsync(SstStructure.Roles, null, new() { Parent = site, Name = "Operador", Sector = "Área" }, ct);
        var worker = await Worker("Trabalhador alocado", "A");
        await Worker("Trabalhador sem alocação", "B");
        var first = await Group("GHE externo 1", external, [worker]);
        var second = await Group("GHE externo 2", external, [worker]);
        var inside = await Group("GHE interno", null, []);
        var riskA = await Risk(first, "Ruído da obra");
        var riskB = await Risk(second, "Vibração da obra");
        var internalRisk = await Risk(inside, "Perigo interno");
        await Action(riskA, "Controle externo");
        await Action(internalRisk, "Controle interno");

        var draft = new SstPreventionInput { Site = site, ExternalEnvironment = external, Responsible = "Equipe de teste",
            IncludeActions = true, Program = new() { IncludeWorkerCount = true, WarnUncoveredRisks = true } };
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Programs, null, draft with { ExternalEnvironment = otherExternal }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Programs, null, draft with { ExternalEnvironment = emptyExternal }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Programs, null, draft with { Source = first }, ct));

        var program = await prevention.SaveAsync(SstPrevention.Programs, null, draft, ct);
        var preview = await prevention.PreviewAsync(program, ct);
        Assert.Equal("Ambiente externo", preview.Scope!.Label);
        Assert.Equal(new[] { first, second }.Order(), preview.Scope.Groups.Select(group => group.Id).Order());
        Assert.Equal(new[] { riskA, riskB }.Order(), preview.Risks.Select(risk => risk.Id).Order());
        Assert.Equal("Controle externo", Assert.Single(preview.Actions).Title);
        Assert.Equal(1, preview.Document!.WorkerCount);
        Assert.Single(preview.Document.RisksWithoutAction!);
        Assert.Equal(SstPrevention.ProgramRiskMatrix, preview.Matrix);
        var pdf = Encoding.Latin1.GetString(SstPrevention.PreviewPdf(preview).Content);
        using var word = new ZipArchive(new MemoryStream(SstPrevention.PreviewWord(preview).Content));
        using var wordReader = new StreamReader(word.GetEntry("word/document.xml")!.Open());
        foreach (var text in new[] { pdf, await wordReader.ReadToEndAsync(ct) })
        {
            Assert.Contains("Obra Norte de teste", text);
            Assert.Contains("GHE externo 2", text);
            Assert.DoesNotContain("Perigo interno", text);
        }
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SaveAsync(SstPrevention.Programs, program,
            draft with { ExternalEnvironment = null, Version = preview.Program.Form.Version }, ct));

        var siteProgram = await prevention.SaveAsync(SstPrevention.Programs, null, draft with { ExternalEnvironment = null }, ct);
        var sitePreview = await prevention.PreviewAsync(siteProgram, ct);
        Assert.Equal("Estabelecimento completo", sitePreview.Scope!.Label);
        Assert.Equal(3, sitePreview.Risks.Count);
        Assert.Equal(2, sitePreview.Document!.WorkerCount);
        Assert.Equal(2, sitePreview.Actions.Count);
        var legacy = await prevention.SaveAsync(SstPrevention.Programs, null, new() { Source = inside, Responsible = "Equipe de teste" }, ct);
        Assert.Equal(internalRisk, Assert.Single((await prevention.PreviewAsync(legacy, ct)).Risks).Id);
        var listed = await prevention.ListAsync(SstPrevention.Programs, null, first, null, null, false, 1, ct, site);
        Assert.Equal(new[] { program, siteProgram }.Order(), listed.Select(row => row.Id).Order());

        var revision = await prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct);
        var issued = await prevention.IssuedPdfAsync(program, revision, ct);
        var oldEnvironment = await structure.GetAsync(SstStructure.ExternalEnvironments, external, ct);
        await structure.SaveAsync(SstStructure.ExternalEnvironments, external, oldEnvironment.Form with { Name = "Obra Norte revisada" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => prevention.IssueAsync(program, Guid.NewGuid(), preview.Fingerprint, ct));
        Assert.Equal(issued.Content, (await prevention.IssuedPdfAsync(program, revision, ct)).Content);
        Assert.Equal("Obra Norte revisada", (await prevention.PreviewAsync(program, ct)).Scope!.ExternalEnvironment!.Name);

        var groupA = await structure.GetAsync(SstStructure.Groups, first, ct);
        await structure.SaveAsync(SstStructure.Groups, first, groupA.Form with { ExternalEnvironmentId = Guid.Empty }, ct);
        var groupB = await structure.GetAsync(SstStructure.Groups, second, ct);
        await Assert.ThrowsAsync<InvalidData>(() => structure.SaveAsync(SstStructure.Groups, second, groupB.Form with { ExternalEnvironmentId = Guid.Empty }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => prevention.SetActiveAsync(SstPrevention.Risks, riskB, 1, false, ct));
        Assert.Equal(riskB, Assert.Single((await prevention.PreviewAsync(program, ct)).Risks).Id);
        await transaction.RollbackAsync(ct);

        Task<Guid> Site(string name) => structure.SaveAsync(SstStructure.Establishments, null, new() { Parent = client, Name = name, Responsible = "Responsável fictício" }, ct);
        Task<Guid> Environment(Guid parent, string name) => structure.SaveAsync(SstStructure.ExternalEnvironments, null, new() { Parent = parent, Name = name, ExternalKind = "Obra" }, ct);
        Task<Guid> Worker(string name, string suffix) => structure.SaveAsync(SstStructure.Workers, null, new() { Parent = site, Role = role,
            Code = stamp + suffix, Name = name, Employment = "Próprio" }, ct);
        Task<Guid> Group(string name, Guid? environment, Guid[] workers) => structure.SaveAsync(SstStructure.Groups, null, new() { Parent = site,
            Name = name, Environment = "Ambiente de teste", ExternalEnvironmentId = environment, Roles = [role], Workers = workers }, ct);
        Task<Guid> Risk(Guid group, string name) => prevention.SaveAsync(SstPrevention.Risks, null, new() { Source = group, Name = name,
            Category = "Físico", Probability = 2, Severity = 3 }, ct);
        Task<Guid> Action(Guid risk, string name) => prevention.SaveAsync(SstPrevention.Actions, null, new() { Source = risk, Name = name,
            Assignee = admin.User.Id, Deadline = SstTrainings.Today, Control = "Medida de teste" }, ct);
    }
}
