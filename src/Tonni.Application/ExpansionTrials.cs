using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record TrialRequest(string Name, string Business, string Email, string Phone, string Document, string Plan);
public sealed record TrialInvitation(TrialRequest Details, Guid Id, DateTimeOffset Sent);
public sealed record TrialWorkspace(Guid Account, Guid Company, Guid Branch, DateTimeOffset End);

public sealed class ExpansionTrials(TonniDb db, IDataProtectionProvider protection, TimeProvider clock)
{
    public const int Days = 14;
    public static bool Supports(string? product) => product is "oticas" or "contabilidade";
    private IDataProtector Seal => protection.CreateProtector("Tonni.Avaliacao.v1",db.ProductSlug);
    private static string Subject(string email) => "avaliacao-" + IdentitySecurity.Hash(email);
    private string Issuer => "tonni-local:" + db.ProductSlug;

    public static TrialRequest Validate(string product, TrialRequest request)
    {
        if (!Supports(product)) throw new MissingRecord();
        static string Name(string? value, string label)
        {
            var normalized = value?.Trim() ?? "";
            if (normalized.Length is < 2 or > 130 || normalized.Any(char.IsControl))
                throw new InvalidData($"Informe {label} com 2 a 130 caracteres.");
            return normalized;
        }
        var email = request.Email?.Trim().ToLowerInvariant() ?? "";
        if (email.Length is < 5 or > 200 || email.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            !MailAddress.TryCreate(email,out var addr) || addr.Address != email || !addr.Host.Contains('.'))
            throw new InvalidData("Confira o e-mail para ativação.");
        var phone = request.Phone?.Trim() ?? "";
        if (phone.Length > 24 || phone.Any(c => !char.IsAsciiDigit(c) && !"+ ()-".Contains(c)))
            throw new InvalidData("Confira o telefone ou deixe o campo em branco.");
        phone = string.Concat(phone.Where(char.IsAsciiDigit));
        if (phone.Length is > 0 and (< 10 or > 15)) throw new InvalidData("Confira o telefone com DDD.");
        var doc = product == "contabilidade" ? request.Document?.Trim() ?? "" : "";
        if (product == "contabilidade")
        {
            if (doc.Length > 18 || doc.Any(c => !char.IsAsciiDigit(c) && !"./-".Contains(c)))
                throw new InvalidData("Confira o CNPJ do escritório.");
            doc = string.Concat(doc.Where(char.IsAsciiDigit));
            if (doc.Length != 14 || doc.Distinct().Count()==1 || !ValidDigit(12) || !ValidDigit(13))
                throw new InvalidData("Confira os 14 dígitos do CNPJ do escritório.");
            bool ValidDigit(int n)
            {
                var mod = Enumerable.Range(0,n).Sum(i => (doc[i]-'0') * ((n-1-i)%8+2)) % 11;
                return doc[n]-'0' == (mod<2 ? 0 : 11-mod);
            }
        }
        if (!ExpansionSubscriptions.ValidPlan(request.Plan)) throw new InvalidData("Escolha um plano para avaliar.");
        return new(Name(request.Name,"seu nome"),Name(request.Business,"o nome da empresa"),email,phone,doc,request.Plan);
    }

    private Task<bool> Exists(string email,CancellationToken ct)
    {
        var subject=Subject(email);
        return db.Accounts.IgnoreQueryFilters().AnyAsync(a => a.Email==email || a.Issuer==Issuer && a.Subject==subject,ct);
    }

    public async Task RequestAsync(TrialRequest request, Uri origin, CancellationToken ct)
    {
        var details=Validate(db.ProductSlug,request);
        if ((!origin.IsLoopback && origin.Scheme!=Uri.UriSchemeHttps) || origin.AbsolutePath!="/" ||
            origin.UserInfo!="" || origin.Query!="" || origin.Fragment!="") throw new InvalidData("Origem de ativação inválida.");
        if (await Exists(details.Email,ct) || await db.Credentials.AnyAsync(c=>c.Email==details.Email || c.Login==details.Email,ct)) return;
        var now=clock.GetUtcNow();
        var ticket=Seal.Protect(JsonSerializer.Serialize(new TrialInvitation(details,Guid.NewGuid(),now)));
        var link=origin.GetLeftPart(UriPartial.Authority)+"/"+db.ProductSlug+"/experimentar?etapa=confirmar#"+ticket;
        var product=Products.Find(db.ProductSlug)!;
        IdentityOutbox.Add(db,protection,new IdentityMessage(details.Email,"Ativar avaliação · Tonni "+product.Name,
            "Para confirmar seu e-mail e definir a senha, abra este link em até 24 horas.\r\n"+link+
            "\r\nConfira a empresa antes de prosseguir. Se não solicitou o acesso, ignore esta mensagem."),now.AddDays(1),now);
        db.IdentityAudits.Add(new IdentityAudit { Action="avaliacao.solicitar", Result="enfileirada", Created=now });
        await db.SaveChangesAsync(ct);
    }

    public TrialInvitation Review(string? value)
    {
        if (!Supports(db.ProductSlug)) throw new MissingRecord();
        if (value is { Length: > 0 and <= 5500 })
        {
            try
            {
                var invitation=JsonSerializer.Deserialize<TrialInvitation>(Seal.Unprotect(value));
                var now=clock.GetUtcNow();
                if (invitation is not null && invitation.Id!=Guid.Empty && invitation.Sent<=now && invitation.Sent.AddDays(1)>now)
                    return invitation;
            }
            catch (CryptographicException) { }
            catch (JsonException) { }
        }
        throw new InvalidData("O link de ativação é inválido ou venceu. Solicite outro.");
    }

    public async Task<TrialWorkspace> ActivateAsync(string? ticket,string? password,string? confirmation,bool accepted,CancellationToken ct)
    {
        var invitation=Review(ticket);
        var data=Validate(db.ProductSlug,invitation.Details);
        if (!accepted) throw new InvalidData("Confirme os dados e as condições da avaliação.");
        if (IdentitySecurity.ValidatePassword(password,confirmation) is { } problem) throw new InvalidData(problem);
        var hash=IdentitySecurity.HashPassword(password!);
        var now=clock.GetUtcNow();
        var end=now.AddDays(Days);
        await using var transaction=await db.Database.BeginTransactionAsync(ct);
        if (await Exists(data.Email,ct) || await db.Credentials.AnyAsync(c=>c.Email==data.Email || c.Login==data.Email,ct))
            throw Used();
        // O documento foi declarado pelo interessado. A ativação não reivindica um CNPJ nem vincula uma empresa já existente.
        var company=new Company { Name=data.Business };
        var branch=new Branch { CompanyId=company.Id,Name="Matriz",Headquarters=true };
        var account=new Account { Id=invitation.Id,Issuer=Issuer,Subject=Subject(data.Email),Name=data.Name,Email=data.Email };
        var credential=new Credential { AccountId=account.Id,Login="teste-"+account.Id.ToString("N"),Email=data.Email,
            EmailVerified=true,PasswordHash=hash };
        db.AddRange(company,branch,account,credential,
            new Membership { AccountId=account.Id,CompanyId=company.Id,BranchId=branch.Id,Role=Roles.Administrator,Permissions=Permission.Standard },
            new AccountPreference { AccountId=account.Id,Phone=data.Phone=="" ? null : data.Phone,PreferredBranchId=branch.Id },
            new IdentityAudit { AccountId=account.Id,Action="avaliacao.confirmar",Result="ativada",Created=now });
        try
        {
            await db.SaveChangesAsync(ct);
            ExpansionSubscriptions.BeginTrial(db,company.Id,branch.Id,account.Id,data,now,end);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is MySqlException { Number: 1062 })
        {
            db.ChangeTracker.Clear();
            throw Used();
        }
        return new(account.Id,company.Id,branch.Id,end);
        static InvalidData Used()=>new("Esta ativação não está mais disponível. Entre com seu e-mail ou recupere sua senha.");
    }
}
