using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ExpansionMeetings
{
    private static string Input(string? value,int max,bool required=true)
    {
        var text=value?.Trim()??"";
        if(text.Length>max || required && text.Length==0 || text.Any(c=>char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw new InvalidData($"Confira o texto. Limite de {max} caracteres.");
        return text;
    }
    private static string[] Options(string[]? values,int max)
    {
        if(values==null || values.Length<2 || values.Length>max) throw new InvalidData($"Informe de 2 a {max} opções distintas.");
        var options=values.Select(s=>Input(s,60)).ToArray();
        if(options.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=options.Length) throw new InvalidData("Use nomes diferentes.");
        return options;
    }
    private static string Https(string? value)
    {
        if(!Uri.TryCreate(Input(value,1500),UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
            !uri.IsDefaultPort || uri.IsLoopback || !string.IsNullOrEmpty(uri.UserInfo) ||
            uri.HostNameType!=UriHostNameType.Dns || !uri.Host.Contains('.') || uri.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase))
            throw new InvalidData("Use um endereço HTTPS com domínio público.");
        return uri.AbsoluteUri;
    }
    private static long Deadline(int minutes)
    {
        if(minutes is <1 or >240) throw new InvalidData("Informe uma duração de 1 a 240 minutos.");
        return Clock+minutes*60000L;
    }

    private async Task ModifyAsync(ExpansionRecord room,Guid actor,bool host,MeetingCommand c,CancellationToken ct,
        ExpansionFile? upload=null)
    {
        if(room.State!="Aberta") throw new InvalidData("A reunião precisa estar aberta.");
        var record=await ScopedWorkspace(db,room).SingleOrDefaultAsync(ct);
        var state=Decode(record,room);
        var area=state.Area(actor);
        if(area.Id!=c.Space) throw new ConcurrentEdit("A sala mudou. Confira o grupo atual.");
        var rule=state.Rules;
        void HostOnly() { if(!host) throw new AccessDenied(); }
        void RequireVersion(int current) { if(c.Version!=current) throw new ConcurrentEdit(); }
        void BoardAccess() { if(!host && rule.Drawing) throw new AccessDenied(); }
        async Task<ExpansionRecord> Guest()
        {
            HostOnly();
            return await Invites(room).SingleOrDefaultAsync(i=>i.Id==c.Person,ct)??throw new MissingRecord();
        }
        switch(c.Command)
        {
            case "react":
                if(!host && rule.Reactions) throw new AccessDenied();
                if(c.Text is not ("👍" or "❤️" or "😂" or "🎉" or "👏" or "🙌" or "😯")) throw new InvalidData("Reação indisponível.");
                state.Reactions[actor]=new(c.Text,Clock+12000);
                break;
            case "raise":
                state.Hands.Add(actor);
                break;
            case "lower":
                if(c.Person!=null && c.Person!=actor) HostOnly();
                state.Hands.Remove(c.Person??actor);
                break;
            case "notes":
                if(!host && rule.Writing) throw new AccessDenied();
                RequireVersion(area.NoteVersion);
                area.Notes=Input(c.Text,4000,false);
                area.NoteVersion++;
                break;
            case "draw":
                BoardAccess();
                if(c.Points is not {Length:>=4 and <=600} points || points.Length%2!=0 || c.Width is <1 or >12 ||
                    points.Where((p,i)=>p<0 || p>(i%2==0?1000:560)).Any() ||
                    c.Text is not ("#18365b" or "#027c75" or "#c44b33" or "#7b44c3" or "#e89216"))
                    throw new InvalidData("Traço inválido.");
                if(area.Board.Count>=100) throw new InvalidData("Quadro cheio. Salve uma cópia e limpe o quadro.");
                if(c.Target is not Guid stroke || stroke==Guid.Empty) throw new InvalidData("Traço sem identificação.");
                if(area.Board.Any(s=>s.Id==stroke)) return;
                area.Board.Add(new(stroke,actor,c.Text,c.Width,points));
                area.BoardVersion++;
                break;
            case "undo":
                BoardAccess();
                var last=area.Board.FindLastIndex(item=>item.Artist==actor);
                if(last<0) throw new InvalidData("Você ainda não desenhou neste quadro.");
                area.Board.RemoveAt(last);
                area.BoardVersion++;
                break;
            case "clear":
                HostOnly();
                RequireVersion(area.BoardVersion);
                area.Board.Clear();
                area.BoardVersion++;
                break;
            case "poll":
                HostOnly();
                if(area.Poll is { Closed:false }) throw new InvalidData("Encerre a enquete anterior.");
                area.Poll=new() { Question=Input(c.Text,180),Choices=Options(c.Choices,6) };
                break;
            case "vote":
                if(area.Poll is not { Closed:false } poll || poll.Id!=c.Target ||
                    !int.TryParse(c.Text,out var index) || index<0 || index>=poll.Choices.Length)
                    throw new InvalidData("Confira a enquete e a opção.");
                if(!poll.Votes.TryAdd(actor,index) && poll.Votes[actor]!=index) throw new InvalidData("Voto já confirmado.");
                break;
            case "close-poll":
                HostOnly();
                if(area.Poll==null || area.Poll.Id!=c.Target) throw new ConcurrentEdit();
                area.Poll.Closed=true;
                break;
            case "timer":
                HostOnly();
                area.Timer=c.Minutes==0?null:Deadline(c.Minutes);
                break;
            case "link":
                HostOnly();
                area.Link=string.IsNullOrWhiteSpace(c.Text)?null:Https(c.Text);
                break;
            case "video":
                HostOnly();
                area.ClipKey=upload==null?null:RandomNumberGenerator.GetBytes(32);
                if(upload!=null)
                {
                    var content=upload.Content;
                    var encrypted=new byte[28+content.Length];
                    RandomNumberGenerator.Fill(encrypted.AsSpan(0,12));
                    using var cipher=new AesGcm(area.ClipKey!,16);
                    cipher.Encrypt(encrypted.AsSpan(0,12),content,encrypted.AsSpan(28),encrypted.AsSpan(12,16),upload.Id.ToByteArray());
                    upload.Content=encrypted;
                }
                area.Clip=new(Guid.NewGuid(),upload==null?Https(c.Text):null,upload?.Id,0,false,Clock);
                break;
            case "play" or "pause" or "stop":
                HostOnly();
                if(area.Clip is not { } clip || clip.Id!=c.Target) throw new ConcurrentEdit();
                if(!double.IsFinite(c.Position) || c.Position is <0 or >86400) throw new InvalidData("Posição inválida.");
                if(c.Command=="stop") area.ClipKey=null;
                area.Clip=c.Command=="stop"?null:clip with {Playing=c.Command=="play",Offset=c.Position,Changed=Clock};
                break;
            case "lobby":
                HostOnly();
                state.Lobby=Input(c.Text,300,false);
                break;
            case "rules":
                HostOnly();
                var next=c.Rules??throw new InvalidData("Escolha os bloqueios.");
                if(next.Microphone!=rule.Microphone || next.Camera!=rule.Camera || next.Screen!=rule.Screen)
                    foreach(var place in state.Groups.Prepend(state.Main)) Rotate(room,state,place);
                if(next.Reactions) state.Reactions.Clear();
                state.Rules=next;
                break;
            case "admit" or "deny" or "remove":
                var invite=await Guest();
                if(invite.State!=(c.Command=="remove"?"Admitido":"Aguardando")) throw new ConcurrentEdit();
                if(c.Command=="remove")
                {
                    Rotate(room,state,state.Area(invite.Id));
                    state.Assignment.Remove(invite.Id);
                    state.Reactions.Remove(invite.Id);
                    state.Hands.Remove(invite.Id);
                }
                invite.State=c.Command=="admit"?"Admitido":c.Command=="deny"?"Recusado":"Removido";
                invite.Version++;
                invite.Changed=DateTimeOffset.UtcNow;
                break;
            case "groups":
                HostOnly();
                if(state.Groups.Count>0) throw new InvalidData("Encerre os grupos anteriores.");
                state.Ends=Deadline(c.Minutes);
                state.Welcome=Input(c.Text,300,false);
                state.Return=c.Return;
                state.Choose=c.Choose;
                foreach(var name in Options(c.Choices,8))
                {
                    var group=new MeetingArea {Name=name};
                    if(c.CopyNotes) group.Notes=area.Notes;
                    if(c.CopyBoard) group.Board=[..area.Board];
                    if(c.CopyPoll && area.Poll is { Closed:false } active) group.Poll=new(){Question=active.Question,Choices=active.Choices};
                    state.Groups.Add(group);
                    CloseChannel(db,room,group.Channel,state.Ends);
                }
                if(c.Random)
                {
                    var participants=await Invites(room).Where(r=>r.State=="Admitido").Select(i=>i.Id).ToArrayAsync(ct);
                    Random.Shared.Shuffle(participants);
                    for(var n=0;n<participants.Length;n++) state.Assignment[participants[n]]=state.Groups[n%state.Groups.Count].Id;
                    if(participants.Length>0) Rotate(room,state,state.Main);
                }
                state.Hands.Clear();
                state.Reactions.Clear();
                break;
            case "move":
                var person=c.Person??actor;
                if(person!=actor && (await Guest()).State!="Admitido") throw new InvalidData("Admitir antes de mover.");
                if(!host && !(c.Target==room.Id?state.Return:state.Choose)) throw new AccessDenied();
                if(state.Groups.Count==0 || !state.Groups.Prepend(state.Main).Any(a=>a.Id==c.Target)) throw new MissingRecord();
                var old=state.Area(person);
                if(old.Id==c.Target) return;
                Rotate(room,state,old);
                state.Assignment[person]=c.Target!.Value;
                state.Hands.Remove(person);
                state.Reactions.Remove(person);
                break;
            case "finish":
                HostOnly();
                foreach(var group in state.Groups) CloseChannel(db,room,group.Channel);
                state.ResetGroups();
                break;
            default: throw new InvalidData("Ação indisponível.");
        }
        if(record==null)
        {
            record=new() { Kind=WorkspaceKind(room.Id),Name="Colaboração",State="Aberta",
                AuthorId=room.AuthorId,CompanyId=room.CompanyId,BranchId=room.BranchId };
            db.ExpansionRecords.Add(record);
        }
        else record.Version++;
        record.Data=JsonSerializer.Serialize(state);
        record.Changed=DateTimeOffset.UtcNow;
        if(upload!=null)
        {
            upload.RecordId=record.Id;
            db.ExpansionFiles.Add(upload);
        }
        if(host && c.Command is "finish" or "groups" or "rules" or "admit" or "deny" or "remove" or "move")
        {
            db.ExpansionEvents.Add(new()
            {
                CompanyId=room.CompanyId,BranchId=room.BranchId,RecordId=room.Id,AuthorId=actor,OperationId=Guid.NewGuid(),
                Created=record.Changed,State=room.State,RecordVersion=room.Version,Action=c.Command switch
                {
                    "finish"=>"Grupos encerrados","groups"=>"Grupos iniciados","rules"=>"Bloqueios atualizados",
                    "admit"=>"Participante admitido","deny"=>"Convite recusado","remove"=>"Participante removido",_=>"Troca de sala"
                }
            });
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<MeetingStage> UploadClipAsync(Guid id,Guid space,Upload input,FileVerification verifier,CancellationToken ct)
    {
        if(input.Length is <12 or >8*1024*1024) throw new InvalidData("Escolha um vídeo MP4 ou WebM de até 8 MB.");
        var room=await HostRoomAsync(id,ct);
        using var data=new MemoryStream();
        await input.Content.CopyToAsync(data,ct);
        var bytes=data.ToArray();
        var type=Path.GetExtension(input.Name).ToLowerInvariant() switch {
            ".mp4" when bytes.Length>=12 && bytes.AsSpan(4,4).SequenceEqual("ftyp"u8)=>"video/mp4",
            ".webm" when bytes.AsSpan().StartsWith(new byte[]{26,69,223,163})=>"video/webm",
            _=>throw new InvalidData("Formato de vídeo inválido.")
        };
        if(data.Length!=input.Length || !await verifier.CleanAsync(bytes,ct)) throw new InvalidData("Vídeo recusado pela verificação.");
        await LockAsync(ct);
        await db.Entry(room).ReloadAsync(ct);
        if(room.Archived || room.State!="Aberta") throw new MissingRecord();
        var workspaceIds=ScopedWorkspace(db,room).Select(r=>r.Id);
        if(await db.ExpansionFiles.Where(f=>f.CompanyId==room.CompanyId && f.BranchId==room.BranchId &&
            f.Field=="clip" && workspaceIds.Contains(f.RecordId)).CountAsync(ct)>=10)
            throw new InvalidData("A reunião atingiu o limite de dez arquivos de vídeo.");
        await ModifyAsync(room,access.User.Id,true,new("video",space),ct,new(){
            CompanyId=room.CompanyId,BranchId=room.BranchId,Field="clip",Name="video"+Path.GetExtension(input.Name).ToLowerInvariant(),
            Content=bytes,ContentType=type
        });
        return await HostStageAsync(id,ct);
    }

    public async Task<ExpansionFile> HostClipAsync(Guid id,Guid file,CancellationToken ct) =>
        await ClipAsync(await HostRoomAsync(id,ct),access.User.Id,file,ct);

    public async Task<ExpansionFile> GuestClipAsync(MeetingGuestPass pass,Guid file,CancellationToken ct) =>
        await ClipAsync((await GuestRoomAsync(pass,ct)).Room,pass.Invite,file,ct);

    private async Task<ExpansionFile> ClipAsync(ExpansionRecord room,Guid actor,Guid file,CancellationToken ct)
    {
        var record=await ScopedWorkspace(db,room).AsNoTracking().SingleOrDefaultAsync(ct);
        if(room.State!="Aberta" || record==null) throw new MissingRecord();
        var area=Decode(record,room).Area(actor);
        if(area.Clip?.File!=file || area.ClipKey==null) throw new MissingRecord();
        var data=await db.ExpansionFiles.AsNoTracking().IgnoreQueryFilters().SingleOrDefaultAsync(f=>f.Id==file &&
            f.RecordId==record.Id && f.Field=="clip" && f.BranchId==room.BranchId && f.CompanyId==room.CompanyId,ct)??throw new MissingRecord();
        var bytes=data.Content;
        if(bytes.Length<28) throw new MissingRecord();
        data.Content=new byte[bytes.Length-28];
        using var cipher=new AesGcm(area.ClipKey,16);
        cipher.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),data.Content,file.ToByteArray());
        return data;
    }
}
