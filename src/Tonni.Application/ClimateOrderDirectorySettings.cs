using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateOrderDirectoryPreference(int PageSize, string[] Columns, int Version);
public sealed record ClimateOrderDirectoryPreferenceInput(int PageSize, string[]? Columns, int Version);

public sealed class ClimateOrderDirectorySettings(TonniDb db, Access access)
{
    public const string Suffix = "/configuracao";
    public const string Client = "cliente";
    public const string Technician = "tecnico";
    public const string Status = "situacao";
    public const string Opened = "aberta-em";
    public const string Due = "prazo";
    public const string Timing = "atendimento";

    public static IReadOnlyList<(string Key, string Label)> OptionalColumns { get; } =
    [
        (Client, "Cliente"), (Technician, "Técnico"), (Status, "Situação"), (Opened, "Aberta em"), (Due, "Prazo"), (Timing, "Atendimento")
    ];

    private sealed record StoredPreference(int PageSize, string[] Columns);
    private IQueryable<AccountPreference> Current => db.AccountPreferences.Where(row => row.AccountId == access.User.Id);

    public static ClimateOrderDirectoryPreference Default(int version = 0) =>
        new(ClimateOrderDirectory.DefaultPageSize, OptionalColumns.Select(column => column.Key).ToArray(), version);

    public async Task<ClimateOrderDirectoryPreference> ReadAsync(CancellationToken ct)
    {
        RequireAccess();
        var row = await Current.AsNoTracking().Select(item => new { item.ClimateOrderDirectoryPreferences, item.Version }).SingleOrDefaultAsync(ct);
        var version = row?.Version ?? 0;
        var saved = ReadStored(row?.ClimateOrderDirectoryPreferences);
        return saved is null ? Default(version) : new(saved.PageSize, saved.Columns, version);
    }

    public async Task SaveAsync(ClimateOrderDirectoryPreferenceInput input, CancellationToken ct)
    {
        RequireAccess();
        if (!ClimateOrderDirectory.PageSizes.Contains(input.PageSize))
            throw new InvalidData("Selecione uma quantidade válida de ordens por página.");
        var requested = input.Columns ?? [];
        var columns = OptionalColumns.Select(column => column.Key).Where(key => requested.Contains(key, StringComparer.Ordinal)).ToArray();
        if (requested.Length != columns.Length) throw new InvalidData("Selecione apenas as colunas disponíveis, sem repetições.");

        var row = await Current.SingleOrDefaultAsync(ct);
        if (input.Version != (row?.Version ?? 0)) throw new ConcurrentEdit("A configuração mudou. Atualize a página antes de salvar.");
        var useDefault = input.PageSize == ClimateOrderDirectory.DefaultPageSize && columns.Length == OptionalColumns.Count;
        var saved = ReadStored(row?.ClimateOrderDirectoryPreferences);
        if (saved is null ? useDefault : saved.PageSize == input.PageSize && saved.Columns.SequenceEqual(columns)) return;
        if (row is null)
        {
            row = new() { AccountId = access.User.Id };
            db.AccountPreferences.Add(row);
        }
        else row.Version++;
        row.ClimateOrderDirectoryPreferences = useDefault ? null : JsonSerializer.Serialize(new StoredPreference(input.PageSize, columns));
        db.IdentityAudits.Add(new IdentityAudit { AccountId = access.User.Id, Action = "clima.carteira_os.editar",
            Result = "permitida", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private static StoredPreference? ReadStored(string? json) => json is null ? null : JsonSerializer.Deserialize<StoredPreference>(json);

    private void RequireAccess()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
    }
}
