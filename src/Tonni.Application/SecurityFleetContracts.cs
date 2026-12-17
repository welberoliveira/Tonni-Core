using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityFleetState(bool Enabled, bool Subscribed, int Version, bool CanConfigure, bool CanManage, bool CanSeeCosts)
{
    public bool Available => Enabled && Subscribed;
}
public sealed record SecurityFleetConfiguration(bool Enabled, int Version);
public sealed record SecurityFleetChoice(Guid Id, string Label);
public sealed record SecurityFleetVehicleInput(Guid OperationId, int Version, string? Plate, string? Name, string? Model, string? Note, int? InitialOdometer);
public sealed record SecurityFleetVehicleRow(Guid Id, string Code, string Plate, string Name, string Model, string Note, int InitialOdometer,
    int Odometer, DateOnly? LastReadingOn, bool Active, int Version);
public sealed record SecurityFleetUseInput(Guid OperationId, int Version, Guid? VehicleId, Guid? DriverId, Guid? OrderId, DateOnly? Day,
    int? InitialOdometer, string? Note);
public sealed record SecurityFleetUseClose(int Version, DateOnly? Day, int? FinalOdometer);
public sealed record SecurityFleetVoid(int Version, string? Reason);
public sealed record SecurityFleetUseRow(Guid Id, string Code, Guid VehicleId, string Vehicle, Guid DriverId, string Driver, Guid? OrderId,
    string? OrderCode, DateOnly Day, int InitialOdometer, int? FinalOdometer, DateOnly? EndedOn, string Note, bool Cancelled, string CancellationReason, int Version)
{
    public bool Open => !Cancelled && !FinalOdometer.HasValue;
    public int? Distance => Cancelled ? null : FinalOdometer - InitialOdometer;
    public string Status => Cancelled ? "Cancelado" : Open ? "Em aberto" : "Encerrado";
}
public sealed record SecurityFleetServiceInput(Guid OperationId, int Version, Guid? VehicleId, string? Kind, DateOnly? Day, int? Odometer,
    string? Note, decimal? Liters, decimal? Cost);
public sealed record SecurityFleetReviewClose(int Version, DateOnly? Day, int? Odometer, string? Note, decimal? Cost);
public sealed record SecurityFleetServiceRow(Guid Id, string Code, Guid VehicleId, string Kind, DateOnly Day, int? Odometer, string Note,
    decimal? Liters, decimal? Cost, DateOnly? CompletedOn, int? CompletedOdometer, string CompletionNote,
    bool Cancelled, string CancellationReason, bool Due, int Version)
{
    public bool Scheduled => Kind == SecurityFleet.Review && !CompletedOn.HasValue && !Cancelled;
    public string Status => Cancelled ? "Cancelado" : Scheduled ? Due ? "Vencimento atingido" : "Programado"
        : CompletedOn.HasValue ? "Concluído" : "Registrado";
}
public sealed record SecurityFleetDirectory(SecurityFleetState State, SecurityFleetVehicleRow[] Rows, int Page, bool More);
public sealed record SecurityFleetHistory(SecurityFleetState State, SecurityFleetVehicleRow Vehicle,
    SecurityFleetUseRow[] Uses, SecurityFleetServiceRow[] Services, long TotalKm, decimal TotalLiters, decimal? TotalCost,
    int Page, bool More);
public sealed record SecurityFleetOrder(SecurityFleetChoice Order, SecurityFleetState State, SecurityFleetUseRow[] Uses, long TotalKm, bool CanStart);

public sealed partial class SecurityFleet
{
    public const string Path = "/frota";
    public const string Title = "Frota";
    public const string Fuel = "abastecimento";
    public const string Maintenance = "manutencao";
    public const string Review = "revisao";
    public const int PageSize = 20;

    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>
    {
        [Fuel] = "Abastecimento", [Maintenance] = "Manutenção", [Review] = "Revisão programada"
    };

    internal static string Plate(string? input)
    {
        var value = string.Concat((input ?? "").Trim().ToUpperInvariant().Where(character => character is not (' ' or '-')));
        if (value.Length != 7 || !value.Take(3).All(char.IsAsciiLetterUpper) || !char.IsAsciiDigit(value[3])
            || !char.IsAsciiLetterOrDigit(value[4]) || !char.IsAsciiDigit(value[5]) || !char.IsAsciiDigit(value[6]))
            throw new InvalidData("Informe uma placa brasileira no formato ABC-1234 ou ABC1D23.");
        return value;
    }

    private static DateOnly Date(DateOnly? input, string label, bool future = false)
    {
        if (input is not DateOnly day || day.Year < 1900 || !future && day > SecuritySubscriptionRules.Today)
            throw new InvalidData($"Informe uma data válida para {label}.");
        return day;
    }

    private static int Reading(int? value) => value is >= 0 ? value.Value : throw new InvalidData("Informe a quilometragem em número inteiro a partir de zero.");
    private static string Description(string? value, bool required = false) => CompanyService.Text(value, "Descrição", 600, required);

    private static void Version(int current, int expected)
    {
        if (current != expected) throw new ConcurrentEdit();
    }

    private static void CheckOperation(Guid operation)
    {
        if (operation == Guid.Empty) throw new InvalidData("Identifique o envio do registro.");
    }

    private static SecurityFleetVehicleRow VehicleRow(SecurityFleetVehicle row) => new(row.Id, RecordCode.Format(row.Number, "VF"),
        row.Plate, row.Name, row.Model, row.Note, row.InitialOdometer, row.Odometer, row.LastReadingOn, row.Active, row.Version);

    private static SecurityFleetUseRow UseRow(SecurityFleetUse row, string vehicle, string driver, ushort? order) => new(row.Id,
        RecordCode.Format(row.Number, "FD"), row.VehicleId, vehicle, row.DriverId, driver, order.HasValue ? row.OrderId : null,
        order.HasValue ? RecordCode.Format(order.Value, RecordCode.OrderPrefix) : null,
        row.Day, row.InitialOdometer, row.FinalOdometer, row.EndedOn, row.Note, row.Cancelled, row.CancellationReason, row.Version);

    private static SecurityFleetServiceRow ServiceRow(SecurityFleetServiceRecord row, bool showCost, int odometer, DateOnly today) =>
        new(row.Id, RecordCode.Format(row.Number, "FR"), row.VehicleId, row.Kind, row.Day, row.Odometer, row.Note, row.Liters,
            showCost ? row.Cost : null, row.CompletedOn, row.CompletedOdometer, row.CompletionNote, row.Cancelled, row.CancellationReason,
            row.Kind == Review && row.CompletedOn is null && !row.Cancelled && (row.Day <= today || row.Odometer <= odometer), row.Version);
}
