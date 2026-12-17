using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record MeetingMark(Guid Id, Guid Artist, string Color, int Width, int[] Points);
public sealed record MeetingClip(Guid Id, string? Url, Guid? File, double Offset, bool Playing, long Changed);
public sealed record MeetingRules(bool Locked=false, bool Microphone=false, bool Camera=false, bool Screen=false,
    bool Drawing=false, bool Writing=false, bool Reactions=false);
public sealed record MeetingCommand(string Command, Guid Space, string? Text=null, Guid? Person=null,
    Guid? Target=null, int Version=0, int Minutes=0, string[]? Choices=null, int[]? Points=null, int Width=0,
    bool Choose=false, bool Return=false, bool Random=false, bool CopyNotes=false, bool CopyBoard=false,
    bool CopyPoll=false, double Position=0, MeetingRules? Rules=null);
public sealed record MeetingPerson(Guid Id,string Name,string Role,string State,Guid Space,bool Hand,string? Emoji);
public sealed record MeetingGroup(Guid Id,string Name);
public sealed record MeetingPoll(Guid Id,string Question,string[] Choices,int[] Counts,int? Choice,bool Closed);
public sealed record MeetingStage(Guid Space, Guid Channel, Guid Me, string Title, int Revision, long Now,
    MeetingPerson[] People, MeetingGroup[] Groups, long? Ends, bool Choose, bool Return, string Welcome, string Lobby,
    MeetingRules Rules, MeetingMark[] Board, int BoardVersion, string Notes, int NoteVersion, MeetingPoll? Poll,
    long? Timer, string? Link, MeetingClip? Clip);

internal sealed class MeetingWorkspace
{
    public MeetingArea Main { get; set; }=new();
    public MeetingRules Rules { get; set; }=new();
    public string Lobby { get; set; }="";
    public List<MeetingArea> Groups { get; set; }=[];
    public long? Ends { get; set; }
    public bool Choose { get; set; }
    public bool Return { get; set; }
    public string Welcome { get; set; }="";
    public Dictionary<Guid,Guid> Assignment { get; set; }=[];
    public HashSet<Guid> Hands { get; set; }=[];
    public Dictionary<Guid,MeetingReaction> Reactions { get; set; }=[];
    public MeetingArea Area(Guid person) => Groups.Find(g=>g.Id==Assignment.GetValueOrDefault(person))??Main;
    public void ResetGroups()
    {
        Groups.Clear();
        Assignment.Clear();
        Ends=null;
        Choose=Return=false;
        Welcome="";
        Reactions.Clear();
        Hands.Clear();
    }
}
internal sealed record MeetingReaction(string Icon,long Until);
internal sealed class MeetingArea
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid Channel { get; set; }=Guid.NewGuid();
    public string Name { get; set; }="Sala principal";
    public string Notes { get; set; }="";
    public int NoteVersion { get; set; }
    public List<MeetingMark> Board { get; set; }=[];
    public int BoardVersion { get; set; }
    public MeetingBallot? Poll { get; set; }
    public long? Timer { get; set; }
    public string? Link { get; set; }
    public MeetingClip? Clip { get; set; }
    public byte[]? ClipKey { get; set; }
}
internal sealed class MeetingBallot
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public string Question { get; set; }="";
    public string[] Choices { get; set; }=[];
    public Dictionary<Guid,int> Votes { get; set; }=[];
    public bool Closed { get; set; }
    public MeetingPoll Show(Guid user) => new(Id,Question,Choices,
        Enumerable.Range(0,Choices.Length).Select(n=>Votes.Values.Count(i=>i==n)).ToArray(),
        Votes.TryGetValue(user,out var option)?option:null,Closed);
}

public sealed partial class ExpansionMeetings
{
    private static long Clock => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private static string WorkspaceKind(Guid room) => "sala-"+room.ToString("N");
    private static IQueryable<ExpansionRecord> ScopedWorkspace(TonniDb context,ExpansionRecord room)
    {
        var kind=WorkspaceKind(room.Id);
        return context.ExpansionRecords.IgnoreQueryFilters().Where(r=>r.CompanyId==room.CompanyId &&
            r.BranchId==room.BranchId && r.Kind==kind && !r.Archived);
    }

    private static MeetingWorkspace Decode(ExpansionRecord? row,ExpansionRecord room)
    {
        var state=row==null? new MeetingWorkspace { Main=new(){Id=room.Id,Channel=room.Id} }
            : JsonSerializer.Deserialize<MeetingWorkspace>(row.Data)!;
        if (state.Ends<=Clock || room.State=="Encerrada") state.ResetGroups();
        return state;
    }

    private async Task<MeetingWorkspace> WorkspaceAsync(ExpansionRecord room,CancellationToken ct) =>
        Decode(await ScopedWorkspace(db,room).AsNoTracking().SingleOrDefaultAsync(ct),room);

    private static void CloseChannel(TonniDb context,ExpansionRecord room,Guid channel,long? deadline=null)
    {
        context.Jobs.Add(new()
        {
            CompanyId=room.CompanyId,BranchId=room.BranchId,Kind=ExpansionMeetingMedia.CloseJob,
            Available=deadline.HasValue?DateTimeOffset.FromUnixTimeMilliseconds(deadline.Value):DateTimeOffset.UtcNow,
            Payload=JsonSerializer.Serialize(new { reuniao=channel })
        });
    }

    // A troca de grupo ou de permissão invalida o canal para as próximas conexões.
    // O worker encerra as conexões antigas e os clientes só recebem tokens para o novo canal.
    private void Rotate(ExpansionRecord room,MeetingWorkspace state,MeetingArea area)
    {
        CloseChannel(db,room,area.Channel);
        area.Channel=Guid.NewGuid();
        if(area.Id!=room.Id) CloseChannel(db,room,area.Channel,state.Ends);
    }

    internal static async Task CloseAllAsync(TonniDb db,ExpansionRecord room,CancellationToken ct)
    {
        var row=await ScopedWorkspace(db,room).SingleOrDefaultAsync(ct);
        var state=row==null?null:JsonSerializer.Deserialize<MeetingWorkspace>(row.Data);
        CloseChannel(db,room,state?.Main.Channel??room.Id);
        if(state!=null)
        {
            foreach(var area in state.Groups) CloseChannel(db,room,area.Channel);
            row!.Archived=true;
            row.Version++;
            row.Data="{}";
            // A tabela de anexos é imutável. As chaves dos vídeos saem junto com o estado da sala.
        }
    }

    private MeetingToken Publish(MeetingWorkspace state,Guid actor,bool organizer,bool participant)
    {
        var rules=organizer?new MeetingRules():state.Rules;
        return media.Issue(state.Area(actor).Channel,actor,organizer||participant,rules);
    }

    public async Task<MeetingToken> GuestMediaAsync(MeetingGuestPass pass,CancellationToken ct)
    {
        var (room,invite)=await GuestRoomAsync(pass,ct);
        return Publish(await WorkspaceAsync(room,ct),invite.Id,false,Data(invite)["papel"]=="Participante");
    }

    public async Task<MeetingStage> HostStageAsync(Guid id,CancellationToken ct) =>
        await StageAsync(await HostRoomAsync(id,ct),access.User.Id,true,ct);

    public async Task<MeetingStage> GuestStageAsync(MeetingGuestPass pass,CancellationToken ct)
    {
        var (room,invite)=await GuestRoomAsync(pass,ct);
        return await StageAsync(room,invite.Id,false,ct);
    }

    private async Task<MeetingStage> StageAsync(ExpansionRecord room,Guid me,bool host,CancellationToken ct)
    {
        if(room.State!="Aberta") throw new MissingRecord();
        var row=await ScopedWorkspace(db,room).AsNoTracking().SingleOrDefaultAsync(ct);
        var state=Decode(row,room);
        var area=state.Area(me);
        var now=Clock;
        var list=await Invites(room).IgnoreQueryFilters().AsNoTracking().OrderBy(r=>r.Name).ToListAsync(ct);
        var people=new List<MeetingPerson>();
        void AddPerson(Guid id,string name,string role,string status)
        {
            var place=state.Area(id);
            if (!host && (status!="Admitido" || place.Id!=area.Id)) return;
            var reaction=state.Reactions.GetValueOrDefault(id);
            people.Add(new(id,name,role,status,place.Id,state.Hands.Contains(id),reaction?.Until>now?reaction.Icon:null));
        }
        AddPerson(room.AuthorId,host && me==room.AuthorId?access.User.Name:"Organização","Organizador","Admitido");
        if(host && me!=room.AuthorId) AddPerson(me,access.User.Name,"Organizador","Admitido");
        foreach(var g in list) AddPerson(g.Id,g.Name,Data(g)["papel"],g.State);
        var groups=state.Groups.Prepend(state.Main).Where(g=>host || g.Id==area.Id ||
            (g.Id==room.Id?state.Return:state.Choose)).Select(g=>new MeetingGroup(g.Id,g.Name)).ToArray();
        return new(area.Id,area.Channel,me,area.Name,row?.Version??0,now,people.ToArray(),groups,state.Ends,
            state.Choose,state.Return,state.Welcome,host?state.Lobby:"",state.Rules,area.Board.ToArray(),
            area.BoardVersion,area.Notes,area.NoteVersion,area.Poll?.Show(me),area.Timer,area.Link,area.Clip);
    }

    public async Task<MeetingStage> ChangeHostAsync(Guid id,MeetingCommand input,CancellationToken ct)
    {
        await LockAsync(ct);
        var room=await HostRoomAsync(id,ct);
        await ModifyAsync(room,access.User.Id,true,input,ct);
        return await StageAsync(room,access.User.Id,true,ct);
    }

    public async Task<MeetingStage> ChangeGuestAsync(MeetingGuestPass pass,MeetingCommand input,CancellationToken ct)
    {
        await using var transaction=db.Database.CurrentTransaction==null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,ct):null;
        if (!await DbScope.LockActiveBranchAsync(db,pass.Company,pass.Branch,ct)) throw new AccessDenied();
        var (room,invite)=await GuestRoomAsync(pass,ct);
        await ModifyAsync(room,invite.Id,false,input,ct);
        var result=await StageAsync(room,invite.Id,false,ct);
        if(transaction!=null) await transaction.CommitAsync(ct);
        return result;
    }
}
