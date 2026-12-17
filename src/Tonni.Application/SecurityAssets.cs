using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityAssetInput(Guid SiteId, Guid SystemId, string Name, string? Serial, int? Channels,
    string? Communication, string? TechnicalReference, string? Storage, string? Retention, DateOnly? WarrantyUntil, int Version = 0,
    SecurityAssetSpecifications? Specifications = null, int? FieldConfigurationVersion = null, bool? Active = null);
public sealed record SecurityAssetSpecifications(string? Manufacturer = null, string? Brand = null, string? Model = null, int? ConnectedPoints = null,
    string? CctvTechnology = null, string? Battery = null, DateOnly? InstalledOn = null, string? Ownership = null, string? InstallationSpot = null,
    string? Description = null)
{
    public static SecurityAssetSpecifications From(InstalledSecurityAsset asset) => new(asset.Manufacturer, asset.Brand, asset.Model, asset.ConnectedPoints,
        asset.CctvTechnology, asset.Battery, asset.InstalledOn, asset.Ownership, asset.InstallationSpot, asset.Description);
}
public sealed record SecurityAssetFilter(string? Search = null, Guid? ClientUnitId = null, Guid? SiteId = null, Guid? SystemId = null, bool? Active = true)
{
    public string Situation => Active switch { true => "ativos", false => "arquivados", _ => "todos" };

    public static SecurityAssetFilter FromQuery(string? search, Guid? client, Guid? site, Guid? system, string? situation, bool archived)
    {
        bool? active = situation?.Trim().ToLowerInvariant() switch
        {
            null or "" => !archived,
            "ativos" => true,
            "arquivados" => false,
            "todos" => null,
            _ => throw new InvalidData("Selecione uma situação válida para os equipamentos.")
        };
        return new(search, client, site, system, active);
    }
}

public sealed record SecurityAssetOption(Guid Id, Guid SiteId, Guid SystemId, string Name, string? Serial, bool Active)
{
    public string Label => Name + (Serial is null ? "" : " · " + Serial) + (Active ? "" : " (arquivado)");
}
public sealed record SecurityAssetRow
{
    public required InstalledSecurityAsset Asset { get; init; }
    public required string Site { get; init; }
    public required string System { get; init; }
    public required string Client { get; init; }
    public Guid ClientUnitId { get; init; }
    public required string SiteAddress { get; init; }
    [JsonIgnore] public string? AddressDetailsJson { get; init; }
    public SecuritySiteAddress? AddressDetails => AddressDetailsJson is { } json ? JsonSerializer.Deserialize<SecuritySiteAddress>(json) : null;
}

public sealed class SecurityAssets(TonniDb db, Access access, AccessService audit, SecurityOperations security)
{
    public const string Title = "Centrais, câmeras e equipamentos";

    private IQueryable<SecurityAssetRow> Rows() =>
        from asset in Scope(db, access).AsNoTracking()
        join site in db.SecuritySites.AsNoTracking() on new { asset.CompanyId, asset.BranchId, Id = asset.SiteId }
            equals new { site.CompanyId, site.BranchId, site.Id }
        join system in db.SecuritySystems.AsNoTracking() on new { asset.CompanyId, asset.BranchId, asset.SiteId, Id = asset.SystemId }
            equals new { system.CompanyId, system.BranchId, system.SiteId, system.Id }
        join local in db.ClientUnits.AsNoTracking() on site.ClientUnitId equals local.Id
        join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
        select new SecurityAssetRow
        {
            Asset = asset, Site = site.Name, System = system.Name, Client = client.Name, ClientUnitId = local.Id,
            SiteAddress = site.Address, AddressDetailsJson = site.AddressDetailsJson
        };

    public async Task<SecurityAssetFieldConfiguration> FormConfigurationAsync(CancellationToken ct)
    {
        security.Require();
        return SecurityAssetFields.From(await WorkService.CurrentCompanySettingsAsync(db, access.CompanyId, ct));
    }

    public async Task<IReadOnlyList<SecurityOption>> FilterClientsAsync(CancellationToken ct)
    {
        security.Require();
        var clients = from local in db.ClientUnits.AsNoTracking()
                      join client in db.Clients.AsNoTracking() on local.ClientId equals client.Id
                      where local.CompanyId == access.CompanyId && local.BranchId == access.BranchId
                      orderby client.Name, local.Id
                      select new SecurityOption(local.Id, client.Name);
        return await clients.ToListAsync(ct);
    }

    public Task<IReadOnlyList<SecurityAssetRow>> ListAsync(string? search, Guid? site, Guid? system, bool archived,
        int offset, int count, CancellationToken ct) => ListAsync(new(search, SiteId: site, SystemId: system, Active: !archived), offset, count, ct);

    public async Task<IReadOnlyList<SecurityAssetRow>> ListAsync(SecurityAssetFilter filter, int offset, int count, CancellationToken ct)
    {
        security.Require();
        var rows = Rows();
        if (filter.Active is bool active) rows = rows.Where(row => row.Asset.Active == active);
        if (filter.ClientUnitId is Guid client) rows = rows.Where(row => row.ClientUnitId == client);
        if (filter.SiteId is Guid site) rows = rows.Where(row => row.Asset.SiteId == site);
        if (filter.SystemId is Guid system) rows = rows.Where(row => row.Asset.SystemId == system);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            rows = rows.Where(row => row.Asset.Name.Contains(term) ||
                (row.Asset.Serial != null && row.Asset.Serial.Contains(term)) || (row.Asset.Manufacturer != null && row.Asset.Manufacturer.Contains(term))
                || (row.Asset.Brand != null && row.Asset.Brand.Contains(term)) || (row.Asset.Model != null && row.Asset.Model.Contains(term)));
        }
        return await rows.OrderBy(row => row.Asset.Name).ThenBy(row => row.Asset.Id).Skip(offset).Take(count).ToListAsync(ct);
    }

    public async Task<SecurityAssetRow> DetailAsync(Guid id, CancellationToken ct)
    {
        security.Require();
        var row = await Rows().SingleOrDefaultAsync(item => item.Asset.Id == id, ct) ?? throw new MissingRecord();
        audit.Log(id, "seguranca.equipamento_consultar");
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<SecurityAssetOption>> OptionsAsync(CancellationToken ct, Guid? include = null, bool archived = false)
    {
        security.Require();
        return await Scope(db, access).AsNoTracking().Where(row => archived || row.Active || row.Id == include)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row =>
                new SecurityAssetOption(row.Id, row.SiteId, row.SystemId, row.Name, row.Serial, row.Active)).ToListAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, SecurityAssetInput input, CancellationToken ct, Guid? expectedClient = null)
    {
        await LockAsync(ct);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new InstalledSecurityAsset
        {
            CompanyId = access.CompanyId, BranchId = access.BranchId, SiteId = input.SiteId, SystemId = input.SystemId
        };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active && input.Active is null) throw new InvalidData("Restaure o equipamento antes de editá-lo.");
        if (row.SiteId != input.SiteId || row.SystemId != input.SystemId)
            throw new InvalidData("A unidade e o sistema do equipamento permanecem vinculados ao cadastro original.");
        if (!id.HasValue || (!row.Active && input.Active == true)) await CheckParentAsync(row, ct, expectedClient);
        var configuration = await FormConfigurationAsync(ct);
        if (input.FieldConfigurationVersion is int expected && expected != configuration.Version)
            throw new ConcurrentEdit("A configuração dos campos mudou. Confira os campos obrigatórios e tente novamente.");
        if (input.Channels is < 1 or > 100000) throw new InvalidData("Informe entre 1 e 100.000 canais ou zonas.");
        if (input.WarrantyUntil is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data válida para a garantia.");
        var serial = CompanyService.Text(input.Serial, "Número de série", 100, false);
        if (serial.Length > 0 && await Scope(db, access).AnyAsync(item => item.Id != row.Id && item.Serial == serial, ct))
            throw new ConcurrentEdit("Já existe um equipamento com esse número de série na filial.");
        row.Name = CompanyService.Text(input.Name, "Equipamento", 150);
        row.Serial = serial.Length > 0 ? serial : null;
        row.Channels = input.Channels;
        row.Communication = CompanyService.Text(input.Communication, "Comunicação", 120, false);
        row.TechnicalReference = CompanyService.Text(input.TechnicalReference, "Referência técnica", 160, false);
        row.Storage = CompanyService.Text(input.Storage, "Armazenamento", 120, false);
        row.Retention = CompanyService.Text(input.Retention, "Retenção informada", 120, false);
        row.WarrantyUntil = input.WarrantyUntil;
        if (input.Specifications is { } specifications) ApplySpecifications(row, specifications);
        if (row.InstalledOn is DateOnly installation && row.WarrantyUntil is DateOnly warranty && warranty < installation)
            throw new InvalidData("A garantia deve terminar na data da instalação ou depois dela.");
        SecurityAssetFields.RequireConfiguredFields(row, configuration);
        row.FieldConfigurationVersion = configuration.Version;
        if (input.Active is bool active && row.Active != active) ApplyStatus(row, active);
        if (id.HasValue) row.Version++;
        else db.SecurityAssets.Add(row);
        audit.Log(row.Id, id.HasValue ? "seguranca.equipamento_editar" : "seguranca.equipamento_criar",
            detail: $"Revisão dos campos: {configuration.Version}");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    private static void ApplySpecifications(InstalledSecurityAsset row, SecurityAssetSpecifications input)
    {
        if (input.ConnectedPoints is < 0 or > 100000) throw new InvalidData("Informe entre 0 e 100.000 pontos ligados.");
        if (input.InstalledOn is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data válida para a instalação.");
        row.Manufacturer = Optional(input.Manufacturer, "Fabricante", 100);
        row.Brand = Optional(input.Brand, "Marca", 100);
        row.Model = Optional(input.Model, "Modelo", 100);
        row.ConnectedPoints = input.ConnectedPoints;
        row.CctvTechnology = Choice(input.CctvTechnology, "Tecnologia do CFTV", SecurityAssetFields.CctvTechnologies);
        row.Battery = Optional(input.Battery, "Bateria", 160);
        row.InstalledOn = input.InstalledOn;
        row.Ownership = Choice(input.Ownership, "Propriedade do equipamento", SecurityAssetFields.OwnershipOptions);
        row.InstallationSpot = Optional(input.InstallationSpot, "Local de instalação", 100);
        row.Description = Optional(input.Description, "Descrição do equipamento", 2000);
    }

    private static string? Choice(string? value, string label, IReadOnlyList<string> options)
    {
        var choice = Optional(value, label, 40);
        if (choice is not null && !options.Contains(choice, StringComparer.Ordinal)) throw new InvalidData("Confira a opção de " + label + ".");
        return choice;
    }

    private static string? Optional(string? value, string field, int length) =>
        CompanyService.Text(value, field, length, false) is { Length: > 0 } text ? text : null;

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await FindAsync(id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active) await CheckParentAsync(row, ct);
        ApplyStatus(row, active);
        row.Version++;
        await db.SaveChangesAsync(ct);
    }

    private void ApplyStatus(InstalledSecurityAsset row, bool active)
    {
        row.Active = active;
        audit.Log(row.Id, active ? "seguranca.equipamento_restaurar" : "seguranca.equipamento_arquivar");
    }

    private Task<InstalledSecurityAsset> FindAsync(Guid id, CancellationToken ct) => FindAsync(db, access, id, ct);

    private static async Task<InstalledSecurityAsset> FindAsync(TonniDb db, Access access, Guid id, CancellationToken ct) =>
        await Scope(db, access).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    internal static async Task<InstalledSecurityAsset?> ResolveAsync(TonniDb db, Access access, Guid site, Guid? system,
        Guid? asset, bool requireActive, CancellationToken ct)
    {
        if (!asset.HasValue) return null;
        var row = await Scope(db, access).SingleOrDefaultAsync(item => item.Id == asset && item.SiteId == site && item.SystemId == system, ct);
        if (row is null || (requireActive && !row.Active))
            throw new InvalidData(requireActive ? "Escolha um equipamento ativo do sistema selecionado." : "O equipamento deve pertencer ao sistema selecionado.");
        return row;
    }

    private static IQueryable<InstalledSecurityAsset> Scope(TonniDb db, Access access) => db.SecurityAssets
        .Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private async Task CheckParentAsync(InstalledSecurityAsset row, CancellationToken ct, Guid? expectedClient = null)
    {
        var system = await security.SystemAsync(row.SystemId, ct);
        if (system.System.SiteId != row.SiteId || !system.System.Active ||
            !await DbScope.ActiveSecurityRecordAsync(db, row.CompanyId, row.BranchId, row.SiteId, false, ct))
            throw new InvalidData("Escolha um sistema ativo da unidade selecionada.");
        if (expectedClient.HasValue && (await security.SiteAsync(row.SiteId, ct)).Site.ClientUnitId != expectedClient)
            throw new InvalidData("Escolha uma unidade monitorada deste cliente.");
    }

    private async Task LockAsync(CancellationToken ct)
    {
        security.Require();
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }
}
