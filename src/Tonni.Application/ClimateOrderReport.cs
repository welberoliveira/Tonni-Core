using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal static class ClimateOrderReport
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly ReportColor SectionColor = new(235, 243, 248);

    internal static ReportBrand Brand(ReportBrand? brand, string company) =>
        brand ?? new(company, ReportColor.Parse(Products.Find("climatizacao")?.Color) ?? new ReportColor(33, 109, 176), "", null);

    internal static byte[] Example(ClimateReportLayout layout, ReportBrand? brand) =>
        PdfReport.CreateStyled("Relatório de manutenção", [new("Prévia com dados fictícios"), .. ExampleLines(layout)], footerLine: layout.Footer, brand: brand);

    internal static IReadOnlyList<ReportLine> ExampleLines(ClimateReportLayout layout, bool secondOrder = false)
    {
        var data = Sections();
        Add(data[ClimateReportLayout.Identification], "Ordem", secondOrder ? "OS013 · Ajuste de vazão" : "OS012 · Manutenção preventiva");
        Add(data[ClimateReportLayout.Identification], "Cliente", "Mercado Exemplo");
        Add(data[ClimateReportLayout.Identification], "Local", "Loja central · Área de atendimento");
        Add(data[ClimateReportLayout.Identification], "Equipamento", "EQ015 · Split 18.000 BTU/h");
        Add(data[ClimateReportLayout.Time], "Horário de atendimento", "10/03/2026 das 09:00 às 10:15");
        Add(data[ClimateReportLayout.Tasks], "Serviço", secondOrder ? "Ajuste da vazão e conferência de grelhas" : "Higienização e teste de funcionamento");
        Add(data[ClimateReportLayout.Tasks], "Fotos da visita", "Registro do filtro e das serpentinas");
        Add(data[ClimateReportLayout.Checklist], "Checklist", "Identificação, evidências e conclusão conferidas");
        Add(data[ClimateReportLayout.Temperatures], "Temperatura registrada", "21,5 °C");
        Add(data[ClimateReportLayout.Materials], "Peças utilizadas", "1 filtro de ar e produto de limpeza");
        Add(data[ClimateReportLayout.Value], "Valor registrado na ordem", "R$ 240,00");
        Add(data[ClimateReportLayout.Signature], "Responsável que assinou", "Maria Exemplo");
        return Lines(data, layout);
    }

    internal static async Task<byte[]> CreateAsync(TonniDb db, WorkView view, WorkEvent source, ClimateReportLayout layout,
        string title, IReadOnlyList<string> intro, ReportBrand? brand, CancellationToken ct) =>
        PdfReport.CreateStyled(title, [.. intro.Select(line => new ReportLine(line)), .. await ComposeAsync(db, view, source, layout, ct)],
            footerLine: layout.Footer, brand: brand);

    internal static async Task<IReadOnlyList<ReportLine>> ComposeAsync(TonniDb db, WorkView view, WorkEvent source, ClimateReportLayout layout, CancellationToken ct)
    {
        var data = Sections();
        var order = view.Order;
        var visit = view.ClimateRecord;
        var execution = view.History.Where(row => row.Stage == "ordens" && !row.Held && row.ResultVersion <= source.ResultVersion)
            .OrderBy(row => row.ResultVersion).ThenBy(row => row.Created).ToArray();
        Dictionary<string, string> values = execution.Length == 0 ? [] : WorkService.Parse(execution[^1].Values);
        var closing = WorkService.Parse(source.Values);

        var identity = data[ClimateReportLayout.Identification];
        Add(identity, "Ordem", $"{order.Number} · {order.Title}");
        Add(identity, "Cliente", view.Client);
        Add(identity, "Local", view.ClimateOpening?.Location.Place ?? view.ClimateEquipment?.Place ?? view.ClimateVisit?.Place);
        Add(identity, "Ambiente", view.ClimateOpening?.Location.Room ?? view.ClimateEquipment?.Room ?? view.ClimateVisit?.Room);
        Add(identity, "Endereço de atendimento", view.ClimateOpening?.ServiceAddress?.Text);
        if (view.ClimateEquipment is { } equipment)
        {
            Add(identity, "Equipamento", $"{equipment.Code} · {equipment.Model} · {equipment.Serial}");
            Add(identity, "Código do modelo", equipment.ModelCode);
        }

        var hours = data[ClimateReportLayout.Time];
        if (view.ClimateVisit is { HasTime: true } scheduled)
            Add(hours, "Visita agendada", $"{ClimateOrderTiming.Stamp(scheduled.Starts)} até {ClimateOrderTiming.Stamp(scheduled.Ends)}");
        if (visit is not null) Add(hours, "Visita registrada", $"{visit.Day:dd/MM/yyyy} · {visit.TimeLabel}");
        if (view.ClimateTiming?.ArrivedAt is { } arrival) Add(hours, "Chegada", ClimateOrderTiming.Stamp(arrival));
        if (view.ClimateTiming?.ResolvedAt is { } resolved) Add(hours, "Resolução", ClimateOrderTiming.Stamp(resolved));
        Add(hours, "Responsável pela execução", visit?.Performer ?? view.Executor);

        var tasks = data[ClimateReportLayout.Tasks];
        Add(tasks, "Descrição do problema", view.ClimateOpening?.Problem);
        Add(tasks, "Observação ao cliente", view.ClimateOpening?.CustomerNotes);
        Add(tasks, "Serviço", visit?.Service ?? values.GetValueOrDefault("servico"));
        Add(tasks, "Conclusão", closing.GetValueOrDefault("conclusao"));
        Add(tasks, "Causa do defeito", visit?.Repair?.Cause);

        var checklist = data[ClimateReportLayout.Checklist];
        if (view.ClimateProcedure is { } procedure)
            Add(checklist, "Procedimento", $"{procedure.Name} · revisão {procedure.Revision}");
        if (view.StageDefinitions?.GetValueOrDefault("ordens") is { } stage)
            foreach (var field in stage.Fields.Where(item => item.Key.StartsWith("procedimento_", StringComparison.Ordinal)))
                Add(checklist, field.DisplayLabel, FormatField(field.Kind, values.GetValueOrDefault(field.Key)));
        var temperatures = data[ClimateReportLayout.Temperatures];
        Add(temperatures, "Temperatura registrada", Temperature(visit?.Temperature ?? values.GetValueOrDefault("temperatura")));

        var materials = data[ClimateReportLayout.Materials];
        Add(materials, "Produto de limpeza", visit?.CleaningProduct);
        if (visit?.Repair is { } repair)
            foreach (var item in repair.Parts) Add(materials, "Peça", item.Label);
        else Add(materials, "Peças utilizadas", visit?.Parts);
        if (visit?.Repair is null && values.ContainsKey("pecas_estoque"))
        {
            var events = execution.Select(row => row.Id).ToArray();
            var used = await (from movement in db.ClimateStockMovements.AsNoTracking()
                              join part in db.ClimateParts.AsNoTracking() on movement.PartId equals part.Id
                              where movement.CompanyId == order.CompanyId && movement.BranchId == order.BranchId
                                  && part.CompanyId == order.CompanyId && part.BranchId == order.BranchId
                                  && movement.OrderId == order.Id && movement.EventId.HasValue && events.Contains(movement.EventId.Value)
                                  && movement.Quantity < 0
                              orderby part.Name, movement.Id
                              select new { part.Name, part.Unit, movement.Quantity }).ToArrayAsync(ct);
            foreach (var item in used) Add(materials, "Peça", $"{item.Name} · {(-item.Quantity).ToString("0.###", Portuguese)} {item.Unit}");
            if (used.Length == 0) Add(materials, "Peças registradas", values.GetValueOrDefault("pecas_estoque"));
        }

        var signature = data[ClimateReportLayout.Signature];
        var photosEnabled = layout.Sections.Any(item => item.Key == ClimateReportLayout.Tasks && item.Enabled);
        var signEnabled = layout.Sections.Any(item => item.Key == ClimateReportLayout.Signature && item.Enabled);
        foreach (var entry in execution.Where(item => !string.IsNullOrEmpty(item.Evidence)))
        {
            using var evidence = JsonDocument.Parse(entry.Evidence);
            var report = FieldReportInput.Read(evidence.RootElement);
            if (report?.Checklist is { } check)
            {
                Add(checklist, "Identificação conferida", YesNo(check.Identified));
                Add(checklist, "Evidências conferidas", YesNo(check.EvidenceChecked));
                Add(checklist, "Conclusão conferida", YesNo(check.ConclusionChecked));
                Add(checklist, "Observações do checklist", check.Note);
            }
            if (photosEnabled)
            {
                Add(tasks, "Registro da foto", report?.Photo?.Description);
                if (EmbeddedImage(evidence.RootElement, "photo") is { } photo) AddFigure(tasks, "Foto do atendimento", photo);
            }
            if (signEnabled)
            {
                Add(signature, "Responsável que assinou", report?.Signer?.Signer);
                if (EmbeddedImage(evidence.RootElement, "signature") is { } sign)
                    AddFigure(signature, $"Assinatura da visita · {order.Number}", sign, signature: true);
            }
        }
        if (visit is not null && (photosEnabled || signEnabled))
        {
            var files = await db.ClimateVisitEvidence.AsNoTracking().Where(file => file.CompanyId == order.CompanyId && file.BranchId == order.BranchId
                && file.VisitId == visit.Id && (file.Signature && signEnabled || !file.Signature && !file.Sheet && photosEnabled && file.MediaType.StartsWith("image/")))
                .OrderBy(file => file.Name).ThenBy(file => file.Id).Select(file => new { file.Name, file.Signature, file.Content }).ToArrayAsync(ct);
            foreach (var file in files)
                AddFigure(file.Signature ? signature : tasks, file.Signature ? $"Assinatura da visita · {order.Number}" : "Foto · " + file.Name,
                    file.Content, file.Signature);
        }
        if (layout.IncludesValue) Add(data[ClimateReportLayout.Value], "Valor registrado na ordem", order.Amount.ToString("C", Portuguese));

        return Lines(data, layout);
    }

    private static Dictionary<string, List<ReportLine>> Sections() =>
        ClimateReportLayout.Labels.Keys.ToDictionary(key => key, _ => new List<ReportLine>());

    private static IReadOnlyList<ReportLine> Lines(Dictionary<string, List<ReportLine>> sections, ClimateReportLayout layout)
    {
        var lines = new List<ReportLine>();
        foreach (var section in layout.Sections.Where(section => section.Enabled))
        {
            lines.Add(new(""));
            lines.Add(new(ClimateReportLayout.Labels[section.Key], SectionColor, KeepWithNext: true));
            var entries = sections[section.Key];
            if (entries.Count == 0) lines.Add(new("Sem registro para esta seção."));
            else lines.AddRange(entries);
        }
        return lines;
    }

    private static void Add(List<ReportLine> section, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) section.Add(new($"{label}: {value}"));
    }

    private static void AddFigure(List<ReportLine> section, string caption, byte[] content, bool signature = false)
    {
        var cleaned = caption.Length <= 85 ? caption : caption[..82] + "...";
        var image = ReportImage.Normalize(content, signature ? 640 : 800, allowWebp: true);
        if (image is not null) section.Add(new(cleaned, Figure: new(cleaned, image, signature ? 270 : 420, signature ? 100 : 218)));
    }

    private static byte[]? EmbeddedImage(JsonElement evidence, string key)
    {
        if (!evidence.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.String) return null;
        var encoded = field.GetString();
        return encoded is { Length: > 0 } && encoded.IndexOf(',') is > 0 and var offset
            ? Convert.FromBase64String(encoded[(offset + 1)..]) : null;
    }

    private static string? Temperature(string? raw) => decimal.TryParse(raw?.Replace(',', '.'), NumberStyles.AllowLeadingSign
        | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value.ToString("0.##", Portuguese) + " °C" : raw;
    private static string? FormatField(string kind, string? text) => kind is "check" or "flag" && text is not null ? YesNo(text is "true" or "on") : text;
    private static string YesNo(bool value) => value ? "Sim" : "Não";
}
