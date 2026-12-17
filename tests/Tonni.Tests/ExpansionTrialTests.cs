using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private sealed class TrialClock : TimeProvider
    {
        public DateTimeOffset Now=DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow()=>Now;
    }

    private static TrialRequest TrialSample()=>new("Patrícia Teste","Negócio "+Fresh(),"teste-"+Fresh()+"@example.test",
        "","11.222.333/0001-81","Completo");

    private static async Task<string> TrialLink(TonniDb db,ExpansionTrials trials,IDataProtectionProvider keys,TrialRequest data)
    {
        await using var tx=await db.Database.BeginTransactionAsync();
        await trials.RequestAsync(data,new Uri("https://tonni.example.test"),ExpansionCt);
        var message=Assert.Single(db.IdentityMails.Local);
        Assert.DoesNotContain(data.Email,message.Payload);
        var clear=IdentityOutbox.Read(keys,message.Payload);
        Assert.Equal(data.Email,clear.Email);
        var link=clear.Message.Split("\r\n")[1];
        Assert.StartsWith("https://tonni.example.test/"+db.ProductSlug+"/experimentar?etapa=confirmar#",link);
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
        return new Uri(link).Fragment[1..];
    }

    [Fact]
    public void ExpansionTrialValidatesBusinessDocumentPhoneEmailAndPlan()
    {
        var data=TrialSample();
        Assert.Equal("11222333000181",ExpansionTrials.Validate("contabilidade",data).Document);
        Assert.Empty(ExpansionTrials.Validate("oticas",data).Phone);
        Assert.Empty(ExpansionTrials.Validate("oticas",data).Document);
        Assert.Throws<MissingRecord>(()=>ExpansionTrials.Validate("sst",data));
        foreach (var invalid in new[]{data with {Email="Ana <nome@example.test>"},data with {Business=" "},data with {Phone="1"},
                     data with {Document="11222333000182"},data with {Document="00000000000000"},data with {Plan="Administrador"}})
            Assert.Throws<InvalidData>(()=>ExpansionTrials.Validate("contabilidade",invalid));
    }

    [Fact]
    public async Task ExpansionTrialRejectsWrongProductAlteredAndExpiredLinksAndPublicHttp()
    {
        var keys=new EphemeralDataProtectionProvider();
        var clock=new TrialClock();
        var sample=TrialSample();
        await using var db=Open("oticas");
        var service=new ExpansionTrials(db,keys,clock);
        await Assert.ThrowsAsync<InvalidData>(()=>service.RequestAsync(sample,new Uri("http://fora.example.test"),ExpansionCt));
        var token=await TrialLink(db,service,keys,sample);
        Assert.Equal(sample.Email,service.Review(token).Details.Email);
        await using var other=AccountingDb();
        Assert.Throws<InvalidData>(()=>new ExpansionTrials(other,keys,clock).Review(token));
        Assert.Throws<InvalidData>(()=>service.Review(token[..^20]));
        clock.Now=clock.Now.AddDays(1);
        Assert.Throws<InvalidData>(()=>service.Review(token));
    }

    [Fact]
    public async Task ExpansionTrialRequiresExplicitConsentAndMatchingPasswordBeforeProvisioning()
    {
        var keys=new EphemeralDataProtectionProvider();
        await using var db=Open("oticas");
        var service=new ExpansionTrials(db,keys,TimeProvider.System);
        var input=TrialSample();
        var ticket=await TrialLink(db,service,keys,input);
        var pass=IdentitySecurity.Token();
        await Assert.ThrowsAsync<InvalidData>(()=>service.ActivateAsync(ticket,pass,pass,false,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>service.ActivateAsync(ticket,pass,pass+"x",true,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>service.ActivateAsync(ticket,"curta","curta",true,ExpansionCt));
        Assert.False(await db.Accounts.IgnoreQueryFilters().AnyAsync(a=>a.Email==input.Email));
        Assert.False(await db.Companies.IgnoreQueryFilters().AnyAsync(a=>a.Name==input.Business));
    }

    [Fact]
    public async Task ExpansionTrialIsolatesNewHeadquartersAndStopsAtFourteenDays()
    {
        var keys=new EphemeralDataProtectionProvider();
        var clock=new TrialClock();
        await using var db=AccountingDb();
        var service=new ExpansionTrials(db,keys,clock);
        var input=TrialSample();
        var ticket=await TrialLink(db,service,keys,input);
        var pass=IdentitySecurity.Token();
        var result=await service.ActivateAsync(ticket,pass,pass,true,ExpansionCt);
        Assert.Equal(clock.Now.AddDays(14),result.End);
        db.ChangeTracker.Clear();
        var access=new Access();
        await new AccessService(db,access).ResolveLocalAsync(result.Account,true,null,null,ExpansionCt);
        Assert.Equal(result.Company,access.CompanyId);
        Assert.True(Assert.Single(access.Units).IsHeadquarters);
        Assert.True(access.CanManageCompany);
        Assert.Null((await db.Companies.SingleAsync()).TaxId);
        Assert.Equal(input.Email,(await db.Credentials.SingleAsync(v=>v.AccountId==result.Account)).Email);
        var plan=new ExpansionSubscriptions(db,access,clock);
        var view=await plan.ViewAsync(ExpansionCt);
        Assert.Equal("0181",view.DocumentEnd);
        Assert.Equal(0,view.Units);
        Assert.Single(view.History);
        Assert.False(await ExpansionSubscriptions.ExpiredAsync(db,result.Company,result.End.AddSeconds(-1),ExpansionCt));
        clock.Now=result.End;
        Assert.True(await ExpansionSubscriptions.ExpiredAsync(db,result.Company,result.End,ExpansionCt));
        Assert.True((await plan.ViewAsync(ExpansionCt)).Expired);
    }

    [Fact]
    public async Task ExpansionTrialResendAndRepeatedConfirmationCannotCreateAnotherCompany()
    {
        var keys=new EphemeralDataProtectionProvider();
        await using var db=Open("oticas");
        var service=new ExpansionTrials(db,keys,TimeProvider.System);
        var input=TrialSample();
        var first=await TrialLink(db,service,keys,input);
        var next=await TrialLink(db,service,keys,input);
        Assert.NotEqual(first,next);
        var pass=IdentitySecurity.Token();
        await service.ActivateAsync(next,pass,pass,true,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>service.ActivateAsync(next,pass,pass,true,ExpansionCt));
        await Assert.ThrowsAsync<InvalidData>(()=>service.ActivateAsync(first,pass,pass,true,ExpansionCt));
        Assert.Equal(1,await db.Companies.IgnoreQueryFilters().CountAsync(c=>c.Name==input.Business));
        await service.RequestAsync(input,new Uri("https://tonni.example.test"),ExpansionCt);
        Assert.Empty(db.IdentityMails.Local);
    }

    [Fact]
    public async Task ExpansionTrialExistingTeamAccountCannotBecomeOwner()
    {
        var keys=new EphemeralDataProtectionProvider();
        await using var db=AccountingDb();
        var original=await SignIn(db,"tecnico");
        var service=new ExpansionTrials(db,keys,TimeProvider.System);
        await service.RequestAsync(TrialSample() with { Email="tecnico@tonni.test" },new Uri("https://tonni.example.test"),ExpansionCt);
        Assert.Empty(db.IdentityMails.Local);
        Assert.False(ExpansionSubscriptions.CanRead(original));
        await Assert.ThrowsAsync<AccessDenied>(()=>new ExpansionSubscriptions(db,original,TimeProvider.System).ViewAsync(ExpansionCt));
    }

    [Fact]
    public void ExpansionTrialPricesUseTheWholePortfolioAtTheApplicableRate()
    {
        var catalog=new SubscriptionRates { Tiers=[new(10,15,25),new(100,10,20)] };
        Assert.Equal(0,catalog.Calculate("Completo",0)!.Total);
        Assert.Equal(250,catalog.Calculate("Completo",10)!.Total);
        Assert.Equal(220,catalog.Calculate("Completo",11)!.Total);
        Assert.Equal(110,catalog.Calculate("Essencial",11)!.Total);
        Assert.Null(catalog.Calculate("Essencial",101));
        Assert.Null(new SubscriptionRates().Calculate("Essencial",4));
        Assert.Throws<InvalidData>(()=>catalog.Calculate("Essencial",-1));
        Assert.Throws<InvalidData>(()=>new SubscriptionRates { Tiers=[new(10,1,1),new(4,2,2)] }.Calculate("Completo",1));
        Assert.Throws<InvalidData>(()=>new SubscriptionRates { Tiers=[new(10,0.555m,1)] }.Calculate("Essencial",1));
    }

    [Fact]
    public async Task ExpansionTrialPlanRequestsAreScopedAndReplayedOnce()
    {
        await using var db=Open("logistica");
        await using var tx=await db.Database.BeginTransactionAsync();
        var admin=await SignIn(db,"admin");
        var service=new ExpansionSubscriptions(db,admin,TimeProvider.System);
        var initial=await service.ViewAsync(ExpansionCt);
        var id=Guid.NewGuid();
        Task Submit(Guid company,Guid branch,string action)=>service.ChangeAsync(company,branch,initial.Version,id,action,null,true,ExpansionCt);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>Submit(Guid.NewGuid(),admin.BranchId,"exportar"));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>Submit(admin.CompanyId,Guid.NewGuid(),"exportar"));
        await Submit(admin.CompanyId,admin.BranchId,"exportar");
        await Submit(admin.CompanyId,admin.BranchId,"exportar");
        var changed=await service.ViewAsync(ExpansionCt);
        Assert.Equal(initial.Version+1,changed.Version);
        Assert.Equal("Exportação de dados",changed.Pending);
        Assert.Equal(initial.History.Length+1,changed.History.Length);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>Submit(admin.CompanyId,admin.BranchId,"encerrar"));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>service.ChangeAsync(admin.CompanyId,admin.BranchId,initial.Version,
            Guid.NewGuid(),"encerrar",null,true,ExpansionCt));
    }

    [Fact]
    public async Task ExpansionTrialWithdrawalPreservesHistoryAndDoesNotCloseTheCompany()
    {
        await using var db=Open("advocacia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var admin=await SignIn(db,"admin");
        var service=new ExpansionSubscriptions(db,admin,TimeProvider.System);
        var initial=await service.ViewAsync(ExpansionCt);
        async Task Send(string action,string? option,int version,bool confirm=true)
        {
            await service.ChangeAsync(admin.CompanyId,admin.BranchId,version,Guid.NewGuid(),action,option,confirm,ExpansionCt);
        }
        await Assert.ThrowsAsync<InvalidData>(()=>Send("encerrar",null,initial.Version,false));
        Assert.False(db.ChangeTracker.HasChanges());
        await Send("encerrar",null,initial.Version);
        var pending=await service.ViewAsync(ExpansionCt);
        Assert.Equal("Encerramento da conta",pending.Pending);
        await Assert.ThrowsAsync<InvalidData>(()=>Send("plano","Completo",pending.Version));
        Assert.False(db.ChangeTracker.HasChanges());
        await Send("retirar",null,pending.Version);
        var current=await service.ViewAsync(ExpansionCt);
        Assert.Equal("",current.Pending);
        Assert.Contains("retirada",current.History[0].Action);
        Assert.True(await db.Branches.AnyAsync(b=>b.Id==admin.BranchId && b.Active));
        await Send("plano","Completo",current.Version);
        Assert.Equal("Proposta · Completo",(await service.ViewAsync(ExpansionCt)).Pending);
    }

    [Fact]
    public async Task ExpansionTrialPaymentPreferenceDoesNotCollectCardOrCreateCharges()
    {
        await using var db=Open("oticas");
        await using var tx=await db.Database.BeginTransactionAsync();
        var admin=await SignIn(db,"admin");
        var service=new ExpansionSubscriptions(db,admin,TimeProvider.System);
        var initial=await service.ViewAsync(ExpansionCt);
        var count=await db.ExpansionRecords.CountAsync(r=>r.Kind!=ExpansionSubscriptions.Kind);
        Task Save(string value)=>service.ChangeAsync(admin.CompanyId,admin.BranchId,initial.Version,Guid.NewGuid(),
            "pagamento",value,false,ExpansionCt);
        await Assert.ThrowsAsync<InvalidData>(()=>Save("123456"));
        db.ChangeTracker.Clear();
        await Save("Cartão recorrente");
        Assert.Equal("Cartão recorrente",(await service.ViewAsync(ExpansionCt)).Payment);
        Assert.Equal(count,await db.ExpansionRecords.CountAsync(r=>r.Kind!=ExpansionSubscriptions.Kind));
        Assert.Empty(db.IdentityMails.Local);
    }
}
