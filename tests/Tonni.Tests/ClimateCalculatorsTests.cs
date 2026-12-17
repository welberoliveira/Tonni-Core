using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateSaturationUsesBothCurvesAndConvertsPressureAndTemperatureUnits()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var service = new ClimateCalculators(access, product, new(db, access, audit, product), new(db, access, audit, product));
        var direct = new ClimateSaturationInput("R-134a", "temperatura", "bar", "c", "absoluta", 0);
        var pure = service.Saturation(direct);
        Assert.Equal((2.93m, 2.93m, 2.93m), (pure.Bubble, pure.Dew, pure.Average));
        Assert.Equal(5, pure.Nearby.Count);
        Assert.Null(pure.Glide);
        Assert.Null(pure.AtmosphericPressure);
        Assert.Equal(2.99m, service.Saturation(direct with { PressureUnit = "kgf", TemperatureUnit = "f", Value = 32 }).Bubble);
        Assert.Equal(42.47m, service.Saturation(direct with { PressureUnit = "psi" }).Dew);

        var gauge = direct with { Direction = "pressao", Basis = "manometrica", Value = 1.91478182m };
        var seaLevel = service.Saturation(gauge);
        Assert.Equal((0m, 0m, 1.01m), (seaLevel.Bubble, seaLevel.Dew, seaLevel.AtmosphericPressure!.Value));
        var higher = service.Saturation(gauge with { Altitude = 850 });
        Assert.True(higher.Dew < seaLevel.Dew);
        Assert.InRange(higher.AtmosphericPressure!.Value, .90m, .93m);
        Assert.Equal(seaLevel.Dew, service.Saturation(gauge with { Basis = "absoluta", Value = 2.92803182m, Altitude = 850 }).Dew);

        // Direct HEOS reference values at identical pressures, without table interpolation.
        var blend = service.Saturation(direct with { Fluid = "R-407C", Direction = "pressao", Value = 5 });
        Assert.Equal((-3.85m, 2.36m), (blend.Bubble, blend.Dew));
        Assert.InRange(blend.Glide!.Value, 6.21m, 6.22m);
        Assert.Equal((11.27m, 9.60m), Pressures("R-448A"));
        Assert.Equal((11.12m, 9.58m), Pressures("R-449A"));
        var lines = service.Refrigeration(new("R-407C", "bar", "f", "absoluta", 5, 50, 16, 89.6m));
        Assert.Equal(13.75m, lines.Superheat!.Difference);
        Assert.Equal(7.92m, lines.Subcooling!.Difference);
        Assert.Null(service.Refrigeration(new("R-407C", "bar", "c", "absoluta", 5, 10, null, null)).Subcooling);
        Assert.Throws<InvalidData>(() => service.Refrigeration(new("R-407C", "bar", "c", "absoluta", 5, null, null, null)));
        Assert.Throws<InvalidData>(() => service.Saturation(direct with { Fluid = "R-744", Value = 31 }));
        Assert.Throws<InvalidData>(() => service.Saturation(gauge with { Value = -2 }));
        Assert.Throws<InvalidData>(() => service.Saturation(gauge with { Altitude = 10_000 }));
        Assert.Throws<InvalidData>(() => service.Saturation(direct with { PressureUnit = "pascal" }));
        Assert.Equal(12, ClimateCalculators.Refrigerants.Count);
        foreach (var fluid in ClimateCalculators.Refrigerants)
        {
            var available = service.Saturation(direct with { Fluid = fluid, Value = 10 });
            Assert.True(available.Bubble >= available.Dew && available.Dew > 0);
        }

        (decimal Bubble, decimal Dew) Pressures(string fluid)
        {
            var range = service.Saturation(direct with { Fluid = fluid, Value = 20 });
            return (range.Bubble, range.Dew);
        }
    }

    [Fact]
    public async Task ClimateCalculatorUnitsBelongToTheAccountAndPreserveItsProfile()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var before = await For(await SignIn(db, "tecnico")).ReadAsync(ct);
        var admin = await SignIn(db, "admin");
        var settings = For(admin);
        var original = await settings.ReadAsync(ct);
        var profile = await new AccountSettings(db, admin).ReadAsync(ct);
        await settings.SaveAsync(original with { Pressure = "psi", Temperature = "f" }, ct);
        var saved = await settings.ReadAsync(ct);
        Assert.Equal(("psi", "f", original.Version + 1), (saved.Pressure, saved.Temperature, saved.Version));
        var updatedProfile = await new AccountSettings(db, admin).ReadAsync(ct);
        Assert.Equal((profile.Name, profile.Phone, profile.PreferredBranchId), (updatedProfile.Name, updatedProfile.Phone, updatedProfile.PreferredBranchId));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(original, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(saved with { Temperature = "kelvin" }, ct));

        var technician = await SignIn(db, "tecnico");
        var other = await For(technician).ReadAsync(ct);
        Assert.Equal(before, other);
        var anotherUnit = admin.Units.First(unit => unit.CompanyId == admin.CompanyId && unit.BranchId != admin.BranchId);
        var sameAccount = await SignIn(db, "admin", anotherUnit.CompanyId, anotherUnit.BranchId);
        Assert.Equal(saved, await For(sameAccount).ReadAsync(ct));
        await transaction.RollbackAsync(ct);

        ClimateCalculatorSettings For(Access actor)
        {
            var audit = new AccessService(db, actor);
            return new(db, actor, new(actor, product, new(db, actor, audit, product), new(db, actor, audit, product)));
        }
    }


    [Fact]
    public async Task ClimateAirSizingBreaksDownLoadAndFindsSufficientModelsOnlyInTheActiveBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var assets = new ClimateAssets(db, access, audit, product);
        var service = new ClimateCalculators(access, product, assets, new(db, access, audit, product));
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var below = await assets.SaveAsync("modelos-equipamentos", null, new()
        { Name = "Equipamento insuficiente " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 17623 }, ct);
        var suitable = await assets.SaveAsync("modelos-equipamentos", null, new()
        { Name = "Equipamento suficiente " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 18000 }, ct);
        var input = new ClimateAirSizingInput(null, 5, 4, 2.7m, 2, "direto", 2, 100, 100);
        var estimate = await service.EstimateAirAsync(input, ct);
        Assert.Equal((20, 16000, 600, 1023.64m, 17623.65m, 18000),
            (estimate.Area, estimate.AreaLoad, estimate.OccupantLoad, estimate.EquipmentLoad, estimate.BtuPerHour, estimate.NominalCapacity!.Value));
        Assert.Contains(estimate.MatchingModels, item => item.Id == suitable);
        Assert.DoesNotContain(estimate.MatchingModels, item => item.Id == below);
        var shaded = await service.EstimateAirAsync(input with { Area = 20, Length = null, Width = null, Sun = "sombra", Occupants = 0 }, ct);
        Assert.Equal(12000, shaded.AreaLoad);
        Assert.Equal(0, shaded.OccupantLoad);
        var justOver = await service.EstimateAirAsync(new(30, null, null, 3, 1, "sombra", 0, null, .001m), ct);
        Assert.Equal(18000.01m, justOver.BtuPerHour);
        Assert.DoesNotContain(justOver.MatchingModels, item => item.Id == suitable);

        await Assert.ThrowsAsync<InvalidData>(() => service.EstimateAirAsync(input with { Area = 20 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.EstimateAirAsync(input with { Ceiling = 3.1m }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => service.EstimateAirAsync(input with { DeviceWatts = null }, ct));

        var unit = access.Units.First(row => row.Active && row.BranchId != access.BranchId);
        var other = await SignIn(db, "admin", unit.CompanyId, unit.BranchId);
        var otherAudit = new AccessService(db, other);
        var scoped = new ClimateCalculators(other, product, new(db, other, otherAudit, product), new(db, other, otherAudit, product));
        Assert.DoesNotContain((await scoped.EstimateAirAsync(input, ct)).MatchingModels, item => item.Id == suitable);
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateColdRoomSeparatesThermalLoadsAndUsesProductCoolingTime()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var service = new ClimateCalculators(access, product, new(db, access, audit, product), new(db, access, audit, product));
        var settings = new ClimateColdRoomSettings(null, null, null, null, null, null, 0, null, null);
        var beef = new ClimateColdProductInput("bovina", 500, null, 12, null, null, null, null, null, null, null);
        var inside = new ClimateColdInternalInput(100, "w", null, 60, 4, 1, 2);
        var input = new ClimateColdRoomInput(4, 3, 2.5m, "pu", 30, 2, settings, beef, inside);
        var result = service.EstimateColdRoom(input);
        Assert.Equal((30, 59, .23m, 16, 24), (result.Volume, result.EnvelopeArea, result.UValue, result.CompressorHours, result.CoolingHours!.Value));
        Assert.Equal((569.94m, 0, 204.12m, 100, 15, 32.25m, 92.13m),
            (result.TransmissionWatts, result.InfiltrationWatts, result.ProductWatts, result.FanWatts, result.LightingWatts, result.PeopleWatts, result.MarginWatts));
        Assert.Equal(1.013m, result.Kilowatts);
        Assert.False(result.EstimatedAirChanges);
        var drier = service.EstimateColdRoom(input with { Settings = settings with { AirChanges = null, OutdoorHumidity = 30 } });
        var wetter = service.EstimateColdRoom(input with { Settings = settings with { AirChanges = null, OutdoorHumidity = 80 } });
        Assert.True(drier.EstimatedAirChanges);
        Assert.True(wetter.InfiltrationWatts > drier.InfiltrationWatts && drier.InfiltrationWatts > 0);
        var busy = service.EstimateColdRoom(input with { Settings = settings with { AirChanges = null, DoorUse = "intenso" } });
        Assert.InRange(Math.Abs(drier.AirChanges * 2 - busy.AirChanges), 0, .02m);
        Assert.Equal(result.InfiltrationWatts, service.EstimateColdRoom(input with
            { Settings = settings with { DoorUse = "intenso" } }).InfiltrationWatts);
        Assert.Throws<InvalidData>(() => service.EstimateColdRoom(input with { Length = .5m, Width = 1, Settings = settings with { AirChanges = null } }));
        Assert.Throws<InvalidData>(() => service.EstimateColdRoom(input with { Internal = inside with { LightingHours = null } }));

        var custom = beef with { Profile = "personalizado", DailyMass = 120, EntryTemperature = 4, FreezingPoint = -2,
            SpecificHeatAbove = 3.8m, SpecificHeatBelow = 1.9m, LatentHeat = 250 };
        var frozen = input with { Inside = -18, Product = custom };
        var frozenResult = service.EstimateColdRoom(frozen);
        Assert.Equal((18, 12, 842.22m), (frozenResult.CompressorHours, frozenResult.CoolingHours!.Value, frozenResult.ProductWatts));
        Assert.Equal(34.31m, service.EstimateColdRoom(frozen with { Product = custom with { EntryTemperature = -5 } }).ProductWatts);
        Assert.Equal(0, service.EstimateColdRoom(frozen with { Product = custom with { EntryTemperature = -18 } }).ProductWatts);
        Assert.Throws<InvalidData>(() => service.EstimateColdRoom(frozen with { Product = custom with { LatentHeat = null } }));

        var apples = beef with { Profile = "maca", DailyMass = 0, EntryTemperature = null, StoredMass = 1000 };
        var estimatedProduce = service.EstimateColdRoom(input with { Product = apples });
        Assert.True(estimatedProduce.EstimatedRespirationRate);
        Assert.Equal(23.64m, estimatedProduce.RespirationRate);
        Assert.Equal(35.46m, estimatedProduce.RespirationWatts);
        Assert.Throws<InvalidData>(() => service.EstimateColdRoom(input with { Product = apples with { TargetTemperature = 25 } }));
        var storedProduce = service.EstimateColdRoom(input with { Product = apples with { RespirationRate = 25 } });
        Assert.Equal(37.5m, storedProduce.RespirationWatts);
        Assert.False(storedProduce.EstimatedRespirationRate);
        Assert.Equal(0, storedProduce.ProductWatts);
    }

    [Fact]
    public async Task ClimateCalculatorsCompareCatalogEnergyAndTravelInTheCurrentBranch()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var assets = new ClimateAssets(db, access, audit, product);
        var costs = new ClimateCosts(db, access, audit, product);
        var calculations = new ClimateCalculators(access, product, assets, costs);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var smaller = await assets.SaveAsync("modelos-equipamentos", null, new()
        { Name = "Modelo pequeno " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 9000 }, ct);
        var suitable = await assets.SaveAsync("modelos-equipamentos", null, new()
        { Name = "Modelo nominal " + stamp, Manufacturer = "Fabricante fictício", Kind = "Split", Capacity = 12000 }, ct);
        var result = await calculations.CapacityAsync(new(32, 5, 12000), ct);
        Assert.Equal(375, result.LoadPerArea);
        Assert.Equal(2400, result.LoadPerPerson);
        Assert.Contains(result.MatchingModels, row => row.Id == suitable);
        Assert.DoesNotContain(result.MatchingModels, row => row.Id == smaller);
        await Assert.ThrowsAsync<InvalidData>(() => calculations.CapacityAsync(new(0, 5, 12000), ct));
        Assert.Null((await calculations.CapacityAsync(new(10, 0, 9000), ct)).LoadPerPerson);

        var energy = calculations.Consumption(new(1.2m, 0.8m, 8, 20, .9m));
        Assert.Equal(new ClimateConsumptionResult(192, 128, 172.8m, 115.2m), energy);
        Assert.Null(calculations.Consumption(new(1.2m, null, 8, 20, null)).Cost);
        Assert.Throws<InvalidData>(() => calculations.Consumption(new(1.2m, null, 25, 20, null)));

        var rates = await costs.RatesAsync(ct);
        await costs.SetRatesAsync(rates with { Kilometer = 1.6m }, ct);
        var travel = await calculations.TravelAsync(new(35, 30, null, 20, true), ct);
        Assert.Equal(new ClimateTravelResult(70, 60, 1.6m, 20, 132, 116, true), travel);
        Assert.Equal(80, (await calculations.TravelAsync(new(40, null, 2, null, false), ct)).Cost);
        await Assert.ThrowsAsync<InvalidData>(() => calculations.TravelAsync(new(-1, null, 2, null, false), ct));

        var anotherUnit = access.Units.First(row => row.Active && row.BranchId != access.BranchId);
        var other = await SignIn(db, "admin", anotherUnit.CompanyId, anotherUnit.BranchId);
        var otherAudit = new AccessService(db, other);
        var scoped = new ClimateCalculators(other, product, new ClimateAssets(db, other, otherAudit, product), new ClimateCosts(db, other, otherAudit, product));
        Assert.DoesNotContain((await scoped.CapacityAsync(new(32, 5, 12000), ct)).MatchingModels, row => row.Id == suitable);
    }
}
