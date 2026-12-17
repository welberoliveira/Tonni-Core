using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateRoomProfile
{
    public string? Type { get; init; }
    public int? FixedOccupants { get; init; }
    public int? FloatingOccupants { get; init; }
    public string? OutsideAir { get; init; }
    public decimal? TargetTemperature { get; init; }
    public decimal? MinimumTemperature { get; init; }
    public decimal? MaximumTemperature { get; init; }
    public decimal? TargetHumidity { get; init; }
}

public sealed record ClimateRoomStatusTarget(Guid Id, int Version);
public sealed record ClimateRoomStatusInput(bool? Active, ClimateRoomStatusTarget[]? Selected);

public sealed partial class ClimateAssets
{
    public const string UnclassifiedRoom = "Não informado";
    public static IReadOnlyList<string> RoomTypes { get; } = ["Câmara fria", "Expositor", "Sala técnica", "Freezer",
        "Antessala", "Ambiente climatizado", "Outro"];
    public static IReadOnlyList<string> RoomAirSources { get; } = ["Com sistema de ar exterior", "Sem sistema de ar exterior", "A confirmar"];

    public Task<ClimateAssetPage> RoomPageAsync(string? search, Guid? place, Guid? client, string? type, string status,
        int? size, int page, CancellationToken ct, bool clampPage = true)
    {
        Require("ambientes");
        if (type is not null && type != UnclassifiedRoom && !RoomTypes.Contains(type)) throw new InvalidData("Selecione um tipo de ambiente válido.");
        var rows = Rows("ambientes");
        if (place.HasValue) rows = rows.Where(row => row.Form.ParentId == place);
        if (client.HasValue) rows = rows.Where(row => row.ClientUnitId == client);
        if (type == UnclassifiedRoom) rows = rows.Where(row => row.Form.Room!.Type == null);
        else if (type is not null) rows = rows.Where(row => row.Form.Room!.Type == type);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length > 0)
            rows = rows.Where(row => row.Name.Contains(term) || row.Context.Contains(term) || row.Form.Kind!.Contains(term)
                || row.Form.Room!.Type != null && row.Form.Room.Type.Contains(term));
        return DirectoryPageAsync(rows, status, size, page, ct, clampPage);
    }

    public async Task<IReadOnlyList<ClimateChoice>> RoomPlacesAsync(CancellationToken ct, bool activeOnly = false)
    {
        Require("ambientes");
        var rows = Rows("locais");
        if (activeOnly) rows = rows.Where(row => row.Active && Local(db.ClientUnits).Any(link => link.Id == row.Form.ParentId && link.Active));
        return await rows.OrderBy(row => row.Context).ThenBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new ClimateChoice(row.Id, row.Context + " · " + row.Name, null, null)).ToListAsync(ct);
    }

    public async Task<int> SetRoomStatusesAsync(ClimateRoomStatusInput input, CancellationToken ct)
    {
        Require("ambientes", manage: true);
        if (input.Active is not bool active) throw new InvalidData("Escolha arquivar ou restaurar os ambientes selecionados.");
        if (input.Selected is not { Length: >= 1 and <= 100 } selected
            || selected.Any(target => target is null || target.Id == Guid.Empty || target.Version < 1)
            || selected.Select(target => target.Id).Distinct().Count() != selected.Length)
            throw new InvalidData("Selecione de 1 a 100 ambientes da página.");

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        await LockAsync(ct);
        var versions = selected.ToDictionary(target => target.Id, target => target.Version);
        var ids = versions.Keys.ToArray();
        var rooms = await Local(db.ClimateRooms).Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        if (rooms.Length != selected.Length) throw new MissingRecord();
        if (rooms.Any(row => row.Version != versions[row.Id]))
            throw new ConcurrentEdit("A lista mudou. Confira os ambientes antes de continuar.");

        var changed = rooms.Where(row => row.Active != active).ToArray();
        await ValidateRoomStatusAsync(changed, active, ct);
        foreach (var room in changed)
        {
            room.Active = active;
            room.Version++;
            audit.Log(room.Id, active ? "clima.restaurar.ambientes" : "clima.arquivar.ambientes");
        }
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return changed.Length;
    }

    private async Task ValidateRoomStatusAsync(ClimateRoom[] rooms, bool active, CancellationToken ct)
    {
        if (rooms.Length == 0) return;
        if (active)
        {
            var places = rooms.Select(room => room.PlaceId).OfType<Guid>().Distinct().ToArray();
            if (places.Length != 0 && await ActivePlaces().CountAsync(place => places.Contains(place.Id), ct) != places.Length)
                throw new InvalidData("Escolha um local ativo com cliente ativo na filial.");
            return;
        }

        var ids = rooms.Select(room => room.Id).ToArray();
        if (await ActiveEquipment().AnyAsync(equipment => ids.Contains(equipment.RoomId), ct))
            throw new InvalidData("Arquive os equipamentos ativos do ambiente primeiro.");
        if (await (from visit in Local(db.ClimateVisits) join order in Local(db.Orders) on visit.OrderId equals order.Id
                   where visit.RoomId.HasValue && ids.Contains(visit.RoomId.Value)
                         && visit.Cancelled == null && order.Closed == null && !order.Archived
                   select visit.Id).AnyAsync(ct))
            throw new InvalidData("Conclua ou cancele as visitas abertas deste ambiente.");
    }

    private static void SaveRoomProfile(ClimateRoom row, ClimateRoomProfile profile)
    {
        if (profile.Type is not null && !RoomTypes.Contains(profile.Type))
            throw new InvalidData("Selecione um tipo de ambiente válido.");
        if (profile.OutsideAir is not null && !RoomAirSources.Contains(profile.OutsideAir))
            throw new InvalidData("Selecione uma opção válida para entrada de ar exterior.");
        if (profile.FixedOccupants is < 0 or > 1_000_000 || profile.FloatingOccupants is < 0 or > 1_000_000
            || (profile.FixedOccupants ?? 0) + (long)(profile.FloatingOccupants ?? 0) > 1_000_000)
            throw new InvalidData("Confira as quantidades de ocupantes fixos e flutuantes.");
        if (profile.TargetTemperature.HasValue) CheckRoomTemperature(profile.TargetTemperature.Value);
        if (profile.MinimumTemperature.HasValue || profile.MaximumTemperature.HasValue)
        {
            var (minimum, maximum) = ClimateMonitoring.Range(profile.MinimumTemperature, profile.MaximumTemperature, "°C");
            CheckRoomTemperature(profile.MinimumTemperature!.Value);
            CheckRoomTemperature(profile.MaximumTemperature!.Value);
            if (profile.TargetTemperature < minimum || profile.TargetTemperature > maximum)
                throw new InvalidData("A temperatura de referência deve ficar dentro da faixa informada.");
        }
        if (profile.TargetHumidity is decimal humidity && (humidity is < 0 or > 100 || humidity != decimal.Round(humidity, 2)))
            throw new InvalidData("Informe a umidade entre 0 e 100%, com até duas casas decimais.");

        row.RoomType = profile.Type;
        row.FixedOccupants = profile.FixedOccupants;
        row.FloatingOccupants = profile.FloatingOccupants;
        row.OutsideAir = profile.OutsideAir;
        row.TargetTemperature = profile.TargetTemperature;
        row.MinimumTemperature = profile.MinimumTemperature;
        row.MaximumTemperature = profile.MaximumTemperature;
        row.TargetHumidity = profile.TargetHumidity;
    }

    private static void CheckRoomTemperature(decimal value)
    {
        if (value is < -273.15m or > 2000m || value != decimal.Round(value, 2))
            throw new InvalidData("Informe temperaturas em °C com até duas casas decimais e dentro dos limites aceitos.");
    }
}
