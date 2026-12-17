using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateAuditFilter(DateOnly? Start = null, DateOnly? End = null, string? Kind = null,
    string? Result = null, Guid? Client = null, int? Page = null, int? Size = null);

public sealed record ClimateAuditEvent(DateTimeOffset Date, string Action, string Result, string? Actor,
    string? Detail, string Kind, string? Item, string? ClientName, Guid? Client);

public sealed record ClimateAuditPage(DateOnly Start, DateOnly End, int Page, int Size, int Total,
    IReadOnlyList<ClimateAuditEvent> Rows);

public sealed class ClimateAuditDirectory(TonniDb db, Access access, CompanyService companies, WorkService work, AccessService audit)
{
    public static IReadOnlyList<int> Sizes { get; } = [10, 25, 50, 100];
    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>
    {
        ["clientes"] = "Clientes", ["ordens"] = "Ordens de serviço e visitas", ["ativos"] = "Locais, ambientes e equipamentos",
        ["estoque"] = "Estoque de peças",
        ["manutencao"] = "Manutenção e PMOC", ["comercial"] = "Orçamentos, oportunidades e contratos",
        ["financeiro"] = "Financeiro e fiscal", ["monitoramento"] = "Monitoramento", ["acessos"] = "Equipe e permissões",
        ["outros"] = "Outros eventos"
    };
    public const int ExportLimit = 10_000;
    public static IReadOnlyList<string> Results { get; } = ["ok", "permitido", "restrito", "falha", "negado", "ignorado"];
    public bool CanFilterClients => ClimatePermissions.CanReadClients(access.Unit);

    public async Task<IReadOnlyList<ClientOption>> ClientsAsync(CancellationToken ct)
    {
        RequireAccess();
        if (!CanFilterClients) return [];
        return await companies.ClientRows().OrderBy(row => row.Name).ThenBy(row => row.LocalId)
            .Select(row => new ClientOption(row.LocalId, row.Name)).ToListAsync(ct);
    }

    public async Task<ClimateAuditPage> ReadAsync(ClimateAuditFilter filter, bool export, CancellationToken ct)
    {
        RequireAccess();
        filter = filter with { Kind = BlankAsNull(filter.Kind), Result = BlankAsNull(filter.Result) };
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var start = filter.Start ?? today.AddDays(-29);
        var end = filter.End ?? today;
        if (start > end || end.DayNumber - start.DayNumber > 365 || end == DateOnly.MaxValue)
            throw new InvalidData("Informe um período válido de até 366 dias.");
        var size = filter.Size ?? 50;
        if (!Sizes.Contains(size)) throw new InvalidData("Selecione uma quantidade válida de itens por página.");
        var page = Math.Clamp(filter.Page ?? 1, 1, 10_000);
        if (filter.Kind is not null && !Kinds.ContainsKey(filter.Kind)) throw new InvalidData("Selecione um tipo de evento válido.");
        if (filter.Result is not null && !Results.Contains(filter.Result)) throw new InvalidData("Selecione um resultado válido.");

        if (filter.Client is Guid client)
        {
            access.RequireClients(db.ProductSlug);
            if (!await companies.ClientRows().AnyAsync(row => row.LocalId == client, ct)) throw new MissingRecord();
        }

        var from = ClimateAgenda.StartOfLocalDay(start);
        var until = ClimateAgenda.StartOfLocalDay(end.AddDays(1));
        var ownHistory = !access.Unit.Administrator;
        var events = InUnit(db.Audit).Where(row => row.Created >= from && row.Created < until);
        if (ownHistory) events = events.Where(row => row.ActorId == access.User.Id);
        if (filter.Result is not null) events = events.Where(row => row.Result == filter.Result);
        var canReadFinance = access.Unit.Can(Permission.Finance);
        var planEditions = InUnit(db.ClimateSiteMaintenanceEditions);
        if (!canReadFinance)
            events = events.Where(row => !row.Action.StartsWith("clima.plano_local_") ||
                (row.Action != "clima.plano_local_custo_consultar" &&
                    !planEditions.Any(edition => edition.Id == row.EntityId && edition.IncludesCost)));
        var classified = events.Select(row => new
        {
            Event = row,
            Kind = row.Action.StartsWith("cliente.") || row.Action.StartsWith("clima.espaco_") || row.Action.StartsWith("clima.portal_") ? "clientes"
                : row.Action.StartsWith("ordem.") || row.Action.StartsWith("clima.ordem_") || row.Action.StartsWith("clima.visita_")
                    || row.Action.StartsWith("clima.atendimento_") || row.Action.StartsWith("clima.agenda_") ? "ordens"
                : row.Action.EndsWith(".locais") || row.Action.EndsWith(".ambientes") || row.Action.EndsWith(".equipamentos")
                    || row.Action.EndsWith(".modelos") || row.Action.StartsWith("clima.equipamento") || row.Action.StartsWith("clima.etiqueta_")
                    || row.Action.StartsWith("clima.ativo_") ? "ativos"
                : row.Action.StartsWith("clima.pmoc") || row.Action.StartsWith("clima.rotina") || row.Action.StartsWith("clima.plano_")
                    || row.Action.StartsWith("clima.manutencao_") || row.Action.StartsWith("clima.procedimento_") ? "manutencao"
                : row.Action.StartsWith("clima.peca_") ? "estoque"
                : row.Action.StartsWith("clima.orcamento_") || row.Action.StartsWith("clima.oportunidade_") || row.Action.EndsWith(".contratos")
                    || row.Action.StartsWith("clima.contrato_") ? "comercial"
                : row.Action.StartsWith("clima.financeiro_") || row.Action.StartsWith("clima.fiscal_") || row.Action.StartsWith("clima.nfse_")
                    || row.Action.StartsWith("clima.mensalidade_") || row.Action.StartsWith("clima.comissao_")
                    || row.Action.StartsWith("clima.custo_") ? "financeiro"
                : row.Action.StartsWith("clima.sensor") || row.Action.StartsWith("clima.sitrad") || row.Action.StartsWith("clima.placa")
                    || row.Action.StartsWith("clima.alarme") || row.Action.StartsWith("clima.monitoramento") ? "monitoramento"
                : row.Action.StartsWith("permissao.") || row.Action.StartsWith("auditoria.") ? "acessos" : "outros"
        });
        if (filter.Kind is not null) classified = classified.Where(row => row.Kind == filter.Kind);

        var clientUnits = InUnit(db.ClientUnits);
        var contacts = InUnit(db.ClientContacts);
        var addresses = InUnit(db.ClientAddresses);
        var canReadOrders = ClimatePermissions.CanOrder(access.Unit, ClimatePermissions.OrdersRead);
        var orders = canReadOrders ? work.Visible().AsNoTracking() : InUnit(db.Orders).Where(_ => false);
        var places = InUnit(db.ClimatePlaces);
        var rooms = InUnit(db.ClimateRooms);
        var equipment = InUnit(db.ClimateEquipment);
        var quotes = InUnit(db.ClimateQuotes);
        var opportunity = InUnit(db.ClimateOpportunities);
        var contracts = InUnit(db.ClimateContracts);
        var pmocs = InUnit(db.ClimateSitePmocs);
        var pmocEditions = InUnit(db.ClimateSitePmocEditions);
        var bills = InUnit(db.ClimateBills);

        var canReadOperations = access.Unit.Can(Permission.Operations);
        var canReadAssets = ClimatePermissions.CanReadAssets(access.Unit);
        var canReadQuotes = ClimatePermissions.CanReadQuotes(access.Unit);
        var canReadStock = ClimatePermissions.CanReadStock(access.Unit);
        var stock = InUnit(db.ClimateParts);
        var canReadClients = CanFilterClients;
        // Eventos anteriores referenciam o item auditado. O cliente é resolvido na unidade do evento.
        var related = classified.Select(row => new
        {
            row.Event, row.Kind,
            Client = row.Event.Action == "cliente.salvar" || row.Event.Action == "cliente.editar" || row.Event.Action == "cliente.arquivar"
                    || row.Event.Action == "cliente.restaurar"
                ? clientUnits.Where(item => item.ClientId == row.Event.EntityId).Select(item => (Guid?)item.Id).FirstOrDefault()
                : row.Event.Action == "cliente.contato_listar" || row.Event.Action == "cliente.endereco_listar"
                ? clientUnits.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.Id).FirstOrDefault()
                : row.Event.Action.StartsWith("cliente.contato_")
                ? contacts.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : row.Event.Action.StartsWith("cliente.endereco_")
                ? addresses.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : row.Event.Action.StartsWith("ordem.") || row.Event.Action.StartsWith("clima.ordem_") || row.Event.Action == "clima.atendimento_qr_consultar_ordem"
                ? orders.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadAssets && row.Event.Action.EndsWith(".locais")
                ? places.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadAssets && row.Event.Action.EndsWith(".ambientes")
                ? (from room in rooms join place in places on room.PlaceId equals place.Id
                   where room.Id == row.Event.EntityId select (Guid?)place.ClientUnitId).FirstOrDefault()
                : canReadAssets && (row.Event.Action.EndsWith(".equipamentos") || row.Event.Action.StartsWith("clima.equipamento")
                    || row.Event.Action.StartsWith("clima.etiqueta_"))
                ? (from asset in equipment join room in rooms on asset.RoomId equals room.Id join place in places on room.PlaceId equals place.Id
                   where asset.Id == row.Event.EntityId select (Guid?)place.ClientUnitId).FirstOrDefault()
                : canReadStock && row.Event.Action == "clima.peca_baixa_ordem"
                ? orders.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadStock && row.Kind == "estoque"
                ? stock.Where(item => item.Id == row.Event.EntityId).Select(item => item.ClientUnitId).FirstOrDefault()
                : canReadQuotes && row.Event.Action.StartsWith("clima.orcamento_")
                ? quotes.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadOperations && row.Event.Action.StartsWith("clima.oportunidade_")
                ? opportunity.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadOperations && row.Event.Action.EndsWith(".contratos")
                ? contracts.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadOperations && row.Event.Action.StartsWith("clima.pmoc_local_")
                ? pmocs.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                    ?? (from edition in pmocEditions join pmoc in pmocs on edition.PmocId equals pmoc.Id
                        where edition.Id == row.Event.EntityId select (Guid?)pmoc.ClientUnitId).FirstOrDefault()
                : canReadOperations && row.Event.Action == "clima.plano_local_custo_consultar"
                ? places.Where(item => item.Id == row.Event.EntityId).Select(item => (Guid?)item.ClientUnitId).FirstOrDefault()
                : canReadOperations && row.Event.Action.StartsWith("clima.plano_local_")
                ? (from edition in planEditions join place in places on edition.PlaceId equals place.Id
                   where edition.Id == row.Event.EntityId select (Guid?)place.ClientUnitId).FirstOrDefault()
                : row.Kind == "financeiro" && canReadFinance
                ? bills.Where(item => item.Id == row.Event.EntityId).Select(item => item.ClientUnitId).FirstOrDefault()
                : null
        });
        if (filter.Client is Guid selected) related = related.Where(row => row.Client == selected);
        var total = await related.CountAsync(ct);
        if (export && total > ExportLimit) throw new InvalidData("Reduza os filtros para exportar até 10.000 eventos.");

        var clients = companies.ClientRows();
        var query = from row in related
                    join account in db.Accounts.AsNoTracking() on row.Event.ActorId equals account.Id into names
                    from account in names.DefaultIfEmpty()
                    orderby row.Event.Created descending, row.Event.Id
                    select new ClimateAuditEvent(row.Event.Created, row.Event.Action, row.Event.Result, account == null ? null : account.Name,
                        ownHistory || !canReadQuotes && row.Event.Action.StartsWith("clima.orcamento_")
                            || row.Kind == "financeiro" && !canReadFinance ? null : row.Event.Detail, row.Kind,
                        row.Kind == "ordens" && canReadOrders
                            ? orders.Where(item => item.Id == row.Event.EntityId).Select(item => item.Title).FirstOrDefault()
                        : row.Event.Action.EndsWith(".locais") && canReadAssets
                            ? places.Where(item => item.Id == row.Event.EntityId).Select(item => item.Name).FirstOrDefault()
                        : row.Event.Action.EndsWith(".ambientes") && canReadAssets
                            ? rooms.Where(item => item.Id == row.Event.EntityId).Select(item => item.Name).FirstOrDefault()
                        : row.Kind == "estoque" && canReadStock
                            ? stock.Where(item => item.Id == row.Event.EntityId).Select(item => item.Name).FirstOrDefault()
                        : row.Event.Action.StartsWith("clima.orcamento_") && canReadQuotes
                            ? quotes.Where(item => item.Id == row.Event.EntityId).Select(item => item.Title).FirstOrDefault()
                        : row.Event.Action.EndsWith(".contratos") && canReadOperations
                            ? contracts.Where(item => item.Id == row.Event.EntityId).Select(item => item.Name).FirstOrDefault()
                        : null,
                        canReadClients ? clients.Where(item => item.LocalId == row.Client).Select(item => item.Name).FirstOrDefault() : null,
                        canReadClients ? row.Client : null);
        var rows = await (export ? query.Take(ExportLimit) : query.Skip((page - 1) * size).Take(size)).ToListAsync(ct);
        audit.Log(Guid.Empty, export ? "auditoria.exportar" : "auditoria.consultar",
            detail: $"Período {start:dd/MM/yyyy} a {end:dd/MM/yyyy} · {rows.Count} eventos");
        await db.SaveChangesAsync(ct);
        return new(start, end, page, size, total, rows);
    }

    private static string? BlankAsNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private void RequireAccess()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        if (!ClimatePermissions.CanReadAudit(access.Unit)) throw new AccessDenied();
    }

    private IQueryable<T> InUnit<T>(IQueryable<T> source) where T : class, IBranchRecord =>
        source.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
}
