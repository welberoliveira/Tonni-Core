using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateWarrantyPolicyInput(Guid Operation, string? Kind, int Days, string? Conditions, bool Enabled, int Version = 0);
public sealed record ClimateWarrantyNotice(DateOnly CheckDay, DateOnly EndsOn, Guid? Warranty, string? Code);
public sealed record ClimateWarrantyContext(Guid? IssuedTerm, ClimateWarrantyNotice? Prior);

public sealed partial class ClimateAftercare
{
    public async Task<IReadOnlyList<ClimateWarrantyPolicy>> PoliciesAsync(CancellationToken ct)
    {
        Require(true);
        return await Scope(db.ClimateWarrantyPolicies).AsNoTracking().OrderBy(row => row.Kind).ToArrayAsync(ct);
    }

    public async Task<ClimateWarrantyPolicy> PolicyAsync(Guid id, CancellationToken ct)
    {
        Require(true);
        return await Scope(db.ClimateWarrantyPolicies).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new MissingRecord();
    }

    public async Task<Guid> SavePolicyAsync(Guid? id, ClimateWarrantyPolicyInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        if (input.Kind is not { } kind || !ClimateAgenda.Kinds.Contains(kind) || input.Days is < 1 or > 3650)
            throw new InvalidData("Selecione um tipo de visita e informe de 1 a 3650 dias.");
        var conditions = CompanyService.Text(input.Conditions, "Condições da garantia", 2000);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o envio da regra.");
        var rows = Scope(db.ClimateWarrantyPolicies);
        var row = await rows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id is null && row is not null)
        {
            if (row.Kind == kind && row.Days == input.Days && row.Conditions == conditions && row.Enabled == input.Enabled) return row.Id;
            throw new ConcurrentEdit("Identificador de cadastro já usado.");
        }
        if (id.HasValue && row is null) throw new MissingRecord();
        if (row is null)
        {
            if (await rows.AnyAsync(item => item.Kind == kind, ct)) throw new ConcurrentEdit("Edite a regra já cadastrada para este tipo de visita.");
            row = new ClimateWarrantyPolicy { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = kind };
            db.ClimateWarrantyPolicies.Add(row);
        }
        else
        {
            if (row.Version != input.Version) throw new ConcurrentEdit();
            if (row.Kind != kind) throw new InvalidData("O tipo é definido no cadastro da regra.");
            row.Version++;
        }
        row.Days = input.Days;
        row.Conditions = conditions;
        row.Enabled = input.Enabled;
        audit.Log(row.Id, id.HasValue ? "clima.garantia_regra_editar" : "clima.garantia_regra_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    // The caller holds the branch lock and saves the execution and generated warranty number in the same transaction.
    internal async Task<ClimateWarranty?> PrepareAutomaticAsync(WorkOrder order, WorkEvent closing, CancellationToken ct)
    {
        var recorded = await ClimateVisitRegistration.ForOrderAsync(db, order, ct);
        var kind = recorded?.Kind ?? (await ClimateAgenda.ForOrderAsync(db, order, ct))?.Kind;
        if (kind is null) return null;
        var policy = await Scope(db.ClimateWarrantyPolicies).AsNoTracking().SingleOrDefaultAsync(row => row.Kind == kind && row.Enabled, ct);
        if (policy is null || await Scope(db.ClimateWarranties).AnyAsync(row => row.OrderId == order.Id, ct)) return null;
        var execution = closing.Stage == "ordens" ? closing
            : await Events("ordens").Where(row => row.OrderId == order.Id).OrderByDescending(row => row.ResultVersion).FirstOrDefaultAsync(ct);
        if (execution is null) return null;
        var start = ClimateAgenda.LocalDay(recorded?.Performed ?? execution.Created);
        var row = new ClimateWarranty
        {
            Id = Guid.NewGuid(), CompanyId = order.CompanyId, BranchId = order.BranchId, OrderId = order.Id, EventId = execution.Id,
            Service = kind, Conditions = policy.Conditions, StartsOn = start, EndsOn = start.AddDays(policy.Days - 1),
            Issued = closing.Created, Issuer = access.User.Name[..Math.Min(access.User.Name.Length, 150)], Automatic = true
        };
        db.ClimateWarranties.Add(row);
        audit.Log(row.Id, "clima.garantia_automatica", detail: $"{kind} · {policy.Days} dias · revisão {policy.Version}");
        return row;
    }

    internal async Task FinishAutomaticAsync(ClimateWarranty row, CancellationToken ct) =>
        row.Pdf = await RenderAsync(row, await DetailAsync(row.OrderId, ct), false, ct);

    internal async Task<ClimateWarrantyContext?> ForOrderAsync(WorkOrder order, Guid? equipment, DateTimeOffset returned, CancellationToken ct)
    {
        if (!access.Unit.Can(Permission.Operations) || order.Archived) return null;
        var terms = Scope(db.ClimateWarranties).AsNoTracking().Where(row => row.Issued != null && row.Archived == null);
        var current = await terms.Where(row => row.OrderId == order.Id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        if (equipment is not Guid asset) return current is null ? null : new(current, null);
        var day = ClimateAgenda.LocalDay(returned);
        var prior = await (from warranty in terms
                           join source in Scope(db.Orders).AsNoTracking() on warranty.OrderId equals source.Id
                           join snapshot in Scope(db.ClimateOrderEquipment).AsNoTracking() on source.Id equals snapshot.OrderId
                           where source.Id != order.Id && !source.Archived && source.ClientUnitId == order.ClientUnitId && snapshot.EquipmentId == asset
                               && warranty.StartsOn <= day && warranty.EndsOn >= day
                           orderby warranty.StartsOn descending, warranty.Issued descending, warranty.SequenceNumber descending
                           select new { warranty.Id, warranty.SequenceNumber, warranty.EndsOn, source.AssignedId }).FirstOrDefaultAsync(ct);
        if (prior is null) return current is null ? null : new(current, null);
        var mayOpen = Manage || prior.AssignedId == access.User.Id;
        return new(current, new(day, prior.EndsOn, mayOpen ? prior.Id : null,
            mayOpen ? RecordCode.Format(prior.SequenceNumber, Prefix) : null));
    }
}
