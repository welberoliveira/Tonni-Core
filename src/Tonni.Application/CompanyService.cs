using System.Net.Mail;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClientInput(string Name, string? Document, string Address, string Contact, string Email, string? EmployerGroup = null,
    SecurityClientProfile? SecurityProfile = null, SecurityClientAddressInput? InitialAddress = null, bool? Active = null, ClimateClientProfile? ClimateProfile = null);
public sealed record ClientRow
{
    public Guid Id { get; init; }
    public Guid LocalId { get; init; }
    public string Name { get; init; } = "";
    public string? Document { get; init; }
    public string Address { get; init; } = "";
    public string Contact { get; init; } = "";
    public string Email { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EmployerGroup { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<SecurityClientCity>? Cities { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SecurityClientProfile? SecurityProfile { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ClimateClientProfile? ClimateProfile { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ClimateClientCompletion? ClimateCompletion { get; init; }
    public bool Active { get; init; }
    public int Version { get; init; }
    public int CompanyVersion { get; init; }
}
public sealed record ClientOption(Guid LocalId, string Name);
public sealed record ReportRow(Guid BranchId, string Branch, int Orders, int InTime, int Closed, decimal? Revenue, int Pending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? NetReceipts = null);

public sealed partial class CompanyService(TonniDb db, Access access, AccessService security)
{
    internal IQueryable<ClientRow> ClientRows()
    {
        return from unit in db.ClientUnits.AsNoTracking()
            join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
            where unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId
            select new ClientRow { Id = client.Id, LocalId = unit.Id, Name = client.Name, Document = client.TaxId, Address = unit.Address,
                Contact = unit.Contact, Email = unit.Email, Active = unit.Active, Version = unit.Version, CompanyVersion = client.Version };
    }

    public async Task<IReadOnlyList<ClientRow>> ClientsAsync(string? search, int offset, int take, CancellationToken ct, bool archived = false)
    {
        access.RequireClients(db.ProductSlug);
        var rows = await PageClientsAsync(FilterClients(search, archived), offset, take, ct);
        return db.ProductSlug == "climatizacao" ? await WithClimateProfilesAsync(rows, ct) : rows;
    }

    private IQueryable<ClientRow> FilterClients(string? search, bool archived)
    {
        var query = ClientRows().Where(item => item.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim() + "%";
            query = query.Where(item => EF.Functions.Like(item.Name, pattern) || EF.Functions.Like(item.Document ?? "", pattern));
        }
        return query;
    }

    private static Task<List<ClientRow>> PageClientsAsync(IQueryable<ClientRow> query, int offset, int take, CancellationToken ct) =>
        query.OrderBy(item => item.Name).ThenBy(item => item.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(take, 1, 100)).ToListAsync(ct);

    public async Task<ClientRow> ClientAsync(Guid id, CancellationToken ct)
    {
        access.RequireClients(db.ProductSlug);
        var row = await ClientRows().SingleOrDefaultAsync(item => item.LocalId == id, ct) ?? throw new MissingRecord();
        if (db.ProductSlug == "climatizacao")
        {
            var profiles = await WithClimateProfilesAsync([row], ct);
            return (await ClimateClientEntriesAsync(profiles, ct)).Single().Client;
        }
        if (db.ProductSlug != "sst") return row;
        var group = await db.ClientUnits.Where(unit => unit.Id == id && unit.CompanyId == access.CompanyId && unit.BranchId == access.BranchId)
            .Select(unit => unit.EmployerGroup).SingleAsync(ct);
        return row with { EmployerGroup = group };
    }

    public async Task<IReadOnlyList<ClientOption>> OperationClientsAsync(CancellationToken ct)
    {
        access.Require(Permission.Operations);
        return await ClientRows().Where(row => row.Active).OrderBy(row => row.Name).ThenBy(row => row.LocalId)
            .Select(row => new ClientOption(row.LocalId, row.Name)).ToListAsync(ct);
    }

    public async Task<Guid> AddClientAsync(ClientInput input, CancellationToken ct, bool preserveExistingBranchDetails = false)
    {
        access.RequireClients(db.ProductSlug, manage: true);
        var isSecurity = db.ProductSlug == "seguranca";
        var profile = isSecurity ? NormalizeSecurityProfile(input.SecurityProfile) : null;
        var active = isSecurity ? input.Active : null;
        var initialAddress = isSecurity ? PrepareSecurityClientAddress(input.InitialAddress) : null;
        if (initialAddress is not null && string.IsNullOrWhiteSpace(input.Address))
            input = input with { Address = $"{initialAddress.Street}, {initialAddress.Number}" };
        await LockClientDeliveryScopeAsync(ct);
        var name = Text(input.Name, "Nome", 150);
        var taxId = ClientTaxId(input.Document);
        var personType = NullIfEmpty(profile?.PersonType);
        RequireMatchingSecurityDocument(personType, taxId);
        var climateProfile = db.ProductSlug == "climatizacao" ? NormalizeClimateProfile(input.ClimateProfile, taxId) : null;
        var climateType = climateProfile?.PersonType;

        var client = taxId is null
            ? await db.Clients.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.TaxId == null && row.Name.ToLower() == name.ToLower(), ct)
            : await db.Clients.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.TaxId == taxId, ct);
        var newClient = client is null;
        if (personType is not null && client is not null &&
            (client.SecurityPersonType ?? SecurityClientTypes.Infer(client.TaxId)) is { } currentType && currentType != personType)
            throw new InvalidData("O tipo informado difere do cadastro existente. Edite a ficha do cliente para alterá-lo.");
        var completeType = !newClient && client?.SecurityPersonType is null && personType is not null;
        if (climateType is not null && client is not null &&
            (client.ClimatePersonType ?? SecurityClientTypes.Infer(client.TaxId)) is { } previousClimateType && previousClimateType != climateType)
            throw new InvalidData("O tipo informado difere do cadastro existente. Edite a ficha do cliente para alterá-lo.");
        var completeClimateType = !newClient && client?.ClimatePersonType is null && climateType is not null;
        client ??= new Client { CompanyId = access.CompanyId, Name = name, TaxId = taxId, SecurityTradeName = NullIfEmpty(profile?.TradeName),
            SecurityPersonType = personType, ClimatePersonType = climateType };
        var local = await db.ClientUnits.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && row.ClientId == client.Id, ct);
        var newLink = local is null;
        local ??= new ClientUnit { ClientId = client.Id, CompanyId = access.CompanyId, BranchId = access.BranchId, Active = active ?? true,
            PestRegisteredAt = db.ProductSlug == "dedetizacao" ? DateTimeOffset.UtcNow : null,
            RentalRegisteredAt = db.ProductSlug == "locacao" ? DateTimeOffset.UtcNow : null };
        if (!newLink && !local.Active && active != false)
            throw new InvalidData("Este cliente está arquivado nesta filial. Restaure o cadastro existente.");
        if (!newLink && local.Active && active == false)
            throw new InvalidData("Este cliente já está ativo nesta filial. Altere a situação pela ficha existente.");

        var addressToAdd = initialAddress is not null && (newLink || await CanAddSecurityClientAddressAsync(local, initialAddress, ct))
            ? initialAddress : null;
        var saveLink = newLink || !preserveExistingBranchDetails;
        if (saveLink)
        {
            await SetClimateClientAlarmOrderAsync(local, climateProfile?.AlarmOrder, ct);
            WriteClientContact(local, input, profile, climateProfile);
            if (newClient) db.Clients.Add(client);
            if (newLink) db.ClientUnits.Add(local);
            else local.Version++;
            security.Log(client.Id, "cliente.salvar", detail: db.ProductSlug == "climatizacao" ?
                newLink ? "Ficha vinculada à filial." : ClimateClientChanges(local, null) : null);
            if (newLink && !local.Active) LogClientStatus(local);
        }
        if (completeType)
        {
            client.SecurityPersonType = personType;
            client.Version++;
            if (!saveLink) security.Log(client.Id, "cliente.editar");
        }
        if (completeClimateType)
        {
            client.ClimatePersonType = climateType;
            client.Version++;
            security.Log(client.Id, "cliente.editar", detail: "Tipo de cliente");
        }
        if (addressToAdd is not null) AttachSecurityClientAddress(local, addressToAdd);
        if (saveLink || completeType || completeClimateType || addressToAdd is not null) await db.SaveChangesAsync(ct);
        return local.Id;
    }

    public async Task EditClientAsync(Guid id, ClientInput input, int version, int companyVersion, CancellationToken ct)
    {
        access.RequireClients(db.ProductSlug, manage: true);
        if (db.ProductSlug == "seguranca" && input.InitialAddress is { HasValues: true })
            throw new InvalidData("Use Endereços da filial para cadastrar ou editar o endereço de uma ficha existente.");
        var isSecurity = db.ProductSlug == "seguranca";
        var profile = isSecurity ? NormalizeSecurityProfile(input.SecurityProfile) : null;
        var active = isSecurity ? input.Active : null;
        await LockClientDeliveryScopeAsync(ct);
        var local = await FindLocalClientAsync(id, ct);
        var account = await db.Clients.SingleAsync(item => item.Id == local.ClientId && item.CompanyId == access.CompanyId, ct);
        if (!local.Active && active is null) throw new InvalidData("Restaure o cadastro antes de editar.");
        if (local.Version != version || account.Version != companyVersion) throw new ConcurrentEdit();
        var name = Text(input.Name, "Nome", 150);
        var taxId = ClientTaxId(input.Document);
        var tradeName = profile?.TradeName is string alias ? NullIfEmpty(alias) : account.SecurityTradeName;
        var personType = profile?.PersonType is string selected ? NullIfEmpty(selected) : account.SecurityPersonType;
        RequireMatchingSecurityDocument(personType, taxId);
        var climateProfile = db.ProductSlug == "climatizacao" ? NormalizeClimateProfile(input.ClimateProfile, taxId) : null;
        var climateType = climateProfile?.PersonType ?? account.ClimatePersonType;
        RequireMatchingSecurityDocument(climateType, taxId);
        await SetClimateClientAlarmOrderAsync(local, climateProfile?.AlarmOrder, ct);
        WriteClientContact(local, input, profile, climateProfile);
        if (account.Name != name || account.TaxId != taxId || account.SecurityTradeName != tradeName ||
            account.SecurityPersonType != personType || account.ClimatePersonType != climateType)
        {
            account.Name = name;
            account.TaxId = taxId;
            account.SecurityTradeName = tradeName;
            account.SecurityPersonType = personType;
            account.ClimatePersonType = climateType;
            account.Version++;
        }
        if (active is bool selectedStatus && local.Active != selectedStatus)
        {
            local.Active = selectedStatus;
            LogClientStatus(local);
        }
        local.Version++;
        security.Log(local.ClientId, "cliente.editar", detail: db.ProductSlug == "climatizacao" ? ClimateClientChanges(local, account) : null);
        await db.SaveChangesAsync(ct);
    }

    private string ClimateClientChanges(ClientUnit unit, Client? client)
    {
        var branch = db.Entry(unit);
        var changes = new List<string>();
        if (branch.Property(row => row.Address).OriginalValue != unit.Address) changes.Add("Endereço");
        if (branch.Property(row => row.Contact).OriginalValue != unit.Contact) changes.Add("Contato");
        if (branch.Property(row => row.Email).OriginalValue != unit.Email) changes.Add("E-mail");
        if (branch.Property(row => row.ClimatePhone).OriginalValue != unit.ClimatePhone) changes.Add("Telefone");
        if (branch.Property(row => row.ClimateNotes).OriginalValue != unit.ClimateNotes) changes.Add("Observações");
        if (branch.Property(row => row.ClimateAlarmAutomaticOrder).OriginalValue != unit.ClimateAlarmAutomaticOrder
            || branch.Property(row => row.ClimateAlarmOrderAssigneeId).OriginalValue != unit.ClimateAlarmOrderAssigneeId)
            changes.Add("Abertura automática de OS por alarme");
        if (client is not null)
        {
            var account = db.Entry(client);
            if (account.Property(row => row.Name).OriginalValue != client.Name) changes.Add("Nome");
            if (account.Property(row => row.TaxId).OriginalValue != client.TaxId) changes.Add("CPF ou CNPJ");
            if (account.Property(row => row.ClimatePersonType).OriginalValue != client.ClimatePersonType) changes.Add("Tipo de cliente");
        }
        return changes.Count == 0 ? "Campos cadastrais preservados." : string.Join(" · ", changes);
    }

    private async Task LockClientDeliveryScopeAsync(CancellationToken ct)
    {
        if (db.ProductSlug == "locacao" && !await DbScope.LockOpenRentalCompanyAsync(db, access.CompanyId, ct, exclusive: true))
            throw new MissingRecord();
        if (db.ProductSlug is "extintores" or "seguranca" or "locacao" or "dedetizacao" or "climatizacao"
            && !await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct))
            throw new MissingRecord();
        if (db.ProductSlug is "dedetizacao" or "seguranca" or "climatizacao" && !await DbScope.LockCompanyAsync(db, access.CompanyId, ct))
            throw new MissingRecord();
    }

    public async Task SetClientActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        access.RequireClients(db.ProductSlug, manage: true);
        if (db.ProductSlug is "extintores" or "seguranca" or "locacao" || !active && db.Prefix is "climatizacao_" or "sst_" or "dedetizacao_")
        {
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
            if (db.Prefix == "climatizacao_") await RequireClimateClientsWithoutActiveSitesAsync([id], ct);
            if (db.Prefix == "sst_" && await db.SstEstablishments.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == id && row.Active, ct))
                throw new InvalidData("Arquive os estabelecimentos ativos deste empregador antes de arquivá-lo.");
            if (db.Prefix == "sst_" && await db.SstProjects.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == id && row.Status == SstRelationships.Current, ct))
                throw new InvalidData("Encerre os contratos ativos deste empregador antes de arquivá-lo.");
            if (db.Prefix == "sst_" && await db.SstThirdParties.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == id && row.Active, ct))
                throw new InvalidData("Arquive os terceiros ativos deste empregador antes de arquivá-lo.");
            if (db.Prefix == "dedetizacao_" && await db.PestAssets.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == id && row.Active, ct))
                throw new InvalidData("Arquive os cadastros ativos de manejo deste cliente primeiro.");
            if (db.Prefix == "dedetizacao_" && await db.PestVisits.AnyAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
                && row.ClientUnitId == id && row.Cancelled == null && row.Completed == null, ct))
                throw new InvalidData("Conclua ou cancele as visitas agendadas para este cliente.");
        }
        var local = await FindLocalClientAsync(id, ct);
        if (local.Version != version) throw new ConcurrentEdit();
        if (local.Active == active) return;
        ApplyClientStatus(local, active);
        await db.SaveChangesAsync(ct);
    }

    private void ApplyClientStatus(ClientUnit local, bool active)
    {
        local.Active = active;
        local.Version++;
        LogClientStatus(local);
    }

    private void LogClientStatus(ClientUnit local) =>
        security.Log(local.ClientId, local.Active ? "cliente.restaurar" : "cliente.arquivar");

    private async Task<ClientUnit> FindLocalClientAsync(Guid id, CancellationToken ct)
    {
        return await db.ClientUnits.SingleOrDefaultAsync(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId
            && row.Id == id, ct) ?? throw new MissingRecord();
    }

    private void WriteClientContact(ClientUnit unit, ClientInput input, SecurityClientProfile? profile, ClimateClientProfile? climateProfile)
    {
        var address = Text(input.Address, "Endereço", 250, required: db.ProductSlug != "climatizacao");
        var contact = Text(input.Contact, "Contato", 150, required: false);
        var email = Email(input.Email, required: false);
        var employerGroup = db.ProductSlug == "sst" && input.EmployerGroup is not null
            ? Text(input.EmployerGroup, "Grupo do empregador", 100, false) : null;
        unit.Address = address;
        unit.Contact = contact;
        unit.Email = email;
        if (profile?.Phone is string phone) unit.SecurityPhone = NullIfEmpty(phone);
        if (climateProfile?.Phone is string climatePhone) unit.ClimatePhone = NullIfEmpty(climatePhone);
        if (climateProfile?.Notes is string climateNotes) unit.ClimateNotes = NullIfEmpty(climateNotes);
        if (profile?.WhatsApp is string whatsapp) unit.SecurityWhatsapp = NullIfEmpty(whatsapp);
        if (profile?.Notes is string notes) unit.SecurityNotes = NullIfEmpty(notes);
        if (employerGroup is not null) unit.EmployerGroup = NullIfEmpty(employerGroup);
    }

    public bool MayEditCompany => db.ProductSlug == "climatizacao" ? access.CanManageSettings(db.ProductSlug, companyOnly: true)
        : access.Units.Any(unit => unit.CompanyId == access.CompanyId && unit.IsHeadquarters && unit.Administrator && unit.Active);

    public async Task<Company> ProfileAsync(CancellationToken ct)
    {
        access.RequireAdmin();
        var row = await db.Companies.AsNoTracking().SingleAsync(item => item.Id == access.CompanyId, ct);
        if (db.ProductSlug == "seguranca")
        {
            security.Log(row.Id, "empresa.consultar");
            await db.SaveChangesAsync(ct);
        }
        return row;
    }

    public async Task UpdateCompanyAsync(string name, string? document, int version, CancellationToken ct, SecurityCompanyProfile? securityProfile = null)
    {
        access.RequireAdmin();
        if (!MayEditCompany) throw new AccessDenied();
        var isSecurity = db.ProductSlug == "seguranca";
        if (!isSecurity && securityProfile is not null) throw new InvalidData("A ficha comercial está disponível em Segurança Eletrônica.");
        if (isSecurity)
        {
            var matrix = access.Units.Single(unit => unit.CompanyId == access.CompanyId && unit.IsHeadquarters && unit.Administrator && unit.Active);
            if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, matrix.BranchId, ct)
                || !await DbScope.BranchAdministratorAsync(db, access.CompanyId, matrix.BranchId, access.User.Id, ct)
                || !await DbScope.LockCompanyAsync(db, access.CompanyId, ct)) throw new AccessDenied();
        }

        var company = await db.Companies.SingleAsync(row => row.Id == access.CompanyId, ct);
        if (company.Version != version) throw new ConcurrentEdit();
        var legalName = Text(name, "Razão social", 150);
        var taxId = TaxId(document);

        var profileJson = securityProfile is null ? null : NormalizeSecurityCompanyProfile(securityProfile);
        company.Name = legalName;
        company.TaxId = taxId;
        if (profileJson is not null) company.SecurityCompanyProfileJson = profileJson;
        company.Version++;
        security.Log(company.Id, "empresa.editar");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) when (isSecurity) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (isSecurity && error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("Este documento já foi cadastrado neste segmento."); }
    }

    public async Task<IReadOnlyList<Branch>> BranchesAsync(CancellationToken ct)
    {
        access.RequireAdmin();
        var ids = access.Units.Where(unit => unit.CompanyId == access.CompanyId && unit.Administrator).Select(unit => unit.BranchId).ToArray();
        return await db.Branches.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && ids.Contains(row.Id))
            .OrderByDescending(row => row.Headquarters).ThenBy(row => row.Name).ToListAsync(ct);
    }

    public async Task UpdateBranchAsync(Guid id, string name, string city, int version, CancellationToken ct)
    {
        var branch = await FindBranchAsync(id, ct);
        if (branch.Version != version) throw new ConcurrentEdit();
        branch.Name = Text(name, "Nome", 150);
        branch.City = Text(city, "Cidade", 100);
        branch.Version++;
        security.Log(id, "filial.editar");
        await db.SaveChangesAsync(ct);
    }

    public async Task SetBranchActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        var branch = await FindBranchAsync(id, ct);
        if (branch.Version != version) throw new ConcurrentEdit();
        if (branch.Active == active) return;
        if (!active && (branch.Headquarters || branch.Id == access.BranchId))
            throw new InvalidData("Selecione outra unidade para arquivar a filial. A matriz permanece disponível.");
        if (!active && (!await DbScope.LockActiveBranchAsync(db, branch.CompanyId, id, ct)
            || await DbScope.UnfinishedOrdersAsync(db, branch.CompanyId, id, ct)))
            throw new InvalidData("Conclua ou arquive as operações em andamento nesta filial.");
        if (!active && db.ProductSlug == "dedetizacao" && await db.PestVisits.AnyAsync(row => row.CompanyId == branch.CompanyId
            && row.BranchId == id && row.Cancelled == null && row.Completed == null, ct))
            throw new InvalidData("Conclua ou cancele as visitas agendadas nesta filial.");
        if (!active && db.ProductSlug == "dedetizacao" && await db.PestRoutes.AnyAsync(row => row.CompanyId == branch.CompanyId
            && row.BranchId == id && row.Status == PestRouting.Planned, ct))
            throw new InvalidData("Conclua ou cancele os roteiros programados nesta filial.");
        if (!active && db.ProductSlug == "dedetizacao" && await PestEquipmentService.HasOutstandingAsync(db, branch.CompanyId, id, null, ct))
            throw new InvalidData("Devolva os equipamentos e EPIs em uso nesta filial.");
        if (!active && await DbScope.OpenTicketsAsync(db, branch.CompanyId, id, ct))
            throw new InvalidData("Resolva ou cancele os chamados em aberto nesta filial.");
        branch.Active = active;
        branch.Version++;
        security.Log(id, active ? "filial.restaurar" : "filial.arquivar");
        await db.SaveChangesAsync(ct);
    }

    private async Task<Branch> FindBranchAsync(Guid id, CancellationToken ct)
    {
        access.RequireAdmin();
        if (!access.Units.Any(unit => unit.CompanyId == access.CompanyId && unit.BranchId == id && unit.Administrator))
            throw new MissingRecord();
        return await db.Branches.SingleOrDefaultAsync(branch => branch.Id == id && branch.CompanyId == access.CompanyId, ct)
            ?? throw new MissingRecord();
    }

    public async Task<Guid> AddBranchAsync(string name, string city, CancellationToken ct)
    {
        access.RequireAdmin();
        var row = new Branch { CompanyId = access.CompanyId, Name = Text(name, "Nome", 150), City = Text(city, "Cidade", 100) };
        db.Branches.Add(row);
        await db.SaveChangesAsync(ct);
        DbScope.Context(db, access.CompanyId, access.Units.Where(item => item.CompanyId == access.CompanyId)
            .Select(item => item.BranchId).Append(row.Id), access.Unit.Can(Permission.Clinical) ? access.BranchId : null);
        db.Memberships.Add(new Membership { CompanyId = row.CompanyId, BranchId = row.Id, AccountId = access.User.Id,
            Role = Roles.Administrator, Permissions = access.Unit.Permissions.Where(p => p != Permission.Clinical).ToArray() });
        if (db.ProductSlug == "climatizacao") db.ClimateReferences.AddRange(ClimateReference.TypesFor(row));
        security.Log(row.Id, "filial.criar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<IReadOnlyList<ReportRow>> ReportAsync(DateOnly from, DateOnly to, Guid? branch, bool consolidated, bool export, CancellationToken ct,
        bool includeAmounts = true)
    {
        access.Require(Permission.Reports);
        if (from > to || to.DayNumber - from.DayNumber > 740) throw new InvalidData("Selecione um período válido de até 740 dias.");
        if (consolidated) access.RequireAdmin();
        var branches = consolidated
            ? access.Units.Where(item => item.CompanyId == access.CompanyId && item.Administrator && (branch is null || item.BranchId == branch)).ToArray()
            : [access.Unit];
        if ((!consolidated && branch.HasValue && branch != access.BranchId) || branches.Length == 0) throw new AccessDenied();
        var ids = branches.Select(item => item.BranchId).ToArray();
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var limit = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var rows = await db.Orders.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && ids.Contains(item.BranchId)
            && (!item.Archived || item.Closed != null) && item.Created < limit
            && (item.Created >= start || item.Closed == null || item.Closed >= start))
            .Select(item => new { item.Id, item.BranchId, item.Created, item.Closed, item.Due, item.Amount }).ToListAsync(ct);
        var billsByOrder = new Dictionary<Guid, decimal>();
        var billsByBranch = new Dictionary<Guid, decimal>();
        var receiptsByBranch = new Dictionary<Guid, decimal>();
        bool CanViewRevenue(AllowedUnit unit) =>
            includeAmounts && unit.Can(Permission.Finance) && (db.ProductSlug != "sst" || unit.Can(Permission.Operations));
        var financeIds = branches.Where(CanViewRevenue).Select(unit => unit.BranchId).ToArray();
        if (db.ProductSlug == "climatizacao" && financeIds.Length > 0)
        {
            var billRows = db.ClimateBills.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && financeIds.Contains(item.BranchId));
            billsByOrder = await (from bill in billRows
                join order in db.Orders.AsNoTracking() on bill.OrderId equals (Guid?)order.Id
                where bill.EventId != null && order.Closed >= start && order.Closed < limit
                group bill by order.Id into linked
                select new { OrderId = linked.Key, Amount = linked.Sum(row => row.Cancelled == null ? row.Amount : 0m) })
                .ToDictionaryAsync(row => row.OrderId, row => row.Amount, ct);
            billsByBranch = await billRows.Where(row => row.EventId == null && row.Cancelled == null && row.Kind != ClimateBilling.Expense
                    && row.DueOn >= from && row.DueOn <= to).GroupBy(row => row.BranchId)
                .Select(rows => new { BranchId = rows.Key, Amount = rows.Sum(row => row.Amount) })
                .ToDictionaryAsync(row => row.BranchId, row => row.Amount, ct);
        }
        if (db.ProductSlug == "dedetizacao" && financeIds.Length > 0)
        {
            var titles = db.WorkshopReceivables.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && financeIds.Contains(item.BranchId));
            billsByOrder = await (from bill in titles
                join order in db.Orders.AsNoTracking() on bill.OrderId equals (Guid?)order.Id
                where order.Closed >= start && order.Closed < limit
                select new { order.Id, Amount = bill.CancelledAt == null ? bill.Amount : 0m })
                .ToDictionaryAsync(item => item.Id, item => item.Amount, ct);
            billsByBranch = await titles.Where(row => row.OrderId == null && row.CancelledAt == null && row.IssuedOn >= from && row.IssuedOn <= to)
                .GroupBy(row => row.BranchId).Select(group => new { Branch = group.Key, Amount = group.Sum(row => row.Amount) })
                .ToDictionaryAsync(row => row.Branch, row => row.Amount, ct);
        }
        if (db.ProductSlug == "agua-e-gas" && financeIds.Length > 0)
        {
            billsByBranch = await db.WaterCounterSales.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && financeIds.Contains(row.BranchId)
                    && ((row.Day >= from && row.Day <= to) || (row.CancelDay >= from && row.CancelDay <= to)))
                .GroupBy(row => row.BranchId).Select(group => new { Branch = group.Key,
                    Amount = group.Sum(row => (row.Day >= from && row.Day <= to ? row.Total : 0m)
                        - (row.CancelDay >= from && row.CancelDay <= to ? row.Total : 0m)) })
                .ToDictionaryAsync(row => row.Branch, row => row.Amount, ct);
            var issuedFrom = from;
            var supplyCharges = await (from charge in db.WaterSupplyCharges.AsNoTracking()
                join title in db.WorkshopReceivables.AsNoTracking() on new { charge.CompanyId, charge.BranchId, Id = charge.ReceivableId }
                    equals new { title.CompanyId, title.BranchId, title.Id }
                where charge.CompanyId == access.CompanyId && financeIds.Contains(charge.BranchId) && title.CancelledAt == null
                    && title.IssuedOn >= issuedFrom && title.IssuedOn <= to
                group title by title.BranchId into chargesByUnit
                select new { Branch = chargesByUnit.Key, Amount = chargesByUnit.Sum(row => row.Amount) }).ToListAsync(ct);
            foreach (var item in supplyCharges) billsByBranch[item.Branch] = billsByBranch.GetValueOrDefault(item.Branch) + item.Amount;
        }
        var usesReceiptLedger = db.ProductSlug is "seguranca" or "locacao" or "sst";
        if (usesReceiptLedger && financeIds.Length > 0)
        {
            var titles = db.WorkshopReceivables.AsNoTracking().Where(item => item.CompanyId == access.CompanyId && financeIds.Contains(item.BranchId));
            var closedOrderIds = rows.Where(item => item.Closed >= start && item.Closed < limit).Select(item => item.Id).ToArray();
            billsByOrder = await titles.Where(item => item.OrderId.HasValue && closedOrderIds.Contains(item.OrderId.Value))
                .ToDictionaryAsync(item => item.OrderId!.Value, _ => 0m, ct);
            billsByBranch = await titles.Where(item => item.CancelledAt == null && item.IssuedOn >= from && item.IssuedOn <= to)
                .GroupBy(item => item.BranchId).Select(group => new { Branch = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.Branch, item => item.Amount, ct);
            receiptsByBranch = await db.WorkshopReceiptPayments.AsNoTracking().Where(item => item.CompanyId == access.CompanyId
                    && financeIds.Contains(item.BranchId) && item.ReceivedOn >= from && item.ReceivedOn <= to)
                .GroupBy(item => item.BranchId).Select(group => new { Branch = group.Key, Amount = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.Branch, item => item.Amount, ct);
        }
        var result = branches.Select(unit =>
        {
            var local = rows.Where(item => item.BranchId == unit.BranchId).ToArray();
            var closed = local.Where(item => item.Closed >= start && item.Closed < limit).ToArray();
            return new ReportRow(unit.BranchId, unit.Branch, local.Count(item => item.Created >= start),
                closed.Count(item => item.Closed <= item.Due), closed.Length,
                CanViewRevenue(unit) ? closed.Sum(item => billsByOrder.GetValueOrDefault(item.Id, item.Amount))
                    + billsByBranch.GetValueOrDefault(unit.BranchId) : null,
                local.Count(item => item.Closed == null || item.Closed >= limit),
                usesReceiptLedger && CanViewRevenue(unit) ? receiptsByBranch.GetValueOrDefault(unit.BranchId) : null);
        }).ToArray();
        security.Log(Guid.Empty, export ? "relatorio.exportar" : "relatorio.consultar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    private string? ClientTaxId(string? input) => db.ProductSlug == "sst" ? SstTaxId(input) : TaxId(input);

    internal static string? SstTaxId(string? input) => string.IsNullOrWhiteSpace(input) ? null
        : Esocial.NormalizeDocument(input) ?? throw new InvalidData("Informe CPF com 11 dígitos ou CNPJ com 14 posições e os dois dígitos finais numéricos.");

    internal static string? TaxId(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var value = string.Concat(input.Where(char.IsAsciiDigit));
        if (value.Length is not (11 or 14) || input.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('.' or '-' or '/' or ' ')))
            throw new InvalidData("Informe CPF com 11 dígitos ou CNPJ com 14 dígitos.");
        return value;
    }

    public static string Text(string? value, string label, int max, bool required = true)
    {
        var result = value?.Trim() ?? "";
        if ((required && result.Length == 0) || result.Length > max)
            throw new InvalidData($"{label}: informe um valor válido de até {max} caracteres.");
        return result;
    }

    internal static string Email(string? input, bool required = true)
    {
        var value = Text(input, "E-mail", 254, required);
        if (value.Length > 0 && (!MailAddress.TryCreate(value, out var address) || address.Address != value))
            throw new InvalidData("Informe um e-mail válido.");
        return value.ToLowerInvariant();
    }
}
