using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[RequestFormLimits(MultipartBodyLengthLimit = ClimateMediaReader.UploadLimit)]
public sealed class ClimateRecordedVisitFormModel(ClimateVisitRegistration visits, ClimatePlans plans, Access access, ClimateRecordedVisitMaterial material) : PageModel
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public int Version { get; set; }
        public Guid? Client { get; set; }
        public Guid? Equipment { get; set; }
        public Guid? Place { get; set; }
        public string? Cause { get; set; }
        public List<PartFields> RepairParts { get; set; } = [];
        public DateOnly? Day { get; set; }
        public TimeOnly? Time { get; set; }
        public string Kind { get; set; } = "Corretiva";
        public Guid? Technician { get; set; }
        public string? ExternalPerformer { get; set; }
        public string? Service { get; set; }
        public string? CleaningProduct { get; set; }
        public string? Parts { get; set; }
        public string? Note { get; set; }
        public string? Temperature { get; set; }
    }

    public sealed class PartFields
    {
        public string? Name { get; set; }
        public string? Quantity { get; set; }
        public string? Unit { get; set; } = "un";
        public string? StockCode { get; set; }
    }

    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public List<IFormFile> Photos { get; set; } = [];
    [BindProperty] public IFormFile? Signature { get; set; }
    [BindProperty] public IFormFile? Sheet { get; set; }
    [BindProperty(SupportsGet = true, Name = "folha")] public bool SheetMode { get; set; }
    [BindProperty(SupportsGet = true, Name = "conserto")] public bool RepairMode { get; set; }
    public bool IsRepair => RepairMode || Existing?.Visit.Repair is not null;
    [BindProperty(SupportsGet = true, Name = "material")] public string? MaterialMode { get; set; }
    public bool ShowMaterial => !Id.HasValue && MaterialMode is "midia" or "folha";
    public bool CanReadMaterialFile => MaterialMode == "folha" ? material.SheetAvailable || material.ImageAvailable
        : material.ImageAvailable || material.AudioAvailable;
    public string MaterialFormats => MaterialMode == "folha" ? "application/pdf,image/png,image/jpeg,image/webp" :
        string.Join(",", new[] { material.ImageAvailable ? "image/png,image/jpeg,image/webp" : null,
            material.AudioAvailable ? ".wav,.mp3,.m4a,.ogg,.webm" : null }.Where(format => format is not null));
    public string MaterialAddress => $"{Request.PathBase}/visitas/nova?handler=LerMaterial";
    public IReadOnlyList<PartFields> RepairPartRows => Input.RepairParts.Count > 0 ? Input.RepairParts : [new()];
    [BindProperty] public string? SignatureDrawing { get; set; }
    [BindProperty(SupportsGet = true, Name = "voltar")] public string? ReturnTo { get; set; }
    [BindProperty(SupportsGet = true, Name = "origemOrdem")] public bool OrderOrigin { get; set; }
    public Guid? Id { get; private set; }
    public bool Manage => access.Unit.Administrator;
    public bool MayConsumeStock => ClimatePermissions.CanConsumeStock(access.Unit);
    public string? Error { get; private set; }
    public RecordedVisitDetail? Existing { get; private set; }
    public IReadOnlyList<RecordedVisitOption> Assets { get; private set; } = [];
    public IReadOnlyList<ClimateChoice> Technicians { get; private set; } = [];
    public DateOnly Today => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
    private string ListLink => $"{Request.PathBase}/visitas";
    public string Back
    {
        get
        {
            if (Id.HasValue) return QueryHelpers.AddQueryString($"{ListLink}/{Id:D}", "voltar", SafeReturn);
            return OrderOrigin ? $"{Request.PathBase}/ordens/novo" : SafeReturn;
        }
    }

    private string SafeReturn => ReturnTo is not null && Url.IsLocalUrl(ReturnTo) && ReturnTo.Split('?', 2)[0] == ListLink
        ? ReturnTo : ListLink;

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, [FromQuery] Guid? cliente, [FromQuery] Guid? local,
        [FromQuery] Guid? equipamento, CancellationToken ct)
    {
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o cliente, o local e o equipamento.");
        if (id.HasValue) visits.Require();
        else visits.RequireRegistration();
        Id = id;
        if (id.HasValue)
        {
            Existing = await visits.DetailAsync(id.Value, ct);
            if (!Existing.MayEdit) return LocalRedirect(Back);
            var row = Existing.Visit;
            var repair = row.Repair;
            Input = new() { Operation = row.Id, Version = row.Version, Client = Existing.ClientId, Equipment = Existing.Equipment?.EquipmentId,
                Day = row.Day, Time = row.Time, Kind = row.Kind, Technician = row.External ? null : Existing.AssignedId,
                ExternalPerformer = row.External ? row.Performer : null, Service = row.Service, CleaningProduct = row.CleaningProduct,
                Parts = row.Parts, Note = row.Note, Temperature = row.Temperature, Place = Existing.Equipment?.PlaceId ?? Existing.Location?.PlaceId, Cause = repair?.Cause,
                RepairParts = repair?.Parts.Select(part => new PartFields { Name = part.Name, Quantity = part.Quantity.ToString(CultureInfo.InvariantCulture),
                    StockCode = part.StockCode, Unit = part.Unit }).ToList() ?? [] };
        }
        else Input.Day = Today;
        await OptionsAsync(ct);
        if (id is null && equipamento is Guid asset)
        {
            var chosen = Assets.SingleOrDefault(option => option.Id == asset &&
                (cliente is null || option.ClientId == cliente) && (local is null || option.PlaceId == local)) ?? throw new MissingRecord();
            Input.Client = chosen.ClientId;
            Input.Place = chosen.PlaceId;
            Input.Equipment = chosen.Id;
        }
        else if (id is null && local is Guid site && Assets.FirstOrDefault(option => option.PlaceId == site &&
            (cliente is null || option.ClientId == cliente)) is { } place)
        {
            Input.Client = place.ClientId;
            Input.Place = place.PlaceId;
        }
        else if (id is null && cliente is Guid customer && Assets.Any(option => option.ClientId == customer))
        {
            Input.Client = customer;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        if (id.HasValue) visits.Require();
        else visits.RequireRegistration();
        Id = id;
        if (id.HasValue) Existing = await visits.DetailAsync(id.Value, ct);
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os dados da visita.");
            var attachments = await FilesAsync(ct);
            var repair = IsRepair ? new ClimateRepairInput(Input.Place ?? Guid.Empty, Input.Cause,
                Input.RepairParts.Select(part => new ClimateRepairPartInput(part.Name, Quantity(part.Quantity), part.Unit, part.StockCode)).ToArray()) : null;
            var record = new RecordedVisitInput(Input.Operation, Input.Client ?? Guid.Empty, Input.Equipment ?? Guid.Empty,
                Input.Day ?? default, Input.Time, IsRepair ? ClimateRecordedRepair.Corrective : Input.Kind, Input.Technician, Input.ExternalPerformer,
                Input.Service ?? "", Input.CleaningProduct, Input.Parts, Input.Note, Input.Temperature, Input.Version, repair,
                id is null && !IsRepair ? Input.Place : null);
            var saved = ShowMaterial
                ? await visits.SaveHistoricalAsync(record, attachments, ct, SignatureDrawing)
                : await visits.SaveAsync(id, record, attachments, ct, SignatureDrawing);
            TempData["RegistroSalvo"] = IsRepair ? "Conserto registrado." : id.HasValue ? "Registro de visita atualizado." : "Visita realizada registrada.";
            return LocalRedirect(QueryHelpers.AddQueryString($"{ListLink}/{saved:D}", "voltar", SafeReturn));
        }
        catch (Tonni.Application.InvalidData error) { return await FailureAsync(error.Message, 400, ct); }
        catch (ConcurrentEdit error) { return await FailureAsync(error.Message, 409, ct); }
    }

    public async Task<IActionResult> OnPostLerMaterialAsync(IFormFile? arquivoMaterial, string? textoMaterial, CancellationToken ct)
    {
        visits.RequireRegistration();
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira o material enviado.");
            await using var stream = arquivoMaterial?.OpenReadStream();
            var upload = arquivoMaterial is { Length: > 0 } && stream is not null ?
                new Upload(arquivoMaterial.FileName, stream, arquivoMaterial.Length) : null;
            var suggestion = await material.PrepareAsync(upload, textoMaterial, ct);
            RecordedVisitOption? equipment = null;
            if (suggestion.EquipmentCode is { } code)
            {
                var found = (await visits.OptionsAsync(ct)).Where(option => option.Equipment.StartsWith(code + " · ", StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if (found.Length == 1) equipment = found[0];
            }
            return new JsonResult(new
            {
                suggestion.Text, suggestion.EquipmentCode, suggestion.Day, Time = suggestion.Time?.ToString("HH:mm", CultureInfo.InvariantCulture),
                suggestion.Service, suggestion.Cause, suggestion.Temperature, suggestion.CleaningProduct, suggestion.Note,
                Equipment = equipment?.Id, Client = equipment?.ClientId, Place = equipment?.PlaceId
            });
        }
        catch (Tonni.Application.InvalidData error) { return new JsonResult(new { error = error.Message }) { StatusCode = 400 }; }
        catch (ExternalUnavailable error) { return new JsonResult(new { error = error.Message }) { StatusCode = 503 }; }
    }

    private static decimal? Quantity(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity))
            throw new Tonni.Application.InvalidData("Informe uma quantidade válida para cada peça.");
        return quantity;
    }

    private async Task<IActionResult> FailureAsync(string message, int status, CancellationToken ct)
    {
        Error = message;
        Response.StatusCode = status;
        await OptionsAsync(ct);
        return Page();
    }

    private async Task OptionsAsync(CancellationToken ct)
    {
        if (Id.HasValue) return;
        Assets = await visits.OptionsAsync(ct);
        if (Manage) Technicians = await plans.TechniciansAsync(ct);
    }

    private async Task<IReadOnlyList<RecordedVisitFile>> FilesAsync(CancellationToken ct)
    {
        if (SheetMode && Sheet is null && Existing?.Files.Any(file => file.Sheet) != true)
            throw new Tonni.Application.InvalidData("Anexe a folha preenchida para registrar a visita.");
        var data = Photos.Select(photo => (File: photo, Signature: false, Sheet: false)).ToList();
        if (Signature is not null) data.Add((Signature, true, false));
        if (Sheet is not null) data.Add((Sheet, false, true));
        if (data.Count > 8 || data.Sum(item => item.File.Length) > WorkService.StageUploadLimit || data.Any(item => item.File.Length == 0))
            throw new Tonni.Application.InvalidData("Envie até oito arquivos, incluindo assinatura e folha preenchida, no limite de 3 MB por envio.");
        var files = new List<RecordedVisitFile>(data.Count);
        foreach (var item in data)
        {
            using var stream = new MemoryStream((int)item.File.Length);
            await item.File.CopyToAsync(stream, ct);
            files.Add(new(item.File.FileName, stream.ToArray(), item.Signature, item.Sheet));
        }
        return files;
    }
}
