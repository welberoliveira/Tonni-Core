using Tonni.Application;
using Xunit;

namespace Tonni.Tests;

public sealed class SstEsocialDeadlineTests
{
    [Theory]
    [InlineData(2026, 11, 19, 2026, 11, 23)]
    [InlineData(2026, 10, 30, 2026, 11, 3)]
    [InlineData(2026, 12, 24, 2026, 12, 28)]
    public void AccidentReferenceSkipsWeekendsAndFixedHolidays(int y, int m, int d, int dueY, int dueM, int dueD) =>
        Assert.Equal(new DateOnly(dueY, dueM, dueD), SstEsocialDeadlines.Calculate(SstEsocialSources.Accident, Source(new(y, m, d))).Day);

    [Fact]
    public void FatalCatUsesTheInformedDeathDay()
    {
        const string signedContent = """
            <eSocial xmlns="http://www.esocial.gov.br/schema/evt/evtCAT/v_S_01_03_00">
              <evtCAT><cat><dtAcid>2026-12-03</dtAcid><indCatObito>S</indCatObito><dtObito>2026-12-06</dtObito></cat></evtCAT>
            </eSocial>
            """;
        var deadline = SstEsocialDeadlines.Calculate(SstEsocialSources.Accident, Source(new(2026, 12, 3)), signedContent);
        Assert.Equal(new DateOnly(2026, 12, 6), deadline.Day);
        Assert.Contains("imediata", deadline.Basis);
    }

    [Fact]
    public void MedicalReferenceUsesAdmissionOrIssueAndPreservesUnknownAdmission()
    {
        var issue = new DateOnly(2026, 10, 29);
        var admission = new DateOnly(2026, 12, 2);
        var source = Source(issue, "Periódico");
        Assert.Equal(new DateOnly(2026, 11, 16), SstEsocialDeadlines.Calculate(SstEsocialSources.Medical, source).Day);
        var admissionSource = source with { Context = "Admissional", AdmissionDay = admission };
        Assert.Equal(new DateOnly(2027, 1, 15), SstEsocialDeadlines.Calculate(SstEsocialSources.Medical, admissionSource).Day);
        Assert.Null(SstEsocialDeadlines.Calculate(SstEsocialSources.Medical, admissionSource with { AdmissionDay = null }).Day);
    }

    [Fact]
    public void AbsenceSeparatesInclusiveDurationFromReturnMonth()
    {
        var start = new DateOnly(2026, 1, 1);
        var source = Source(start) with { AbsenceThrough = start.AddDays(14) };
        Assert.Equal(new DateOnly(2026, 2, 16), SstEsocialDeadlines.Calculate(SstEsocialSources.Absence, source).Day);
        Assert.Equal(new DateOnly(2026, 1, 16), SstEsocialDeadlines.Calculate(SstEsocialSources.Absence,
            source with { AbsenceThrough = start.AddDays(15) }).Day);
        var ending = new DateOnly(2026, 1, 31);
        var term = SstEsocialDeadlines.Calculate(SstEsocialSources.Absence, source with
            { AbsenceThrough = ending, AbsenceEnding = new(Guid.Empty, Guid.Empty, "EV001", "Fictício", ending) });
        Assert.Equal(new DateOnly(2026, 2, 1), term.ReferenceDay);
        Assert.Equal(new DateOnly(2026, 3, 16), term.Day);
    }

    [Fact]
    public void ExposureUsesTheRegisteredStartWithFiscalReference()
    {
        var start = new DateOnly(2026, 10, 1);
        Assert.Equal(new DateOnly(2026, 11, 16), SstEsocialDeadlines.Calculate(SstEsocialSources.Exposure, Source(start)).Day);
    }

    private static EsocialSource Source(DateOnly day, string context = "") =>
        new(Guid.Empty, null, Guid.Empty, 1, "", "", "", "", day, "", context);
}
