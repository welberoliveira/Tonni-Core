using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateSitradInput(string? Name, Guid? Client, string? Server, string? Username, string? Password,
    string? CertificateSha256, bool Active = true, int Version = 0)
{
    public override string ToString() => $"Conexão Sitrad (revisão {Version}).";
}

public sealed class ClimateSitradView
{
    public Guid Id { get; init; }
    public ushort Number { get; init; }
    public required string Name { get; init; }
    public Guid? Client { get; init; }
    public string? ClientName { get; init; }
    public required string Server { get; init; }
    public required string Username { get; init; }
    public string? CertificateSha256 { get; init; }
    public bool Active { get; init; }
    public bool HasCollector { get; init; }
    public int Version { get; init; }
    public string Code => RecordCode.Format(Number, ClimateSitradConnections.Prefix);
}

public sealed record ClimateSitradPage(IReadOnlyList<ClimateSitradView> Rows, bool More);
public sealed record ClimateSitradPointInput(Guid Sensor, int Instrument, string? Channel, int Version = 0);
public sealed record ClimateSitradPointView(Guid Sensor, string SensorName, string Hardware, string Unit, bool Active, int Instrument, string Channel, int Version);
public sealed record ClimateSitradDetail(ClimateSitradView Connection, IReadOnlyList<ClimateSitradPointView> Points);
public sealed record ClimateSitradChoice(Guid Id, string Name);

public sealed class ClimateSitradConnections(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection)
{
    public const string Path = "/integracoes/sitrad";
    public const string Title = "Conexões Sitrad";
    public const string Prefix = "SI";
    private const int PageSize = 25;

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<ClimateSitradConnection> Connections => Local(db.ClimateSitradConnections);
    private IQueryable<ClimateSitradPoint> Points => Local(db.ClimateSitradPoints);

    public static bool CanRead(AllowedUnit unit) => ClimatePermissions.CanMonitor(unit, ClimatePermissions.ModulesRead)
        && (unit.Administrator || unit.Can(ClimatePermissions.IoTCustom));

    public bool May(string action) => db.ProductSlug == "climatizacao" && access.Current is { } unit && CanRead(unit)
        && ClimatePermissions.CanMonitor(unit, action);

    private void Require(string action)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        if (!May(action)) throw new AccessDenied();
    }

    private async Task LockAsync(string action, CancellationToken ct)
    {
        Require(action);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private IQueryable<ClimateSitradView> Directory()
    {
        var showConfiguration = May(ClimatePermissions.ModulesConfigure);
        return from row in Connections.AsNoTracking()
        select new ClimateSitradView
        {
            Id = row.Id, Number = row.Number, Name = row.Name, Client = row.ClientUnitId,
            ClientName = (from unit in Local(db.ClientUnits) join client in db.Clients on unit.ClientId equals client.Id
                          where unit.Id == row.ClientUnitId select client.Name).FirstOrDefault(),
            Server = showConfiguration ? row.Server : "", Username = showConfiguration ? row.Username : "",
            CertificateSha256 = showConfiguration ? row.CertificateSha256 : null, Active = row.Active,
            HasCollector = row.CollectorKeyHash != null, Version = row.Version
        };
    }

    public async Task<ClimateSitradPage> ListAsync(string? search, bool inactive, int page, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        var term = CompanyService.Text(search, "Busca", 120, false);
        var matches = Connections.AsNoTracking().Where(row => inactive ? !row.Active : row.Active);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            matches = matches.Where(row => row.Name.Contains(term) || row.Number == code);
        }
        var rows = await Directory().Where(row => matches.Any(record => record.Id == row.Id))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        audit.Log(Guid.Empty, "clima.sitrad_listar");
        await db.SaveChangesAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<ClimateSitradDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        var connection = await Directory().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var points = await (from point in Points.AsNoTracking()
                            join sensor in Local(db.ClimateSensors).AsNoTracking() on point.SensorId equals sensor.Id
                            where point.ConnectionId == id
                            orderby sensor.Name, sensor.Id
                            select new ClimateSitradPointView(sensor.Id, sensor.Name, sensor.Hardware, sensor.Unit, sensor.Active,
                                point.Instrument, point.Channel, point.Version)).ToArrayAsync(ct);
        audit.Log(id, "clima.sitrad_consultar");
        await db.SaveChangesAsync(ct);
        return new(connection, points);
    }

    public async Task<IReadOnlyList<ClimateSitradChoice>> ClientsAsync(string? search, Guid? selected, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesRead);
        if (!May(ClimatePermissions.ModulesPair) && !May(ClimatePermissions.ModulesConfigure)) throw new AccessDenied();
        var term = CompanyService.Text(search, "Busca de cliente", 120, false);
        return await (from unit in Local(db.ClientUnits).AsNoTracking()
                      join client in db.Clients.AsNoTracking() on unit.ClientId equals client.Id
                      where unit.Id == selected || unit.Active && (term.Length == 0 || client.Name.Contains(term))
                      orderby unit.Id == selected descending, client.Name, unit.Id
                      select new ClimateSitradChoice(unit.Id, client.Name)).Take(40).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateSitradInput input, CancellationToken ct)
    {
        await LockAsync(id.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair, ct);
        var row = id is Guid key ? await Connections.SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord()
            : new ClimateSitradConnection { Id = Guid.NewGuid(), CompanyId = access.CompanyId, BranchId = access.BranchId };
        if (id.HasValue && input.Version != row.Version) throw new ConcurrentEdit();
        if (id.HasValue && input.Active != row.Active) Require(ClimatePermissions.DevicesRetire);

        var name = CompanyService.Text(input.Name, "Nome da conexão", 120);
        var username = CompanyService.Text(input.Username, "Usuário da API", 120);
        if (name.Any(char.IsControl) || username.Any(char.IsControl) || username.Contains(':'))
            throw new InvalidData("Confira o nome da conexão e o usuário da API.");
        var server = NormalizeServer(input.Server);
        var certificate = CompanyService.Text(input.CertificateSha256, "Impressão SHA-256 do certificado", 64, false).ToUpperInvariant();
        if (certificate.Length != 0 && (certificate.Length != 64 || !certificate.All(Uri.IsHexDigit)))
            throw new InvalidData("Informe os 64 dígitos hexadecimais da impressão SHA-256.");
        var pin = certificate.Length == 0 ? null : certificate;
        var password = input.Password;
        var newPassword = !string.IsNullOrEmpty(password);
        if (!id.HasValue && !newPassword || newPassword && (Encoding.UTF8.GetByteCount(password!) > 768 || password!.Any(char.IsControl)))
            throw new InvalidData("Informe uma senha válida da API do Sitrad.");
        if ((row.Server != server || row.Username != username) && id.HasValue && !newPassword)
            throw new InvalidData("Informe a senha da API ao alterar o servidor ou o usuário.");
        if (input.Client is Guid client && (row.ClientUnitId != input.Client || input.Active)
            && !await Local(db.ClientUnits).AnyAsync(unit => unit.Id == client && unit.Active, ct))
            throw new InvalidData("Selecione um cliente ativo da filial.");
        if (input.Client is Guid restricted && input.Client != row.ClientUnitId &&
            await (from point in Points join sensor in SensorClients() on point.SensorId equals sensor.SensorId
                   where point.ConnectionId == row.Id && sensor.Client != restricted select point.SensorId).AnyAsync(ct))
            throw new InvalidData("Há sensores vinculados a outro cliente. Revise os pontos antes de limitar a conexão.");
        if (await Connections.AnyAsync(item => item.Id != row.Id && item.Name == name, ct))
            throw new InvalidData("Já existe uma conexão com esse nome na filial.");

        if (!id.HasValue)
        {
            var last = await Connections.MaxAsync(item => (ushort?)item.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A sequência de conexões desta filial atingiu o limite.");
            row.Number = (ushort)(last + 1);
            db.ClimateSitradConnections.Add(row);
        }
        else row.Version++;

        if (!input.Active || newPassword || row.Server != server || row.Username != username || row.CertificateSha256 != pin
            || input.Client != row.ClientUnitId)
            ClearKey(row);
        row.Name = name;
        row.Server = server;
        row.Username = username;
        row.CertificateSha256 = pin;
        row.ClientUnitId = input.Client;
        row.Active = input.Active;
        if (newPassword) row.ProtectedPassword = Protector(row).Protect(password!);
        audit.Log(row.Id, id.HasValue ? "clima.sitrad_editar" : "clima.sitrad_cadastrar");
        await db.SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task<string?> ChangeKeyAsync(Guid connection, int version, bool issue, CancellationToken ct)
    {
        await LockAsync(issue ? ClimatePermissions.ModulesPair : ClimatePermissions.DevicesRetire, ct);
        var row = await Connections.SingleOrDefaultAsync(item => item.Id == connection, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (issue && !row.Active) throw new InvalidData("Ative a conexão antes de emitir a credencial do coletor.");
        ClearKey(row);
        var key = issue ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : null;
        if (key is not null)
        {
            row.CollectorKeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            row.CollectorOwnerId = access.User.Id;
        }
        row.Version++;
        audit.Log(connection, issue ? "clima.sitrad_credencial_emitir" : "clima.sitrad_credencial_revogar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task<IReadOnlyList<ClimateSitradChoice>> SensorsAsync(Guid id, CancellationToken ct)
    {
        Require(ClimatePermissions.ModulesPair);
        var connection = await Connections.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        return await (from sensor in SensorClients()
                      where sensor.Active && sensor.Connection == ClimateMonitoring.Sitrad && (connection.ClientUnitId == null || sensor.Client == connection.ClientUnitId)
                          && !Points.Any(point => point.SensorId == sensor.SensorId)
                          && !Local(db.ClimateBoards).Any(board => board.SensorId == sensor.SensorId)
                      orderby sensor.Label, sensor.SensorId
                      select new ClimateSitradChoice(sensor.SensorId, sensor.Label)).ToArrayAsync(ct);
    }

    public async Task SavePointAsync(Guid id, Guid? sensor, ClimateSitradPointInput input, CancellationToken ct)
    {
        await LockAsync(sensor.HasValue ? ClimatePermissions.ModulesConfigure : ClimatePermissions.ModulesPair, ct);
        var connection = await Connections.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (!connection.Active) throw new InvalidData("Ative a conexão antes de alterar seus pontos.");
        if (sensor.HasValue && sensor != input.Sensor) throw new InvalidData("O sensor fica definido no vínculo.");
        var target = await SensorClients().SingleOrDefaultAsync(row => row.SensorId == input.Sensor, ct) ?? throw new MissingRecord();
        if (!target.Active || target.Connection != ClimateMonitoring.Sitrad || connection.ClientUnitId is Guid client && client != target.Client
            || await Local(db.ClimateBoards).AnyAsync(board => board.SensorId == target.SensorId, ct))
            throw new InvalidData("Selecione um sensor Sitrad ativo do cliente autorizado, disponível para vinculação.");
        var channel = CompanyService.Text(input.Channel, "Código do canal", 60);
        if (input.Instrument < 1 || channel.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('_' or '-' or '.' or ':')))
            throw new InvalidData("Informe um identificador de instrumento positivo e um código de canal válido.");
        var row = await Points.SingleOrDefaultAsync(item => item.SensorId == input.Sensor, ct);
        if (sensor.HasValue && (row is null || row.ConnectionId != id)) throw new MissingRecord();
        if (!sensor.HasValue && row is not null || row is not null && row.Version != input.Version) throw new ConcurrentEdit();
        if (row is not null && (row.Instrument != input.Instrument || row.Channel != channel)
            && await Local(db.ClimateReadings).AnyAsync(reading => reading.SensorId == row.SensorId, ct))
            throw new InvalidData("O ponto já possui leituras. Cadastre outro sensor para acompanhar um canal diferente.");
        if (await Points.AnyAsync(point => point.SensorId != input.Sensor && point.ConnectionId == id
            && point.Instrument == input.Instrument && point.Channel == channel, ct))
            throw new InvalidData("Esse canal do instrumento já está vinculado na conexão.");

        if (row is null)
        {
            row = new() { CompanyId = access.CompanyId, BranchId = access.BranchId, SensorId = input.Sensor, ConnectionId = id };
            db.ClimateSitradPoints.Add(row);
        }
        else row.Version++;
        row.Instrument = input.Instrument;
        row.Channel = channel;
        audit.Log(row.SensorId, sensor.HasValue ? "clima.sitrad_ponto_editar" : "clima.sitrad_ponto_vincular");
        await db.SaveChangesAsync(ct);
    }

    public async Task RemovePointAsync(Guid id, Guid sensor, int version, CancellationToken ct)
    {
        await LockAsync(ClimatePermissions.DevicesRetire, ct);
        var row = await Points.SingleOrDefaultAsync(point => point.SensorId == sensor && point.ConnectionId == id, ct)
            ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (await Local(db.ClimateReadings).AnyAsync(reading => reading.SensorId == sensor, ct))
            throw new InvalidData("O ponto tem histórico. Desative o sensor para interromper as próximas leituras.");
        db.ClimateSitradPoints.Remove(row);
        audit.Log(sensor, "clima.sitrad_ponto_desvincular");
        await db.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        await LockAsync(ClimatePermissions.DevicesRetire, ct);
        var connection = await Connections.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        if (connection.Version != version) throw new ConcurrentEdit();
        if (connection.Active == active) return;
        if (active && connection.ClientUnitId is Guid client && !await Local(db.ClientUnits).AnyAsync(row => row.Id == client && row.Active, ct))
            throw new InvalidData("Restaure o cliente da conexão antes de reativá-la.");
        connection.Active = active;
        if (!active) ClearKey(connection);
        connection.Version++;
        audit.Log(id, active ? "clima.sitrad_reativar" : "clima.sitrad_desativar");
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<SitradSensor> SensorClients() =>
        from sensor in Local(db.ClimateSensors).AsNoTracking()
        join room in Local(db.ClimateRooms).AsNoTracking() on sensor.RoomId equals room.Id
        join place in Local(db.ClimatePlaces).AsNoTracking() on room.PlaceId equals place.Id
        join unit in Local(db.ClientUnits).AsNoTracking() on place.ClientUnitId equals unit.Id
        select new SitradSensor
        {
            SensorId = sensor.Id,
            Client = unit.Id,
            Active = sensor.Active && room.Active && place.Active && unit.Active,
            Label = sensor.Name + " · " + room.Name + " · " + sensor.Hardware,
            Connection = sensor.Connection,
            Unit = sensor.Unit,
            Interval = sensor.SampleMinutes
        };

    private sealed class SitradSensor
    {
        public Guid SensorId { get; init; }
        public Guid Client { get; init; }
        public bool Active { get; init; }
        public required string Label { get; init; }
        public required string Connection { get; init; }
        public required string Unit { get; init; }
        public int Interval { get; init; }
    }

    internal static string NormalizeServer(string? input)
    {
        var text = CompanyService.Text(input, "Endereço do servidor Sitrad", 300);
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString()
            || uri.Scheme != Uri.UriSchemeHttps || uri.HostNameType == UriHostNameType.Unknown || uri.Port < 1
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || uri.AbsolutePath.TrimEnd('/') is not ("" or "/api/v1"))
            throw new InvalidData("Informe a origem HTTPS do servidor Sitrad ou sua URL terminada em /api/v1.");
        return new UriBuilder(uri) { Path = "/api/v1/" }.Uri.AbsoluteUri;
    }

    private IDataProtector Protector(ClimateSitradConnection row) => protection.CreateProtector("Tonni.Climatizacao.Sitrad.v1",
        row.CompanyId.ToString("D"), row.BranchId.ToString("D"), row.Id.ToString("D"));

    private static void ClearKey(ClimateSitradConnection row)
    {
        row.CollectorKeyHash = null;
        row.CollectorOwnerId = null;
        row.LastContactAt = null;
    }

    public async Task<SitradCollectorConfiguration> CollectorConfigurationAsync(Guid id, byte[] digest, CancellationToken ct)
    {
        var connection = await AuthorizeCollectorAsync(id, digest, ct);
        string password;
        try { password = Protector(connection).Unprotect(connection.ProtectedPassword); }
        catch (CryptographicException) { throw new ExternalUnavailable("A senha Sitrad precisa ser gravada novamente na conexão."); }
        var points = await CollectorPoints(connection).ToArrayAsync(ct);
        audit.Log(id, "clima.sitrad_coletor_consultar");
        await db.SaveChangesAsync(ct);
        return new(connection.Server, connection.Username, password, connection.CertificateSha256, points);
    }

    public async Task ReceiveCollectorContactAsync(Guid id, byte[] digest, CancellationToken ct)
    {
        var connection = await AuthorizeCollectorAsync(id, digest, ct);
        var now = DateTimeOffset.UtcNow;
        var updated = await db.ClimateSitradConnections.Where(row => row.Id == connection.Id && row.CompanyId == connection.CompanyId
                && row.BranchId == connection.BranchId && row.Active && row.CollectorKeyHash == connection.CollectorKeyHash)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.LastContactAt, now), ct);
        if (updated != 1) throw new ClimateGatewayKeyRejected();
    }

    public async Task<ClimateReadingReceipt> ReceiveAsync(Guid connection, Guid sensor, byte[] digest, ClimateReadingInput input,
        ClimateMonitoring monitoring, CancellationToken ct)
    {
        var row = await AuthorizeCollectorAsync(connection, digest, ct);
        if (!await CollectorPoints(row, sensor).AnyAsync(ct)) throw new MissingRecord();
        return await monitoring.ReceiveSitradAsync(connection, sensor, input, ct);
    }

    private IQueryable<SitradCollectorPoint> CollectorPoints(ClimateSitradConnection connection, Guid? sensorId = null) =>
        from point in Points.AsNoTracking()
        join sensor in SensorClients() on point.SensorId equals sensor.SensorId
        where point.ConnectionId == connection.Id && (!sensorId.HasValue || point.SensorId == sensorId)
            && sensor.Active && sensor.Connection == ClimateMonitoring.Sitrad
            && (connection.ClientUnitId == null || connection.ClientUnitId == sensor.Client)
        orderby point.Instrument, point.Channel, point.SensorId
        select new SitradCollectorPoint(point.SensorId, point.Instrument, point.Channel, sensor.Unit, sensor.Interval);

    private async Task<ClimateSitradConnection> AuthorizeCollectorAsync(Guid id, byte[] digest, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        var candidate = await db.ClimateSitradConnections.IgnoreQueryFilters().AsNoTracking().Where(row => row.Id == id)
            .Select(row => new { row.CompanyId, row.BranchId }).SingleOrDefaultAsync(ct);
        if (candidate is null || !await DbScope.LockActiveBranchAsync(db, candidate.CompanyId, candidate.BranchId, ct, shared: true))
            throw new ClimateGatewayKeyRejected();
        var row = await db.ClimateSitradConnections.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id
            && item.CompanyId == candidate.CompanyId && item.BranchId == candidate.BranchId && item.Active, ct);
        if (row?.CollectorOwnerId is not Guid owner || row.CollectorKeyHash is not { Length: 64 } hash || !hash.All(Uri.IsHexDigit)
            || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(hash), digest)) throw new ClimateGatewayKeyRejected();
        await audit.ResolveBranchAutomationAsync(owner, row.CompanyId, row.BranchId, ct);
        return row;
    }
}
