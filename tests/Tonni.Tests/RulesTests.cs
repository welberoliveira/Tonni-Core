using System.Text;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;
public sealed class RulesTests
{
    [Theory]
    [InlineData(1, "OP001", "CH001")]
    [InlineData(999, "OP999", "CH999")]
    [InlineData(1000, "OQ001", "CI001")]
    [InlineData(65535, "QC600", "EU600")]
    public void ShortCodesKeepTwoLettersAndThreeDigits(int value, string order, string ticket)
    {
        var sequence = (ushort)value;
        Assert.Equal(order, RecordCode.Format(sequence, RecordCode.OrderPrefix));
        Assert.Equal(ticket, RecordCode.Format(sequence, RecordCode.TicketPrefix));
        Assert.Equal(sequence, RecordCode.Parse(order.ToLowerInvariant(), RecordCode.OrderPrefix));
        Assert.Equal(sequence, RecordCode.Parse(ticket.ToLowerInvariant(), RecordCode.TicketPrefix));
    }

    [Theory]
    [InlineData("OP26800", RecordCode.OrderPrefix, 26800)]
    [InlineData("ch1000", RecordCode.TicketPrefix, 1000)]
    [InlineData("op65535", RecordCode.OrderPrefix, 65535)]
    [InlineData("AZ001", "ZZ", 25975)]
    public void ShortCodesResolveOldNumericAliasesAndCoverLetterRollover(string code, string prefix, int number)
    {
        Assert.Equal((ushort)number, RecordCode.Parse(code, prefix));
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", RecordCode.Format(number, prefix));
        Assert.Equal((ushort)number, RecordCode.Parse(RecordCode.Format(number, prefix), prefix));
    }

    [Fact]
    public void ShortCodesKeepTheSameOrderAcrossAlarmAndOrderViews()
    {
        const ushort sequence = 26800;
        var order = new WorkOrder { SequenceNumber = sequence };
        var alarm = new ClimateAlarmRow { Alarm = new(), Sensor = "Sensor", Room = "Ambiente", OrderSequence = sequence };
        Assert.Matches("^[A-Z]{2}[0-9]{3}$", order.Number);
        Assert.Equal(order.Number, alarm.OrderNumber);
        Assert.Equal("ZZ999", RecordCode.Format(RecordCode.Capacity, "AA"));
        Assert.Null(RecordCode.Parse("OP01000", RecordCode.OrderPrefix));
        Assert.Null(RecordCode.Parse("OP65536", RecordCode.OrderPrefix));
        Assert.Equal("27f49b55", RecordCode.LegacyIdPrefix("OP-27F49B55", RecordCode.OrderPrefix));
        Assert.Null(RecordCode.LegacyIdPrefix("OP-27X49B55", RecordCode.OrderPrefix));
        Assert.Null(RecordCode.LegacyIdPrefix("SUP-", "SUP", minimumLength: 1));
    }

    [Fact]
    public void EachProductOwnsItsStages()
    {
        Assert.Equal(8, Products.All.Select(item => item.TablePrefix).Distinct().Count());
        Assert.All(Products.All, item => Assert.Equal(item.Stages.Length, item.Stages.Select(stage => stage.Key).Distinct().Count()));
        Assert.Single(Products.All, item => item.StageOf("pmoc") is not null);
        Assert.Single(Products.All, item => item.StageOf("clinica") is not null);
        Assert.Single(Products.All, item => item.StageOf("reservas") is not null);
    }

    [Fact]
    public void StageRejectsBadAmountsAndUnrecognizedFields()
    {
        var stage = new Stage("cobranca", "Cobrança", [new Field("valor","Valor","money"), new Field("data","Data","date")]);
        Assert.Throws<InvalidData>(() => WorkService.ValidateFields(stage, new Dictionary<string,string?> {["valor"]="-10",["data"]="2026-12-01"}));
        Assert.Throws<InvalidData>(() => WorkService.ValidateFields(stage, new Dictionary<string,string?> {["valor"]="10",["data"]="2026-02-31"}));
        Assert.Throws<InvalidData>(() => WorkService.ValidateFields(stage, new Dictionary<string,string?> {["extra"]="x"}));
        Assert.Equal("10.25", WorkService.ValidateFields(stage, new Dictionary<string,string?> {["valor"]="10,25",["data"]="2026-12-01"})["valor"]);
    }

    [Fact]
    public void WaterRouteComparisonRoundsCurrencyAfterCalculatingFuel()
    {
        var result = WaterRouteCosts.Calculate(WaterRouteCosts.Example);
        Assert.Equal(4.667m, result.Litres);
        Assert.Equal(1_684.93m, result.Base.TotalCost);
        Assert.Equal(475.07m, result.Base.Profit);
        Assert.Equal(21.99m, result.Base.Margin);
        Assert.Equal(93.61m, result.Base.CostPerStop);
        Assert.Equal(1_689.60m, result.Alternative.TotalCost);
        Assert.Equal(470.40m, result.Alternative.Profit);
        Assert.Equal(-4.67m, result.ProfitDifference);
    }

    [Fact]
    public void WaterRouteCanDeriveRevenueAndHasNoPercentageForZeroRevenue()
    {
        var input = WaterRouteCosts.Example with { Revenue = null, Units = 10, UnitPrice = 20m, UnitCost = 8m };
        Assert.Equal(200m, WaterRouteCosts.Calculate(input).Revenue);
        var noRevenue = WaterRouteCosts.Calculate(input with { UnitPrice = 0m });
        Assert.Null(noRevenue.Base.Margin);
        Assert.Equal(-108.93m, noRevenue.Base.Profit);
        Assert.Throws<InvalidData>(() => WaterRouteCosts.Calculate(input with { Consumption = 0m }));
    }

    [Fact]
    public void MediaVerificationUsesContent()
    {
        Assert.Null(FileVerification.MediaType("evidencia.png", "<svg>texto</svg>"u8));
        Assert.Null(FileVerification.MediaType("arquivo.html", "<b>texto</b>"u8));
        Assert.Equal("application/pdf", FileVerification.MediaType("laudo.pdf", "%PDF-1.4"u8));
        Assert.Equal("text/plain", FileVerification.MediaType("observacao.txt", "Observação da filial"u8));
    }

    [Fact]
    public void PdfEscapesTextAndPaginates()
    {
        var pdf = Encoding.Latin1.GetString(PdfReport.Create("Relatório (Tonni)", Enumerable.Repeat("Vistoria concluída", 45)));
        Assert.StartsWith("%PDF-1.4", pdf);
        Assert.Contains("/Count 2", pdf);
        Assert.Contains(@"Relatório \(Tonni\)", pdf);
        Assert.Contains("startxref", pdf);

        var first = new string('a', 82);
        var wrapped = Encoding.Latin1.GetString(PdfReport.Create("Quebra de linha", [$"{first} equipamento revisado"]));
        Assert.Contains($"({first}) Tj", wrapped);
        Assert.Contains("(equipamento revisado) Tj", wrapped);
    }

    [Fact]
    public void EsocialParsesProtocolAndRejectsDoctype()
    {
        Assert.Throws<EsaFormatException>(() => Esocial.Read("<!DOCTYPE lote [<!ENTITY texto 'exemplo'>]><lote>&texto;</lote>"));
        var result = Esocial.Result("<retorno><status><cdResposta>101</cdResposta></status><protocoloEnvio>1.1.0001</protocoloEnvio></retorno>");
        Assert.Equal("101", result.Code);
        Assert.Equal("1.1.0001", result.Protocol);
    }
}
