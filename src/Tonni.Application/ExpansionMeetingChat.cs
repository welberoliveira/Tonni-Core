using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record MeetingGuestPass(Guid Company, Guid Branch, Guid Meeting, Guid Invite, int Version);
public sealed record MeetingEntry(MeetingGuestPass Pass, MeetingToken? Media);
public sealed record MeetingMessage(Guid Id, int Position, int Revision, string Name, string Role, string? Text, DateTimeOffset Sent);
public sealed record MeetingChatPage(IReadOnlyList<MeetingMessage> Messages, bool More, bool Paused, bool Closed, Guid Space);

public sealed partial class ExpansionMeetings
{
    public const int MessageLimit = 500;
    private const int PageSize = 50;

    public async Task<MeetingChatPage> HostChatAsync(Guid id, int after, int before, CancellationToken ct)
        => await ReadChatAsync(await HostRoomAsync(id, ct), access.User.Id, after, before, ct);

    public async Task<MeetingMessage> SendHostMessageAsync(Guid id, Guid operation, string? text, CancellationToken ct, Guid? expectedSpace=null)
    {
        await LockAsync(ct);
        var room = await HostRoomAsync(id, ct);
        return await SendMessageAsync(room, access.User.Id, access.User.Name, "Organizador", operation, text, ct, expectedSpace);
    }

    public async Task<MeetingChatPage> GuestChatAsync(MeetingGuestPass pass, int after, int before, CancellationToken ct)
    {
        var (room, _) = await GuestRoomAsync(pass, ct);
        return await ReadChatAsync(room, pass.Invite, after, before, ct);
    }

    public async Task<MeetingMessage> SendGuestMessageAsync(MeetingGuestPass pass, Guid operation, string? text, CancellationToken ct, Guid? expectedSpace=null)
    {
        // The public guest page is outside AccountScopeMiddleware. Serialize sends with closure and moderation.
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, pass.Company, pass.Branch, ct)) throw new AccessDenied();
        var (room, invite) = await GuestRoomAsync(pass, ct);
        var message = await SendMessageAsync(room, invite.Id, invite.Name, Data(invite)["papel"], operation, text, ct, expectedSpace);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return message;
    }

    public async Task SetChatPausedAsync(Guid id, bool paused, CancellationToken ct)
    {
        await LockAsync(ct);
        var room = await HostRoomAsync(id, ct);
        if (room.State != "Aberta") throw new InvalidData("A reunião precisa estar aberta.");
        var data = Data(room);
        if (Paused(room) == paused) return;
        data["chatPausado"] = paused ? "true" : "false";
        room.Data = JsonSerializer.Serialize(data);
        room.Version++;
        room.Changed = DateTimeOffset.UtcNow;
        db.ExpansionEvents.Add(new()
        {
            CompanyId = room.CompanyId, BranchId = room.BranchId, RecordId = room.Id, AuthorId = access.User.Id,
            Action = paused ? "Chat pausado" : "Chat reaberto", State = room.State, RecordVersion = room.Version,
            OperationId = Guid.NewGuid(), Created = room.Changed
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<MeetingMessage> RemoveMessageAsync(Guid id, Guid message, CancellationToken ct)
    {
        await LockAsync(ct);
        var room = await HostRoomAsync(id, ct);
        if (room.State != "Aberta") throw new InvalidData("O histórico da reunião encerrada é somente leitura.");
        var space=(await WorkspaceAsync(room,ct)).Area(access.User.Id).Id;
        var row = await Messages(room,space).SingleOrDefaultAsync(item => item.Id == message, ct) ?? throw new MissingRecord();
        if (row.State == "Removida") return Display(row);
        var data = Data(row);
        data.Remove("texto");
        data["removidoPor"] = access.User.Id.ToString();
        data["removidoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        row.Data = JsonSerializer.Serialize(data);
        row.State = "Removida";
        row.Version = await NextRevisionAsync(room,space,ct);
        await db.SaveChangesAsync(ct);
        return Display(row);
    }

    private async Task<(ExpansionRecord Room, ExpansionRecord Invite)> GuestRoomAsync(MeetingGuestPass pass, CancellationToken ct)
    {
        var scope = db.ExpansionRecords.IgnoreQueryFilters().AsNoTracking().Where(row =>
            row.CompanyId == pass.Company && row.BranchId == pass.Branch && !row.Archived);
        var invite = await scope.SingleOrDefaultAsync(row => row.Id == pass.Invite && row.Kind == "convidados-reuniao"
            && row.State == "Admitido" && row.Version == pass.Version, ct) ?? throw new MissingRecord();
        var values = Data(invite);
        if (values.GetValueOrDefault("reuniao") != pass.Meeting.ToString()
            || !long.TryParse(values.GetValueOrDefault("expira"), out var expiry) || expiry <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            throw new MissingRecord();
        var room = await scope.SingleOrDefaultAsync(row => row.Id == pass.Meeting && row.Kind == "reunioes"
            && row.State == "Aberta", ct) ?? throw new MissingRecord();
        return (room, invite);
    }

    private async Task<MeetingChatPage> ReadChatAsync(ExpansionRecord room, Guid actor, int after, int before, CancellationToken ct)
    {
        if (room.State is not ("Aberta" or "Encerrada")) throw new MissingRecord();
        if (after < 0 || before < 0 || after > 0 && before > 0) throw new InvalidData("Posição inválida no histórico.");
        var space=(await WorkspaceAsync(room,ct)).Area(actor).Id;
        var query = Messages(room,space).AsNoTracking();
        if (before > 0) query = query.Where(item => item.Version < before);
        var window = after > 0 ? query.Where(item => item.Version > after).OrderBy(item => item.Version)
            : query.OrderByDescending(item => item.Version);
        var rows = await window.Take(PageSize + 1).ToListAsync(ct);
        return new(rows.Take(PageSize).Select(Display).OrderBy(item => item.Position).ToArray(),
            rows.Count > PageSize, Paused(room), room.State == "Encerrada", space);
    }

    private async Task<MeetingMessage> SendMessageAsync(ExpansionRecord room, Guid author, string name, string role,
        Guid operation, string? text, CancellationToken ct, Guid? expectedSpace=null)
    {
        if (room.State != "Aberta") throw new InvalidData("O envio de mensagens exige uma reunião aberta.");
        text = text?.Trim();
        if (operation == Guid.Empty || string.IsNullOrEmpty(text) || text.Length > MessageLimit)
            throw new InvalidData("Escreva uma mensagem de até 500 caracteres.");
        // A retry has the same identity only for the same meeting, sender and operation.
        var space=(await WorkspaceAsync(room,ct)).Area(author).Id;
        if((expectedSpace??room.Id)!=space) throw new ConcurrentEdit("O grupo mudou. Revise o destinatário antes de enviar.");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{space:N}/{author:N}/{operation:N}"));
        var id = new Guid(hash.AsSpan(0, 16));
        var existing = await Messages(room,space).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (existing is not null)
        {
            if (existing.State != "Removida" && Data(existing).GetValueOrDefault("texto") != text) throw new ConcurrentEdit();
            return Display(existing);
        }
        if (Paused(room) && role != "Organizador") throw new InvalidData("O organizador pausou o chat.");
        var revision = await NextRevisionAsync(room,space,ct);
        var message = new ExpansionRecord
        {
            Id = id, CompanyId = room.CompanyId, BranchId = room.BranchId, Kind = ChatKind(space),
            Name = name, AuthorId = author, Changed = DateTimeOffset.UtcNow, Version = revision, State = "Publicada",
            Data = JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["texto"] = text, ["papel"] = role, ["ordem"] = revision.ToString(CultureInfo.InvariantCulture)
            })
        };
        db.ExpansionRecords.Add(message);
        await db.SaveChangesAsync(ct);
        return Display(message);
    }

    // Version orders changes. The original position stays fixed when a moderator removes a message.
    private async Task<int> NextRevisionAsync(ExpansionRecord room, Guid space,CancellationToken ct)
        => (await Messages(room,space).MaxAsync(row => (int?)row.Version, ct) ?? 0) + 1;

    private static bool Paused(ExpansionRecord room) => Data(room).GetValueOrDefault("chatPausado") == "true";
    private static string ChatKind(Guid room) => "chat-" + room.ToString("N");

    private IQueryable<ExpansionRecord> Messages(ExpansionRecord room,Guid space)
    {
        var kind = ChatKind(space);
        return db.ExpansionRecords.IgnoreQueryFilters().Where(row => row.CompanyId == room.CompanyId
            && row.BranchId == room.BranchId && row.Kind == kind && !row.Archived);
    }

    private static MeetingMessage Display(ExpansionRecord row)
    {
        var data = Data(row);
        return new(row.Id, int.Parse(data["ordem"], CultureInfo.InvariantCulture), row.Version,
            row.Name, data["papel"], row.State == "Removida" ? null : data["texto"], row.Changed);
    }
}
