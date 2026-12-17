using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public static class DbScope
{
    public static void Identity(TonniDb db, string issuer, string subject)
    {
        db.Issuer = issuer;
        db.Subject = subject;
    }

    public static void Actor(TonniDb db, Guid actor, bool support, string email)
    {
        db.ActorId = actor;
        db.SupportAgent = support;
        db.VerifiedEmail = email;
    }

    public static void Context(TonniDb db, Guid company, IEnumerable<Guid> branches, Guid? clinicalBranch)
    {
        db.CompanyId = company;
        db.BranchIds = branches.ToArray();
        db.ClinicalBranch = clinicalBranch;
    }

    public static void Invitation(TonniDb db, string hash) => db.InvitationHash = hash;

    public static async Task<Invitation?> TeamInviteForUpdateAsync(TonniDb db, Guid company, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("convite")}` WHERE company_id = {{0}} AND id = {{1}} FOR UPDATE";
        return (await db.Invitations.FromSqlRaw(sql, company.ToString(), id.ToString()).IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<Guid[]> InvitationBranchIdsAsync(TonniDb db, Invitation invite, CancellationToken ct, bool current = false)
    {
        var sql = $"SELECT * FROM `{db.Table("convite_unidade")}` WHERE company_id = {{0}} AND invitation_id = {{1}} FOR SHARE";
        var selected = current
            ? (await db.InvitationUnits.FromSqlRaw(sql, invite.CompanyId.ToString(), invite.Id.ToString()).AsNoTracking().IgnoreQueryFilters().ToListAsync(ct)).Select(unit => unit.BranchId)
            : await db.InvitationUnits.AsNoTracking().IgnoreQueryFilters().Where(unit => unit.CompanyId == invite.CompanyId && unit.InvitationId == invite.Id)
                .Select(unit => unit.BranchId).ToArrayAsync(ct);
        return selected.Prepend(invite.BranchId).Distinct().ToArray();
    }

    public static async Task<bool> BranchAdministratorAsync(TonniDb db, Guid company, Guid branch, Guid user, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("vinculo") + "` WHERE company_id = @company"
            + " AND branch_id = @branch AND account_id = @user AND active = TRUE AND role = @role FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("user", user.ToString()), ("role", Roles.Administrator));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task LockReservationBranchAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        if (!await LockActiveBranchAsync(db, company, branch, ct)) throw new InvalidOperationException("Filial indisponível.");
    }

    public static async Task<bool> LockActiveBranchAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct, bool shared = false)
    {
        if (db.ProductSlug == "energia-solar" && !await LockOpenSolarCompanyAsync(db, company, ct)) return false;
        if (db.ProductSlug == "locacao" && !await LockOpenRentalCompanyAsync(db, company, ct)) return false;
        await using var command = Command(db, "SELECT active FROM `" + db.Table("unidade") + "` WHERE company_id = @company AND id = @branch"
            + (shared ? " FOR SHARE" : " FOR UPDATE"),
            ("company", company.ToString()), ("branch", branch.ToString()));
        return Convert.ToBoolean(await command.ExecuteScalarAsync(ct));
    }

    public static async Task<bool> LockOpenRentalCompanyAsync(TonniDb db, Guid company, CancellationToken ct, bool exclusive = false)
    {
        if (db.ProductSlug != "locacao") throw new InvalidOperationException("O encerramento pertence a Locação.");
        await using var command = Command(db, "SELECT rental_closed_at IS NULL FROM `" + db.Table("empresa") + "` WHERE id = @company"
            + (exclusive ? " FOR UPDATE" : " FOR SHARE"), ("company", company.ToString()));
        return Convert.ToBoolean(await command.ExecuteScalarAsync(ct));
    }

    public static async Task<bool> LockOpenSolarCompanyAsync(TonniDb db, Guid company, CancellationToken ct, bool exclusive = false)
    {
        if (db.ProductSlug != "energia-solar") throw new InvalidOperationException("A suspensão de empresa pertence a Energia Solar.");
        await using var command = Command(db, "SELECT solar_closed_at IS NULL FROM `" + db.Table("empresa") + "` WHERE id = @company"
            + (exclusive ? " FOR UPDATE" : " FOR SHARE"), ("company", company.ToString()));
        return Convert.ToBoolean(await command.ExecuteScalarAsync(ct));
    }

    public static async Task<ClimateQuotePaymentSettings?> ClimateQuotePaymentForShareAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("pagamento_orcamento_clima")}` WHERE company_id = {{0}} AND branch_id = {{1}} FOR SHARE";
        return (await db.ClimateQuotePayments.FromSqlRaw(sql, company.ToString("D"), branch.ToString("D"))
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task LockClimateFeedbackWindowAsync(TonniDb db, Guid company, Guid client, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            INSERT INTO `{db.Table("avaliacao_clima_limite")}` (company_id, client_id) VALUES (@company, @client)
            ON DUPLICATE KEY UPDATE client_id = client_id
            """, ("company", company.ToString()), ("client", client.ToString()));
        await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task<bool> LockCompanyAsync(TonniDb db, Guid company, CancellationToken ct, bool shared = false)
    {
        await using var command = Command(db, "SELECT 1 FROM `" + db.Table("empresa") + "` WHERE id = @company"
            + (shared ? " FOR SHARE" : " FOR UPDATE"),
            ("company", company.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> WorkshopCustodyAsync(TonniDb db, Guid company, Guid branch, Guid asset, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT i.asset_id FROM `{db.Table("recebimento_extintor")}` i
            JOIN `{db.Table("recebimento_oficina")}` r
              ON r.company_id = i.company_id AND r.branch_id = i.branch_id AND r.order_id = i.order_id
            WHERE i.company_id = @company AND i.branch_id = @branch AND i.asset_id = @asset
              AND r.released_on IS NULL LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> WorkshopCashDayClosedAsync(TonniDb db, Guid company, Guid branch, DateOnly day, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT 1 FROM `{db.Table("caixa_fechamento")}`
            WHERE company_id = @company AND branch_id = @branch AND reopened_at IS NULL AND month >= @month
            LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()),
            ("month", new DateTime(day.Year, day.Month, 1)));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<CatalogItem?> WorkshopAssetAsync(TonniDb db, Guid company, Guid branch, string serial, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("cadastro_item")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND code = {{2}} AND active = TRUE FOR UPDATE";
        return (await db.Catalog.FromSqlRaw(sql, company.ToString(), branch.ToString(), serial)
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<ExtinguisherAppointment?> ExtinguisherAppointmentForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("agenda_oficina")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.ExtinguisherAppointments.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<ExtinguisherRechargePlan?> ExtinguisherPlanForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("plano_recarga")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.ExtinguisherRechargePlans.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopMaterial?> WorkshopMaterialForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid? id, string? code, CancellationToken ct)
    {
        var column = id.HasValue ? "id" : "code";
        var sql = $"SELECT * FROM `{db.Table("material_oficina")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND {column} = {{2}} FOR UPDATE";
        return (await db.WorkshopMaterials.FromSqlRaw(sql, company.ToString(), branch.ToString(), id?.ToString() ?? code!)
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopMaterialMovement?> WorkshopMaterialMovementAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("material_oficina_movimento")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR SHARE";
        return (await db.WorkshopMaterialMovements.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopCount?> WorkshopCountForShareAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("inventario_oficina")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR SHARE";
        return (await db.WorkshopCounts.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopSupplier?> WorkshopSupplierForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("fornecedor_oficina")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.WorkshopSuppliers.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopPurchase?> WorkshopPurchaseForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("compra_oficina")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.WorkshopPurchases.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static Task<List<WorkshopPurchaseLine>> WorkshopPurchaseLinesForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("compra_oficina_item")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND purchase_id = {{2}} FOR UPDATE";
        return db.WorkshopPurchaseLines.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString()).IgnoreQueryFilters().ToListAsync(ct);
    }

    public static async Task<WorkshopPurchaseReceipt?> WorkshopPurchaseReceiptForShareAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("compra_oficina_entrada")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR SHARE";
        return (await db.WorkshopPurchaseReceipts.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopPayable?> WorkshopPayableForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("conta_pagar")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.WorkshopPayables.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static Task<List<WorkshopPayablePart>> WorkshopPayablePartsForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("conta_pagar_parcela")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND payable_id = {{2}} FOR UPDATE";
        return db.WorkshopPayableParts.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString()).IgnoreQueryFilters().ToListAsync(ct);
    }

    public static async Task<WorkshopPayablePayment?> WorkshopPaymentForShareAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("conta_pagar_pagamento")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR SHARE";
        return (await db.WorkshopPayablePayments.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<bool> WorkshopPaymentReversedAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT id FROM `{db.Table("conta_pagar_pagamento")}`
            WHERE company_id = @company AND branch_id = @branch AND reverses_id = @id LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<WorkshopReceivable?> WorkshopReceivableForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, bool byOrder, CancellationToken ct)
    {
        var column = byOrder ? "order_id" : "id";
        var sql = $"SELECT * FROM `{db.Table("conta_receber")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND {column} = {{2}} FOR UPDATE";
        return (await db.WorkshopReceivables.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<WorkshopReceiptPayment?> WorkshopReceivedPaymentForShareAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("conta_receber_baixa")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR SHARE";
        return (await db.WorkshopReceiptPayments.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static Task<List<WorkshopReceivablePart>> WorkshopReceivablePartsForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("conta_receber_parcela")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND receivable_id = {{2}} FOR UPDATE";
        return db.WorkshopReceivableParts.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString()).IgnoreQueryFilters().ToListAsync(ct);
    }

    public static async Task<bool> WorkshopReceivedPaymentReversedAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT id FROM `{db.Table("conta_receber_baixa")}`
            WHERE company_id = @company AND branch_id = @branch AND reverses_id = @id LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> WorkshopHasPendingPurchaseAsync(TonniDb db, Guid company, Guid branch, Guid id, bool supplier, CancellationToken ct)
    {
        var sources = supplier ? "" : $"""
            JOIN `{db.Table("compra_oficina_item")}` i ON i.company_id = p.company_id AND i.branch_id = p.branch_id AND i.purchase_id = p.id
            """;
        var match = supplier ? "p.supplier_id = @id" : "i.material_id = @id AND i.received < i.ordered";
        await using var command = Command(db, $"""
            SELECT p.id FROM `{db.Table("compra_oficina")}` p {sources}
            WHERE p.company_id = @company AND p.branch_id = @branch AND p.status IN ('Pendente','Parcial')
                AND {match} LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> HasActiveExtinguisherPlanAsync(TonniDb db, Guid company, Guid branch, Guid asset, Guid except, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT id FROM `{db.Table("plano_recarga")}` WHERE company_id = @company AND branch_id = @branch
              AND asset_id = @asset AND id <> @except AND active = TRUE LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset.ToString()), ("except", except.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<Guid?> ExtinguisherOccurrencePlanAsync(TonniDb db, Guid company, Guid branch, Guid appointment, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT plan_id FROM `{db.Table("plano_recarga_compromisso")}` WHERE company_id = @company AND branch_id = @branch
              AND appointment_id = @appointment FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("appointment", appointment.ToString()));
        return Guid.TryParse(Convert.ToString(await command.ExecuteScalarAsync(ct)), out var id) ? id : null;
    }

    public static async Task<bool> HasExtinguisherOccurrenceAsync(TonniDb db, Guid company, Guid branch, Guid plan, DateOnly day, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT appointment_id FROM `{db.Table("plano_recarga_compromisso")}` WHERE company_id = @company AND branch_id = @branch
              AND plan_id = @plan AND planned_day = @day FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("plan", plan.ToString()), ("day", day.ToDateTime(TimeOnly.MinValue)));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static Task<List<ExtinguisherAppointment>> ExtinguisherScheduleCandidatesAsync(TonniDb db, Guid company, Guid branch, Guid id,
        DateOnly day, Guid? technician, Guid? order, Guid? asset, CancellationToken ct)
    {
        var sql = $$"""
            SELECT * FROM `{{db.Table("agenda_oficina")}}` WHERE company_id = {0} AND branch_id = {1}
              AND id <> {2} AND cancelled IS NULL AND ((day = {3} AND technician_id = {4}) OR order_id = {5} OR asset_id = {6})
            FOR SHARE
            """;
        return db.ExtinguisherAppointments.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString(),
            day.ToDateTime(TimeOnly.MinValue), (object?)technician?.ToString() ?? DBNull.Value, (object?)order?.ToString() ?? DBNull.Value,
            (object?)asset?.ToString() ?? DBNull.Value).IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
    }

    public static async Task<WorkOrder?> OrderForUpdateAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        var sql = $"SELECT * FROM `{db.Table("ordem")}` WHERE company_id = {{0}} AND branch_id = {{1}} AND id = {{2}} FOR UPDATE";
        return (await db.Orders.FromSqlRaw(sql, company.ToString(), branch.ToString(), id.ToString())
            .IgnoreQueryFilters().AsNoTracking().ToListAsync(ct)).SingleOrDefault();
    }

    public static async Task<Guid?> LatestExtinguisherInspectionAsync(TonniDb db, Guid company, Guid branch, Guid asset, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT i.event_id FROM `{db.Table("inspecao_extintor")}` i
            JOIN `{db.Table("ordem_evento")}` e ON e.id = i.event_id
            JOIN `{db.Table("ordem")}` o ON o.id = i.order_id
            WHERE i.company_id = @company AND i.branch_id = @branch AND i.asset_id = @asset AND e.held = FALSE
            ORDER BY e.created DESC, o.sequence_number DESC, e.result_version DESC LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset.ToString()));
        return Guid.TryParse(Convert.ToString(await command.ExecuteScalarAsync(ct)), out var id) ? id : null;
    }

    public static async Task<bool> ExtinguisherStageRecordedAsync(TonniDb db, Guid company, Guid branch, Guid order, string stage, CancellationToken ct)
    {
        await using var command = Command(db, $"""
            SELECT id FROM `{db.Table("ordem_evento")}` WHERE company_id = @company AND branch_id = @branch
              AND order_id = @order AND stage = @stage AND held = FALSE LIMIT 1 FOR SHARE
            """, ("company", company.ToString()), ("branch", branch.ToString()), ("order", order.ToString()), ("stage", stage));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ExtinguisherOrderHasScheduleAsync(TonniDb db, Guid company, Guid branch, Guid order, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("agenda_oficina") + "` WHERE company_id = @company"
            + " AND branch_id = @branch AND order_id = @order LIMIT 1 FOR SHARE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("order", order.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<Guid?> FindIssuedDocumentAsync(TonniDb db, Guid company, Guid branch, Guid order, Guid source, string kind,
        CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("ordem_documento") + "` WHERE company_id = @company"
            + " AND branch_id = @branch AND order_id = @order AND event_id = @source AND kind = @kind FOR SHARE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("order", order.ToString()), ("source", source.ToString()), ("kind", kind));
        var result = await command.ExecuteScalarAsync(ct);
        return Guid.TryParse(result?.ToString(), out var id) ? id : null;
    }

    public static async Task<(int Version, bool Archived, Guid? Assigned)?> LockDocumentOrderAsync(TonniDb db, Guid company, Guid branch, Guid order,
        CancellationToken ct)
    {
        await using var command = Command(db, "SELECT version, archived, assigned_id FROM `" + db.Table("ordem") + "` WHERE company_id = @company"
            + " AND branch_id = @branch AND id = @order FOR UPDATE", ("company", company.ToString()), ("branch", branch.ToString()), ("order", order.ToString()));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var assigned = Guid.TryParse(reader.GetValue(2).ToString(), out var person) ? person : (Guid?)null;
        return (Convert.ToInt32(reader.GetValue(0)), Convert.ToBoolean(reader.GetValue(1)), assigned);
    }

    public static async Task<bool> UnfinishedOrdersAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("ordem") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND archived = FALSE AND closed IS NULL LIMIT 1 FOR UPDATE", ("company", company.ToString()), ("branch", branch.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> OpenTicketsAsync(TonniDb db, Guid company, Guid branch, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("chamado") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND status NOT IN (@closed, @cancelled) LIMIT 1 FOR UPDATE", ("company", company.ToString()), ("branch", branch.ToString()),
            ("closed", TicketStates.Closed), ("cancelled", TicketStates.Cancelled));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ActiveClientAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct, bool shared = false)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("cliente_unidade") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND id = @id AND active = TRUE" + (shared ? " FOR SHARE" : " FOR UPDATE"),
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ReservationOverlapsAsync(TonniDb db, Guid company, Guid branch, string asset, DateOnly starts, DateOnly ends, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("reserva") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND asset = @asset AND active = TRUE AND starts < @ends AND ends > @starts LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset),
            ("starts", starts.ToDateTime(TimeOnly.MinValue)), ("ends", ends.ToDateTime(TimeOnly.MinValue)));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ArchivedAssetAsync(TonniDb db, Guid company, Guid branch, string asset, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("cadastro_item") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND code = @asset AND active = FALSE LIMIT 1 FOR UPDATE", ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ActiveAssetReservationsAsync(TonniDb db, Guid company, Guid branch, string asset, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("reserva") + "` WHERE company_id = @company AND branch_id = @branch"
            + " AND asset = @asset AND active = TRUE LIMIT 1 FOR UPDATE", ("company", company.ToString()), ("branch", branch.ToString()), ("asset", asset));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<Guid?> SecurityReceiptAsync(TonniDb db, Guid company, Guid branch, string source, string environment,
        string protocol, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("ocorrencia") + "` WHERE company_id=@company AND branch_id=@branch"
            + " AND external_source=@source AND source_environment=@environment AND external_protocol=@protocol FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("source", source), ("environment", environment), ("protocol", protocol));
        return Guid.TryParse(Convert.ToString(await command.ExecuteScalarAsync(ct)), out var id) ? id : null;
    }

    public static async Task<bool> ActiveSecurityRecordAsync(TonniDb db, Guid company, Guid branch, Guid id, bool system, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT active FROM `" + db.Table(system ? "sistema_instalado" : "local_monitorado")
            + "` WHERE company_id=@company AND branch_id=@branch AND id=@id FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return Convert.ToBoolean(await command.ExecuteScalarAsync(ct));
    }

    public static async Task<bool> ActiveSecuritySystemsAsync(TonniDb db, Guid company, Guid branch, Guid site, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("sistema_instalado")
            + "` WHERE company_id=@company AND branch_id=@branch AND site_id=@site AND active=TRUE LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("site", site.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> OpenSecurityOccurrencesAsync(TonniDb db, Guid company, Guid branch, Guid id, bool system, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("ocorrencia") + "` WHERE company_id=@company AND branch_id=@branch AND "
            + (system ? "system_id" : "site_id") + "=@id AND resolved IS NULL LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<(Guid System, Guid Site)?> FindMonitoringOriginAsync(TonniDb db, Guid company, Guid branch, string source, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id, site_id FROM `" + db.Table("sistema_instalado")
            + "` WHERE company_id=@company AND branch_id=@branch AND monitoring_reference=@source AND active=TRUE FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("source", source));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetGuid(0), reader.GetGuid(1)) : null;
    }

    public static async Task<SecurityPartMovement?> StockMovementReceiptAsync(TonniDb db, Guid company, Guid branch, Guid part, Guid operation, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id, actor_id, order_id, kind, quantity, balance_after, part_version, reason FROM `"
            + db.Table("peca_movimento") + "` WHERE company_id=@company AND branch_id=@branch AND part_id=@part AND operation_id=@operation FOR SHARE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("part", part.ToString()), ("operation", operation.ToString()));
        await using var row = await command.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return null;
        return new SecurityPartMovement
        {
            Id = row.GetGuid(0), ActorId = row.GetGuid(1), OrderId = row.IsDBNull(2) ? null : row.GetGuid(2), Kind = row.GetString(3),
            Quantity = row.GetInt32(4), BalanceAfter = row.GetInt32(5), PartVersion = row.GetInt32(6), Reason = row.GetString(7)
        };
    }

    public static async Task<bool?> LockStockOrderAsync(TonniDb db, Guid company, Guid branch, Guid id, Guid actor, bool administrator, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT (archived=FALSE AND closed IS NULL) FROM `" + db.Table("ordem")
            + "` WHERE company_id=@company AND branch_id=@branch AND id=@id AND (@administrator=TRUE OR assigned_id=@actor) FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()), ("actor", actor.ToString()), ("administrator", administrator));
        var value = await command.ExecuteScalarAsync(ct);
        return value is null ? null : Convert.ToBoolean(value);
    }

    public static async Task<int?> ActiveChecklistRevisionAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT current_revision FROM `" + db.Table("checklist_modelo")
            + "` WHERE company_id=@company AND branch_id=@branch AND id=@id AND active=TRUE FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        var value = await command.ExecuteScalarAsync(ct);
        return value is null ? null : Convert.ToInt32(value);
    }

    public static async Task<bool> ActivePlansForChecklistAsync(TonniDb db, Guid company, Guid branch, Guid id, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("plano_preventivo")
            + "` WHERE company_id=@company AND branch_id=@branch AND checklist_id=@id AND active=TRUE LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> SecurityVisitOverlapsAsync(TonniDb db, Guid company, Guid branch, Guid technician, Guid visit,
        DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        await using var command = Command(db, "SELECT id FROM `" + db.Table("visita_agendada")
            + "` WHERE company_id=@company AND branch_id=@branch AND technician_id=@technician AND id<>@visit"
            + " AND cancelled IS NULL AND starts<@end AND ends>@start LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("technician", technician.ToString()), ("visit", visit.ToString()),
            ("start", start.UtcDateTime), ("end", end.UtcDateTime));
        return await command.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<bool> ActiveSecurityScheduleAsync(TonniDb db, Guid company, Guid branch, Guid id, bool system, CancellationToken ct)
    {
        var column = system ? "system_id" : "site_id";
        await using var plan = Command(db, "SELECT id FROM `" + db.Table("plano_preventivo")
            + "` WHERE company_id=@company AND branch_id=@branch AND " + column + "=@id AND active=TRUE LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        if (await plan.ExecuteScalarAsync(ct) is not null) return true;
        await using var visit = Command(db, "SELECT v.id FROM `" + db.Table("visita_agendada") + "` v LEFT JOIN `" + db.Table("ordem")
            + "` o ON o.id=v.order_id AND o.company_id=v.company_id AND o.branch_id=v.branch_id"
            + " WHERE v.company_id=@company AND v.branch_id=@branch AND v." + column + "=@id AND v.cancelled IS NULL AND o.closed IS NULL LIMIT 1 FOR UPDATE",
            ("company", company.ToString()), ("branch", branch.ToString()), ("id", id.ToString()));
        return await visit.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task<Guid> OpenClimateServiceVisitAsync(TonniDb db, ClimateRoutine routine, Guid client, Guid place,
        int windowDays, Guid? requiredVisit, CancellationToken ct)
    {
        var table = db.Table("visita_conjunta_clima");
        var parameters = new (string, object)[] { ("company", routine.CompanyId.ToString()), ("branch", routine.BranchId.ToString()),
            ("place", place.ToString()), ("day", routine.NextDay.ToDateTime(TimeOnly.MinValue)), ("technician", routine.TechnicianId.ToString()),
            ("client", client.ToString()) };
        var visitFilter = requiredVisit.HasValue ? "AND v.id = @visit" : "";
        var query = $"""
            SELECT v.id FROM `{table}` v
            WHERE v.company_id=@company AND v.branch_id=@branch AND v.place_id=@place AND v.client_unit_id=@client
              AND v.planned_on BETWEEN @earliest AND @latest AND v.automatic_bucket=@technician AND v.closed IS NULL
              AND (v.planned_on <= @day OR v.starts IS NULL)
              {visitFilter}
              AND NOT EXISTS (
                SELECT 1 FROM `{db.Table("visita_conjunta_ordem_clima")}` l
                JOIN `{db.Table("rotina_clima_execucao")}` r ON r.company_id=l.company_id AND r.branch_id=l.branch_id AND r.order_id=l.order_id
                WHERE l.company_id=v.company_id AND l.branch_id=v.branch_id AND l.visit_id=v.id
                  AND l.released IS NULL AND (r.routine_id=@routine OR r.planned_day>@latest)
              )
            ORDER BY v.planned_on, v.id LIMIT 1 FOR UPDATE
            """;
        await using var find = Command(db, query, [.. parameters, ("earliest", routine.NextDay.AddDays(-windowDays).ToDateTime(TimeOnly.MinValue)),
            ("latest", routine.NextDay.AddDays(windowDays).ToDateTime(TimeOnly.MinValue)), ("routine", routine.Id.ToString()),
            ("visit", requiredVisit?.ToString() ?? "")]);
        var found = await find.ExecuteScalarAsync(ct);
        var existing = found switch { Guid key => key, string text => Guid.Parse(text), _ => (Guid?)null };
        if (existing is Guid target)
        {
            await using var touch = Command(db, "UPDATE `" + table + "` SET planned_on=LEAST(planned_on,@day),version=version+1 WHERE id=@id",
                ("day", routine.NextDay.ToDateTime(TimeOnly.MinValue)), ("id", target.ToString()));
            await touch.ExecuteNonQueryAsync(ct);
            return target;
        }
        if (requiredVisit.HasValue) throw new InvalidOperationException("A visita preventiva deixou de aceitar esta ordem.");

        var id = Guid.NewGuid();
        await using var create = Command(db, "INSERT INTO `" + table + "`"
            + " (id,company_id,branch_id,client_unit_id,place_id,technician_id,planned_on,automatic,note,version)"
            + " VALUES (@id,@company,@branch,@client,@place,@technician,@day,1,'',1)", [.. parameters, ("id", id.ToString())]);
        await create.ExecuteNonQueryAsync(ct);
        return id;
    }

    private static DbCommand Command(TonniDb db, string sql, params (string Name, object Value)[] parameters)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException("A operação exige uma transação.");
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@" + name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        return command;
    }
}
