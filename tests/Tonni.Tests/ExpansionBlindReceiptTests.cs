using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string BlindKey = BlindReceipt.Key;
    private static ExpansionInput ReceiptForecast(Guid depositor, string stamp) =>
        ExpansionValues(("nome", "Descarga " + stamp), ("depositante", depositor.ToString()), ("data", "2026-12-14"),
            ("documento", "Documento reservado " + stamp)) with
        {
            Grids = new()
            {
                ["itensEntrada"] = [
                    new() { ["nome"] = "Produto A " + stamp, ["lote"] = "A", ["quantidade"] = "10", ["local"] = "A-13",
                        ["custo"] = "87.65", ["palete"] = "PL-" + stamp, ["fabricacao"] = "2026-04-01", ["validade"] = "2027-06-01" },
                    new() { ["nome"] = "Produto B " + stamp, ["lote"] = "B", ["quantidade"] = "5" }
                ]
            }
        };

    private static ExpansionInput CountReceipt(ExpansionDetail detail, params string[] quantities)
    {
        var lines = BlindReceipt.Lines(detail.Fields);
        return ExpansionValues(("obs", "Contagem no cais")) with
        {
            Version = detail.Record.Version,
            Grids = new() { ["contagens"] = quantities.Select((quantity, index) =>
                new Dictionary<string,string> { ["linha"] = lines[index]["linha"], ["contado"] = quantity }).ToList() }
        };
    }

    [Fact]
    public async Task ExpansionLogisticsBlindReceiptKeepsForecastPrivateDuringRecountAndPostsOnce()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var operatorAccess = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", operatorAccess.CompanyId, operatorAccess.BranchId);
        var admin = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var counter = new ExpansionDirectory(db, operatorAccess, product, new FileVerification(null, 0, false));
        var stamp = Fresh();
        var depositor = await AddExpanded(admin, "depositantes", ("nome", "Depositante " + stamp));
        var draft = ReceiptForecast(depositor, stamp);
        var proof = new ExpansionUpload("arquivo", "dados.txt", "Documento da carga"u8.ToArray());
        await Assert.ThrowsAsync<AccessDenied>(() => counter.SaveAsync(BlindKey, null, draft, [], ExpansionCt));
        var id = await admin.SaveAsync(BlindKey, null, draft, [proof], ExpansionCt);
        var file = Assert.Single((await admin.ReadAsync(BlindKey, id, ExpansionCt)).Attachments);
        Assert.Empty((await counter.ListAsync(BlindKey, stamp, 1, ExpansionCt)).Items);
        await Assert.ThrowsAsync<MissingRecord>(() => counter.ReadAsync(BlindKey, id, ExpansionCt));
        await ActExpanded(admin, BlindKey, id, "liberar-contagem");
        var before = await counter.ReadAsync(BlindKey, id, ExpansionCt);
        Assert.False(counter.Resolve(BlindKey).Create);
        Assert.Equal("contar-entrada", Assert.Single(counter.Actions(counter.Resolve(BlindKey), before.Record)).Key);
        Assert.Empty(before.History);
        Assert.Empty(before.Attachments);
        await Assert.ThrowsAsync<AccessDenied>(() => counter.DownloadAsync(BlindKey, id, file.Id, ExpansionCt));
        Assert.Equal(["data", "itensEntrada", "nome", "totalItens"], before.Fields.Keys.Order().ToArray());
        Assert.All(BlindReceipt.Lines(before.Fields), line => Assert.All(line.Keys,
            key => Assert.True(key is "linha" or "nome" or "lote" or "palete")));
        var first = CountReceipt(before, "7", "6");
        await Assert.ThrowsAsync<InvalidData>(() => admin.ActAsync(BlindKey, id, "contar-entrada", first, [], ExpansionCt));
        foreach (var bad in new[] { CountReceipt(before, "1"), CountReceipt(before, "2.5", "2"), CountReceipt(before, "-1", "0") })
            await Assert.ThrowsAsync<InvalidData>(() => counter.ActAsync(BlindKey, id, "contar-entrada", bad, [], ExpansionCt));
        var wrong = CountReceipt(before, "10", "5");
        wrong.Grids!["contagens"].Reverse();
        await Assert.ThrowsAsync<InvalidData>(() => counter.ActAsync(BlindKey, id, "contar-entrada", wrong, [], ExpansionCt));
        await counter.ActAsync(BlindKey, id, "contar-entrada", first, [], ExpansionCt);
        await counter.ActAsync(BlindKey, id, "contar-entrada", first, [], ExpansionCt);
        Assert.Equal("Em análise", Assert.Single((await counter.ListAsync(BlindKey, stamp, 1, ExpansionCt)).Items).State);
        Assert.Equal("Divergência", (await admin.ReadAsync(BlindKey, id, ExpansionCt)).Record.State);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(counter, BlindKey, id, "aprovar-entrada", ("motivo", "Teste")));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, BlindKey, id, "aprovar-entrada"));
        await ActExpanded(admin, BlindKey, id, "recontar-entrada", ("motivo", "Separar caixas danificadas"));
        var reopened = await counter.ReadAsync(BlindKey, id, ExpansionCt);
        Assert.Empty(BlindReceipt.Counts(reopened.Fields));
        Assert.Empty((await admin.ListAsync("estoque", stamp, 1, ExpansionCt)).Items);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => counter.ActAsync(BlindKey, id, "contar-entrada", first with { Operation = Guid.NewGuid() }, [], ExpansionCt));
        await counter.ActAsync(BlindKey, id, "contar-entrada", CountReceipt(reopened, "9", "6"), [], ExpansionCt);
        var reviewed = await admin.ReadAsync(BlindKey, id, ExpansionCt);
        var history = BlindReceipt.Counts(reviewed.Fields);
        Assert.Equal(2, history.Length);
        Assert.Equal("Separar caixas danificadas", history[0].RecountReason);
        Assert.Equal([7L, 6L], history[0].Quantities);
        var accept = ExpansionValues(("motivo", "Recebimento conforme contagem física")) with { Version = reviewed.Record.Version };
        await admin.ActAsync(BlindKey, id, "aprovar-entrada", accept, [], ExpansionCt);
        await admin.ActAsync(BlindKey, id, "aprovar-entrada", accept, [], ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => admin.ActAsync(BlindKey, id, "aprovar-entrada", accept with { Operation = Guid.NewGuid() }, [], ExpansionCt));
        var done = await admin.ReadAsync(BlindKey, id, ExpansionCt);
        Assert.Equal("Recebida", done.Record.State);
        Assert.Equal(2, (await admin.ListAsync("estoque", stamp, 1, ExpansionCt)).Total);
        Assert.Equal(2, (await admin.ListAsync("movimentacoes", stamp, 1, ExpansionCt)).Total);
        var lots = BlindReceipt.Lines(done.Fields);
        var lotId = Guid.Parse(lots[0]["loteRecebido"]);
        var stock = await admin.ReadAsync("recebimento", lotId, ExpansionCt);
        Assert.Equal(("9", "0", "87.65", "2027-06-01"), (stock.Fields["saldo"], stock.Fields["reservado"], stock.Fields["custo"], stock.Fields["validade"]));
        Assert.Equal("Alocado", stock.Record.State);
        Assert.False(admin.MayManage(admin.Resolve("recebimento"), stock.Record));
        Assert.Equal(lotId.ToString(), (await admin.ReadAsync("paletes", Guid.Parse(lots[0]["paleteRecebido"]), ExpansionCt)).Fields["lote"]);
        var second = await admin.ReadAsync("estoque", Guid.Parse(lots[1]["loteRecebido"]), ExpansionCt);
        Assert.Equal(("6", "Aguardando alocação"), (second.Fields["saldo"], second.Record.State));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "recebimento", lotId, "arquivar"));
        var other = manager.Units.First(unit => unit.CompanyId == manager.CompanyId && unit.BranchId != manager.BranchId);
        var outside = new ExpansionDirectory(db, await SignIn(db, "admin", other.CompanyId, other.BranchId), product, new FileVerification(null, 0, false));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync(BlindKey, id, ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(() => outside.ReadAsync("recebimento", lotId, ExpansionCt));
    }

    [Fact]
    public async Task ExpansionLogisticsBlindReceiptPreventsPartialPostingAndDuplicatePallets()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var worker = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", worker.CompanyId, worker.BranchId);
        var admin = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var counter = new ExpansionDirectory(db, worker, product, new FileVerification(null, 0, false));
        var stamp = Fresh();
        var depositor = await AddExpanded(admin, "depositantes", ("nome", "Depositante " + stamp));
        var draft = ReceiptForecast(depositor, stamp);
        var disposable = await admin.SaveAsync(BlindKey, null, draft, [], ExpansionCt);
        await ActExpanded(admin, BlindKey, disposable, "arquivar");
        Assert.Empty((await admin.ListAsync(BlindKey, stamp, 1, ExpansionCt)).Items);

        var first = await admin.SaveAsync(BlindKey, null, draft with { Operation = Guid.NewGuid() }, [], ExpansionCt);
        await ActExpanded(admin, BlindKey, first, "liberar-contagem");
        var partial = CountReceipt(await counter.ReadAsync(BlindKey, first, ExpansionCt), "10", "0");
        await counter.ActAsync(BlindKey, first, "contar-entrada", partial, [], ExpansionCt);
        await ActExpanded(admin, BlindKey, first, "aprovar-entrada", ("motivo", "Segundo item não entregue"));
        var items = BlindReceipt.Lines((await admin.ReadAsync(BlindKey, first, ExpansionCt)).Fields);
        Assert.True(items[0].ContainsKey("loteRecebido"));
        Assert.False(items[1].ContainsKey("loteRecebido"));

        var conflict = ReceiptForecast(depositor, stamp);
        conflict.Grids!["itensEntrada"].Reverse();
        var second = await admin.SaveAsync(BlindKey, null, conflict, [], ExpansionCt);
        await ActExpanded(admin, BlindKey, second, "liberar-contagem");
        var counted = CountReceipt(await counter.ReadAsync(BlindKey, second, ExpansionCt), "5", "10");
        await counter.ActAsync(BlindKey, second, "contar-entrada", counted, [], ExpansionCt);
        var error = await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, BlindKey, second, "aprovar-entrada"));
        Assert.Contains("paletes", error.Message);
        Assert.Equal("Conferida", (await admin.ReadAsync(BlindKey, second, ExpansionCt)).Record.State);
        Assert.Single((await admin.ListAsync("estoque", stamp, 1, ExpansionCt)).Items);
        Assert.Single((await admin.ListAsync("paletes", stamp, 1, ExpansionCt)).Items);
        Assert.Single((await admin.ListAsync("movimentacoes", stamp, 1, ExpansionCt)).Items);
    }

    [Fact]
    public async Task ExpansionLogisticsBlindReceiptRejectsEmptyLoadsAndPreservesRefusedHistory()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var worker = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", worker.CompanyId, worker.BranchId);
        var admin = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var counter = new ExpansionDirectory(db, worker, product, new FileVerification(null, 0, false));
        var stamp = Fresh();
        var depositor = await AddExpanded(admin, "depositantes", ("nome", "Depositante " + stamp));
        var draft = ReceiptForecast(depositor, stamp);
        await Assert.ThrowsAsync<InvalidData>(() => admin.SaveAsync(BlindKey, null, draft with { Grids = null }, [], ExpansionCt));
        db.ChangeTracker.Clear();
        var id = await admin.SaveAsync(BlindKey, null, draft, [], ExpansionCt);
        await ActExpanded(admin, BlindKey, id, "liberar-contagem");
        var empty = CountReceipt(await counter.ReadAsync(BlindKey, id, ExpansionCt), "0", "0");
        await counter.ActAsync(BlindKey, id, "contar-entrada", empty, [], ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, BlindKey, id, "aprovar-entrada", ("motivo", "Sem itens")));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, BlindKey, id, "recusar-entrada"));
        await ActExpanded(admin, BlindKey, id, "recusar-entrada", ("motivo", "Carga recusada por avaria"));
        var refused = await admin.ReadAsync(BlindKey, id, ExpansionCt);
        Assert.Empty(admin.Actions(admin.Resolve(BlindKey), refused.Record));
        Assert.Equal("Recusada", refused.Record.State);
        Assert.Equal("Carga recusada por avaria", refused.Fields["motivo"]);
        Assert.Empty((await admin.ListAsync("estoque", stamp, 1, ExpansionCt)).Items);
        Assert.Empty((await admin.ListAsync("paletes", stamp, 1, ExpansionCt)).Items);
        Assert.Empty((await admin.ListAsync("movimentacoes", stamp, 1, ExpansionCt)).Items);
    }
}
