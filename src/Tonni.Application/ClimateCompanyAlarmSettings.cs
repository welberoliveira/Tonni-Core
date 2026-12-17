using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record ClimateAlarmOrderOptions(bool Outside, bool Target, bool Restart, bool Warming, bool Diagnosis,
    bool ControllerLost = false, bool BoardLost = false)
{
    private static readonly ClimateAlarmOrderOptions Default = new(true, false, false, false, false);

    internal static ClimateAlarmOrderOptions Read(string? saved) => saved is null ? Default
        : JsonSerializer.Deserialize<ClimateAlarmOrderOptions>(saved) ?? Default;

    internal bool Allows(string scenario) => scenario switch
    {
        ClimateAlarmScenarios.Outside => Outside,
        ClimateAlarmScenarios.Target => Target,
        ClimateAlarmScenarios.Restart => Restart,
        ClimateAlarmScenarios.Warming => Warming,
        ClimateAlarmScenarios.ControllerLost => ControllerLost,
        ClimateAlarmScenarios.BoardLost => BoardLost,
        _ => false
    };
}

public sealed record ClimateAlarmOrderSettings(bool Enabled, ClimateAlarmOrderOptions Options, int Version)
{
    public const string Path = "/configuracoes/os-automatica";
}

public sealed partial class ClimateCompanyIdentity
{
    public Task<ClimateAlarmOrderSettings> ReadAlarmOrderSettingsAsync(CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao") throw new MissingRecord();
        appearance.RequireViewer();
        return ReadAlarmOrderSettingsAsync(db, access.CompanyId, ct);
    }

    public async Task SaveAlarmOrderSettingsAsync(ClimateAlarmOrderSettings input, CancellationToken ct)
    {
        RequireEditor();
        if (!MayConfigureAlarmOrders) throw new AccessDenied();
        if (input.Options is null) throw new InvalidData("Informe os cenários de abertura automática.");
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var record = await LockedProfileAsync(input.Version, ct);
        record.UseSensorAutomaticOrders = input.Enabled;
        record.AlarmOrderOptions = JsonSerializer.Serialize(input.Options);
        Store(record, "clima.empresa_os_automatica_cenarios");
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
    }

    internal static async Task<ClimateAlarmOrderSettings> ReadAlarmOrderSettingsAsync(TonniDb db, Guid company, CancellationToken ct)
    {
        var row = await db.ClimateCompanyProfiles.AsNoTracking().Where(item => item.CompanyId == company)
            .Select(item => new { item.UseSensorAutomaticOrders, item.AlarmOrderOptions, item.Version }).SingleOrDefaultAsync(ct);
        return new(row?.UseSensorAutomaticOrders ?? true, ClimateAlarmOrderOptions.Read(row?.AlarmOrderOptions), row?.Version ?? 0);
    }
}
