using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private static ExpansionInput BillingSetup(int version,string key) =>
        ExpansionValues(("tipo","EMAIL"),("chave",key),("cidade","São Paulo"),("recebedor","Loja Modelo"),("dias","0"))
            with { Version = version };

    [Fact]
    public async Task ExpansionStorePixUsesOpenBalanceAndInvalidatesChangedTitles()
    {
        await using var db = Open("oticas");
        await using var tx = await db.Database.BeginTransactionAsync();
        var admin = await SignIn(db,"admin");
        var d = new ExpansionDirectory(db,admin,Products.Find("oticas")!,new FileVerification(null,0,false));
        var protection = new EphemeralDataProtectionProvider();
        var key = Fresh()+"@loja.test";
        var initial = await d.StoreBillingAsync(null,protection,ExpansionCt);
        await d.ChangeStoreBillingAsync("salvar",null,BillingSetup(initial.Version,key),protection,ExpansionCt);
        var panel = await d.StoreBillingAsync(null,protection,ExpansionCt);
        Assert.True(panel.Enabled);
        Assert.DoesNotContain(key,(await db.ExpansionRecords.SingleAsync(r=>r.Kind=="otica.pix" &&
            r.BranchId==admin.BranchId)).Data);
        var client = await AddExpanded(d,"clientes",("nome","Cliente "+Fresh()),("tipo","Física"),("status","Ativo"),("telefone","11999991234"));
        ExpansionInput Title(string date,string amount) => ExpansionValues(("nome","Cobrança "+Fresh()),("cliente",client.ToString()),
            ("valor",amount),("prazo",date),("meio","Pix"));
        var title = await d.SaveAsync("receber",null,Title("2000-01-01","42.50"),[],ExpansionCt);
        var later = await d.SaveAsync("receber",null,Title("2099-12-31","100"),[],ExpansionCt);
        var run = ExpansionValues() with {Version=panel.Version};
        Assert.True(await d.ChangeStoreBillingAsync("rodar",null,run,protection,ExpansionCt)>0);
        Assert.Equal(-1,await d.ChangeStoreBillingAsync("rodar",null,run,protection,ExpansionCt));
        await d.ChangeStoreBillingAsync("rodar",null,run with {Operation=Guid.NewGuid()},protection,ExpansionCt);
        panel = await d.StoreBillingAsync(null,protection,ExpansionCt);
        var item = Assert.Single(panel.Queue,r=>r.Title==title);
        Assert.DoesNotContain(panel.Queue,r=>r.Title==later);
        Assert.Null(item.Payload);
        var charge = (await d.StoreBillingAsync(item.Id,protection,ExpansionCt)).Selected!;
        Assert.Equal("5511999991234",charge.Phone);
        Assert.Contains("540542.50",charge.Payload);
        Assert.Contains(key,charge.Payload);
        Assert.Contains(charge.Payload!,charge.Message);
        var original = (await d.ReadAsync("receber",title,ExpansionCt)).Record;
        await d.SaveAsync("receber",title,Title("2000-01-01","50.00") with {Version=original.Version},[],ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.StoreBillingAsync(item.Id,protection,ExpansionCt));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ChangeStoreBillingAsync("concluir",item.Id,
            ExpansionValues(("revisao",item.Version.ToString())) with {Version=panel.Version},protection,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionStorePixProtectsConfigurationAndWithdrawsCodesWhenDisabled()
    {
        await using var db = Open("oticas");
        await using var tx = await db.Database.BeginTransactionAsync();
        var admin = await SignIn(db,"admin");
        var d = new ExpansionDirectory(db,admin,Products.Find("oticas")!,new FileVerification(null,0,false));
        var protection = new EphemeralDataProtectionProvider();
        var panel = await d.StoreBillingAsync(null,protection,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ChangeStoreBillingAsync("salvar",null,BillingSetup(panel.Version,"x"),protection,ExpansionCt));
        await d.ChangeStoreBillingAsync("salvar",null,BillingSetup(panel.Version,"contato@empresa.test"),protection,ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.ChangeStoreBillingAsync("desativar",null,
            ExpansionValues() with {Version=panel.Version},protection,ExpansionCt));
        panel=await d.StoreBillingAsync(null,protection,ExpansionCt);
        await d.ChangeStoreBillingAsync("desativar",null,ExpansionValues() with {Version=panel.Version},protection,ExpansionCt);
        var disabled=await d.StoreBillingAsync(null,protection,ExpansionCt);
        Assert.False(disabled.Enabled);
        Assert.Empty(disabled.Queue);
        await Assert.ThrowsAsync<InvalidData>(()=>d.ChangeStoreBillingAsync("rodar",null,
            ExpansionValues() with {Version=disabled.Version},protection,ExpansionCt));
        var technician = new ExpansionDirectory(db,await SignIn(db,"tecnico"),Products.Find("oticas")!,new FileVerification(null,0,false));
        await Assert.ThrowsAsync<AccessDenied>(()=>technician.StoreBillingAsync(null,protection,ExpansionCt));
        await Assert.ThrowsAsync<AccessDenied>(()=>technician.MenuAsync(null,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionStoreMenuRestrictsTheBranchAndIndividualWithoutGrantingExtraRights()
    {
        await using var db = Open("oticas");
        await using var tx = await db.Database.BeginTransactionAsync();
        var admin = await SignIn(db,"admin");
        var d = new ExpansionDirectory(db,admin,Products.Find("oticas")!,new FileVerification(null,0,false));
        var everyone = await d.MenuAsync(null,ExpansionCt);
        var target = admin.User.Id.ToString();
        Assert.Contains(everyone.Operators,op=>op.Value==target);
        await Assert.ThrowsAsync<AccessDenied>(()=>d.MenuAsync(Guid.NewGuid().ToString(),ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>d.SaveMenuAsync(StoreMenu.Store,false,
            ExpansionValues((StoreMenu.Key,"ocultar")) with {Version=everyone.Version},ExpansionCt));
        var rule = ExpansionValues(("garantias","ocultar")) with {Version=everyone.Version};
        await d.SaveMenuAsync(StoreMenu.Store,false,rule,ExpansionCt);
        await d.SaveMenuAsync(StoreMenu.Store,false,rule,ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>d.SaveMenuAsync(StoreMenu.Store,false,rule with {Operation=Guid.NewGuid()},ExpansionCt));
        var own = await d.MenuAsync(target,ExpansionCt);
        Assert.Contains("garantias",own.Locked);
        await d.SaveMenuAsync(target,false,ExpansionValues(("retornos","ocultar")) with {Version=own.Version},ExpansionCt);
        var hidden = await d.HiddenStoreLinksAsync(ExpansionCt);
        Assert.Contains("/gestao/garantias",hidden);
        Assert.Contains("/gestao/retornos",hidden);
        Assert.DoesNotContain("/gestao/menu-loja",hidden);
        Assert.Equal("retornos",d.Resolve("retornos").Key);
        var other = admin.Units.First(unit=>unit.CompanyId==admin.CompanyId && unit.BranchId!=admin.BranchId);
        var branch = new ExpansionDirectory(db,await SignIn(db,"admin",other.CompanyId,other.BranchId),
            Products.Find("oticas")!,new FileVerification(null,0,false));
        Assert.DoesNotContain("/gestao/retornos",await branch.HiddenStoreLinksAsync(ExpansionCt));
    }
}
