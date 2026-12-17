using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateCalculatorPreference(string Pressure, string Temperature, int Version);

public sealed class ClimateCalculatorSettings(TonniDb db, Access access, ClimateCalculators calculators)
{
    public async Task<ClimateCalculatorPreference> ReadAsync(CancellationToken ct)
    {
        calculators.Require();
        var accountId = access.User.Id;
        var preference = await db.AccountPreferences.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == accountId, ct);
        return new(preference?.ClimatePressureUnit ?? "bar", preference?.ClimateTemperatureUnit ?? "c", preference?.Version ?? 0);
    }

    public async Task SaveAsync(ClimateCalculatorPreference input, CancellationToken ct)
    {
        calculators.Require();
        var (pressure, temperature) = ClimateMeasurementUnits.Check(input.Pressure, input.Temperature);
        var accountId = access.User.Id;
        var current = await db.AccountPreferences.SingleOrDefaultAsync(row => row.AccountId == accountId, ct);
        if (input.Version != (current?.Version ?? 0)) throw new ConcurrentEdit();
        if (current is null)
        {
            current = new() { AccountId = accountId };
            db.AccountPreferences.Add(current);
        }
        else current.Version++;
        current.ClimatePressureUnit = pressure;
        current.ClimateTemperatureUnit = temperature;
        db.IdentityAudits.Add(new IdentityAudit { AccountId = accountId, Action = "clima.unidades.editar", Result = "permitida", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }
}
