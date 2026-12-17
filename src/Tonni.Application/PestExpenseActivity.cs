using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class PestExpenses
{
    public async Task<Guid> PayAsync(Guid id, PayablePaymentInput input, CancellationToken ct, int? partNumber = null)
    {
        Require(true);
        ValidateOperation(input.Operation);
        ValidateMoney(input.Amount);
        if (input.Method is null || !WorkshopPayables.Methods.Contains(input.Method))
            throw new InvalidData("Informe uma forma de pagamento válida.");
        var reference = CompanyService.Text(input.Reference, "Referência do pagamento", 150, false);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await FindOperationAsync(input.Operation, ct) is { } replay)
        {
            if (replay.ExpenseId != id || replay.ReversesId.HasValue || replay.Amount != input.Amount ||
                replay.PaidOn != input.PaidOn || replay.Method != input.Method || replay.Reference != reference ||
                replay.PartNumber != (partNumber ?? 1))
                throw new ConcurrentEdit("Este envio já foi usado em outro lançamento.");
            return replay.Id;
        }
        CheckVersion(row, input.Version);
        if (row.Cancelled) throw new InvalidData("Restaure a despesa antes de registrar um pagamento.");
        if (input.PaidOn < row.IssuedOn || input.PaidOn > WorkshopPayables.Today)
            throw new InvalidData("A data do pagamento deve estar entre a emissão e hoje.");
        if (!partNumber.HasValue && await Parts.AnyAsync(part => part.ExpenseId == id && part.Number > 1, ct))
            throw new InvalidData("Selecione a parcela a pagar.");
        var part = await FindPartAsync(id, partNumber ?? 1, ct);
        if (input.Amount > part.Amount - part.Paid) throw new InvalidData("O pagamento excede o saldo da parcela.");
        var source = await SourceAsync(row.OrderId, row.ReceivableId, false, ct);
        if (source.Waiting) throw new InvalidData("Quite a conta a receber vinculada antes de baixar esta comissão.");
        return await RecordPaymentAsync(row, part, input.Operation, input.PaidOn, input.Amount, input.Method, reference, null, ct);
    }

    public async Task<Guid> ReverseAsync(Guid id, Guid payment, PayableReversalInput input, CancellationToken ct)
    {
        Require(true);
        ValidateOperation(input.Operation);
        var note = CompanyService.Text(input.Reason, "Motivo do estorno", 350);
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (await FindOperationAsync(input.Operation, ct) is { } replay)
        {
            if (replay.ExpenseId != id || replay.ReversesId != payment || replay.Reference != note)
                throw new ConcurrentEdit("Este envio já foi usado em outro lançamento.");
            return replay.Id;
        }
        CheckVersion(row, input.Version);
        if (row.Cancelled) throw new InvalidData("A despesa está cancelada.");
        var original = await Payments.SingleOrDefaultAsync(item => item.Id == payment && item.ExpenseId == id && item.ReversesId == null, ct)
            ?? throw new MissingRecord();
        if (await Payments.AnyAsync(item => item.ExpenseId == id && item.ReversesId == payment, ct))
            throw new InvalidData("Este pagamento já foi estornado.");
        var part = await FindPartAsync(id, original.PartNumber, ct);
        return await RecordPaymentAsync(row, part, input.Operation, WorkshopPayables.Today, -original.Amount, original.Method, note, original.Id, ct);
    }

    private Task<PestExpensePayment?> FindOperationAsync(Guid operation, CancellationToken ct) =>
        Payments.SingleOrDefaultAsync(item => item.OperationId == operation, ct);

    private async Task<PestExpensePart> FindPartAsync(Guid expense, int number, CancellationToken ct) =>
        await Parts.SingleOrDefaultAsync(row => row.ExpenseId == expense && row.Number == number, ct) ?? throw new MissingRecord();

    private async Task<Guid> RecordPaymentAsync(PestExpense row, PestExpensePart part, Guid operation, DateOnly day, decimal amount,
        string method, string reference, Guid? reverses, CancellationToken ct)
    {
        var id = AddPayment(row, part, operation, day, amount, method, reference, reverses);
        await db.SaveChangesAsync(ct);
        return id;
    }

    internal Guid AddPayment(PestExpense row, PestExpensePart part, Guid operation, DateOnly day, decimal amount,
        string method, string reference, Guid? reverses = null, Guid? commissionPayout = null)
    {
        var entry = new PestExpensePayment
        {
            CompanyId = row.CompanyId, BranchId = row.BranchId, ExpenseId = row.Id, OperationId = operation, ActorId = access.User.Id,
            Actor = access.User.Name, Method = method, Reference = reference, PaidOn = day, Created = DateTimeOffset.UtcNow, Amount = amount,
            ReversesId = reverses, PartNumber = part.Number, CommissionPayoutId = commissionPayout
        };
        db.PestExpensePayments.Add(entry);
        part.Paid += amount;
        row.Paid += amount;
        row.HasPayments = true;
        row.Version++;
        audit.Log(row.Id, reverses.HasValue ? "dedet.despesa_estornar" : "dedet.despesa_pagar");
        return entry.Id;
    }

    public async Task<(string Name, string Media, byte[] Bytes)> DownloadAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        var record = await Files.SingleOrDefaultAsync(item => item.Id == file && item.ExpenseId == id, ct) ?? throw new MissingRecord();
        var content = await storage.GetAsync(record.ObjectKey, ct) ?? throw new MissingRecord();
        audit.Log(file, "dedet.despesa_baixar");
        await db.SaveChangesAsync(ct);
        return (record.Name, record.Media, content);
    }

    private async Task<(string Name, string Media, byte[] Bytes)> VerifyFileAsync(Upload upload, CancellationToken ct)
    {
        if (upload.Length is < 1 or > WorkService.StageUploadLimit) throw new InvalidData("Anexe um PDF ou uma imagem de até 3 MB.");
        var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
        var data = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(data, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O comprovante está incompleto."); }
        var media = Tonni.Infrastructure.FileVerification.MediaType(name, data);
        if (media is null || media != "application/pdf" && !media.StartsWith("image/", StringComparison.Ordinal)
            || !await verifier.CleanAsync(data, ct)) throw new InvalidData("Anexe um PDF ou uma imagem válida em PNG, JPEG ou WebP.");
        return (name, media, data);
    }

    private async Task PersistAsync(PestExpense expense, (string Name, string Media, byte[] Bytes)? file, CancellationToken ct)
    {
        if (file is null)
        {
            await db.SaveChangesAsync(ct);
            return;
        }
        var item = new PestExpenseFile
        {
            CompanyId = expense.CompanyId, BranchId = expense.BranchId, ExpenseId = expense.Id, ActorId = access.User.Id,
            Actor = access.User.Name, Name = file.Value.Name, Media = file.Value.Media, Created = DateTimeOffset.UtcNow
        };
        item.ObjectKey = $"{item.CompanyId:N}/{item.BranchId:N}/despesas/{item.Id:N}";
        await storage.PutAsync(item.ObjectKey, file.Value.Bytes, item.Media, ct);
        try
        {
            db.PestExpenseFiles.Add(item);
            audit.Log(item.Id, "dedet.despesa_anexar");
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            try { await storage.DeleteAsync(item.ObjectKey, CancellationToken.None); }
            catch (Amazon.Runtime.AmazonServiceException) { /* O objeto permanece privado. */ }
            throw;
        }
    }
}
