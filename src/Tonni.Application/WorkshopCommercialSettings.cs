using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopCommercialContacts(string? BankDeposit = null, string? NoticeWhatsApp = null, string? QuoteEmail = null);

public sealed record WorkshopCommercialDefaults(int ValidityDays = WorkshopCommercialSettings.StandardValidityDays,
    string? ReceiptFooter = null, int Version = 0, WorkshopCommercialContacts? Contacts = null);

public sealed class WorkshopCommercialSettings(TonniDb db, Access access, AccessService audit, Product product)
{
    public const string Path = "/configuracao/comercial";
    public const string Title = "Configurações comerciais";
    public const int StandardValidityDays = 15;
    public const int MaximumValidityDays = 365;
    public const int MaximumReceiptLength = 180;
    public const int MaximumBankDepositLength = 180;

    public static bool Supports(string? product) => product is "extintores" or "agua-e-gas";
    public static bool CanManage(AllowedUnit unit, string product) => unit.Administrator && (product switch
    {
        "extintores" => WorkshopQuotes.CanRead(unit),
        "agua-e-gas" => unit.Can(Permission.Finance),
        _ => false
    });

    private string AuditPrefix => product.Slug == "agua-e-gas" ? "agua" : "oficina";

    public async Task<WorkshopCommercialDefaults> GetAsync(CancellationToken ct)
    {
        Require();
        var settings = await ReadAsync(db, access, ct);
        audit.Log(access.BranchId, AuditPrefix + ".configuracao_comercial_consultar");
        await db.SaveChangesAsync(ct);
        return settings;
    }

    public async Task SaveAsync(WorkshopCommercialDefaults input, CancellationToken ct)
    {
        Require();
        if (input.ValidityDays is < 1 or > MaximumValidityDays)
            throw new InvalidData("Informe uma validade padrão de 1 a 365 dias.");
        var footer = CompanyService.Text(input.ReceiptFooter, "Mensagem no rodapé do recibo", MaximumReceiptLength, false);
        if (footer.Any(char.IsControl)) throw new InvalidData("Informe a mensagem do recibo em uma única linha.");
        var contacts = input.Contacts is { } submitted ? NormalizeContacts(submitted) : null;

        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var branch = await CurrentBranch(db, access.CompanyId, access.BranchId).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        if (branch.Version != input.Version) throw new ConcurrentEdit();
        branch.WorkshopQuoteValidityDays = input.ValidityDays;
        branch.WorkshopReceiptFooter = footer.Length == 0 ? null : footer;
        if (contacts is not null)
        {
            branch.WorkshopBankDeposit = contacts.BankDeposit;
            branch.WorkshopQuoteEmail = contacts.QuoteEmail;
            branch.WorkshopNoticeWhatsApp = contacts.NoticeWhatsApp;
        }
        branch.Version++;
        audit.Log(branch.Id, AuditPrefix + ".configuracao_comercial_salvar");
        await db.SaveChangesAsync(ct);
    }

    internal static Task<WorkshopCommercialDefaults> ReadAsync(TonniDb db, Access access, CancellationToken ct) =>
        ReadAsync(db, access.CompanyId, access.BranchId, ct);

    internal static async Task<WorkshopCommercialDefaults> ReadAsync(TonniDb db, Guid company, Guid branchId, CancellationToken ct) =>
        await CurrentBranch(db, company, branchId).AsNoTracking().Select(branch => new WorkshopCommercialDefaults(
            branch.WorkshopQuoteValidityDays ?? StandardValidityDays, branch.WorkshopReceiptFooter, branch.Version,
            new WorkshopCommercialContacts(branch.WorkshopBankDeposit, branch.WorkshopNoticeWhatsApp, branch.WorkshopQuoteEmail)))
            .SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private static IQueryable<Branch> CurrentBranch(TonniDb db, Guid company, Guid branch) =>
        db.Branches.Where(row => row.CompanyId == company && row.Id == branch && row.Active);

    private static WorkshopCommercialContacts NormalizeContacts(WorkshopCommercialContacts input)
    {
        var deposit = CompanyService.Text(input.BankDeposit, "Dados bancários para depósito", MaximumBankDepositLength, false);
        if (deposit.Any(char.IsControl)) throw new InvalidData("Informe os dados bancários em uma única linha.");
        var email = CompanyService.Email(input.QuoteEmail, required: false);
        return new(deposit.Length == 0 ? null : deposit, NormalizeWhatsApp(input.NoticeWhatsApp), email.Length == 0 ? null : email);
    }

    private static string? NormalizeWhatsApp(string? input)
    {
        var value = CompanyService.Text(input, "WhatsApp de avisos", 30, false);
        if (value.Length == 0) return null;
        if (value.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or '(' or ')' or '-' or ' ')))
            throw new InvalidData("Informe um número de WhatsApp válido com DDD.");
        return ClientDirectory.WhatsAppPhone(value) ?? throw new InvalidData("Informe um número de WhatsApp válido com DDD.");
    }

    private void Require()
    {
        if (!Supports(product.Slug)) throw new MissingRecord();
        if (!CanManage(access.Unit, product.Slug)) throw new AccessDenied();
    }
}
