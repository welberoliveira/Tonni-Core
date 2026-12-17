using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SubscriptionTier(int Until,decimal Essential,decimal Complete);
public sealed record SubscriptionQuote(string Plan,int Units,decimal UnitPrice,decimal Total);
public sealed class SubscriptionRates
{
    public SubscriptionTier[] Tiers { get; init; } = [];
    public SubscriptionQuote? Calculate(string plan,int units)
    {
        if (!ExpansionSubscriptions.ValidPlan(plan) || units is < 0 or > 1000000)
            throw new InvalidData("Confira o plano e a quantidade.");
        var last=0;
        foreach (var tier in Tiers)
        {
            if (tier.Until<=last || !Money(tier.Essential) || !Money(tier.Complete))
                throw new InvalidData("Confira os limites e valores das faixas configuradas.");
            last=tier.Until;
        }
        var price=Tiers.FirstOrDefault(t=>t.Until>=units);
        if (price==null) return null;
        var each=plan=="Completo" ? price.Complete : price.Essential;
        return new(plan,units,each,units*each);
        static bool Money(decimal value) => value is >=0 and <=1000000 && decimal.Round(value,2)==value;
    }
}

public sealed record SubscriptionLine(DateTimeOffset When,string Action,string State);
public sealed record SubscriptionView(string Company,int Version,string Plan,string Payment,string Pending,
    DateTimeOffset? End,bool Expired,int Units,string? DocumentEnd,SubscriptionLine[] History);

public sealed class ExpansionSubscriptions(TonniDb db,Access access,TimeProvider clock)
{
    public const string Kind="assinatura-core";
    public static bool ValidPlan(string? plan) => plan is "Essencial" or "Completo";
    public static bool CanRead(Access access) => !access.Support && access.CanManageCompany && access.Unit.IsHeadquarters;
    private static Dictionary<string,string> Fields(ExpansionRecord row) =>
        JsonSerializer.Deserialize<Dictionary<string,string>>(row.Data) ?? throw new InvalidData("Confira o cadastro da assinatura.");

    private static DateTimeOffset? End(Dictionary<string,string> fields)
    {
        if (!fields.TryGetValue("fim",out var value)) return null;
        if (!DateTimeOffset.TryParseExact(value,"O",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var date))
            throw new InvalidData("Confira a data da avaliação.");
        return date;
    }

    private static ExpansionRecord New(Guid company,Guid branch,Guid author,DateTimeOffset now) =>
        new() { Id=company,CompanyId=company,BranchId=branch,Kind=Kind,Name="Plano da empresa",AuthorId=author,
            State="Sem solicitação",Changed=now };

    private static ExpansionEvent Log(ExpansionRecord row,Guid actor,Guid operation,string fingerprint,string action) =>
        new() { CompanyId=row.CompanyId,BranchId=row.BranchId,RecordId=row.Id,RecordVersion=row.Version,State=row.State,
            Action=action,Created=row.Changed,AuthorId=actor,OperationId=operation,Fingerprint=fingerprint };

    internal static void BeginTrial(TonniDb db,Guid company,Guid branch,Guid author,TrialRequest data,DateTimeOffset now,DateTimeOffset end)
    {
        var row=New(company,branch,author,now);
        row.State="Em avaliação";
        row.Data=JsonSerializer.Serialize(new Dictionary<string,string> {
            ["plano"]=data.Plan,["fim"]=end.ToString("O",CultureInfo.InvariantCulture),
            ["finalDocumento"]=data.Document.Length>=4 ? data.Document[^4..] : ""
        });
        db.AddRange(row,Log(row,author,Guid.NewGuid(),"","Aceite da avaliação de 14 dias · "+data.Plan));
    }

    private static IQueryable<ExpansionRecord> CompanyPlan(TonniDb db,Guid company) =>
        db.ExpansionRecords.IgnoreQueryFilters().Where(r=>r.Id==company && r.CompanyId==company && r.Kind==Kind);

    public static async Task<bool> ExpiredAsync(TonniDb db,Guid company,DateTimeOffset now,CancellationToken ct)
    {
        if (!ExpansionTrials.Supports(db.ProductSlug)) return false;
        var row=await CompanyPlan(db,company).AsNoTracking().SingleOrDefaultAsync(ct);
        return row!=null && End(Fields(row))<=now;
    }

    private void Guard()
    {
        if (!ExpansionProducts.Includes(db.ProductSlug)) throw new MissingRecord();
        if (!CanRead(access)) throw new AccessDenied();
    }

    public async Task<SubscriptionView> ViewAsync(CancellationToken ct)
    {
        Guard();
        var company=access.CompanyId;
        var row=await CompanyPlan(db,company).AsNoTracking().SingleOrDefaultAsync(ct);
        var fields=row==null ? new Dictionary<string,string>() : Fields(row);
        var end=End(fields);
        var units=db.ProductSlug=="contabilidade" ? await db.ExpansionRecords.IgnoreQueryFilters().CountAsync(
            r=>r.CompanyId==company && r.Kind=="empresas" && !r.Archived,ct) : 1;
        var history=await db.ExpansionEvents.IgnoreQueryFilters().AsNoTracking().Where(e=>e.CompanyId==company && e.RecordId==company)
            .OrderByDescending(e=>e.RecordVersion).Take(50).Select(e=>new SubscriptionLine(e.Created,e.Action,e.State)).ToArrayAsync(ct);
        return new(access.Unit.Company,row?.Version??0,fields.GetValueOrDefault("plano",""),
            fields.GetValueOrDefault("pagamento",""),fields.GetValueOrDefault("solicitacao",""),end,end<=clock.GetUtcNow(),
            units,fields.GetValueOrDefault("finalDocumento"),history);
    }

    public async Task ChangeAsync(Guid company,Guid branch,int version,Guid operation,string command,string? choice,bool confirmed,CancellationToken ct)
    {
        Guard();
        if (operation==Guid.Empty || access.CompanyId!=company || access.BranchId!=branch)
            throw new ConcurrentEdit("A empresa ou a unidade mudou. Abra a assinatura novamente.");
        if (db.Database.CurrentTransaction==null) throw new InvalidOperationException("Transação obrigatória.");
        if (!await DbScope.LockCompanyAsync(db,company,ct)) throw new AccessDenied();
        var fingerprint=IdentitySecurity.Hash(JsonSerializer.Serialize(new {command,choice,confirmed,version}));
        var last=await db.ExpansionEvents.AsNoTracking().FirstOrDefaultAsync(e=>e.AuthorId==access.User.Id && e.OperationId==operation,ct);
        if (last!=null)
        {
            if (last.RecordId!=company || last.Fingerprint!=fingerprint) throw new ConcurrentEdit();
            return;
        }
        var row=await CompanyPlan(db,company).SingleOrDefaultAsync(ct);
        if (version!=(row?.Version??0)) throw new ConcurrentEdit();
        bool adding=row==null;
        row??=New(company,branch,access.User.Id,clock.GetUtcNow());
        var fields=Fields(row);
        var pending=fields.GetValueOrDefault("solicitacao","");
        string action;
        if (command=="pagamento" && choice is "Cartão recorrente" or "Fatura")
        {
            fields["pagamento"]=choice;
            action="Preferência de cobrança · "+choice;
        }
        else if (command=="retirar" && pending!="" && confirmed)
        {
            fields.Remove("solicitacao");
            action="Solicitação retirada · "+pending;
        }
        else
        {
            if (!confirmed) throw new InvalidData("Confirme a solicitação antes de registrar.");
            if (pending!="") throw new InvalidData("Já existe uma solicitação pendente.");
            var title=command switch
            {
                "plano" when ValidPlan(choice) => "Proposta · "+choice,
                "exportar" => "Exportação de dados",
                "encerrar" => "Encerramento da conta",
                "atendimento" => "Contato com especialista",
                _ => throw new InvalidData("Escolha uma solicitação válida.")
            };
            fields["solicitacao"]=title;
            action="Solicitação registrada · "+title;
        }
        if (adding) db.Add(row);
        else row.Version++;
        row.State=fields.ContainsKey("solicitacao") ? "Pendente" : "Sem solicitação";
        row.Data=JsonSerializer.Serialize(fields);
        row.Changed=clock.GetUtcNow();
        db.Add(Log(row,access.User.Id,operation,fingerprint,action));
        await db.SaveChangesAsync(ct);
    }
}
