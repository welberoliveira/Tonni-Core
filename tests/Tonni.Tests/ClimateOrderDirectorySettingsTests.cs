using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateOrderDirectorySettingsArePersonalVersionedAndRequireOrderAccess()
    {
        await using var db = Open("climatizacao");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var settings = new ClimateOrderDirectorySettings(db, technician);
        var initial = await settings.ReadAsync(ct);
        var account = await db.AccountPreferences.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == technician.User.Id, ct);

        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(new(99, [], initial.Version), ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(new(50, ["numero"], initial.Version), ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(new(50, ["cliente", "cliente"], initial.Version), ct));

        var display = new[] { ClimateOrderDirectorySettings.Due, ClimateOrderDirectorySettings.Client };
        await settings.SaveAsync(new(50, display, initial.Version), ct);
        var changed = await settings.ReadAsync(ct);
        Assert.Equal(50, changed.PageSize);
        Assert.Equal(new[] { ClimateOrderDirectorySettings.Client, ClimateOrderDirectorySettings.Due }, changed.Columns);
        Assert.True(changed.Version >= initial.Version);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(new(30, display, changed.Version - 1), ct));
        await settings.SaveAsync(new(50, display, changed.Version), ct);
        Assert.Equal(changed.Version, (await settings.ReadAsync(ct)).Version);

        var another = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var otherOptions = await new ClimateOrderDirectorySettings(db, another).ReadAsync(ct);
        var otherAccount = await db.AccountPreferences.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == another.User.Id, ct);
        if (otherAccount?.ClimateOrderDirectoryPreferences is null)
        {
            Assert.Equal(ClimateOrderDirectory.DefaultPageSize, otherOptions.PageSize);
            Assert.Equal(ClimateOrderDirectorySettings.OptionalColumns.Count, otherOptions.Columns.Length);
        }

        var current = await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId);
        var reopened = new ClimateOrderDirectorySettings(db, current);
        var saved = await reopened.ReadAsync(ct);
        Assert.Equal(changed.PageSize, saved.PageSize);
        Assert.Equal(changed.Columns, saved.Columns);
        Assert.Equal(changed.Version, saved.Version);
        await reopened.SaveAsync(new(10, [], saved.Version), ct);
        var compact = await reopened.ReadAsync(ct);
        Assert.Empty(compact.Columns);
        Assert.Equal(10, compact.PageSize);
        var standard = ClimateOrderDirectorySettings.Default(compact.Version);
        await reopened.SaveAsync(new(standard.PageSize, standard.Columns, standard.Version), ct);
        var restored = await reopened.ReadAsync(ct);
        Assert.Equal(standard.PageSize, restored.PageSize);
        Assert.Equal(standard.Columns, restored.Columns);
        var preference = await db.AccountPreferences.AsNoTracking().SingleAsync(row => row.AccountId == current.User.Id, ct);
        Assert.Null(preference.ClimateOrderDirectoryPreferences);
        Assert.Equal(account?.Phone, preference.Phone);
        Assert.Equal(account?.PreferredBranchId, preference.PreferredBranchId);
        Assert.Equal(account?.ClimatePressureUnit, preference.ClimatePressureUnit);
        Assert.Equal(account?.ClimateTemperatureUnit, preference.ClimateTemperatureUnit);
        Assert.Equal(account?.ClimatePinnedScreens, preference.ClimatePinnedScreens);

        var membership = await db.Memberships.SingleAsync(row => row.AccountId == current.User.Id && row.BranchId == current.BranchId, ct);
        membership.Permissions = [Permission.Operations, ClimatePermissions.OrdersCustom];
        await db.SaveChangesAsync(ct);
        var restricted = new ClimateOrderDirectorySettings(db, await SignIn(db, "tecnico", technician.CompanyId, technician.BranchId));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.ReadAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restricted.SaveAsync(new(50, display, restored.Version), ct));
        await transaction.RollbackAsync(ct);
    }
}
