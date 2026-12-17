using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ApprovalDecision(int Version, bool Approve, string? Note);
public sealed record ApprovalQueueItem(Guid Order, string Title, string Stage, string Requester, DateTimeOffset Requested);
public sealed record ApprovalStatus(Guid Id, string Stage, string Title, string[] Rules, bool Headquarters, bool? Approved, string Requester,
    DateTimeOffset Requested, string? Reviewer, DateTimeOffset? Decided, string? Note, bool CanDecide, string? Values, string? Evidence)
{
    public bool Pending => Approved is null;
}

public sealed partial class WorkService
{
    private IQueryable<WorkApproval> ApprovalRows(Guid id) => db.WorkApprovals.Where(item => item.CompanyId == access.CompanyId
        && item.BranchId == access.BranchId && item.OrderId == id);

    internal Task<bool> HasPendingApprovalAsync(Guid id, CancellationToken ct) => ApprovalRows(id).AnyAsync(item => item.Approved == null, ct);

    private bool CanDecide(WorkApproval item, Stage stage, bool belongsToPmoc) => access.Unit.Administrator && item.RequesterId != access.User.Id
        && (product.Slug != "climatizacao" || (stage.Key == "ordens" && belongsToPmoc
            ? ClimatePermissions.CanApprovePmoc(access.Unit) : ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit)))
        && (!item.Headquarters || access.CanManageCompany) && CanViewStage(access.Unit, stage) && !FinancialStepReadOnly(stage);

    private Task<bool> IsPmocApprovalAsync(Guid id, CancellationToken ct) =>
        ClimateReport.PmocOrderIds(db, access.CompanyId, access.BranchId).AnyAsync(order => order == id, ct);

    public async Task<IReadOnlyList<ApprovalQueueItem>> ApprovalQueueAsync(int offset, int count, CancellationToken ct)
    {
        access.RequireAdmin();
        var orders = Visible().AsNoTracking();
        var allowed = (await LayoutsAsync(ct)).Values.SelectMany(layout => layout).Where(stage => CanViewStage(access.Unit, stage))
            .Select(stage => stage.Key).Distinct().ToArray();
        if (allowed.Length == 0) return [];
        var mayReviewHeadquarters = access.CanManageCompany;
        var requests = db.WorkApprovals.AsNoTracking();
        if (product.Slug == "climatizacao")
        {
            var mayEdit = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersEdit);
            var mayApprovePmoc = ClimatePermissions.CanApprovePmoc(access.Unit);
            if (!mayEdit && !mayApprovePmoc) return [];
            if (mayEdit != mayApprovePmoc)
            {
                var eligible = ClimateReport.PmocOrderIds(db, access.CompanyId, access.BranchId);
                requests = requests.Where(request => (request.Stage == "ordens" && eligible.Contains(request.OrderId)) == mayApprovePmoc);
            }
        }
        return await (from request in requests
            join order in orders on request.OrderId equals order.Id
            where request.CompanyId == access.CompanyId && request.BranchId == access.BranchId && request.Approved == null
                && request.RequesterId != access.User.Id && allowed.Contains(request.Stage) && (mayReviewHeadquarters || !request.Headquarters)
            orderby request.Requested, request.Id
            select new ApprovalQueueItem(order.Id, order.Title, request.Title, request.Requester, request.Requested))
            .Skip(offset).Take(count).ToListAsync(ct);
    }

    private async Task<IReadOnlyList<ApprovalStatus>> ReadApprovalsAsync(WorkOrder order, Stage[] layout, CancellationToken ct)
    {
        var stages = layout.Where(stage => CanViewStage(access.Unit, stage)).ToDictionary(stage => stage.Key);
        var allowed = stages.Keys.ToArray();
        if (allowed.Length == 0) return [];
        var rows = await ApprovalRows(order.Id).AsNoTracking().Where(item => allowed.Contains(item.Stage))
            .OrderByDescending(item => item.Requested).ThenBy(item => item.Id).ToListAsync(ct);
        var belongsToPmoc = product.Slug == "climatizacao" && rows.Any(item => item.Stage == "ordens" && item.Approved is null)
            && await IsPmocApprovalAsync(order.Id, ct);
        return rows.Select(item => new ApprovalStatus(item.Id, item.Stage, item.Title, JsonSerializer.Deserialize<string[]>(item.Rules) ?? [],
            item.Headquarters, item.Approved, item.Requester, item.Requested, item.Reviewer, item.Decided, item.Note,
            item.Approved is null && CanDecide(item, stages[item.Stage], belongsToPmoc), item.Approved is null ? item.Values : null,
            item.Approved is null ? HideStageFiles(item.Evidence) : null)).ToArray();
    }

    private async Task<WorkResult> RequestApprovalAsync(WorkOrder order, Stage stage, Guid operation, Dictionary<string, string> values,
        string? evidence, IReadOnlyList<ApprovalRule> rules, CancellationToken ct)
    {
        order.Version++;
        db.WorkApprovals.Add(new WorkApproval { CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id,
            OperationId = operation, RequesterId = access.User.Id, Requester = access.User.Name, Requested = DateTimeOffset.UtcNow,
            RequestVersion = order.Version, StageIndex = order.Step, Stage = stage.Key, Title = stage.Title,
            Headquarters = rules.Any(rule => rule.Approver == ApprovalPolicies.HeadquartersAdministrator),
            Rules = JsonSerializer.Serialize(rules.Select(rule => rule.Name), Json), Values = JsonSerializer.Serialize(values, Json),
            Evidence = string.IsNullOrEmpty(evidence) || evidence == "{}" ? null : evidence });
        security.Log(order.Id, "ordem.aprovacao_solicitar");
        await SaveOperationAsync(ct);
        return new WorkResult(order.Id, order.Version, order.Step, false, false, true);
    }

    public async Task<WorkResult> DecideApprovalAsync(Guid id, Guid approvalId, ApprovalDecision input, CancellationToken ct)
    {
        if (product.Slug is "dedetizacao" or "agua-e-gas" or "extintores" or "energia-solar" or "locacao" or "climatizacao" or "seguranca")
        {
            access.Require(Permission.Operations);
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        }
        var order = await Visible().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        var row = await ApprovalRows(id).SingleOrDefaultAsync(item => item.Id == approvalId, ct) ?? throw new MissingRecord();
        var rules = ReadRules(await SettingsAsync(order.WorkflowVersion, ct));
        var layout = WorkflowStages.Layout(product, rules);
        var registeredStage = layout.FirstOrDefault(stage => stage.Key == row.Stage) ?? throw new MissingRecord();
        var belongsToPmoc = product.Slug == "climatizacao" && row.Stage == "ordens" && await IsPmocApprovalAsync(id, ct);
        if (!CanDecide(row, registeredStage, belongsToPmoc)) throw new AccessDenied();
        var note = CompanyService.Text(input.Note, "Justificativa", 500, !input.Approve);
        if (row.Approved.HasValue)
        {
            if (row.ReviewerId == access.User.Id && row.Approved == input.Approve && row.Note == note)
            {
                var wasHeld = input.Approve && await Events(id, layout: layout).AnyAsync(item => item.OperationId == row.Id && item.Held, ct);
                return new WorkResult(id, row.DecisionVersion!.Value, row.ResultStep!.Value, row.Completed, true, Held: wasHeld);
            }
            throw new ConcurrentEdit("Esta solicitação já foi decidida.");
        }
        if (order.Version != input.Version || order.Step != row.StageIndex || order.Archived || order.Closed.HasValue) throw new ConcurrentEdit();
        var held = false;
        if (input.Approve)
        {
            if (order.Step >= layout.Length) throw new ConcurrentEdit();
            var stage = PestInventory.DescribeApplication(EffectiveStage(RequestedStage(layout, order.Step, row.Stage), rules), order);
            var values = Parse(row.Values);
            if (product.Slug == "dedetizacao" && stage.Key is "visitas" or "retornos")
                await PestVisits.UseScheduleAsync(db, order, stage.Key, values.ToDictionary(item => item.Key, item => (string?)item.Value), ct);
            if (product.Slug == "dedetizacao" && stage.Key is "oportunidades" or "orcamentos" or "contratos")
                await PestCommercial.UseQuoteAsync(db, order, stage, values.ToDictionary(item => item.Key, item => (string?)item.Value), ct);
            held = await ApplyStageAsync(order, layout, stage, rules.GetValueOrDefault(stage.Key)?.Transition,
                row.Id, row.RequesterId, values, row.Evidence, ct);
        }
        else order.Version++;
        row.Approved = input.Approve;
        row.DecisionVersion = order.Version;
        row.ResultStep = order.Step;
        row.Completed = order.Closed.HasValue;
        row.ReviewerId = access.User.Id;
        row.Reviewer = access.User.Name;
        row.Note = note;
        row.Decided = DateTimeOffset.UtcNow;
        row.Values = "{}";
        row.Evidence = null;
        security.Log(id, input.Approve ? "ordem.aprovacao_aprovar" : "ordem.aprovacao_devolver");
        await SaveOperationAsync(ct);
        return new WorkResult(id, order.Version, order.Step, order.Closed.HasValue, false, Held: held);
    }
}
