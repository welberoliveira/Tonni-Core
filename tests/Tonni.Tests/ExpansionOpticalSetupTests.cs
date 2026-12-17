using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private const string SetupKey="primeiros-passos";
    private static Task<OpticalView> PersonalPanel(ExpansionDirectory d)=>
        ExpansionOpticalViews.ReadAsync(d,"painel-loja",new Dictionary<string,string>(),ExpansionCt);

    [Fact]
    public async Task ExpansionSetupFiltersCardsAndRestoresDefaultsWhenArchived()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        var id=await AddExpanded(d,SetupKey,("nome","Ótica Verde"),("responsavel","Aline"),("uf","sp"),
            ("whatsapp","+55 (11) 90000-1234"),("cep","01234000"),("prioridade","Estoque"),
            ("ocultarMarketing","true"),("ocultarFinanceiro","true"),("oculos","true"),("exames","true"));
        var details=await d.ReadAsync(SetupKey,id,ExpansionCt);
        Assert.Equal("SP",details.Fields["uf"]);
        Assert.Equal("01234-000",details.Fields["cep"]);
        Assert.Equal("11900001234",details.Fields["whatsapp"]);
        var panel=await PersonalPanel(d);
        Assert.Equal("Ótica Verde",panel.Welcome!.Name);
        Assert.Equal("estoque",panel.Welcome.Steps[0].Url);
        Assert.Contains(panel.Welcome.Steps,l=>l.Url=="ordens-servico");
        Assert.DoesNotContain(panel.Welcome.Steps,l=>l.Url=="exames");
        Assert.Empty(panel.Periods);
        Assert.DoesNotContain(panel.Cards,c=>c.Key is "semana" or "hoje" or "receber");
        Assert.Contains("Marketing",await OpticalSetup.HiddenAsync(d,ExpansionCt));
        Assert.NotNull(d.Resolve("campanhas"));
        await ActExpanded(d,SetupKey,id,"arquivar");
        Assert.Empty(await OpticalSetup.HiddenAsync(d,ExpansionCt));
        Assert.Equal(3,(await PersonalPanel(d)).Periods.Count);
    }

    [Fact]
    public async Task ExpansionSetupKeepsProfilesSeparateEvenForBranchAdministrators()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var person=await SignIn(db,"tecnico");
        var admin=await SignIn(db,"admin",person.CompanyId,person.BranchId);
        var product=Products.Find("oticas")!;
        var d=new ExpansionDirectory(db,person,product,new FileVerification(null,0,false));
        var other=new ExpansionDirectory(db,admin,product,new FileVerification(null,0,false));
        var id=await AddExpanded(d,SetupKey,("nome","Preferências individuais"),("responsavel","João"),("ocultarCatalogos","true"));
        Assert.Empty(await OpticalSetup.AddressesAsync(d,ExpansionCt));
        Assert.Empty(await OpticalSetup.HiddenAsync(other,ExpansionCt));
        await Assert.ThrowsAsync<MissingRecord>(()=>other.ReadAsync(SetupKey,id,ExpansionCt));
        var input=ExpansionValues(("nome","Minha loja"),("responsavel","Sofia"));
        await Assert.ThrowsAsync<MissingRecord>(()=>other.SaveAsync(SetupKey,id,input with {Version=1},[],ExpansionCt));
        await other.SaveAsync(SetupKey,null,input,[],ExpansionCt);
        Assert.Equal("João",(await PersonalPanel(d)).Welcome!.Contact);
        Assert.Equal("Sofia",(await PersonalPanel(other)).Welcome!.Contact);
    }

    [Fact]
    public async Task ExpansionSetupValidatesAddressAndBlocksDuplicateProfile()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        Task<Guid> Save(string field,string value)=>AddExpanded(d,SetupKey,("nome","Loja do centro"),("responsavel","Ana"),(field,value));
        await Assert.ThrowsAsync<InvalidData>(()=>Save("uf","XY"));
        await Assert.ThrowsAsync<InvalidData>(()=>Save("whatsapp","11-ABCD"));
        await Assert.ThrowsAsync<InvalidData>(()=>Save("cep","12345"));
        await Save("cep","12345-000");
        await Assert.ThrowsAsync<InvalidData>(()=>Save("cep","98765-000"));
    }

    [Fact]
    public async Task ExpansionSetupSampleIsReadOnlyAndIndependentOfRealSales()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var d=await Expanded(db,"oticas");
        const string example="otica-exemplo";
        Assert.False(d.Resolve(example).Create);
        var count=await db.ExpansionRecords.CountAsync();
        var demo=await ExpansionOpticalViews.ReadAsync(d,example,new Dictionary<string,string>{{"tipo","Agenda"}},ExpansionCt);
        Assert.Equal(2,demo.Rows.Count);
        Assert.All(demo.Rows,r=>{Assert.Null(r.Url);Assert.Equal("Agenda",r.Cells[0]);});
        await Assert.ThrowsAsync<AccessDenied>(()=>AddExpanded(d,example,("nome","Tentativa")));
        Assert.Equal(count,await db.ExpansionRecords.CountAsync());
    }
}
