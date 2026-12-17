using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

[ValidateRecordFormContext]
public sealed class SolarUnitFormModel(SolarSales sales) : RecordForm
{
    public sealed class Fields
    {
        public Guid Operation { get; set; } = Guid.NewGuid();
        public Guid Client { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Distributor { get; set; }
        public string? Site { get; set; }
        public string? City { get; set; }
        public string? State { get; set; }
        public string? ConsumerClass { get; set; }
        public int Version { get; set; }
    }
    [BindProperty] public Fields Input { get; set; } = new();
    [BindProperty] public IFormFile? Bill { get; set; }
    public SolarUnitView? Existing { get; private set; }
    public IReadOnlyList<ClientOption> Clients { get; private set; } = [];
    public Guid? Id { get; private set; }
    public Guid? SourceClient { get; private set; }
    public bool Finance => sales.Finance;
    public bool FixedClient => Existing?.ClientId.HasValue == true || SourceClient.HasValue;
    public string Base => $"{Request.PathBase}/unidades";
    public string Back => Id.HasValue ? $"{Base}/{Id:D}" : SourceClient.HasValue ? $"{Request.PathBase}/clientes?id={SourceClient:D}" : Base;
    public string FormAddress => Id.HasValue ? $"{Back}/editar" : SourceClient is Guid key
        ? QueryHelpers.AddQueryString($"{Base}/novo", "cliente", key.ToString("D")) : $"{Base}/novo";

    private async Task LoadAsync(Guid? id, Guid? client, CancellationToken ct)
    {
        Id = id;
        SourceClient = id is null ? client : null;
        Clients = await sales.ClientsAsync(ct);
        if (id is Guid key) Existing = await sales.ReadUnitAsync(key, ct);
        if (SourceClient is Guid source && !Clients.Any(item => item.LocalId == source)) throw new MissingRecord();
    }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, Guid? cliente, CancellationToken ct)
    {
        await LoadAsync(id, cliente, ct);
        if (Existing is { } row)
        {
            if (!row.Active) return LocalRedirect(Back);
            Input = new() { Operation = row.Id, Client = row.ClientId ?? Guid.Empty, Code = row.Code, Name = row.Name, Distributor = row.Distributor,
                Site = row.Site, City = row.City, State = row.State, ConsumerClass = row.ConsumerClass, Version = row.Version };
        }
        else if (SourceClient.HasValue) Input.Client = SourceClient.Value;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid? id, Guid? cliente, CancellationToken ct)
    {
        await LoadAsync(id, cliente, ct);
        try
        {
            if (!ModelState.IsValid || SourceClient.HasValue && SourceClient != Input.Client)
                throw new InvalidData("Confira o vínculo com o cliente de origem.");
            var saved = await sales.SaveUnitAsync(id, new(Input.Operation, Input.Client, Input.Code, Input.Name, Input.Distributor,
                Input.Site, Input.City, Input.State, Input.ConsumerClass, Input.Version), await ReadAttachmentAsync(Bill, ct), ct);
            return Saved("/SolarUnits", saved, "Unidade consumidora salva.");
        }
        catch (InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, 409); }
    }

    internal static async Task<SolarFileInput?> ReadAttachmentAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null) return null;
        if (file.Length is <= 0 or > SolarSales.FileLimit) throw new InvalidData("O arquivo deve ter até 3 MB.");
        using var stream = new MemoryStream((int)file.Length);
        await file.CopyToAsync(stream, ct);
        return new(file.FileName, stream.ToArray());
    }
}
