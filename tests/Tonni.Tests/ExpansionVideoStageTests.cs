using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    private sealed record CallFixture(ExpansionDirectory Directory,ExpansionMeetings Service,Guid Room,MeetingGuestPass User,
        string Invitation,MeetingGuestPass Other);

    private static async Task<CallFixture> VideoSession(TonniDb db)
    {
        var actor=await SignIn(db,"admin");
        var d=new ExpansionDirectory(db,actor,Products.Find("videoconferencia")!,new FileVerification(null,0,false));
        var m=new ExpansionMeetings(db,actor,new("wss://example.test","fixture",new string('x',32)));
        var room=await AddExpanded(d,"reunioes",("nome","Sala "+Fresh()),("aprovacao","true"));
        await ActExpanded(d,"reunioes",room,"abrir");
        var link=await m.InviteAsync(room,"A","Participante",ExpansionCt);
        var second=await m.InviteAsync(room,"B","Ouvinte",ExpansionCt);
        foreach(var invited in (await m.ReadAsync(room,ExpansionCt)).Guests)
            await m.AdmitAsync(room,invited.Id,ExpansionCt);
        return new(d,m,room,(await m.EnterGuestAsync(link,null,ExpansionCt)).Pass,link,
            (await m.EnterGuestAsync(second,null,ExpansionCt)).Pass);
    }

    [Fact]
    public async Task ExpansionVideoGroupsKeepMediaChatAndNotesSeparate()
    {
        await using var db=Open("videoconferencia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var (d,m,room,user,_,other)=await VideoSession(db);
        var ct=ExpansionCt;
        await m.ChangeHostAsync(room,new("notes",room,"Pauta"),ct);
        await m.SendHostMessageAsync(room,Guid.NewGuid(),"Na sala principal",ct);
        var state=await m.ChangeHostAsync(room,new("groups",room,"Boas-vindas",Minutes:12,Choices:["Azul","Verde"],
            CopyNotes:true,Random:true),ct);
        Assert.Equal(3,state.Groups.Length);
        var left=await m.GuestStageAsync(user,ct);
        var right=await m.GuestStageAsync(other,ct);
        Assert.Equal("Pauta",left.Notes);
        Assert.NotEqual(left.Space,right.Space);
        Assert.NotEqual(room,left.Space);
        Assert.NotEqual((await m.GuestMediaAsync(user,ct)).Channel,(await m.GuestMediaAsync(other,ct)).Channel);
        Assert.Equal(left.Channel,(await m.GuestMediaAsync(user,ct)).Channel);
        Assert.Single(left.Groups);
        Assert.Single(left.People);
        await Assert.ThrowsAsync<AccessDenied>(()=>m.ChangeGuestAsync(user,new("move",left.Space,Target:room),ct));
        await Assert.ThrowsAsync<AccessDenied>(()=>m.ChangeGuestAsync(user,new("move",left.Space,Person:other.Invite,Target:left.Space),ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>m.SendGuestMessageAsync(user,Guid.NewGuid(),"Antiga",ct,room));
        await m.SendGuestMessageAsync(user,Guid.NewGuid(),"Só azul",ct,left.Space);
        await m.ChangeGuestAsync(user,new("notes",left.Space,"Discussão privada"),ct);
        Assert.Empty((await m.GuestChatAsync(other,0,0,ct)).Messages);
        Assert.Equal("Pauta",(await m.GuestStageAsync(other,ct)).Notes);
        Assert.Equal("Na sala principal",Assert.Single((await m.HostChatAsync(room,0,0,ct)).Messages).Text);
        await m.ChangeHostAsync(room,new("move",room,Target:left.Space),ct);
        Assert.Equal("Só azul",Assert.Single((await m.HostChatAsync(room,0,0,ct)).Messages).Text);
        await m.ChangeHostAsync(room,new("finish",left.Space),ct);
        var main=await m.GuestStageAsync(user,ct);
        Assert.Equal(room,main.Space);
        Assert.Equal("Pauta",main.Notes);
        Assert.Equal("Na sala principal",Assert.Single((await m.GuestChatAsync(user,0,0,ct)).Messages).Text);
        Assert.True(await db.Jobs.AnyAsync(j=>j.Kind==ExpansionMeetingMedia.CloseJob && j.Payload.Contains(left.Channel.ToString())));
        await ActExpanded(d,"reunioes",room,"encerrar");
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestStageAsync(user,ct));
    }

    [Fact]
    public async Task ExpansionVideoModerationRevokesAccessAndChangesChannels()
    {
        await using var db=Open("videoconferencia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var (_,m,room,user,link,other)=await VideoSession(db);
        var ct=ExpansionCt;
        var waiting=await m.InviteAsync(room,"Visitante","Participante",ct);
        var lobby=await m.ChangeHostAsync(room,new("lobby",room,"Entrada em instantes."),ct);
        var id=lobby.People.Single(p=>p.State=="Aguardando").Id;
        Assert.Equal("Entrada em instantes.",(await m.GuestAsync(waiting,ct)).Lobby);
        await m.ChangeHostAsync(room,new("deny",room,Person:id),ct);
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestAsync(waiting,ct));
        var first=await m.GuestMediaAsync(user,ct);
        Assert.True(first.Camera && first.Microphone);
        var locked=new MeetingRules(true,true,true,true,true,true,true);
        await m.ChangeHostAsync(room,new("rules",room,Rules:locked),ct);
        var after=await m.GuestMediaAsync(user,ct);
        Assert.NotEqual(first.Channel,after.Channel);
        Assert.False(after.Camera || after.Microphone || after.Screen);
        Assert.False((await m.GuestMediaAsync(other,ct)).CanPublish);
        Assert.True((await m.JoinHostAsync(room,ct)).Camera);
        await Assert.ThrowsAsync<InvalidData>(()=>m.EnterGuestAsync(link,null,ct));
        foreach(var command in new[]{"rules","notes","react","draw","finish","lobby","remove","poll","timer","link","video"})
            await Assert.ThrowsAsync<AccessDenied>(()=>m.ChangeGuestAsync(user,new(command,room,"X",Person:other.Invite),ct));
        await m.ChangeHostAsync(room,new("remove",room,Person:user.Invite),ct);
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestMediaAsync(user,ct));
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestChatAsync(user,0,0,ct));
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestAsync(link,ct));
        Assert.NotEqual(after.Channel,(await m.GuestMediaAsync(other,ct)).Channel);
    }

    [Fact]
    public async Task ExpansionVideoBoardVotesNotesAndReactionsRespectOwnership()
    {
        await using var db=Open("videoconferencia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var (_,m,room,user,_,other)=await VideoSession(db);
        var ct=ExpansionCt;
        var update=new MeetingCommand("draw",room,"#027c75",Target:Guid.NewGuid(),Points:[0,0,1000,560],Width:4);
        await m.ChangeGuestAsync(user,update,ct);
        await m.ChangeGuestAsync(user,update,ct);
        Assert.Single((await m.GuestStageAsync(other,ct)).Board);
        await Assert.ThrowsAsync<InvalidData>(()=>m.ChangeGuestAsync(other,new("undo",room),ct));
        await Assert.ThrowsAsync<InvalidData>(()=>m.ChangeGuestAsync(user,update with {Points=[0,0,0,561]},ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>m.ChangeHostAsync(room,new("clear",room),ct));
        await m.ChangeGuestAsync(user,new("undo",room),ct);
        var notes=await m.ChangeGuestAsync(other,new("notes",room,"Versão 1"),ct);
        Assert.Empty(notes.Board);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>m.ChangeHostAsync(room,new("notes",room,"Sobrescrever"),ct));
        var stage=await m.ChangeHostAsync(room,new("poll",room,"O quê?",Choices:["Um","Dois"]),ct);
        var vote=new MeetingCommand("vote",room,"1",Target:stage.Poll!.Id);
        await m.ChangeGuestAsync(user,vote,ct);
        await m.ChangeGuestAsync(user,vote,ct);
        await Assert.ThrowsAsync<InvalidData>(()=>m.ChangeGuestAsync(user,vote with {Text="0"},ct));
        var closed=await m.ChangeHostAsync(room,new("close-poll",room,Target:vote.Target),ct);
        Assert.Equal(new[]{0,1},closed.Poll!.Counts);
        Assert.Null(closed.Poll.Choice);
        await Assert.ThrowsAsync<InvalidData>(()=>m.ChangeGuestAsync(other,vote,ct));
        await m.ChangeGuestAsync(user,new("raise",room),ct);
        await m.ChangeGuestAsync(user,new("react",room,"🎉"),ct);
        var person=(await m.HostStageAsync(room,ct)).People.Single(x=>x.Id==user.Invite);
        Assert.True(person.Hand);
        Assert.Equal("🎉",person.Emoji);
        Assert.False((await m.ChangeHostAsync(room,new("lower",room,Person:user.Invite),ct)).People.Single(x=>x.Id==user.Invite).Hand);
    }

    [Fact]
    public async Task ExpansionVideoPlaybackAndUploadsFollowTheActiveGroup()
    {
        await using var db=Open("videoconferencia");
        await using var tx=await db.Database.BeginTransactionAsync();
        var (d,m,room,user,_,_)=await VideoSession(db);
        var ct=ExpansionCt;
        await Assert.ThrowsAsync<InvalidData>(()=>m.ChangeHostAsync(room,new("link",room,"http://localhost"),ct));
        var video=await m.ChangeHostAsync(room,new("video",room,"https://example.test/movie.mp4"),ct);
        var play=new MeetingCommand("play",room,Target:video.Clip!.Id,Position:15);
        await m.ChangeHostAsync(room,play,ct);
        var playing=(await m.GuestStageAsync(user,ct)).Clip!;
        Assert.Equal(15,playing.Offset);
        Assert.True(playing.Playing);
        await Assert.ThrowsAsync<AccessDenied>(()=>m.ChangeGuestAsync(user,play,ct));
        byte[] sample=[26,69,223,163,0,0,0,0,0,0,0,0,0];
        using var stream=new MemoryStream(sample);
        var result=await m.UploadClipAsync(room,room,new("teste.webm",stream,stream.Length),new(null,0,false),ct);
        var file=result.Clip!.File!.Value;
        Assert.Equal(sample,(await m.GuestClipAsync(user,file,ct)).Content);
        await Assert.ThrowsAsync<ConcurrentEdit>(()=>m.ChangeHostAsync(room,play,ct));
        var rooms=await m.ChangeHostAsync(room,new("groups",room,Minutes:2,Choose:true,Return:true,Choices:["A","B"]),ct);
        var side=rooms.Groups[1].Id;
        await m.ChangeGuestAsync(user,new("move",room,Target:side),ct);
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestClipAsync(user,file,ct));
        await m.ChangeGuestAsync(user,new("move",side,Target:room),ct);
        Assert.Equal(file,(await m.GuestClipAsync(user,file,ct)).Id);
        await ActExpanded(d,"reunioes",room,"encerrar");
        await Assert.ThrowsAsync<MissingRecord>(()=>m.GuestClipAsync(user,file,ct));
        await Assert.ThrowsAsync<MissingRecord>(()=>m.HostClipAsync(room,file,ct));
        Assert.NotEqual(sample,(await db.ExpansionFiles.AsNoTracking().SingleAsync(f=>f.Id==file)).Content);
        var closed=await db.ExpansionRecords.AsNoTracking().SingleAsync(r=>r.Kind=="sala-"+room.ToString("N"));
        Assert.True(closed.Archived);
        Assert.Equal("{}",closed.Data);
    }
}
