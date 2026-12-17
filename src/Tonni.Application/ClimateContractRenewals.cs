using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateRenewalInput(Guid Operation, int Version, DateOnly EndsOn, decimal? MonthlyValue, string? Reason,
    string? Confirmation = null);
public sealed record ClimateRenewalPreview(DateOnly PreviousEnd, DateOnly StartsOn, DateOnly EndsOn, decimal? PreviousAmount,
    decimal? MonthlyValue, int AffectedRoutines, string Confirmation);
public sealed record ClimateRenewalRow(Guid Id, int Revision, DateOnly StartsOn, DateOnly EndsOn, decimal? MonthlyValue,
    string Reason, DateTimeOffset Confirmed, string Author)
{
    internal const string Prefix = "RV";
    public string Code => RecordCode.Format(Revision, Prefix);
}

public sealed partial class ClimatePlans
{
    private sealed record RenewalTerms(string Reason, string Confirmation, decimal? RequestedAmount);

    public async Task<IReadOnlyList<ClimateRenewalRow>> RenewalsAsync(Guid contract, CancellationToken ct)
    {
        Require(true);
        if (!await Local(db.ClimateContracts).AnyAsync(row => row.Id == contract, ct)) throw new MissingRecord();
        var finance = Finance;
        return await Local(db.ClimateContractRenewals).AsNoTracking().Where(row => row.ContractId == contract)
            .OrderByDescending(row => row.Revision).Select(row => new ClimateRenewalRow(row.Id, row.Revision, row.StartsOn, row.EndsOn,
                finance ? row.MonthlyValue : null, row.Reason, row.Confirmed, row.Author)).ToArrayAsync(ct);
    }

    public async Task<ClimateRenewalPreview> PreviewRenewalAsync(Guid id, ClimateRenewalInput input, CancellationToken ct)
    {
        Require(true);
        var terms = ValidateRenewalInput(id, input);
        var contract = await Local(db.ClimateContracts).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        await ValidateRenewableAsync(contract, input, ct);
        var current = await LatestRenewalAsync(id, ct);
        var oldAmount = current is null ? contract.MonthlyValue : current.Value.MonthlyValue;
        var affected = await NewlyCoveredRoutines(contract, input.EndsOn).CountAsync(ct);
        return new(contract.EndsOn, contract.EndsOn.AddDays(1), input.EndsOn, Finance ? oldAmount : null,
            Finance ? terms.RequestedAmount ?? oldAmount : null, affected, terms.Confirmation);
    }

    public async Task<Guid> RenewContractAsync(Guid id, ClimateRenewalInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var terms = ValidateRenewalInput(id, input);
        if (terms.Confirmation != input.Confirmation) throw new ConcurrentEdit("Confira uma prévia dos dados atuais antes de confirmar.");
        var contract = await Local(db.ClimateContracts).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var existing = await Local(db.ClimateContractRenewals).AsNoTracking().Where(row => row.Id == input.Operation)
            .Select(row => new { row.Id, row.ContractId, row.Confirmation }).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (existing.ContractId == id && existing.Confirmation == terms.Confirmation) return existing.Id;
            throw new ConcurrentEdit("Este identificador de renovação já foi usado.");
        }
        await ValidateRenewableAsync(contract, input, ct);
        var current = await LatestRenewalAsync(id, ct);
        var previousRevision = current?.Revision ?? 0;
        if (previousRevision >= RecordCode.Capacity) throw new InvalidData("A sequência de renovações deste contrato foi esgotada.");
        var person = access.User.Name;
        var renewal = new ClimateContractRenewal
        {
            Id = input.Operation, CompanyId = Company, BranchId = Branch, ContractId = id, AuthorId = access.User.Id,
            StartsOn = contract.EndsOn.AddDays(1), EndsOn = input.EndsOn, Reason = terms.Reason,
            MonthlyValue = terms.RequestedAmount ?? (current is null ? contract.MonthlyValue : current.Value.MonthlyValue),
            Author = person[..Math.Min(150, person.Length)], Revision = previousRevision + 1,
            Confirmed = DateTimeOffset.UtcNow, Confirmation = terms.Confirmation
        };
        renewal.Pdf = await RenewalPdfContentsAsync(contract, renewal, ct);
        var affected = await NewlyCoveredRoutines(contract, input.EndsOn).Where(row => row.AutomationOwnerId != null).ToArrayAsync(ct);
        foreach (var routine in affected)
        {
            ClimateAutomation.Schedule(db, routine, renewal.EndsOn);
            routine.Version++;
        }
        db.ClimateContractRenewals.Add(renewal);
        contract.EndsOn = renewal.EndsOn;
        contract.Version++;
        audit.Log(renewal.Id, "clima.contrato_renovar");
        await db.SaveChangesAsync(ct);
        await ClimateMonthlyBills.ScheduleAsync(db, contract, ct);
        await db.SaveChangesAsync(ct);
        return renewal.Id;
    }

    public async Task<(byte[] Content, string FileName)> RenewalPdfAsync(Guid contract, Guid id, CancellationToken ct)
    {
        Require(true);
        access.Require(Permission.Finance);
        var row = await Local(db.ClimateContractRenewals).AsNoTracking().Where(row => row.ContractId == contract && row.Id == id)
            .Select(row => new { row.Pdf, row.Revision }).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, "clima.contrato_renovacao_pdf");
        await db.SaveChangesAsync(ct);
        return (row.Pdf, $"renovacao-{RecordCode.Format(row.Revision, ClimateRenewalRow.Prefix)}.pdf");
    }

    private RenewalTerms ValidateRenewalInput(Guid contract, ClimateRenewalInput input)
    {
        if (input.Operation == Guid.Empty) throw new InvalidData("Reabra o formulário para identificar a renovação.");
        var reason = CompanyService.Text(input.Reason, "Motivo da renovação", 1200);
        if (input.MonthlyValue is decimal amount)
        {
            if (!MayManageFinance) throw new AccessDenied();
            if (amount is < 0 or > 999999999999.99m || amount != decimal.Round(amount, 2))
                throw new InvalidData("Informe um valor mensal igual ou superior a zero com até duas casas decimais.");
        }
        var confirmation = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            contract, input.Operation, input.Version, input.EndsOn, amount = input.MonthlyValue?.ToString("0.00", CultureInfo.InvariantCulture), reason
        })));
        return new(reason, confirmation, input.MonthlyValue);
    }

    private async Task ValidateRenewableAsync(ClimateContract contract, ClimateRenewalInput input, CancellationToken ct)
    {
        await RequireTermChangeAsync(contract.Id, ct);
        CheckVersion(contract.Active, contract.Version, input.Version);
        if (input.EndsOn <= contract.EndsOn || input.EndsOn.Year > 2100)
            throw new InvalidData("Informe uma data posterior ao término atual, até o ano de 2100.");
        if (!await Local(db.ClientUnits).AnyAsync(row => row.Id == contract.ClientUnitId && row.Active, ct))
            throw new InvalidData("Restaure o cliente antes de renovar o contrato.");
        if (await Local(db.ClimateBills).AnyAsync(row => row.ContractId == contract.Id && row.Competence != null && row.DueOn > contract.EndsOn, ct))
            throw new InvalidData("Confira as mensalidades já emitidas após o fim atual antes de renovar o contrato.");
        var equipment = await Local(db.ClimateContractAssets).Where(row => row.ContractId == contract.Id).Select(row => row.EquipmentId).ToArrayAsync(ct);
        if (equipment.Length == 0) throw new InvalidData("Vincule um equipamento ativo antes de renovar o contrato.");
        await CheckAssetsAsync(contract.ClientUnitId, equipment, ct);
    }

    private IQueryable<ClimateRoutine> NewlyCoveredRoutines(ClimateContract contract, DateOnly end) =>
        Local(db.ClimateRoutines).Where(row => row.ContractId == contract.Id && row.Active && row.NextDay > contract.EndsOn && row.NextDay <= end);

    private async Task<(decimal? MonthlyValue, int Revision)?> LatestRenewalAsync(Guid contract, CancellationToken ct)
    {
        var last = await Local(db.ClimateContractRenewals).AsNoTracking().Where(row => row.ContractId == contract)
            .OrderByDescending(row => row.StartsOn).Select(row => new { row.MonthlyValue, row.Revision }).FirstOrDefaultAsync(ct);
        return last is null ? null : (last.MonthlyValue, last.Revision);
    }

    private async Task<byte[]> RenewalPdfContentsAsync(ClimateContract contract, ClimateContractRenewal renewal, CancellationToken ct)
    {
        var client = await (from unit in Local(db.ClientUnits).AsNoTracking()
                            join person in db.Clients.AsNoTracking() on unit.ClientId equals person.Id
                            where unit.Id == contract.ClientUnitId
                            select person.Name).SingleAsync(ct);
        var value = renewal.MonthlyValue?.ToString("C", CultureInfo.GetCultureInfo("pt-BR")) ?? "Sem valor mensal";
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, contract.CompanyId, ct);
        return PdfReport.Create($"Termo de renovação {RecordCode.Format(renewal.Revision, ClimateRenewalRow.Prefix)}",
        [
            $"{access.Unit.Company} · {access.Unit.Branch}", $"Contrato: {contract.Name}", $"Cliente: {client}",
            $"Término anterior: {contract.EndsOn:dd/MM/yyyy}", $"Nova vigência: {renewal.StartsOn:dd/MM/yyyy} a {renewal.EndsOn:dd/MM/yyyy}",
            $"Valor mensal do período: {value}", $"Dia de vencimento: {contract.BillingDay ?? contract.StartsOn.Day}",
            $"Registrado por {renewal.Author} em {ClimateAgenda.LocalDay(renewal.Confirmed):dd/MM/yyyy}.", "", "Motivo", renewal.Reason
        ], brand: identity.Brand);
    }
}
