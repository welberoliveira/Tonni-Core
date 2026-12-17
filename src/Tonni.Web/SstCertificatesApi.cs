using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

internal static class SstCertificatesApi
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    internal sealed class Filters
    {
        [FromQuery(Name = "trabalhador")] public Guid? Worker { get; init; }
        [FromQuery(Name = "atendimento")] public Guid? Encounter { get; init; }
        [FromQuery(Name = "empregador")] public Guid? Employer { get; init; }
        [FromQuery(Name = "grupo")] public string? EmployerGroup { get; init; }
        [FromQuery(Name = "pai")] public Guid? Site { get; init; }
        [FromQuery(Name = "ghe")] public Guid? Group { get; init; }
        [FromQuery(Name = "q")] public string? Search { get; init; }
        [FromQuery(Name = "situacao")] public string? Status { get; init; }
        [FromQuery(Name = "tipo")] public string? Kind { get; init; }
        [FromQuery(Name = "de")] public DateOnly? From { get; init; }
        [FromQuery(Name = "ate")] public DateOnly? To { get; init; }
        [FromQuery(Name = "hoje")] public bool? Today { get; init; }
        [FromQuery(Name = "periodo")] public string? Period { get; init; }
        [FromQuery(Name = "page")] public int? Page { get; init; }
        public SstCertificateFilter Input() => new(Worker, Encounter, Employer, Site, Group, Search, Status, Kind, From, To, Today == true, EmployerGroup);
    }

    public static void MapSstCertificatesApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/atestados").RequireAuthorization();
        api.MapGet("", (SstCertificates service, [AsParameters] Filters f, CancellationToken ct) => service.ListAsync(f.Input(), f.Page ?? 1, ct));
        api.MapGet("/painel", (SstCertificates service, [AsParameters] Filters f, CancellationToken ct) => service.DashboardAsync(f.Input(), f.Period, false, ct));
        api.MapGet("/painel/exportar", async (SstCertificates service, [AsParameters] Filters f, string formato, CancellationToken ct) =>
            File(await AbsenceExport(service, f.Input(), f.Period, formato, ct)));
        api.MapPost("/trabalhadores/busca", (SstCertificates service, SstCertificateWorkerSearch input, CancellationToken ct) =>
            service.FindWorkersAsync(input, ct));
        api.MapGet("/{id:guid}", (SstCertificates service, Guid id, CancellationToken ct) => service.ReadAsync(id, ct));
        api.MapPost("", async (SstCertificates service, SstCertificateInput input, HttpRequest request, CancellationToken ct) =>
        {
            var id = await service.SaveAsync(null, input, null, ct);
            return Results.Created($"{request.PathBase}/api/v1/atestados/{id:D}", new { id });
        });
        api.MapPut("/{id:guid}", async (SstCertificates service, Guid id, SstCertificateInput input, CancellationToken ct) =>
        {
            await service.SaveAsync(id, input, null, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/situacao", async (SstCertificates service, Guid id, SstCertificateTransition input, CancellationToken ct) =>
        {
            await service.ChangeAsync(id, input, ct);
            return Results.NoContent();
        });
        api.MapPost("/{id:guid}/arquivos", async (SstCertificates service, Guid id, int version, Guid? operation, HttpRequest request, CancellationToken ct) =>
        {
            service.Require();
            if (!request.HasFormContentType) throw new InvalidData("Envie o documento em um formulário.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files.GetFile("arquivo") is not { } file) throw new InvalidData("Selecione um arquivo.");
            await using var stream = file.OpenReadStream();
            await service.AddFileAsync(id, version, operation, new(file.FileName, stream, file.Length), ct);
            return Results.NoContent();
        });
        api.MapGet("/{id:guid}/arquivos/{arquivo:guid}", async (SstCertificates service, Guid id, Guid arquivo, CancellationToken ct) =>
            File(await service.DownloadAsync(id, arquivo, ct)));
        api.MapGet("/{id:guid}/previa", async (SstCertificates service, Guid id, CancellationToken ct) => File(await service.PreviewAsync(id, ct)));
    }

    internal static async Task<SstPreventionFile> AbsenceExport(SstCertificates service, SstCertificateFilter filter, string? period,
        string format, CancellationToken ct)
    {
        if (format is not ("csv" or "pdf")) throw new InvalidData("Selecione CSV ou PDF para exportar.");
        var data = await service.DashboardAsync(filter, period, true, ct);
        var name = $"absenteismo-{data.From:yyyyMMdd}-{data.To:yyyyMMdd}";
        var rows = new List<(string Category, string Item, decimal? Total)> { ("Resumo", "Registros confirmados no período", data.Certificates),
            ("Resumo", "Trabalhadores com afastamentos", data.Workers), ("Resumo", "Dias calendário de afastamento", data.CalendarDays),
            ("Resumo", "Afastados hoje", data.AbsentToday), ("Resumo", "Trabalhadores com atestado", data.WorkersWithCertificate),
            ("Resumo", "Média de dias por atestado confirmado", data.AverageDaysPerCertificate), ("Resumo", "Atestados sem CID informado", data.WithoutClassification) };
        const string schedule = "Jornadas";
        if (data.WorkDays is { } workdays)
        {
            rows.Add((schedule, "Taxa nos dias com jornada (%)", workdays.Rate));
            rows.Add((schedule, "Dias de trabalho previstos", workdays.PlannedDays));
            rows.Add((schedule, "Dias de trabalho perdidos", workdays.AbsenceDays));
            rows.Add((schedule, "Trabalhadores com dias previstos", workdays.WorkersWithPlannedDays));
            rows.Add((schedule, "Dias de afastamento sem jornada cadastrada", workdays.AbsenceDaysWithoutSchedule));
            if (workdays.Through >= data.From && workdays.Through < data.To)
                rows.Add((schedule, $"Apuração dos dias de trabalho até {workdays.Through:dd/MM/yyyy}", null));
        }
        else if (data.WorkDaysNote is { } note) rows.Add((schedule, note, null));
        rows.AddRange(data.Months.Select(row => ("Dias por mês", row.Label, (decimal?)row.Count)));
        rows.AddRange(data.Sectors.Select(row => ("Dias por setor", row.Label, (decimal?)row.Count)));
        foreach (var (category, values) in data.Breakdowns.Sections())
        {
            foreach (var row in values)
            {
                var label = row.Context is null ? row.Label : $"{row.Label} · {row.Context}";
                rows.Add(($"Dias corridos por {category}", label, row.CalendarDays));
                if (row.WorkDaysLost is int lost) rows.Add(($"Dias de trabalho perdidos por {category}", label, lost));
                if (row.DaysWithoutSchedule is int missing) rows.Add(($"Dias sem jornada por {category}", label, missing));
            }
        }
        if (data.Breakdowns.ExposureGroups.Count > 0)
            rows.Add(("GHE", "O mesmo dia aparece em cada GHE registrado do trabalhador.", null));
        rows.AddRange(data.Codes.Select(row => ("Frequência por CID informado", row.Label, (decimal?)row.Count)));
        rows.AddRange(data.Groups.Select(row => ("Frequência por grupo de CID", row.Label, (decimal?)row.Count)));
        rows.AddRange(data.Ranking.Select(row => ("Dias por trabalhador", $"{row.Name} · {row.Registration}", (decimal?)row.Days)));
        if (format == "pdf") return new(PdfReport.Create("Relatório de absenteísmo · Área clínica",
            [$"Período: {data.From:dd/MM/yyyy} a {data.To:dd/MM/yyyy}", "Cada dia calendário conta uma vez por trabalhador.",
                .. rows.Select(row => $"{row.Category} · {row.Item}" + (row.Total is decimal total ? " · " + total.ToString("0.##", Portuguese) : ""))]), name + ".pdf");
        var csv = "Seção;Item;Total\r\n" + string.Join("\r\n", rows.Select(row =>
            $"{Ui.CsvCell(row.Category)};{Ui.CsvCell(row.Item)};{row.Total?.ToString("0.##", Portuguese)}")) + "\r\n";
        return new(Encoding.UTF8.GetBytes("\uFEFF" + csv), name + ".csv", "text/csv; charset=utf-8");
    }

    private static IResult File(SstPreventionFile file) => Results.File(file.Content, file.MediaType, file.Name);
}
