using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WaterLoanInput(Guid Operation, Guid Client, Guid Type, int Quantity, DateOnly DeliveryDay, DateOnly Due,
    string? Responsible, string? ReplacementValue, string? Terms, int Version = 0);
public sealed record WaterLoanIssue(Guid Operation, int Version, string? Confirmation = null);
public sealed record WaterLoanReturn(Guid Operation, int Version, int Quantity, string? Condition, string? Confirmation = null);
public sealed record WaterLoanDraft(string ClientName, string TypeName, int Quantity, DateOnly DeliveryDay, DateOnly Due,
    string Responsible, decimal? ReplacementValue, string Terms);
public sealed record WaterLoanView(WaterVesselLoan Item, string Status)
{
    public string Code => RecordCode.Format(Item.SequenceNumber, WaterLoans.Prefix);
    public int Remaining => Item.Issued.HasValue ? Item.Quantity - Item.Returned : 0;
}
public sealed record WaterLoanPage(IReadOnlyList<WaterLoanView> Items, bool More);

public sealed class WaterLoans(TonniDb db, Access access, AccessService audit, WaterInventory inventory, WaterVessels vessels)
{
    public const string Prefix = "CM";
    public const string Draft = "Rascunho";
    public const string Open = "Em aberto";
    public const string Late = "Vencido";
    public const string Closed = "Devolvido";
    public const string Cancelled = "Cancelado";
    public static IReadOnlyList<string> Statuses { get; } = [Draft, Open, Late, Closed, Cancelled];
    private IQueryable<WaterVesselLoan> Loans => inventory.Local(db.WaterVesselLoans);

    public void Require()
    {
        inventory.Require(manage: true);
        access.Require(Permission.Finance);
    }

    public async Task<WaterLoanPage> ListAsync(Guid? client, Guid? type, string? status, string? search, int page, CancellationToken ct)
    {
        Require();
        var rows = Loans.AsNoTracking();
        var today = WaterPricing.Today;
        if (client.HasValue) rows = rows.Where(item => item.ClientUnitId == client);
        if (type.HasValue) rows = rows.Where(item => item.TypeId == type);
        rows = status switch
        {
            Draft => rows.Where(row => row.Issued == null && row.Cancelled == null),
            Cancelled => rows.Where(row => row.Cancelled != null),
            Closed => rows.Where(row => row.Issued != null && row.Returned == row.Quantity),
            Open => rows.Where(row => row.Issued != null && row.Returned < row.Quantity && row.Due >= today),
            Late => rows.Where(row => row.Issued != null && row.Returned < row.Quantity && row.Due < today),
            null or "" => rows,
            _ => throw new InvalidData("Selecione uma situação de comodato válida.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix).GetValueOrDefault();
            rows = rows.Where(row => row.SequenceNumber == code || row.ClientName.Contains(term) || row.TypeName.Contains(term));
        }
        var list = await rows.OrderByDescending(row => row.SequenceNumber).Skip(WaterVessels.Offset(page))
            .Take(WaterInventory.PageSize + 1).ToListAsync(ct);
        return new(list.Take(WaterInventory.PageSize).Select(View).ToArray(), list.Count > WaterInventory.PageSize);
    }

    public async Task<WaterLoanView> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return View(await Loans.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord());
    }

    public Task<WaterLoanDraft> PreviewAsync(WaterLoanInput input, CancellationToken ct)
    {
        Require();
        return PrepareAsync(input, ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, WaterLoanInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Operation == Guid.Empty) throw new InvalidData("Identifique o cadastro do comodato.");
        var stamp = WaterVessels.Hash(input with { Version = 0 });
        if (!id.HasValue)
        {
            var replay = await Loans.AsNoTracking().SingleOrDefaultAsync(row => row.CreatedBy == access.User.Id && row.CreateOperation == input.Operation, ct);
            if (replay is not null)
            {
                if (replay.CreateStamp != stamp) throw new ConcurrentEdit("Identificador já usado em outro comodato.");
                return replay.Id;
            }
        }
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new WaterVesselLoan { CompanyId = access.CompanyId,
            BranchId = access.BranchId, CreatedBy = access.User.Id, CreateOperation = input.Operation, CreateStamp = stamp };
        if (id.HasValue) CheckDraft(row, input.Version);
        var draft = await PrepareAsync(input, ct);
        row.ClientUnitId = input.Client;
        row.TypeId = input.Type;
        row.ClientName = draft.ClientName;
        row.TypeName = draft.TypeName;
        row.Quantity = draft.Quantity;
        row.DeliveryDay = draft.DeliveryDay;
        row.Due = draft.Due;
        row.Responsible = draft.Responsible;
        row.ReplacementValue = draft.ReplacementValue;
        row.Terms = draft.Terms;
        if (id.HasValue) row.Version++;
        else db.WaterVesselLoans.Add(row);
        audit.Log(row.Id, id.HasValue ? "agua.comodato_editar" : "agua.comodato_criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<VesselPreview> PreviewIssueAsync(Guid id, WaterLoanIssue input, CancellationToken ct)
    {
        Require();
        return await PrepareIssueAsync(await FindAsync(id, ct), input, ct);
    }

    public async Task<Guid> IssueAsync(Guid id, WaterLoanIssue input, CancellationToken ct)
    {
        await LockAsync(ct);
        var stamp = WaterVessels.Hash(new { id, Action = WaterVessels.Loan });
        if (await vessels.ReplayAsync(input.Operation, stamp, ct) is { } replay) return replay.Id;
        var row = await FindAsync(id, ct);
        var preview = await PrepareIssueAsync(row, input, ct);
        WaterVessels.Confirm(input.Confirmation, preview.Signature);
        row.Issued = DateTimeOffset.UtcNow;
        row.WaterBrandVersion = await WaterDocumentBrand.CurrentVersionAsync(db, row.CompanyId, ct);
        row.Version++;
        var move = WaterVessels.Record(db, row.CompanyId, row.BranchId, row.ClientUnitId, row.TypeId, WaterVessels.Loan, row.Quantity, 0,
            row.Quantity, "", access.User.Id, loan: row.Id, operation: input.Operation, stamp: stamp);
        audit.Log(id, "agua.comodato_entregar");
        await db.SaveChangesAsync(ct);
        return move.Id;
    }

    public async Task<VesselPreview> PreviewReturnAsync(Guid id, WaterLoanReturn input, CancellationToken ct)
    {
        Require();
        return PrepareReturn(await FindAsync(id, ct), input);
    }

    public async Task<Guid> ReturnAsync(Guid id, WaterLoanReturn input, CancellationToken ct)
    {
        await LockAsync(ct);
        var condition = CompanyService.Text(input.Condition, "Condição", 300, false);
        var stamp = WaterVessels.Hash(new { id, Action = WaterVessels.Return, input.Quantity, Condition = condition });
        if (await vessels.ReplayAsync(input.Operation, stamp, ct) is { } replay) return replay.Id;
        var row = await FindAsync(id, ct);
        var preview = PrepareReturn(row, input);
        WaterVessels.Confirm(input.Confirmation, preview.Signature);
        row.Returned += input.Quantity;
        row.Version++;
        var move = WaterVessels.Record(db, row.CompanyId, row.BranchId, row.ClientUnitId, row.TypeId, WaterVessels.Return, input.Quantity, 0,
            -input.Quantity, condition, access.User.Id, loan: row.Id, operation: input.Operation, stamp: stamp);
        audit.Log(id, "agua.comodato_devolver");
        await db.SaveChangesAsync(ct);
        return move.Id;
    }

    public async Task CancelAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        CheckDraft(row, version);
        row.Cancelled = DateTimeOffset.UtcNow;
        row.CancelReason = CompanyService.Text(reason, "Motivo do cancelamento", 300);
        row.Version++;
        audit.Log(id, "agua.comodato_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> DocumentAsync(Guid id, CancellationToken ct)
    {
        var loan = (await GetAsync(id, ct)).Item;
        if (!loan.Issued.HasValue) throw new InvalidData("Confirme a entrega para emitir o termo.");
        var brand = await WaterDocumentBrand.ForVersionAsync(db, loan.CompanyId, loan.WaterBrandVersion, access.Unit.Company, ct);
        var document = RenderDocument(loan, brand);
        audit.Log(id, "agua.comodato_termo");
        await db.SaveChangesAsync(ct);
        return document;
    }

    internal static (byte[] Content, string Name) RenderDocument(WaterVesselLoan loan, ReportBrand? brand)
    {
        var code = RecordCode.Format(loan.SequenceNumber, Prefix);
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var content = PdfReport.Create("Termo de comodato de vasilhames",
        [
            $"Comodato {code}", $"Cliente: {loan.ClientName}", $"Vasilhame: {loan.TypeName}",
            $"Quantidade emprestada: {loan.Quantity}", $"Entrega: {loan.DeliveryDay:dd/MM/yyyy}",
            $"Previsão de retorno: {loan.Due:dd/MM/yyyy}", $"Responsável: {loan.Responsible}",
            $"Valor de reposição: {loan.ReplacementValue?.ToString("C", pt) ?? "Não informado"}",
            "", loan.Terms, "", "Assinatura da distribuidora: ____________________",
            "Assinatura do cliente: ____________________"
        ], brand: brand);
        return (content, code + ".pdf");
    }

    private async Task<WaterLoanDraft> PrepareAsync(WaterLoanInput input, CancellationToken ct)
    {
        if (input.Quantity <= 0) throw new InvalidData("Informe uma quantidade positiva.");
        if (input.DeliveryDay.Year < 1000 || input.Due < input.DeliveryDay)
            throw new InvalidData("Informe uma previsão de retorno na data da entrega ou depois dela.");
        var client = await vessels.ClientAsync(input.Client, true, ct);
        var type = await vessels.FindTypeAsync(input.Type, ct);
        var person = CompanyService.Text(input.Responsible, "Responsável", 150);
        var terms = CompanyService.Text(input.Terms, "Condições do comodato", 1500, false);
        return new(client, type.Name, input.Quantity, input.DeliveryDay, input.Due, person, Money(input.ReplacementValue), terms);
    }

    private async Task<VesselPreview> PrepareIssueAsync(WaterVesselLoan row, WaterLoanIssue input, CancellationToken ct)
    {
        CheckDraft(row, input.Version);
        if (input.Operation == Guid.Empty || row.DeliveryDay > WaterPricing.Today)
            throw new InvalidData("A entrega pode ser confirmada a partir da data informada.");
        _ = await vessels.ClientAsync(row.ClientUnitId, true, ct);
        var token = WaterVessels.Hash(new { row.Id, row.Version, input.Operation, Action = WaterVessels.Loan });
        return new(row.ClientName, row.TypeName, WaterVessels.Loan, row.Quantity, 0, row.Quantity, token);
    }

    private static VesselPreview PrepareReturn(WaterVesselLoan row, WaterLoanReturn input)
    {
        if (row.Version != input.Version) throw new ConcurrentEdit();
        var remaining = row.Quantity - row.Returned;
        if (!row.Issued.HasValue || input.Quantity <= 0 || input.Quantity > remaining || input.Operation == Guid.Empty)
            throw new InvalidData("Informe uma devolução que caiba na quantidade em comodato.");
        var condition = CompanyService.Text(input.Condition, "Condição", 300, false);
        var token = WaterVessels.Hash(new { row.Id, row.Version, input.Operation, input.Quantity, Condition = condition });
        return new(row.ClientName, row.TypeName, WaterVessels.Return, input.Quantity, remaining, remaining - input.Quantity, token);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        await inventory.LockAsync(ct);
    }

    private async Task<WaterVesselLoan> FindAsync(Guid id, CancellationToken ct) =>
        await Loans.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void CheckDraft(WaterVesselLoan loan, int version)
    {
        if (loan.Version != version) throw new ConcurrentEdit();
        if (loan.Issued.HasValue || loan.Cancelled.HasValue) throw new InvalidData("Esta ação está disponível enquanto o comodato for um rascunho.");
    }

    private static WaterLoanView View(WaterVesselLoan row) => new(row, row.Cancelled.HasValue ? Cancelled : !row.Issued.HasValue ? Draft
        : row.Returned == row.Quantity ? Closed : row.Due < WaterPricing.Today ? Late : Open);

    private static decimal? Money(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var result)
            || result < 0 || result > 999999999999m || result != decimal.Round(result, 2))
            throw new InvalidData("Informe um valor de reposição não negativo com até duas casas decimais.");
        return result;
    }
}
