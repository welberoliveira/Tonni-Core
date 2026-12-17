using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarProjectItem(string Code, string Category, string Name, decimal Quantity);
public sealed record SolarProjectScope(Guid Proposal, string ProposalCode, int Revision, Guid Order, string OrderCode, string Client, string Unit,
    SolarStageSizing Sizing, SolarStageLayout Layout, DateOnly AcceptedOn, IReadOnlyList<SolarProjectItem> Items);
public sealed record SolarProjectInput(Guid Operation, Guid Acceptance, string? Title, Guid Responsible, DateOnly? Start, DateOnly? Due,
    string? Tasks, int Version = 0);
public sealed record SolarProjectPlan(string Title, Guid ResponsibleId, string Responsible, DateOnly Start, DateOnly Due, IReadOnlyList<string> Tasks,
    SolarProjectScope Scope);
public sealed record SolarProjectView(Guid Id, Guid Acceptance, ushort Number, int Version, string Stage, bool Registered, bool CanEdit, SolarProjectPlan Plan)
{
    public string Code => RecordCode.Format(Number, "PF");
}
public sealed record SolarStageProject(Guid Id, string Code, Guid ResponsibleId, string Responsible, DateOnly Due, string ProposalCode, int Revision, bool Registered)
{
    public string Reference => $"{Code} · {ProposalCode} revisão {Revision}";
}

public sealed partial class SolarEngineering
{
    private IQueryable<SolarProject> Projects => Within(db.SolarProjects);
    private sealed class ProjectRow
    {
        public required SolarProject Record { get; init; }
        public bool Archived { get; init; }
        public bool Closed { get; init; }
        public bool Pending { get; init; }
        public bool Installed { get; init; }
        public bool Connected { get; init; }
        public bool Delivered { get; init; }
    }

    private IQueryable<ProjectRow> ProjectRows() =>
        from row in Projects.AsNoTracking()
        join order in VisibleOrders on row.OrderId equals order.Id
        select new ProjectRow
        {
            Record = row, Archived = order.Archived, Closed = order.Closed != null,
            Pending = db.WorkApprovals.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == row.OrderId && item.Approved == null),
            Installed = db.WorkEvents.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == row.OrderId
                && item.Stage == "instalacao" && !item.Held),
            Connected = db.WorkEvents.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == row.OrderId
                && item.Stage == ConnectionStage && !item.Held),
            Delivered = db.WorkEvents.Any(item => item.CompanyId == Company && item.BranchId == Branch && item.OrderId == row.OrderId
                && item.Stage == "entrega" && !item.Held)
        };

    private static SolarProjectView View(ProjectRow found)
    {
        var row = found.Record;
        var registered = row.RegisteredEventId.HasValue;
        var stage = found.Archived ? "Arquivado" : found.Delivered ? "Entregue" : found.Closed ? "Concluído"
            : found.Connected ? DeliveryTitle : found.Installed ? "Homologação" : registered ? "Instalação" : "Projeto";
        return new(row.Id, row.AcceptanceId, row.Number, row.Version, stage, registered,
            !registered && !found.Archived && !found.Closed && !found.Pending,
            new(row.Title, row.ResponsibleId, row.Responsible, row.Start, row.Due,
                JsonSerializer.Deserialize<string[]>(row.Tasks)!, ReadProjectScope(row.Scope)));
    }

    internal static SolarProjectScope ReadProjectScope(string json) => JsonSerializer.Deserialize<SolarProjectScope>(json)!;

    public async Task<SolarProjectView> ReadProjectAsync(Guid id, CancellationToken ct)
    {
        Require();
        return View(await ProjectRows().SingleOrDefaultAsync(row => row.Record.Id == id, ct) ?? throw new MissingRecord());
    }

    public async Task<SolarPage<SolarProjectView>> ListProjectsAsync(Guid? order, string? search, bool archived, int page, CancellationToken ct)
    {
        Require();
        if (order.HasValue && !await VisibleOrders.AnyAsync(row => row.Id == order, ct)) throw new MissingRecord();
        var rows = ProjectRows().Where(row => row.Archived == archived);
        if (order.HasValue) rows = rows.Where(row => row.Record.OrderId == order);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, "PF");
            rows = rows.Where(row => row.Record.Number == code || row.Record.Title.Contains(term) || row.Record.Responsible.Contains(term));
        }
        var result = await PageAsync(rows.OrderByDescending(row => row.Record.Number), page, ct);
        return new(result.Rows.Select(View).ToArray(), result.More);
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> ProjectChoicesAsync(CancellationToken ct)
    {
        RequireComparison();
        var rows = await AcceptanceRows().Where(row => row.Confirmed && row.Current && row.Project == null
                && VisibleOrders.Any(order => order.Id == row.Order && !order.Archived && order.Closed == null))
            .OrderByDescending(row => row.Number).ToListAsync(ct);
        return rows.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "AC")} · " +
            $"{RecordCode.Format(row.ProposalNumber, "PS")} revisão {row.RevisionNumber} · {ReadProposalSnapshot(row.ProposalSnapshot).Basis.Client}")).ToArray();
    }

    public async Task<SolarProjectScope> ProjectScopeAsync(Guid acceptance, CancellationToken ct)
    {
        RequireComparison();
        var origin = await ReadAcceptanceAsync(acceptance, ct);
        if (!origin.Confirmed || !origin.Current) throw new InvalidData("Confirme o aceite da proposta vigente antes de abrir o projeto.");
        var offer = await ReadProposalAsync(origin.Revision, ct);
        if (!offer.Accepted.HasValue) throw new InvalidData("O aceite ainda não foi registrado na operação.");
        var info = offer.Snapshot;
        return new(offer.Id, offer.Code, offer.Number, origin.Order, origin.OrderCode, info.Basis.Client, info.Basis.Unit,
            info.Basis.Sizing, info.Basis.Layout, origin.Day, info.Items.Select(item => new SolarProjectItem(item.Code, item.Category, item.Name, item.Quantity)).ToArray());
    }

    private static SolarProjectInput ProjectInputs(Guid? id, SolarProjectInput input)
    {
        if (input.Start is not { Year: >= 2000 and <= 2100 } || input.Due is not { Year: >= 2000 and <= 2100 } || input.Due < input.Start)
            throw new InvalidData("Informe o período do projeto, com início até a previsão de entrega.");
        if (input.Responsible == Guid.Empty) throw new InvalidData("Escolha um responsável técnico.");
        return input with { Operation = Key(id ?? input.Operation), Title = CompanyService.Text(input.Title, "Nome do projeto", 120),
            Tasks = CompanyService.Text(input.Tasks, "Tarefas previstas", 4000, false) };
    }

    private async Task<(SolarProjectPlan Plan, WorkView Order)> PlanProjectAsync(Guid? id, SolarProjectInput input, CancellationToken ct)
    {
        SolarProjectScope scope;
        if (id.HasValue)
        {
            var found = await ReadProjectAsync(id.Value, ct);
            CheckVersion(found.Version, input.Version);
            if (!found.CanEdit || found.Acceptance != input.Acceptance)
                throw new InvalidData("Edite um projeto em preparação mantendo o aceite de origem.");
            scope = found.Plan.Scope;
        }
        else scope = await ProjectScopeAsync(input.Acceptance, ct);
        var order = await work.GetAsync(scope.Order, false, ct);
        if (order.Next?.Key != "projetos" || !order.CanAdvance)
            throw new InvalidData("A operação precisa aguardar o registro do projeto técnico.");
        if (input.Start < scope.AcceptedOn) throw new InvalidData("O início do projeto deve ser igual ou posterior à data do aceite.");
        if (!Manage && order.Order.AssignedId != input.Responsible) throw new AccessDenied();
        await work.ValidateAssignmentAsync(input.Responsible, ct);
        var responsible = await db.Accounts.AsNoTracking().Where(row => row.Id == input.Responsible).Select(row => row.Name).SingleAsync(ct);
        var tasks = input.Tasks!.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tasks.Length > 20 || tasks.Any(line => line.Length > 180))
            throw new InvalidData("Informe até 20 tarefas, uma por linha, com até 180 caracteres cada.");
        return (new(input.Title!, input.Responsible, responsible, input.Start!.Value, input.Due!.Value, tasks, scope), order);
    }

    public async Task<SolarProjectPlan> PreviewProjectAsync(Guid? id, SolarProjectInput input, CancellationToken ct)
    {
        Require();
        return (await PlanProjectAsync(id, ProjectInputs(id, input), ct)).Plan;
    }

    public async Task<Guid> SaveProjectAsync(Guid? id, SolarProjectInput input, CancellationToken ct)
    {
        Require();
        if (!id.HasValue) RequireComparison();
        await LockAsync(ct);
        var clean = ProjectInputs(id, input);
        var hash = Fingerprint(clean);
        var found = await ProjectRows().SingleOrDefaultAsync(row => row.Record.Id == clean.Operation, ct);
        if (id.HasValue && found is null) throw new MissingRecord();
        if (found is not null && !id.HasValue) return Replay(found.Record.Id, hash, found.Record.CreateHash);
        if (!id.HasValue && (await ReadAcceptanceAsync(clean.Acceptance, ct)).Project is not null)
            throw new ConcurrentEdit("Este aceite já está vinculado a um projeto.");
        var (plan, order) = await PlanProjectAsync(id, clean, ct);
        var row = found is null ? new SolarProject { Id = clean.Operation, CompanyId = Company, BranchId = Branch, OrderId = plan.Scope.Order,
            AcceptanceId = clean.Acceptance, Scope = JsonSerializer.Serialize(plan.Scope), CreateHash = hash }
            : await Projects.SingleAsync(item => item.Id == clean.Operation, ct);
        if (found is null) db.SolarProjects.Add(row);
        else row.Version++;
        row.Title = plan.Title;
        row.Responsible = plan.Responsible;
        row.ResponsibleId = plan.ResponsibleId;
        row.Start = plan.Start;
        row.Due = plan.Due;
        row.Tasks = JsonSerializer.Serialize(plan.Tasks);
        audit.Log(row.Id, id.HasValue ? "solar.projeto_editar" : "solar.aceite_converter");
        if (order.Order.AssignedId != plan.ResponsibleId || order.Order.Due != WorkService.DueAt(plan.Due))
            await work.EditAsync(order.Order.Id, new(order.Order.Title, order.Order.ClientUnitId, plan.ResponsibleId, plan.Due, order.Order.Version),
                ct, throughSolarProject: true);
        else await db.SaveChangesAsync(ct);
        return row.Id;
    }
}
