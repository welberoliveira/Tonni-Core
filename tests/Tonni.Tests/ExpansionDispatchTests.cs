using Microsoft.AspNetCore.DataProtection;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExpansionLogisticsDispatchRequiresIndependentCountAndProtectsOrderAndReservation()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var worker = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", worker.CompanyId, worker.BranchId);
        var admin = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var team = new TeamAdministration(db, manager, new(db, manager), product, new EphemeralDataProtectionProvider());
        var member = Assert.Single(await team.MembersAsync(worker.BranchId, "tecnico@tonni.test", null, true, 0, 10, ExpansionCt));
        const string queue = Permission.DispatchCheck;
        await Assert.ThrowsAsync<InvalidData>(() => team.UpdateMemberAsync(member.Id, new(member.Role,
            [Permission.Operations, queue], true, member.Version, "Conferência e separação"), ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => team.UpdateMemberAsync(member.Id, new(member.Role,
            [Permission.Reports, queue], true, member.Version, "Relatórios e conferência"), ExpansionCt));
        await team.UpdateMemberAsync(member.Id, new(Roles.Technician, [queue], true, member.Version, "Conferência independente"), ExpansionCt);
        var granted = await SignIn(db, "tecnico", manager.CompanyId, manager.BranchId);
        var inspector = new ExpansionDirectory(db, granted, product, new FileVerification(null, 0, false));
        foreach (var key in new[] { "pedidos", "ondas", "estoque", "relatorio", "movimentacoes", "recebimento" })
            Assert.Throws<AccessDenied>(() => inspector.Resolve(key));
        var stamp = Fresh();
        var depositor = await AddExpanded(admin, "depositantes", ("nome", "Depositante " + stamp));
        var lot = await AddExpanded(admin, "recebimento", ("depositante", depositor.ToString()), ("nome", "Peça " + stamp),
            ("lote", "ABC"), ("quantidade", "15"), ("data", "2026-12-14"), ("local", "G-01"));
        var order = await AddExpanded(admin, "pedidos", ("nome", "Cliente " + stamp), ("quantidade", "3"),
            ("lote", lot.ToString()), ("data", "2026-12-14"), ("conferenciaSaida", "true"));
        await Assert.ThrowsAsync<MissingRecord>(() => inspector.ReadAsync(queue, order, ExpansionCt));
        await ActExpanded(admin, "pedidos", order, "separar");
        var pending = await inspector.ReadAsync(queue, order, ExpansionCt);
        Assert.Equal(["data", "nome", "produtoSaida"], pending.Fields.Keys.Order().ToArray());
        Assert.Equal("Peça " + stamp, pending.Fields["produtoSaida"]);
        Assert.Empty(pending.History);
        Assert.Empty(pending.Attachments);
        Assert.Equal(["data"], Assert.Single((await inspector.ListAsync(queue, stamp, 1, ExpansionCt)).Items).Columns!.Keys.ToArray());
        var check = ExpansionValues(("loteLido", "XYZ"), ("contado", "3")) with { Version = pending.Record.Version };
        await Assert.ThrowsAsync<InvalidData>(() => admin.ActAsync(queue, order, "conferir-saida", check, [], ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "pedidos", order, "romaneio"));
        await inspector.ActAsync(queue, order, "conferir-saida", check, [], ExpansionCt);
        await inspector.ActAsync(queue, order, "conferir-saida", check, [], ExpansionCt);
        Assert.Empty((await inspector.ListAsync(queue, stamp, 1, ExpansionCt)).Items);
        var issue = await admin.ReadAsync("pedidos", order, ExpansionCt);
        Assert.Equal("Revisar separação", issue.Record.State);
        Assert.False(Assert.Single(DispatchInspection.History(issue.Fields)).Matched);
        await ActExpanded(admin, "pedidos", order, "reenviar-conferencia", ("motivo", "Substituído lote"));
        await ActExpanded(inspector, queue, order, "conferir-saida", ("loteLido", "ABC"), ("contado", "3"));
        var accepted = await admin.ReadAsync("pedidos", order, ExpansionCt);
        Assert.Equal("Separado", accepted.Record.State);
        Assert.Equal(2, DispatchInspection.History(accepted.Fields).Length);
        Assert.Equal("3", (await admin.ReadAsync("estoque", lot, ExpansionCt)).Fields["reservado"]);
        var vehicle = await AddExpanded(admin, "frota", ("nome", "Frota " + stamp), ("placa", "QA00001"), ("km", "1"), ("status", "Disponível"));
        await ActExpanded(admin, "pedidos", order, "romaneio", ("veiculo", vehicle.ToString()), ("destino", "QA"));
        var delivery = Assert.Single((await admin.ListAsync("entregas", stamp, 1, ExpansionCt)).Items);
        await ActExpanded(admin, "entregas", delivery.Id, "entregar", ("recebedor", "Cliente fictício"));
        Assert.Equal("12", (await admin.ReadAsync("estoque", lot, ExpansionCt)).Fields["saldo"]);
        async Task<Guid> Return(string amount) => await AddExpanded(admin, "devolucoes", ("nome", "Retorno " + stamp),
            ("lote", lot.ToString()), ("quantidade", amount), ("data", "2026-12-14"), ("entrega", delivery.Id.ToString()));
        var partial = await Return("2");
        await ActExpanded(admin, "devolucoes", partial, "confirmar-devolucao", ("motivo", "Retorno parcial"));
        var excess = await Return("2");
        await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "devolucoes", excess, "confirmar-devolucao", ("motivo", "Excesso")));
        Assert.Equal("14", (await admin.ReadAsync("estoque", lot, ExpansionCt)).Fields["saldo"]);
        Assert.Equal("2", (await admin.ReadAsync("entregas", delivery.Id, ExpansionCt)).Fields["devolvido"]);
    }

    [Fact]
    public async Task ExpansionLogisticsBlindWaveChecksQuantityBeforeReleaseAndCancelsWithoutLeaking()
    {
        await using var db = Open("logistica");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var product = Products.Find("logistica")!;
        var worker = await SignIn(db, "tecnico");
        var manager = await SignIn(db, "admin", worker.CompanyId, worker.BranchId);
        var admin = new ExpansionDirectory(db, manager, product, new FileVerification(null, 0, false));
        var team = new TeamAdministration(db, manager, new(db, manager), product, new EphemeralDataProtectionProvider());
        var member = Assert.Single(await team.MembersAsync(worker.BranchId, "tecnico@tonni.test", null, true, 0, 10, ExpansionCt));
        const string queue = Permission.DispatchCheck;
        await team.UpdateMemberAsync(member.Id, new(Roles.Technician, [queue], true, member.Version, "Conferência na onda"), ExpansionCt);
        var inspector = new ExpansionDirectory(db, await SignIn(db, "tecnico", worker.CompanyId, worker.BranchId),
            product, new FileVerification(null, 0, false));
        var stamp = Fresh();
        var depositor = await AddExpanded(admin, "depositantes", ("nome", "Depositante " + stamp));
        var lot = await AddExpanded(admin, "recebimento", ("depositante", depositor.ToString()), ("nome", "Peça " + stamp),
            ("lote", "ABC"), ("quantidade", "15"), ("data", "2026-12-14"), ("local", "G-01"));
        foreach (var cancel in new[] { true, false })
        {
            var order = await AddExpanded(admin, "pedidos", ("nome", "Pedido " + Fresh()), ("quantidade", "3"),
                ("lote", lot.ToString()), ("data", "2026-12-14"), ("conferenciaSaida", "true"));
            var wave = await admin.SaveAsync("ondas", null, ExpansionValues(("nome", "Onda " + Fresh()), ("data", "2026-12-14")) with
            {
                Grids = new() { ["pedidosOnda"] = [new() { ["pedido"] = order.ToString() }] }
            }, [], ExpansionCt);
            await ActExpanded(admin, "ondas", wave, "liberar-onda");
            await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "pedidos", order, "conferir-onda", ("confirmadoOnda", "3")));
            await ActExpanded(admin, "pedidos", order, "enviar-conferencia");
            await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "ondas", wave, "concluir-onda"));
            if (cancel)
            {
                await ActExpanded(admin, "ondas", wave, "cancelar-onda", ("motivo", "Replanejar"));
                await Assert.ThrowsAsync<MissingRecord>(() => inspector.ReadAsync(queue, order, ExpansionCt));
                Assert.Equal("15", (await admin.ReadAsync("estoque", lot, ExpansionCt)).Fields["saldo"]);
                continue;
            }
            await ActExpanded(inspector, queue, order, "conferir-saida", ("loteLido", "ABC"), ("contado", "2"));
            await Assert.ThrowsAsync<InvalidData>(() => ActExpanded(admin, "ondas", wave, "concluir-onda"));
            await ActExpanded(admin, "pedidos", order, "reenviar-conferencia", ("motivo", "Separar mais uma unidade"));
            await ActExpanded(inspector, queue, order, "conferir-saida", ("loteLido", "ABC"), ("contado", "3"));
            await ActExpanded(admin, "ondas", wave, "concluir-onda");
            Assert.Equal("Separado", (await admin.ReadAsync("pedidos", order, ExpansionCt)).Record.State);
            var final = await ExpansionPickingWaves.ReadAsync(admin, wave, ExpansionCt);
            Assert.Equal("2", Assert.Single(final.Discrepancies).Counted);
            Assert.Equal("3", Assert.Single(final.Orders).Counted);
            Assert.Equal("12", (await admin.ReadAsync("estoque", lot, ExpansionCt)).Fields["saldo"]);
        }
    }
}
