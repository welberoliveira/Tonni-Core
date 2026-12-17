using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateScreenPinChange(string? Path, bool Pinned, int Version);
public sealed record ClimateScreenPinView(int Version, IReadOnlyList<string> Paths);

public sealed class ClimateScreenPins(TonniDb db, Access access)
{
    private IQueryable<AccountPreference> Current => db.AccountPreferences.Where(row => row.AccountId == access.User.Id);

    public async Task<ClimateScreenPinView> ReadAsync(IEnumerable<string> authorized, CancellationToken ct)
    {
        RequireAccess();
        var preference = await Current.AsNoTracking().SingleOrDefaultAsync(ct);
        var visible = authorized.ToHashSet(StringComparer.Ordinal);
        return new(preference?.Version ?? 0, ReadPaths(preference).Where(visible.Contains).ToArray());
    }

    public async Task SaveAsync(ClimateScreenPinChange input, IEnumerable<string> authorized, CancellationToken ct)
    {
        RequireAccess();
        var path = input.Path;
        if (string.IsNullOrEmpty(path)) throw new InvalidData("Selecione uma tela para fixar no menu.");
        if (!authorized.Contains(path, StringComparer.Ordinal)) throw new AccessDenied();

        var preference = await Current.SingleOrDefaultAsync(ct);
        var paths = ReadPaths(preference);
        if (paths.Contains(path, StringComparer.Ordinal) == input.Pinned) return;
        if (input.Version != (preference?.Version ?? 0)) throw new ConcurrentEdit();

        if (preference is null)
        {
            preference = new() { AccountId = access.User.Id };
            db.AccountPreferences.Add(preference);
        }
        else preference.Version++;
        var updated = input.Pinned ? paths.Prepend(path) : paths.Where(item => item != path);
        preference.ClimatePinnedScreens = JsonSerializer.Serialize(updated);
        db.IdentityAudits.Add(new()
        {
            AccountId = access.User.Id,
            Action = input.Pinned ? "clima.menu.fixar" : "clima.menu.desafixar",
            Result = "permitida",
            Created = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    private static string[] ReadPaths(AccountPreference? preference) => preference?.ClimatePinnedScreens is not string json
        ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];

    private void RequireAccess()
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        if (!access.Unit.Active) throw new AccessDenied();
    }
}
