using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class ClimateNameplateTests
{
    [Fact]
    public void ParsesExplicitPortugueseRatingsAndKeepsNameplateAndOperationalCapacity()
    {
        var parsed = ClimateNameplate.Parse("""
            FABRICANTE: TONNI TESTE
            MODELO: CX-18BR
            NÚMERO DE SÉRIE: SN10-7742
            CAPACIDADE DE REFRIGERAÇÃO: 18.000 BTU/h
            REFRIGERANTE: R-410A
            TENSÃO NOMINAL: 220–240 V~
            CORRENTE NOMINAL: 7,50 A
            LRA: 34 A
            """);

        Assert.Equal("TONNI TESTE", parsed.Manufacturer);
        Assert.Equal("CX-18BR", parsed.Model);
        Assert.Equal("SN10-7742", parsed.Serial);
        Assert.Equal(18000m, parsed.RatedCapacity);
        Assert.Equal("BTU/h", parsed.RatedUnit);
        Assert.Equal(18000, parsed.CapacityBtu);
        Assert.Equal("R-410A", parsed.Refrigerant);
        Assert.Equal("220-240 V", parsed.Voltage);
        Assert.Equal(7.5m, parsed.Current);
        Assert.Null(parsed.CatalogModelId);
    }

    [Fact]
    public void ReadsSplitLabelsWithoutUsingSerialOrModelTextAsAnotherField()
    {
        var parsed = ClimateNameplate.Parse("""
            BRAND
            MARINA TÉRMICA
            MODEL NO.
            R410-A
            S/N
            R-290
            COOLING CAPACITY
            1,5 TR
            RATED VOLTAGE
            220/240
            RATED CURRENT
            5.25
            """);

        Assert.Equal("MARINA TERMICA", parsed.Manufacturer);
        Assert.Equal("R410-A", parsed.Model);
        Assert.Equal("R-290", parsed.Serial);
        Assert.Equal(1.5m, parsed.RatedCapacity);
        Assert.Equal("TR", parsed.RatedUnit);
        Assert.Null(parsed.CapacityBtu);
        Assert.Equal("220/240 V", parsed.Voltage);
        Assert.Equal(5.25m, parsed.Current);
        Assert.Null(parsed.Refrigerant);
    }

    [Fact]
    public void OmitsConflictingValuesAndUnlabelledElectricalCurrent()
    {
        var parsed = ClimateNameplate.Parse("""
            MODELO: CX-18BR
            SERIES: COMPONENTE INTERNO
            SERIAL: AB-1250
            NÚMERO DE SÉRIE: XY-399
            18000 BTU/h
            20000 BTU/h
            110 V
            220 V
            Refrigerante: R32 e R410A
            50 Hz
            MCA: 18 A
            LRA: 36 A
            COMPRESSOR 2 HP
            """);

        Assert.Equal("CX-18BR", parsed.Model);
        Assert.Null(parsed.Serial);
        Assert.Null(parsed.RatedCapacity);
        Assert.Null(parsed.CapacityBtu);
        Assert.Null(parsed.Voltage);
        Assert.Null(parsed.Current);
        Assert.Null(parsed.Refrigerant);
    }

    [Theory]
    [InlineData("9,000 BTU/h", 9000)]
    [InlineData("12 000 BTUH", 12000)]
    [InlineData("18.000,00 BTU/h", 18000)]
    [InlineData("24,000.00 BTU/h", 24000)]
    public void ReadsCommonCapacitySeparators(string label, int capacity)
    {
        var parsed = ClimateNameplate.Parse(label);
        Assert.Equal(capacity, parsed.CapacityBtu);
        Assert.Equal((decimal)capacity, parsed.RatedCapacity);
    }

    [Fact]
    public void KeepsRatedUnitsAndRejectsUncertainOrExcessiveNumbers()
    {
        var parsed = ClimateNameplate.Parse("""
            CAPACIDADE NOMINAL: 2 HP
            CORRENTE NOMINAL: 3,123 A
            90.000.000 BTU/h
            """);
        Assert.Equal(2m, parsed.RatedCapacity);
        Assert.Equal("HP", parsed.RatedUnit);
        Assert.Null(parsed.CapacityBtu);
        Assert.Null(parsed.Current);
        Assert.Null(ClimateNameplate.Parse("CORRENTE NOMINAL: 7,5 - 8,2 A").Current);
        Assert.Null(ClimateNameplate.Parse("COMPRESSOR 2 HP").RatedCapacity);
        Assert.Null(ClimateNameplate.Parse("CAPACIDADE: 1,234.567 BTU/h").CapacityBtu);
    }
}

