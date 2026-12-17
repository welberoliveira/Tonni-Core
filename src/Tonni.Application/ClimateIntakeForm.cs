using System.Globalization;
using System.Text.Json.Serialization;

namespace Tonni.Application;

public sealed record ClimateIntakeForm
{
    public Guid Operation { get; set; } = Guid.NewGuid();
    public int DraftVersion { get; set; }
    public bool Performed { get; set; }
    public Guid? Place { get; set; }
    public Guid? Room { get; set; }
    public Guid? Equipment { get; set; }
    public string? Category { get; set; }
    public string? Priority { get; set; } = "Normal";
    public string? Problem { get; set; }
    public string? Notes { get; set; }
    public DateTime? ScheduledStart { get; set; }
    public int? ScheduledMinutes { get; set; }
    public DateOnly? PerformedOn { get; set; }
    public TimeOnly? PerformedAt { get; set; }
    public string? Service { get; set; }
    public string? CustomerNotes { get; set; }
    public ClimateOrderAddressInput ServiceAddress { get; set; } = new();
    public List<ClimateOpeningItemEditor> Items { get; set; } = [];
    public bool ItemsSubmitted { get; set; }

    public bool ValidItemDraft() => Items is not null && Items.Count <= ClimateOpeningItems.Limit
        && Items.All(item => item is not null && item.DraftSize <= 420);

    [JsonIgnore]
    public ClimateOrderFields Fields => new(Category, Priority, Problem, Notes, CustomerNotes ?? "",
        ItemsSubmitted ? Items.Select(item => item.ToInput()).ToArray() : null, ServiceAddress);
}

public sealed record ClimateOpeningItemEditor
{
    public string? Kind { get; set; }
    public Guid? Reference { get; set; }
    public string? Description { get; set; }
    public string? Quantity { get; set; }
    public string? UnitPrice { get; set; }

    public int DraftSize => 70 + (Kind?.Length ?? 0) + (Description?.Length ?? 0)
        + (Quantity?.Length ?? 0) + (UnitPrice?.Length ?? 0);

    public static ClimateOpeningItemEditor From(ClimateOpeningItem item) => new()
    {
        Kind = item.Kind, Reference = item.Reference, Description = item.Description,
        Quantity = item.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
        UnitPrice = item.UnitPrice?.ToString("0.00", CultureInfo.InvariantCulture)
    };

    internal ClimateOpeningItemInput ToInput() => new(Kind, Reference, Description,
        Parse(Quantity) ?? throw new Tonni.Application.InvalidData("Informe a quantidade de cada item."), Parse(UnitPrice));

    private static decimal? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > 18 || !decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
            throw new Tonni.Application.InvalidData("Confira a quantidade e o preço unitário de cada item.");
        return parsed;
    }
}

