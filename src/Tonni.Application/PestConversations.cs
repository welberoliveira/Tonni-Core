using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestConversationInput(Guid Operation, DateOnly? Day, TimeOnly? Time, string? Channel, string? Summary, int Version = 0);
public sealed record PestConversationList(IReadOnlyList<PestConversation> Items, bool HasNext);

public sealed partial class PestCommercial
{
    public static IReadOnlyList<string> ConversationChannels { get; } = ["Telefone", "WhatsApp", "E-mail", "Presencial", "Outro"];
    private IQueryable<PestConversation> Conversations => Local(db.PestConversations);

    public async Task<PestConversationList> ConversationsAsync(Guid opportunity, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (!await Opportunities.AnyAsync(row => row.Id == opportunity, ct)) throw new MissingRecord();
        var rows = await Conversations.AsNoTracking().Where(row => row.OpportunityId == opportunity && row.Archived.HasValue == archived)
            .OrderByDescending(row => row.Occurred).ThenBy(row => row.Id).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(opportunity, "dedet.conversa_consultar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<PestConversation> ConversationAsync(Guid opportunity, Guid id, CancellationToken ct)
    {
        Require();
        var row = await Conversations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.OpportunityId == opportunity, ct)
            ?? throw new MissingRecord();
        audit.Log(id, "dedet.conversa_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Guid> SaveConversationAsync(Guid opportunity, Guid? id, PestConversationInput input, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var source = await Opportunities.AsNoTracking().SingleOrDefaultAsync(row => row.Id == opportunity, ct) ?? throw new MissingRecord();
        if (!id.HasValue)
        {
            RequireOperation(input.Operation);
            var repeated = await Conversations.AsNoTracking().SingleOrDefaultAsync(row => row.OperationId == input.Operation, ct);
            if (repeated is not null) return repeated.OpportunityId == opportunity ? repeated.Id : throw new ConcurrentEdit();
        }
        var row = id.HasValue
            ? await Conversations.SingleOrDefaultAsync(row => row.Id == id && row.OpportunityId == opportunity, ct) ?? throw new MissingRecord()
            : new PestConversation { CompanyId = source.CompanyId, BranchId = source.BranchId, ClientUnitId = source.ClientUnitId, OpportunityId = opportunity,
                OperationId = input.Operation, Recorded = DateTimeOffset.UtcNow, ActorId = access.User.Id, ActorName = access.User.Name };
        if (id.HasValue && (row.Version != input.Version || row.Archived.HasValue)) throw new ConcurrentEdit();
        if (input.Day is not { Year: >= 2000 and <= 2100 } day || input.Time is not { } time || !ConversationChannels.Contains(input.Channel))
            throw new InvalidData("Informe data, horário e canal da conversa.");
        var occurred = ClimateAgenda.At(day, time);
        if (occurred > DateTimeOffset.UtcNow) throw new InvalidData("A conversa precisa ter ocorrido até o momento atual.");
        row.Occurred = occurred;
        row.Channel = input.Channel!;
        row.Summary = CompanyService.Text(input.Summary, "Resumo", 800, false);
        if (id.HasValue) row.Version++;
        else db.PestConversations.Add(row);
        audit.Log(row.Id, id.HasValue ? "dedet.conversa_editar" : "dedet.conversa_registrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetConversationArchivedAsync(Guid opportunity, Guid id, bool archived, int version, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await Conversations.SingleOrDefaultAsync(row => row.Id == id && row.OpportunityId == opportunity, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Archived.HasValue == archived) return;
        row.Archived = archived ? DateTimeOffset.UtcNow : null;
        row.Version++;
        audit.Log(row.Id, archived ? "dedet.conversa_arquivar" : "dedet.conversa_restaurar");
        await db.SaveChangesAsync(ct);
    }
}
