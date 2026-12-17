using System.Globalization;
using Tonni.Infrastructure;

namespace Tonni.Application;

public sealed record EsocialDeadline(DateOnly? ReferenceDay, DateOnly? Day, string Basis, string Guidance)
{
    public const string CalendarGuidance = "Confira feriados locais e prorrogações aplicáveis.";
}

public static class SstEsocialDeadlines
{
    private const string AccidentGuidance = "Em caso de óbito, comunique de imediato. " + EsocialDeadline.CalendarGuidance;
    private const string AbsenceGuidance = "Confira recorrência com benefício anterior, regime previdenciário e a duração efetiva. " + EsocialDeadline.CalendarGuidance;

    public static EsocialDeadline Calculate(string kind, EsocialSource source, string? verifiedXml = null)
    {
        return kind switch
        {
            SstEsocialSources.Accident => Accident(source.EventDay, verifiedXml),
            SstEsocialSources.Medical => Medical(source.EventDay, source.Context.Split(" · ", 2)[0], source.AdmissionDay),
            SstEsocialSources.Absence => Absence(source.EventDay, source.AbsenceThrough, source.AbsenceEnding?.Day),
            SstEsocialSources.Exposure => Exposure(source.EventDay),
            _ => throw new MissingRecord()
        };
    }

    internal static EsocialDeadline Accident(DateOnly day, string? verifiedXml = null)
    {
        if (!string.IsNullOrEmpty(verifiedXml))
        {
            var xml = Esocial.Read(verifiedXml);
            var ns = xml.Name.Namespace;
            var cat = xml.Element(ns + "evtCAT")?.Element(ns + "cat");
            if (cat?.Element(ns + "indCatObito")?.Value == "S")
            {
                var deathDay = DateOnly.TryParseExact(cat.Element(ns + "dtObito")?.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed) ? parsed : (DateOnly?)null;
                return new(deathDay, deathDay, "Comunicação imediata em caso de óbito", "Confirme o envio imediato no ambiente de produção.");
            }
        }
        var due = day < DateOnly.MaxValue ? NextBusinessDay(day.AddDays(1)) : null;
        return new(day, due, "Primeiro dia útil após a ocorrência", AccidentGuidance);
    }

    internal static EsocialDeadline Medical(DateOnly issued, string kind, DateOnly? admission)
    {
        if (kind == "Admissional")
            return new(admission, Monthly(admission), "Dia 15 do mês seguinte à admissão",
                admission.HasValue ? EsocialDeadline.CalendarGuidance : "Informe a data de admissão na ficha do trabalhador e confira a preparação do evento.");
        return new(issued, Monthly(issued), "Dia 15 do mês seguinte à emissão do ASO", EsocialDeadline.CalendarGuidance);
    }

    internal static EsocialDeadline Absence(DateOnly start, DateOnly? through, DateOnly? reportedEnding)
    {
        if (reportedEnding is DateOnly ending && ending < DateOnly.MaxValue)
        {
            var returnDay = ending.AddDays(1);
            return new(returnDay, Monthly(returnDay), "Dia 15 do mês seguinte ao retorno",
                "Confira a data efetiva do retorno. " + EsocialDeadline.CalendarGuidance);
        }
        if (through is not DateOnly last || last < start)
            return new(start, null, "Duração do afastamento a conferir", AbsenceGuidance);
        if (last.DayNumber - start.DayNumber >= 15)
            return new(start, NextBusinessDay(start.AddDays(15)), "16º dia do afastamento", AbsenceGuidance);
        return new(start, Monthly(start), "Dia 15 do mês seguinte ao início", AbsenceGuidance);
    }

    internal static EsocialDeadline Exposure(DateOnly day) => new(day, Monthly(day), "Dia 15 do mês seguinte à data de início da condição",
        "Confira o marco aplicável à carga inicial, ao ingresso ou à alteração da exposição. " + EsocialDeadline.CalendarGuidance);

    private static DateOnly? Monthly(DateOnly? day) =>
        day is null or { Year: 9999, Month: 12 } ? null : NextBusinessDay(new DateOnly(day.Value.Year, day.Value.Month, 15).AddMonths(1));

    internal static DateOnly? NextBusinessDay(DateOnly value)
    {
        for (var day = value; ; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !FixedHoliday(day)) return day;
            if (day == DateOnly.MaxValue) return null;
        }
    }

    private static bool FixedHoliday(DateOnly day) =>
        (day.Month, day.Day) is (1, 1) or (4, 21) or (5, 1) or (9, 7) or (10, 12) or (11, 2) or (11, 15) or (12, 25)
            || day.Year >= 2024 && day.Month == 11 && day.Day == 20;
}
