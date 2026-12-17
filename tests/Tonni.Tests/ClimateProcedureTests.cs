using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateProceduresKeepRevisionsInRoutineOrdersAndValidateFieldEvidence()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var procedures = new ClimateProcedures(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var company = new CompanyService(db, admin, audit);
        var client = await company.AddClientAsync(new("Cliente fictício " + suffix, null, "Endereço fictício", "", ""), ct);
        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Local sintético", Address = "Rua fictícia, 1" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala fictícia", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + suffix, Manufacturer = "Fabricante fictício",
            Kind = "Split", Capacity = 12000 }, ct);
        var asset = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + suffix,
            Serial = "Série " + suffix, Capacity = 12000 }, ct);
        var input = new ClimateProcedureInput(Guid.NewGuid(), 0, "Higienização " + suffix, "Limpeza de filtros", "Preventiva", "Manual fictício",
            "Inspecione antes de limpar.", [new("Antes da partida", ["Limpeza conferida?"]), new("Após a partida", ["Dreno verificado?"])], true);
        var key = await procedures.SaveAsync(null, input, ct);
        Assert.Equal(key, await procedures.SaveAsync(null, input, ct));
        Assert.Equal(key, Assert.Single(await procedures.ListAsync(suffix, "Preventiva", false, 1, 30, ct)).Template.Id);

        var day = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).AddDays(2);
        var routine = await plans.SaveRoutineAsync(null, new(Guid.NewGuid(), asset, null, admin.User.Id, "Rotina " + suffix, "",
            day, 1, ProcedureId: key), ct);
        var first = await plans.GenerateAsync(routine, Guid.NewGuid(), (await plans.RoutineAsync(routine, ct)).Version, ct);
        await Assert.ThrowsAsync<InvalidData>(() => procedures.SetActiveAsync(key, 1, false, ct));
        await procedures.SaveAsync(key, input with { Version = 1, Sections = [new("Depois da limpeza", ["Montagem conferida?"])], RequirePhoto = false }, ct);
        var second = await plans.GenerateAsync(routine, Guid.NewGuid(), (await plans.RoutineAsync(routine, ct)).Version, ct);
        var direct = await work.CreateAsync(new("Avulsa de demonstração", client, admin.User.Id, day, asset, ClimateProcedureId: key), ct);
        var legacy = await work.CreateAsync(new("Ordem avulsa sem modelo", client, admin.User.Id, day, asset), ct);
        Assert.Equal(1, (await work.GetAsync(first, false, ct)).ClimateProcedure!.Revision);
        Assert.Equal(2, (await work.GetAsync(second, false, ct)).ClimateProcedure!.Revision);
        Assert.Equal(2, (await work.GetAsync(direct, false, ct)).ClimateProcedure!.Revision);
        Assert.Null((await work.GetAsync(legacy, false, ct)).ClimateProcedure);
        Assert.Equal(new[] { 2, 1 }, await procedures.HistoryAsync(key, ct));

        await Register("locais", []);
        await Register("equipamentos", []);
        await Register("contratos", []);
        await Register("pmoc", new() { ["responsavel"] = "Técnico fictício", ["revisao"] = "2026-12-01" });
        await Register("agenda", new() { ["visita"] = "2026-12-01", ["janela"] = "Manhã" });
        var field = Assert.Single(await work.FieldQueueAsync(ct), row => row.Order.Id == first);
        Assert.True(field.Next!.PhotoRequired);
        Assert.Contains(field.Next.Fields, item => item.Key == "procedimento_1" && item.DisplayLabel == "Antes da partida · Limpeza conferida?");
        var values = new Dictionary<string, string?> { ["temperatura"] = "21", ["procedimento_1"] = "Sim" };
        var action = new WorkAction(Guid.NewGuid(), field.Order.Version, "ordens", values);
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first, action, true, ct));
        values["procedimento_2"] = "Não";
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first, action, true, ct));
        const string brokenPng = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aU7kAAAAASUVORK5CYII=";
        await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(first, action with { Evidence = brokenPng }, true, ct));
        var photo = JointVisitSignature();
        var completed = await work.AdvanceAsync(first, action with { Evidence = photo }, true, ct);
        Assert.True(completed.Version > field.Order.Version);
        Assert.True((await work.AdvanceAsync(first, action with { Evidence = photo }, true, ct)).Repeated);
        var history = (await work.GetAsync(first, false, ct)).History;
        Assert.Contains("revisão 1", WorkService.Parse(history.Single(row => row.Stage == "pmoc").Values)["atividade"]);
        Assert.Equal("Não", WorkService.Parse(history.Single(row => row.Stage == "ordens").Values)["procedimento_2"]);

        var another = await db.Memberships.AsNoTracking().FirstAsync(row => row.AccountId == admin.User.Id && row.BranchId != admin.BranchId && row.Active, ct);
        var outside = await SignIn(db, "admin", another.CompanyId, another.BranchId);
        var outsideProcedures = new ClimateProcedures(db, outside, new(db, outside), product);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideProcedures.GetAsync(key, null, ct));
        var outsideClient = await new CompanyService(db, outside, new(db, outside))
            .AddClientAsync(new("Outro cliente fictício " + suffix, null, "Endereço fictício", "", ""), ct);
        await Assert.ThrowsAsync<InvalidData>(() => new WorkService(db, outside, new(db, outside), product).CreateAsync(new("Isolamento",
            outsideClient, outside.User.Id, day, ClimateProcedureId: key), ct));
        await transaction.RollbackAsync(ct);

        async Task Register(string stage, Dictionary<string, string?> entries)
        {
            var order = await work.GetAsync(first, false, ct);
            Assert.Equal(stage, order.Next!.Key);
            await work.AdvanceAsync(first, new(Guid.NewGuid(), order.Order.Version, stage, entries), false, ct);
        }
    }
}
