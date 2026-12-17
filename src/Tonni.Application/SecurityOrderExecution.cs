using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public static class SecurityOrderExecution
{
    public const string Pending = "pendente";
    public const string InProgress = "execucao";

    public static bool IsInitialStatus(string? status) => status is Pending or InProgress;

    public static string StatusOf(WorkOrder order)
    {
        if (order.Archived) return "arquivada";
        if (order.Closed.HasValue) return "concluida";
        return order.Step > 0 || order.SecurityExecutionStartedAt.HasValue ? InProgress : Pending;
    }
}

public sealed partial class WorkService
{
    private void ValidateSecurityInitialStatus(NewWork input, Guid? assigned)
    {
        if (input.SecurityInitialStatus is null) return;
        if (product.Slug != "seguranca") throw new InvalidData("A situação inicial pertence às ordens de Segurança Eletrônica.");
        if (!SecurityOrderExecution.IsInitialStatus(input.SecurityInitialStatus))
            throw new InvalidData("Selecione Pendente ou Em execução como situação inicial.");
        if (string.IsNullOrWhiteSpace(input.SecurityKind)) throw new InvalidData("Selecione o tipo da ordem.");
        if (input.SecurityInitialStatus == SecurityOrderExecution.InProgress && assigned is null)
            throw new InvalidData("Defina o responsável para abrir a ordem em execução.");
    }

    public async Task StartSecurityOrderAsync(Guid id, int version, CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new MissingRecord();
        access.Require(Permission.Operations);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var order = await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (order.Archived || order.Closed.HasValue)
            throw new InvalidData("O início só pode ser registrado em ordens abertas e ativas.");
        if (order.SecurityExecutionStartedAt.HasValue) return;
        if (order.Version != version) throw new ConcurrentEdit();
        if (order.Step > 0) throw new InvalidData("A ordem já avançou no atendimento.");
        if (order.AssignedId is not Guid assigned) throw new InvalidData("Defina o responsável antes de iniciar a execução.");
        await ValidateAssignmentAsync(assigned, ct);
        order.SecurityExecutionStartedAt = DateTimeOffset.UtcNow;
        order.Version++;
        security.Log(id, "seguranca.ordem_iniciar_execucao");
        await db.SaveChangesAsync(ct);
    }
}
