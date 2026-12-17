using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record MeetingToken(string Endpoint, string Token, bool CanPublish, Guid Channel,
    bool Camera, bool Microphone, bool Screen);
public sealed record MeetingInviteView(Guid Id, string Name, string Role, string State);
public sealed record MeetingView(string Name, string State, IReadOnlyList<MeetingInviteView> Guests, bool MediaReady);
public sealed record MeetingGuestView(string Meeting, string Name, bool Protected, bool Waiting, string Lobby);

public sealed class ExpansionMeetingMedia(string? endpoint, string? key, string? secret, bool allowLoopback = false)
{
    public const string CloseJob = "video.encerrar-reuniao";
    public Uri? Origin => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
        && (uri.Scheme == "wss" || allowLoopback && uri.Scheme == "ws" && uri.IsLoopback)
        && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) ? uri : null;
    public Uri? HttpOrigin => Origin is { } uri ? new UriBuilder(uri) { Scheme = uri.Scheme == "wss" ? "https" : "http" }.Uri : null;
    public bool Ready => Origin is not null && !string.IsNullOrWhiteSpace(key) && secret is { Length: >= 32 };

    public MeetingToken Issue(Guid room, Guid identity, bool mayPublish, MeetingRules? rules=null)
    {
        if (!Ready) throw new ExternalUnavailable("O servidor de mídia da videoconferência ainda não foi configurado.");
        var sources=new List<string>();
        var camera=mayPublish && rules?.Camera!=true;
        var microphone=mayPublish && rules?.Microphone!=true;
        var screen=mayPublish && rules?.Screen!=true;
        if(camera) sources.Add("camera");
        if(microphone) sources.Add("microphone");
        if(screen) sources.AddRange(["screen_share","screen_share_audio"]);
        var token = Sign(identity.ToString("N"), new
        {
            room = room.ToString("N"), roomJoin = true, canPublish = sources.Count>0,
            canPublishSources=sources, canPublishData = false, canSubscribe = true
        }, 90);
        return new(Origin!.AbsoluteUri,token,mayPublish,room,camera,microphone,screen);
    }

    public async Task<Guid?> DisconnectAsync(QueuedJob job, HttpClient client, CancellationToken ct)
    {
        if (!Ready) throw new ExternalUnavailable("O servidor de mídia da videoconferência ainda não foi configurado.");
        using var payload = JsonDocument.Parse(job.Payload);
        if (!payload.RootElement.TryGetProperty("reuniao",out var value) || !value.TryGetGuid(out var room) || room == Guid.Empty)
            throw new InvalidData("A tarefa não identifica uma reunião.");
        var uri = new Uri(HttpOrigin!, "/twirp/livekit.RoomService/DeleteRoom");
        using var request = new HttpRequestMessage(HttpMethod.Post,uri);
        request.Content = JsonContent.Create(new { room = room.ToString("N") });
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Sign("tonni-worker",new { roomCreate = true },30));
        using var response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var error = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
            if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code",out var code)
                && code.ValueKind == JsonValueKind.String && code.GetString() == "not_found") return room;
        }
        response.EnsureSuccessStatusCode();
        return room;
    }

    private string Sign(string subject, object grant, int seconds)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var body = Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = key, sub = subject, nbf = now - 5, exp = now + seconds, video = grant
        }));
        var message = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" })) + "." + body;
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret!), Encoding.UTF8.GetBytes(message));
        return message + "." + Encode(signature);
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed partial class ExpansionMeetings(TonniDb db, Access access, ExpansionMeetingMedia media)
{
    public async Task<MeetingView> ReadAsync(Guid id, CancellationToken ct)
    {
        var room = await HostRoomAsync(id, ct);
        var rows = await Invites(room).OrderBy(row => row.Name).Take(100).ToListAsync(ct);
        return new(room.Name, room.State, rows.Select(row =>
            new MeetingInviteView(row.Id, row.Name, Data(row)["papel"], row.State)).ToArray(), media.Ready);
    }

    public async Task<string> InviteAsync(Guid id, string name, string role, CancellationToken ct)
    {
        await LockAsync(ct);
        var room = await HostRoomAsync(id, ct);
        name = name.Trim();
        if (name.Length is < 1 or > 100 || role is not ("Participante" or "Ouvinte") || room.State is not ("Agendada" or "Aberta"))
            throw new InvalidData("Confira o nome, o perfil e a situação da reunião.");
        if (await Invites(room).CountAsync(ct) >= 100) throw new InvalidData("A reunião atingiu o limite de convites.");
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var rules = Data(room);
        var invite = new ExpansionRecord
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = "convidados-reuniao", Name = name,
            State = rules.GetValueOrDefault("aprovacao") == "true" ? "Aguardando" : "Admitido",
            AuthorId = access.User.Id, Changed = DateTimeOffset.UtcNow,
            Data = JsonSerializer.Serialize(new Dictionary<string,string>
            {
                ["reuniao"] = id.ToString(), ["hash"] = Hash(code), ["papel"] = role,
                ["expira"] = DateTimeOffset.UtcNow.AddDays(2).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)
            })
        };
        db.ExpansionRecords.Add(invite);
        await db.SaveChangesAsync(ct);
        return code;
    }

    public async Task AdmitAsync(Guid id, Guid guestId, CancellationToken ct)
    {
        await LockAsync(ct);
        var room = await HostRoomAsync(id, ct);
        if (room.State != "Aberta") throw new InvalidData("Abra a reunião antes de admitir convidados.");
        var guest = await Invites(room).SingleOrDefaultAsync(row => row.Id == guestId && row.State == "Aguardando", ct)
            ?? throw new MissingRecord();
        guest.State = "Admitido";
        guest.Version++;
        guest.Changed = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<MeetingToken> JoinHostAsync(Guid id, CancellationToken ct)
    {
        var room = await HostRoomAsync(id, ct);
        if (room.State != "Aberta") throw new InvalidData("Abra a reunião antes de conectar a mídia.");
        return Publish(await WorkspaceAsync(room,ct),access.User.Id,true,true);
    }

    public async Task<MeetingGuestView> GuestAsync(string code, CancellationToken ct)
    {
        var (invite, room) = await FindGuestAsync(code, ct);
        return new(room.Name, invite.Name, Data(room).ContainsKey("senhaHash"), room.State != "Aberta" || invite.State != "Admitido",
            (await WorkspaceAsync(room,ct)).Lobby);
    }

    public async Task<MeetingToken> JoinGuestAsync(string code, string? password, CancellationToken ct)
    {
        var entry = await EnterGuestAsync(code, password, ct);
        return entry.Media ?? throw new ExternalUnavailable("O servidor de mídia da videoconferência ainda não foi configurado.");
    }

    public async Task<MeetingEntry> EnterGuestAsync(string code, string? password, CancellationToken ct)
    {
        var (invite, room) = await FindGuestAsync(code, ct);
        if (room.State != "Aberta" || invite.State != "Admitido") throw new InvalidData("Aguarde a abertura e a admissão pelo organizador.");
        var state=await WorkspaceAsync(room,ct);
        if(state.Rules.Locked) throw new InvalidData("A organização bloqueou novas entradas.");
        var data = Data(room);
        if (data.TryGetValue("senhaHash", out var hash) && !Matches(password, hash)) throw new AccessDenied();
        return new(new(room.CompanyId, room.BranchId, room.Id, invite.Id, invite.Version),
            media.Ready ? Publish(state,invite.Id,false,Data(invite)["papel"] == "Participante") : null);
    }

    private IQueryable<ExpansionRecord> Invites(ExpansionRecord room) => db.ExpansionRecords.Where(row =>
        row.Kind == "convidados-reuniao" && row.CompanyId == room.CompanyId && row.BranchId == room.BranchId && !row.Archived
        && row.Data.Contains(room.Id.ToString()));

    private async Task<ExpansionRecord> HostRoomAsync(Guid id, CancellationToken ct)
    {
        access.Require(Permission.Operations);
        var row = await db.ExpansionRecords.SingleOrDefaultAsync(row => row.Id == id && row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.Kind == "reunioes" && !row.Archived, ct) ?? throw new MissingRecord();
        if (row.AuthorId != access.User.Id && !access.Unit.Administrator) throw new AccessDenied();
        return row;
    }

    private async Task<(ExpansionRecord Invite, ExpansionRecord Room)> FindGuestAsync(string code, CancellationToken ct)
    {
        if (code.Length != 48 || !code.All(Uri.IsHexDigit)) throw new MissingRecord();
        var hash = Hash(code.ToUpperInvariant());
        var invite = await db.ExpansionRecords.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(
            row => row.Kind == "convidados-reuniao" && !row.Archived && row.Data.Contains(hash), ct) ?? throw new MissingRecord();
        var values = Data(invite);
        if (values.GetValueOrDefault("hash") != hash || !long.TryParse(values.GetValueOrDefault("expira"), out var expiration)
            || expiration <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() || !Guid.TryParse(values.GetValueOrDefault("reuniao"), out var id))
            throw new MissingRecord();
        var room = await db.ExpansionRecords.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == invite.CompanyId && row.BranchId == invite.BranchId && row.Kind == "reunioes" && !row.Archived, ct)
            ?? throw new MissingRecord();
        if (room.State == "Encerrada" || invite.State is not ("Aguardando" or "Admitido")) throw new MissingRecord();
        return (invite, room);
    }

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new AccessDenied();
    }

    private static bool Matches(string? password, string encoded)
    {
        if (password is not { Length: >= 8 and <= 500 }) return false;
        var parts = encoded.Split('.', 2);
        if (parts.Length != 2) return false;
        var salt = Convert.FromHexString(parts[0]);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 310_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(parts[1]));
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static Dictionary<string,string> Data(ExpansionRecord row) => ExpansionDirectory.Read(row);
}
