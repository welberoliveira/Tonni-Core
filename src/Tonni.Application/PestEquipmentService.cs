using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestEquipmentInput(Guid Operation, string? Identification, string? Kind, Guid? Responsible, DateOnly? NextReview,
    string? Notes, int Version = 0, Guid? Order = null);
public sealed record PestEquipmentReviewInput(Guid Operation, int Version, DateOnly Day, DateOnly? NextReview, bool Ready, string? Notes);
public sealed record PestEquipmentIssueInput(Guid Operation, Guid Equipment);
public sealed record PestEquipmentReturnInput(Guid Operation, bool Block, string? Notes);
public sealed record PestEquipmentRow(PestEquipment Record, string Responsible, bool Issued)
{
    public string Code => RecordCode.Format(Record.Number, PestEquipmentService.Prefix);
    public string Status => !Record.Active ? PestEquipmentService.Archived : Issued ? PestEquipmentService.InUse
        : !Record.Ready ? PestEquipmentService.Blocked : Record.NextReview < PestMonitoring.Today ? PestEquipmentService.Overdue : PestEquipmentService.Available;
}
public sealed record PestEquipmentDetail(PestEquipmentRow Item, IReadOnlyList<PestEquipmentReview> Reviews, IReadOnlyList<PestEquipmentUse> History);
public sealed record PestEquipmentPage(IReadOnlyList<PestEquipmentRow> Items, bool HasNext);
public sealed record PestEquipmentOrder(Guid Id, string Number, string Title, Guid? Technician, bool MayIssue,
    IReadOnlyList<PestEquipmentUse> Uses, IReadOnlyList<PestEquipmentRow> Choices);

public sealed class PestEquipmentService(TonniDb db, Access access, AccessService audit, Product product, PestVisits visits)
{
    public const string Equipment = "Equipamento";
    public const string Ppe = "EPI";
    public const string Prefix = "EQ";
    public const string Available = "Disponível";
    public const string InUse = "Em uso";
    public const string Blocked = "Bloqueado";
    public const string Overdue = "Revisão vencida";
    public const string Archived = "Arquivado";
    public const int PageSize = 25;
    public static IReadOnlyList<string> Kinds { get; } = [Equipment, Ppe];
    public static IReadOnlyList<string> States { get; } = [Available, InUse, Blocked, Overdue, Archived];
    public bool MayManage => access.Unit.Administrator;

    public void Require(bool manage = false)
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (manage) access.RequireAdmin();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<PestEquipment> Items => Local(db.PestEquipment);
    private IQueryable<PestEquipmentUse> Uses => Local(db.PestEquipmentUses);
    private IQueryable<PestEquipmentReview> Reviews => Local(db.PestEquipmentReviews);
    private IQueryable<WorkOrder> Orders => Local(db.Orders).AsNoTracking().Where(row => MayManage || row.AssignedId == access.User.Id);
    private IQueryable<PestEquipmentUse> VisibleUses => Uses.AsNoTracking().Where(row => Orders.Any(order => order.Id == row.OrderId));
    private IQueryable<PestEquipment> Visible => Items.AsNoTracking().Where(row => MayManage || row.ResponsibleId == access.User.Id
        || VisibleUses.Any(use => use.EquipmentId == row.Id));

    public Task<PestChoice[]> TechniciansAsync(CancellationToken ct)
    {
        Require();
        return visits.TechniciansAsync(ct);
    }

    public async Task<PestEquipmentPage> ListAsync(string? search, string? kind, string? status, Guid? responsible, int page, CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(kind) && !Kinds.Contains(kind)) throw new InvalidData("Selecione um tipo de equipamento.");
        var today = PestMonitoring.Today;
        var rows = Visible;
        if (!string.IsNullOrEmpty(kind)) rows = rows.Where(row => row.Kind == kind);
        if (responsible.HasValue) rows = rows.Where(row => row.ResponsibleId == responsible);
        var result = from row in rows join person in db.Accounts on row.ResponsibleId equals person.Id
                     select new { row, person.Name, Issued = Uses.Any(use => use.EquipmentId == row.Id && use.ReturnedAt == null) };
        result = status switch
        {
            null or "" => result.Where(item => item.row.Active),
            Available => result.Where(item => item.row.Active && !item.Issued && item.row.Ready && (item.row.NextReview == null || item.row.NextReview >= today)),
            InUse => result.Where(item => item.row.Active && item.Issued),
            Blocked => result.Where(item => item.row.Active && !item.Issued && !item.row.Ready),
            Overdue => result.Where(item => item.row.Active && !item.Issued && item.row.Ready && item.row.NextReview < today),
            Archived => result.Where(item => !item.row.Active),
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            result = result.Where(item => item.row.Number == code || item.row.Identification.Contains(term) || item.Name.Contains(term));
        }
        var matches = await result.OrderBy(item => item.row.Identification).ThenBy(item => item.row.Number)
            .Skip((Math.Clamp(page, 1, 3000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        return new(matches.Take(PageSize).Select(item => new PestEquipmentRow(item.row, item.Name, item.Issued)).ToArray(), matches.Length > PageSize);
    }

    public async Task<PestEquipmentDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await (from item in Visible join person in db.Accounts on item.ResponsibleId equals person.Id
                         where item.Id == id select new PestEquipmentRow(item, person.Name,
                             Uses.Any(use => use.EquipmentId == item.Id && use.ReturnedAt == null))).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var reviews = await Reviews.AsNoTracking().Where(item => item.EquipmentId == id).OrderByDescending(item => item.ReviewedOn)
            .ThenByDescending(item => item.Created).ToArrayAsync(ct);
        var history = await VisibleUses.Where(item => item.EquipmentId == id).OrderByDescending(item => item.IssuedAt).ToArrayAsync(ct);
        return new(row, reviews, history);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestEquipmentInput input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        if (id.HasValue && input.Order.HasValue) throw new InvalidData("A edição mantém os vínculos já registrados.");
        var order = input.Order is Guid orderId ? await FindOrderAsync(orderId, ct) : null;
        if (!id.HasValue)
        {
            ValidateOperation(input.Operation);
            if (await Items.Where(item => item.OperationId == input.Operation).Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct) is Guid replay)
            {
                var use = await Uses.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Operation, ct);
                if (use?.OrderId != input.Order || use is not null && (use.EquipmentId != replay || use.IssuerId != access.User.Id))
                    throw new ConcurrentEdit("Identificador de cadastro já utilizado.");
                return replay;
            }
        }
        if (!Kinds.Contains(input.Kind) || input.Responsible is not Guid person || !ValidDay(input.NextReview))
            throw new InvalidData("Confira o tipo, o responsável e a próxima revisão.");
        var people = await TechniciansAsync(ct);
        if (people.All(item => item.Id != person)) throw new InvalidData("Escolha um responsável habilitado nesta filial.");
        var name = CompanyService.Text(input.Identification, "Identificação", 120);
        var notes = CompanyService.Text(input.Notes, "Observações", 1500, false);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new PestEquipment
            { CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = input.Operation, Kind = input.Kind! };
        if (id.HasValue)
        {
            if (input.Version != row.Version) throw new ConcurrentEdit();
            if (!row.Active || row.Kind != input.Kind) throw new InvalidData("Restaure o item antes de editar. O tipo é definido no cadastro.");
            if (row.ResponsibleId != person) await RequireFreeAsync(row.Id, ct);
            if (row.NextReview < PestMonitoring.Today && (input.NextReview is null || input.NextReview > row.NextReview))
                throw new InvalidData("Registre uma revisão para atualizar o prazo vencido.");
        }
        if (await Items.AnyAsync(item => item.Id != row.Id && item.Kind == row.Kind && item.Identification == name, ct))
            throw new InvalidData("Já existe um item desse tipo com esta identificação.");
        row.Identification = name;
        row.ResponsibleId = person;
        row.Notes = notes;
        row.NextReview = input.NextReview;
        if (id.HasValue) row.Version++;
        else
        {
            var previous = await Items.MaxAsync(item => (int?)item.Number, ct) ?? 0;
            if (previous >= ushort.MaxValue) throw new InvalidData("A sequência de equipamentos da filial atingiu o limite.");
            row.Number = (ushort)(previous + 1);
            db.PestEquipment.Add(row);
            if (order is not null) await AddIssueAsync(order, row, input.Operation, ct);
        }
        audit.Log(row.Id, id.HasValue ? "dedet.equipamento_editar" : "dedet.equipamento_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, PestActivation input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        var row = await FindAsync(id, ct);
        if (row.Version != input.Version) throw new ConcurrentEdit();
        if (row.Active == input.Active) return;
        if (!input.Active) await RequireFreeAsync(id, ct);
        row.Active = input.Active;
        row.Version++;
        audit.Log(id, "dedet.equipamento_situacao", detail: row.Active ? "Restaurado" : Archived);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> ReviewAsync(Guid id, PestEquipmentReviewInput input, CancellationToken ct)
    {
        await LockAsync(true, ct);
        ValidateOperation(input.Operation);
        var row = await FindAsync(id, ct);
        var notes = CompanyService.Text(input.Notes, "Observações da revisão", 800, !input.Ready);
        if (await Reviews.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Operation, ct) is { } replay)
        {
            if (replay.EquipmentId != id || replay.ActorId != access.User.Id || replay.ReviewedOn != input.Day || replay.Ready != input.Ready
                || replay.NextReview != input.NextReview || replay.Notes != notes) throw new ConcurrentEdit("Identificador de revisão já utilizado.");
            return replay.Id;
        }
        if (!row.Active || row.Version != input.Version) throw new ConcurrentEdit();
        if (!ValidDay(input.Day) || input.Day > PestMonitoring.Today || !ValidDay(input.NextReview) || input.NextReview <= input.Day)
            throw new InvalidData("Confira a data da revisão e o próximo vencimento.");
        if (await Reviews.AnyAsync(item => item.EquipmentId == id && item.ReviewedOn > input.Day, ct))
            throw new InvalidData("Registre a revisão com data igual ou posterior à última revisão do equipamento.");
        db.PestEquipmentReviews.Add(new() { Id = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId, EquipmentId = id,
            ActorId = access.User.Id, Actor = access.User.Name, ReviewedOn = input.Day, NextReview = input.NextReview, Ready = input.Ready,
            Notes = notes, Created = DateTimeOffset.UtcNow });
        row.Ready = input.Ready;
        row.NextReview = input.NextReview;
        row.Version++;
        audit.Log(id, "dedet.equipamento_revisar", detail: input.Ready ? "Apto" : Blocked);
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    public async Task<PestEquipmentOrder> OrderAsync(Guid orderId, string? search, CancellationToken ct)
    {
        Require();
        var order = await FindOrderAsync(orderId, ct);
        var uses = await VisibleUses.Where(item => item.OrderId == orderId).OrderByDescending(item => item.IssuedAt).ToArrayAsync(ct);
        var mayIssue = CanIssue(order);
        var choices = mayIssue ? await ListAsync(search, null, Available, MayManage ? null : access.User.Id, 1, ct) : null;
        return new(order.Id, order.Number, order.Title, order.AssignedId, mayIssue, uses, choices?.Items ?? []);
    }

    public async Task<Guid> IssueAsync(Guid orderId, PestEquipmentIssueInput input, CancellationToken ct)
    {
        await LockAsync(false, ct);
        ValidateOperation(input.Operation);
        var order = await FindOrderAsync(orderId, ct);
        if (await Uses.AsNoTracking().SingleOrDefaultAsync(item => item.Id == input.Operation, ct) is { } replay)
        {
            if (replay.OrderId != orderId || replay.EquipmentId != input.Equipment || replay.IssuerId != access.User.Id)
                throw new ConcurrentEdit("Identificador de retirada já utilizado.");
            return replay.Id;
        }
        var row = await Visible.SingleOrDefaultAsync(item => item.Id == input.Equipment, ct) ?? throw new MissingRecord();
        await AddIssueAsync(order, row, input.Operation, ct);
        await db.SaveChangesAsync(ct);
        return input.Operation;
    }

    private async Task AddIssueAsync(WorkOrder order, PestEquipment item, Guid operation, CancellationToken ct)
    {
        if (!CanIssue(order) || order.AssignedId is not Guid technician)
            throw new InvalidData("A retirada exige uma ordem aberta e atribuída nesta filial.");
        if (!MayManage && item.ResponsibleId != access.User.Id) throw new AccessDenied();
        if (!item.Active || !item.Ready || item.NextReview < PestMonitoring.Today)
            throw new InvalidData("O item deve estar ativo, apto e com a revisão em dia.");
        if (await Uses.AnyAsync(row => row.EquipmentId == item.Id && row.ReturnedAt == null, ct))
            throw new ConcurrentEdit("O item está em uso em uma ordem. Registre a devolução para liberá-lo.");
        var assignee = (await TechniciansAsync(ct)).SingleOrDefault(row => row.Id == technician)
            ?? throw new InvalidData("O técnico da ordem precisa estar habilitado na filial.");
        db.PestEquipmentUses.Add(new() { Id = operation, CompanyId = access.CompanyId, BranchId = access.BranchId, EquipmentId = item.Id,
            OrderId = order.Id, Equipment = item.Identification, Kind = item.Kind, EquipmentNumber = item.Number, OrderNumber = order.SequenceNumber,
            Technician = assignee.Name, AccountId = technician, IssuerId = access.User.Id, Issuer = access.User.Name, IssuedAt = DateTimeOffset.UtcNow });
        audit.Log(item.Id, "dedet.equipamento_retirar", detail: order.Number);
    }

    public async Task ReturnAsync(Guid orderId, Guid useId, PestEquipmentReturnInput input, CancellationToken ct)
    {
        await LockAsync(false, ct);
        ValidateOperation(input.Operation);
        var order = await FindOrderAsync(orderId, ct);
        var use = await Uses.SingleOrDefaultAsync(item => item.Id == useId && item.OrderId == order.Id, ct) ?? throw new MissingRecord();
        var notes = CompanyService.Text(input.Notes, "Observações da devolução", 800, input.Block);
        if (!MayManage && use.AccountId != access.User.Id) throw new AccessDenied();
        if (use.ReturnOperationId == input.Operation && use.ReturnedById == access.User.Id && use.ReturnBlocked == input.Block
            && use.ReturnNotes == notes) return;
        if (use.ReturnedAt.HasValue || await Uses.AnyAsync(item => item.ReturnOperationId == input.Operation, ct))
            throw new ConcurrentEdit("A devolução já foi registrada ou o identificador está em uso.");
        use.ReturnedAt = DateTimeOffset.UtcNow;
        use.ReturnedBy = access.User.Name;
        use.ReturnedById = access.User.Id;
        use.ReturnOperationId = input.Operation;
        use.ReturnNotes = notes;
        use.ReturnBlocked = input.Block;
        if (input.Block)
        {
            var item = await FindAsync(use.EquipmentId, ct);
            item.Ready = false;
            item.Version++;
        }
        audit.Log(use.EquipmentId, "dedet.equipamento_devolver", detail: order.Number);
        await db.SaveChangesAsync(ct);
    }

    public static Task<bool> HasOutstandingAsync(TonniDb db, Guid company, Guid branch, Guid? order, CancellationToken ct) =>
        db.PestEquipmentUses.AnyAsync(item => item.CompanyId == company && item.BranchId == branch && (!order.HasValue || item.OrderId == order)
            && item.ReturnedAt == null, ct);

    private bool CanIssue(WorkOrder order) => !order.Archived && !order.Closed.HasValue && order.AssignedId.HasValue;
    private async Task<WorkOrder> FindOrderAsync(Guid id, CancellationToken ct) => await Orders.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<PestEquipment> FindAsync(Guid id, CancellationToken ct) => await Items.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private static bool ValidDay(DateOnly? value) => value is null or { Year: >= 2000 and <= 2100 };

    private async Task RequireFreeAsync(Guid id, CancellationToken ct)
    {
        if (await Uses.AnyAsync(item => item.EquipmentId == id && item.ReturnedAt == null, ct))
            throw new InvalidData("Registre a devolução do item antes de arquivar ou transferir a responsabilidade.");
    }

    private static void ValidateOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio para registrar a operação.");
    }

    private async Task LockAsync(bool manage, CancellationToken ct)
    {
        Require(manage);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
