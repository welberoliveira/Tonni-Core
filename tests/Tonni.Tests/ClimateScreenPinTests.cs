using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateScreenPinsRespectAccountAndCurrentMenuWithVersionedChanges()
    {
        await using var db = Open("climatizacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "tecnico");
        var pins = new ClimateScreenPins(db, actor);
        var suffix = Guid.NewGuid().ToString("N");
        var first = "/operacao/primeira-" + suffix;
        var second = "/operacao/segunda-" + suffix;
        var menu = new[] { first, second };
        var before = await db.AccountPreferences.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == actor.User.Id, ct);
        var initial = await pins.ReadAsync(menu, ct);
        Assert.Empty(initial.Paths);

        await pins.SaveAsync(new(first, true, initial.Version), menu, ct);
        var afterFirst = await pins.ReadAsync(menu, ct);
        Assert.Equal(first, Assert.Single(afterFirst.Paths));
        Assert.Equal(initial.Version + 1, afterFirst.Version);
        await pins.SaveAsync(new(first, true, initial.Version), menu, ct);
        Assert.Equal(afterFirst.Version, (await pins.ReadAsync(menu, ct)).Version);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => pins.SaveAsync(new(second, true, initial.Version), menu, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => pins.SaveAsync(new(second, true, afterFirst.Version), [first], ct));
        await Assert.ThrowsAsync<AccessDenied>(() => pins.SaveAsync(new("https://example.invalid", true, afterFirst.Version), menu, ct));

        await pins.SaveAsync(new(second, true, afterFirst.Version), menu, ct);
        var fresh = new ClimateScreenPins(db, await SignIn(db, "tecnico", actor.CompanyId, actor.BranchId));
        var saved = await fresh.ReadAsync(menu, ct);
        Assert.Equal(new[] { second, first }, saved.Paths);
        Assert.Equal(first, Assert.Single((await fresh.ReadAsync([first], ct)).Paths));
        await Assert.ThrowsAsync<AccessDenied>(() => fresh.SaveAsync(new(second, false, saved.Version), [first], ct));
        var otherAccount = await SignIn(db, "admin", actor.CompanyId, actor.BranchId);
        Assert.Empty((await new ClimateScreenPins(db, otherAccount).ReadAsync(menu, ct)).Paths);

        var selected = await SignIn(db, "tecnico", actor.CompanyId, actor.BranchId);
        var current = new ClimateScreenPins(db, selected);
        await current.SaveAsync(new(first, false, saved.Version), menu, ct);
        Assert.Equal(second, Assert.Single((await current.ReadAsync(menu, ct)).Paths));
        var preference = await db.AccountPreferences.AsNoTracking().SingleAsync(row => row.AccountId == selected.User.Id, ct);
        Assert.Equal(before?.Phone, preference.Phone);
        Assert.Equal(before?.PreferredBranchId, preference.PreferredBranchId);
        Assert.Equal(before?.ClimatePressureUnit, preference.ClimatePressureUnit);
        Assert.Equal(before?.ClimateTemperatureUnit, preference.ClimateTemperatureUnit);
        await transaction.RollbackAsync(ct);
    }
}
