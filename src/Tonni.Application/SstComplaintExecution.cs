using System.Data;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstComplaintPublicChannel(string Name, bool Open);
public sealed record SstComplaintReceipt(string Code, string Key, DateTimeOffset Received);
public sealed record SstComplaintPublicMessage(string Author, string Text, DateTimeOffset At);
public sealed record SstComplaintPublicStatus(string Code, string Status, DateTimeOffset Received, int Version, SstComplaintPublicMessage[] Messages);

public sealed partial class SstComplaints
{
    public async Task ActAsync(Guid id, string action, SstComplaintAction input, Upload? upload, CancellationToken ct)
    {
        RequireProduct();
        await LockAsync(Company, Branch, ct);
        await RequireReviewAsync(ct);
        RequireOperation(input.Operation);
        var row = await FindAsync(id, ct);
        if (await DuplicateAsync(row, input.Operation, action, access.User.Id, ct)) return;
        CheckVersion(row, input.Version);
        if (!input.Confirmed) throw new InvalidData("Confirme a ação antes de continuar.");
        if (upload is not null && action != AddEvidence) throw new InvalidData("Anexe a evidência pela ação correspondente.");
        var note = CompanyService.Text(input.Note, "Registro da apuração", 4000, action is Note or Reply or Close or Reopen);
        switch (action)
        {
            case Start:
                RequireStatus(row, Received);
                row.Status = Reviewing;
                break;
            case Note:
            case Reply:
                RequireStatus(row, Reviewing);
                if (action == Reply && row.TrackingHash is null) throw new InvalidData("Este registro interno não possui acompanhamento público.");
                break;
            case AddEvidence:
                if (row.Status == Closed) throw new InvalidData("Reabra a apuração para acrescentar evidências.");
                if (upload is null) throw new InvalidData("Selecione uma evidência.");
                db.SstComplaintEvidence.Add(await MakeEvidenceAsync(row, upload, ct));
                break;
            case Close:
                RequireStatus(row, Reviewing);
                row.Status = Closed;
                row.Closed = Now;
                break;
            case Reopen:
                RequireStatus(row, Closed);
                row.Status = Reviewing;
                row.Closed = null;
                break;
            default: throw new MissingRecord();
        }
        row.Version++;
        Record(row, input.Operation, action, note, action == Reply, access.User);
        await AuditAsync(id, "sst.denuncia_etapa", ct, ActionLabel(action));
    }

    public async Task<SstPreventionFile> EvidenceAsync(Guid id, Guid file, CancellationToken ct)
    {
        await RequireReviewAsync(ct);
        var row = await FindAsync(id, ct);
        var evidence = await Files(id).AsNoTracking().SingleOrDefaultAsync(item => item.Id == file, ct) ?? throw new MissingRecord();
        byte[] bytes;
        try { bytes = Protect(row, "arquivo/" + evidence.Id.ToString("N")).Unprotect(evidence.ProtectedContent); }
        catch (CryptographicException) { throw KeysUnavailable(); }
        await AuditAsync(file, "sst.denuncia_baixar", ct);
        return new(bytes, "evidencia-" + evidence.Id.ToString("N")[..8] + evidence.Extension, evidence.Media);
    }

    private async Task<SstComplaintEvidence> MakeEvidenceAsync(SstComplaint row, Upload upload, CancellationToken ct)
    {
        var data = await SstPrevention.ReadEvidenceAsync(upload, verification, false, ct);
        var extension = data.Media switch
        {
            "application/pdf" => ".pdf", "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp",
            _ => throw new InvalidData("Selecione uma imagem PNG, JPEG, WebP ou um PDF de até 3 MB.")
        };
        var evidence = new SstComplaintEvidence { CompanyId = row.CompanyId, BranchId = row.BranchId, ComplaintId = row.Id,
            Created = Now, Media = data.Media, Extension = extension };
        evidence.ProtectedContent = Protect(row, "arquivo/" + evidence.Id.ToString("N")).Protect(data.Bytes);
        return evidence;
    }

    public async Task<SstComplaintPublicChannel> PublicChannelAsync(Guid id, CancellationToken ct)
    {
        var channel = await FindPublicChannelAsync(id, ct);
        return new(channel.Name, channel.PublicIntake);
    }

    public string NewPublicTicket(Guid channel) => PublicTicket(channel).Protect(IdentitySecurity.Token(), TimeSpan.FromHours(2));

    public async Task<SstComplaintReceipt> ReceivePublicAsync(Guid id, string? ticket, string? label, string? text, bool confirmed, Upload? upload, CancellationToken ct)
    {
        RequireProduct();
        if (ticket is not { Length: >= 20 and <= 600 }) throw InvalidPublicTicket();
        string key;
        try { key = PublicTicket(id).Unprotect(ticket); }
        catch (CryptographicException) { throw InvalidPublicTicket(); }
        var hash = TrackingHash(key);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var scope = await FindPublicChannelAsync(id, ct);
        await LockAsync(scope.CompanyId, scope.BranchId, ct);
        var channel = await FindPublicChannelAsync(id, ct);
        var existing = await Scoped(db.SstComplaints, channel).AsNoTracking().SingleOrDefaultAsync(row => row.ChannelId == id && row.TrackingHash == hash, ct);
        if (existing is not null) return Receipt(existing, key);
        if (!channel.PublicIntake) throw new InvalidData("O canal está fechado para novos registros.");
        if (!confirmed) throw new InvalidData("Confira e confirme o envio reservado.");
        var statement = CompanyService.Text(text, "Relato reservado", 6000);
        var row = await InsertAsync(channel, Guid.NewGuid(), Category(label), statement, null, hash, upload, null, ct);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Receipt(row, key);
    }

    public async Task<SstComplaintPublicStatus> FollowPublicAsync(Guid id, string? key, CancellationToken ct)
    {
        var channel = await FindPublicChannelAsync(id, ct);
        var row = await FindTrackedAsync(channel, key, ct);
        var shared = await Scoped(db.SstComplaintEvents, channel).AsNoTracking()
            .Where(item => item.ComplaintId == row.Id && item.VisibleToReporter)
            .OrderBy(item => item.Version).ToArrayAsync(ct);
        return new(RecordCode.Format(row.Number, "DN"), row.Status, row.Received, row.Version,
            shared.Select(item => new SstComplaintPublicMessage(item.ActorId.HasValue ? "Equipe de análise" : "Você",
                Read(row, "evento/" + item.Id.ToString("N"), item.ProtectedNote), item.At)).ToArray());
    }

    public async Task SupplementPublicAsync(Guid id, string? key, SstComplaintAction input, CancellationToken ct)
    {
        RequireProduct();
        RequireOperation(input.Operation);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var scope = await FindPublicChannelAsync(id, ct);
        await LockAsync(scope.CompanyId, scope.BranchId, ct);
        var channel = await FindPublicChannelAsync(id, ct);
        var row = await FindTrackedAsync(channel, key, ct);
        if (await DuplicateAsync(row, input.Operation, "complementar", null, ct, channel)) return;
        CheckVersion(row, input.Version);
        if (row.Status == Closed) throw new InvalidData("Este registro foi encerrado.");
        if (!input.Confirmed) throw new InvalidData("Confirme o envio da informação complementar.");
        var note = CompanyService.Text(input.Note, "Informação complementar", 4000);
        row.Version++;
        Record(row, input.Operation, "complementar", note, true, null);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    private async Task<SstComplaintChannel> FindPublicChannelAsync(Guid id, CancellationToken ct)
    {
        RequireProduct();
        return await db.SstComplaintChannels.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id &&
            db.Branches.IgnoreQueryFilters().Any(branch => branch.CompanyId == row.CompanyId && branch.Id == row.BranchId && branch.Active), ct)
            ?? throw new MissingRecord();
    }

    private async Task<SstComplaint> FindTrackedAsync(SstComplaintChannel channel, string? key, CancellationToken ct)
    {
        var hash = TrackingHash(key);
        return await Scoped(db.SstComplaints, channel).SingleOrDefaultAsync(row => row.ChannelId == channel.Id && row.TrackingHash == hash, ct)
            ?? throw InvalidTracking();
    }
    private static SstComplaintReceipt Receipt(SstComplaint row, string key) => new(RecordCode.Format(row.Number, "DN"), key, row.Received);
    private static string TrackingHash(string? key)
    {
        key = key?.Trim();
        if (key is not { Length: 64 } || !key.All(char.IsAsciiHexDigit)) throw InvalidTracking();
        return IdentitySecurity.Hash(key.ToUpperInvariant());
    }
    private ITimeLimitedDataProtector PublicTicket(Guid id) => protection.CreateProtector("Tonni.SST.Denuncia.Cadastro.v1", id.ToString("N")).ToTimeLimitedDataProtector();
    private static InvalidData InvalidPublicTicket() => new("Atualize o formulário para enviar um novo registro.");
    private static InvalidData InvalidTracking() => new("Chave indisponível para este canal.");
    private static void RequireStatus(SstComplaint row, string status)
    {
        if (row.Status != status) throw new InvalidData("A situação atual do registro não permite esta ação.");
    }
    private async Task<bool> DuplicateAsync(SstComplaint row, Guid operation, string action, Guid? actor, CancellationToken ct, SstComplaintChannel? channel = null)
    {
        var query = channel is null ? History(row.Id) : Scoped(db.SstComplaintEvents, channel).Where(item => item.ComplaintId == row.Id);
        var previous = await query.AsNoTracking().Where(item => item.OperationId == operation)
            .Select(item => new { item.ActorId, item.Action }).SingleOrDefaultAsync(ct);
        if (previous is null) return false;
        if (previous.ActorId != actor || previous.Action != action) throw new ConcurrentEdit("O identificador de operação já foi usado.");
        return true;
    }
    private void Record(SstComplaint row, Guid operation, string action, string note, bool visible, Account? actor)
    {
        var item = new SstComplaintEvent { CompanyId = row.CompanyId, BranchId = row.BranchId, ComplaintId = row.Id,
            OperationId = operation, Version = row.Version, ActorId = actor?.Id, Actor = actor?.Name ?? "Pessoa denunciante",
            Action = action, At = Now, VisibleToReporter = visible };
        item.ProtectedNote = note.Length == 0 ? "" : Protect(row, "evento/" + item.Id.ToString("N")).Protect(note);
        db.SstComplaintEvents.Add(item);
    }
    public static string ActionLabel(string action) => action switch
    {
        "receber" => "Registro recebido", "classificar" => "Classificação ajustada", Start => "Avaliação iniciada", Note => "Nota reservada",
        Reply => "Resposta publicada", "complementar" => "Complemento da pessoa denunciante", AddEvidence => "Evidência anexada",
        Close => "Apuração encerrada", Reopen => "Apuração reaberta", _ => "Atualização registrada"
    };
}
