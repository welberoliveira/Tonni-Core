using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed partial class ClimateFormModel
{
    private sealed record EquipmentDraft(string Form, string Destination, Guid? EquipmentId, Guid? Place, bool Linking,
        ClimateInput Input, EquipmentFields Fields, EquipmentModelFields Picker);
    public sealed class EquipmentModelFields
    {
        public string? Search { get; set; }
        public string? Manufacturer { get; set; }
        public string? Type { get; set; }
        public bool FavoritesOnly { get; set; }
    }
    private EquipmentDraft? EquipmentSource { get; set; }

    [BindProperty(SupportsGet = true, Name = "rascunhoEquipamento")] public Guid? EquipmentDraftId { get; set; }
    [BindProperty] public EquipmentModelFields ModelPicker { get; set; } = new();

    public string NewRoom => QueryHelpers.AddQueryString(EquipmentForm(), "handler", "NovoAmbiente");
    public string NewModel => QueryHelpers.AddQueryString(EquipmentForm(), "handler", "NovoModelo");

    public Task<IActionResult> OnPostNovoAmbienteAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct) =>
        StartEquipmentDraftAsync(recurso, id, "ambientes", ct);

    public Task<IActionResult> OnPostNovoModeloAsync([FromRoute] string recurso, [FromRoute] Guid? id, CancellationToken ct) =>
        StartEquipmentDraftAsync(recurso, id, "modelos-equipamentos", ct);

    private async Task<IActionResult> StartEquipmentDraftAsync(string resource, Guid? id, string destination, CancellationToken ct)
    {
        if (resource != ClimateAssets.EquipmentPath) throw new MissingRecord();
        SetResource(resource, manage: true);
        RecordId = id;
        RequireValidDraftToken();
        try
        {
            await LoadEquipmentSourceAsync(false, ct);
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os campos do equipamento.");
            if (id.HasValue) await Service.CheckEquipmentDraftAsync(id.Value, Input.Version, Linking, false, ct);
            var place = Input.PlaceId;
            if (!place.HasValue && (Input.ParentId ?? Parent) is Guid roomId)
            {
                var room = await Service.GetAsync("ambientes", roomId, ct);
                if (room.Active) place = room.Form.ParentId;
            }

            var input = new ClimateInput
            {
                ParentId = Input.ParentId, PlaceId = place, ModelId = Input.ModelId, Code = Input.Code, Serial = Input.Serial, Capacity = Input.Capacity,
                Refrigerant = Input.Refrigerant, InstalledOn = Input.InstalledOn, Notes = Input.Notes, Version = Input.Version
            };
            var fields = CanSeeReplacement ? Equipment : Equipment with { ReplacementEstimate = null };
            var draft = new EquipmentDraft(EquipmentForm(), destination, id, place, Linking, input, fields, ModelPicker);
            var size = 2048L + 2L * JsonSerializer.SerializeToUtf8Bytes(draft).Length;
            if (size > 64_000 || fields.AdditionalFields.Count > ClimateAssets.EquipmentFieldLimit)
                throw new Tonni.Application.InvalidData("Confira a quantidade e o tamanho dos campos do equipamento.");
            var token = drafts.Save(access, draft, size);
            return LocalRedirect(QueryHelpers.AddQueryString($"{Request.PathBase}/{destination}/novo", "rascunhoEquipamento", token.ToString("D")));
        }
        catch (Tonni.Application.InvalidData error) { await LoadOptionsAsync(ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadOptionsAsync(ct); return FormError(error.Message, 409); }
    }

    private async Task LoadEquipmentSourceAsync(bool saving, CancellationToken ct)
    {
        if (EquipmentDraftId is not Guid token) return;
        var source = drafts.Read<EquipmentDraft>(access, token)
            ?? throw new Tonni.Application.InvalidData("O rascunho do equipamento expirou ou está indisponível nesta filial.");
        if (IsEquipment)
        {
            if (source.Form != EquipmentForm() || source.EquipmentId != RecordId || source.Linking != Linking) throw new MissingRecord();
        }
        else if (RecordId.HasValue || source.Destination != (Source is not null ? "modelos-equipamentos" : Resource))
            throw new MissingRecord();

        EquipmentSource = source;
        if (source.EquipmentId is Guid id)
            await Service.CheckEquipmentDraftAsync(id, source.Input.Version, source.Linking, saving, ct);
    }

    private void RestoreEquipment(Guid? reference)
    {
        var source = EquipmentSource ?? throw new MissingRecord();
        Input = source.Input;
        Equipment = CanSeeReplacement ? source.Fields : source.Fields with { ReplacementEstimate = null };
        ModelPicker = source.Picker;
        if (reference is not Guid created) return;
        if (source.Destination == "ambientes")
        {
            var room = Parents.FirstOrDefault(option => option.Id == created) ?? throw new MissingRecord();
            Input = Input with { ParentId = created, PlaceId = room.PlaceId };
        }
        else
        {
            if (!Models.Any(option => option.Id == created)) throw new MissingRecord();
            Input = Input with { ModelId = created };
        }
    }

    private string EquipmentForm()
    {
        var form = Link(RecordId is Guid id ? $"/{id:D}/{(Linking ? "vincular" : "editar")}" : "/novo");
        if (RoomOrigin) form = QueryHelpers.AddQueryString(form, "origemAmbiente", "true");
        if (PlaceOrigin && OriginPlaceId is Guid place)
            form = QueryHelpers.AddQueryString(form, new Dictionary<string, string?>
            {
                ["local"] = place.ToString("D"), ["origemLocal"] = "true"
            });
        return form;
    }

    private string EquipmentReturn(EquipmentDraft source, Guid? created = null) => QueryHelpers.AddQueryString(source.Form,
        new Dictionary<string, string?> { ["rascunhoEquipamento"] = EquipmentDraftId?.ToString("D"), ["cadastrado"] = created?.ToString("D") });
}

