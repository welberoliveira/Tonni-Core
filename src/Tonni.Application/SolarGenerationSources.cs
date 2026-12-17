using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarResourceInput(Guid Operation, string? Location, string? Provider, string? SourceVersion, string? Note,
    decimal? Latitude, decimal? Longitude, decimal? Tilt, decimal? Azimuth, decimal? Loss, decimal? SpecificYield,
    decimal? Irradiation, DateOnly? ReferenceDay, int Version = 0);
public sealed record SolarResourceValues(string Location, string Provider, string SourceVersion, string Note, decimal Latitude, decimal Longitude,
    decimal Tilt, decimal Azimuth, decimal Loss, decimal SpecificYield, decimal Irradiation, DateOnly ReferenceDay, DateTimeOffset Checked,
    int? DataFromYear = null, int? DataUntilYear = null);
public sealed record SolarResourcePreview(SolarResourceValues Values, string? Proof);
public sealed record SolarResourceView(Guid Id, ushort Number, int Version, bool Active, SolarResourceValues Values)
{
    public string Code => RecordCode.Format(Number, "FG");
}

public sealed partial class SolarEngineering
{
    public const string Manual = "Entrada técnica manual";
    public const string Pvgis = "PVGIS";
    private sealed record SourceProof(Guid Company, Guid Branch, Guid Actor, string Hash, SolarResourceValues Values);
    private ITimeLimitedDataProtector PreviewProtector => protection
        .CreateProtector("Tonni.EnergiaSolar.FonteGeracao.v1").ToTimeLimitedDataProtector();

    public async Task<SolarPage<SolarResourceView>> ListSourcesAsync(string? search, string? provider, bool archived, int page, CancellationToken ct)
    {
        Require();
        var rows = Within(db.SolarGenerationReferences).AsNoTracking().Where(row => row.Active != archived);
        if (provider is Manual or Pvgis) rows = rows.Where(row => row.Provider == provider);
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var number = RecordCode.Parse(term, "FG");
            rows = rows.Where(row => row.Number == number || row.Location.Contains(term) || row.SourceVersion.Contains(term));
        }
        var records = await PageAsync(rows.OrderByDescending(row => row.ReferenceDay).ThenByDescending(row => row.Number), page, ct);
        return new(records.Rows.Select(View).ToArray(), records.More);
    }

    public async Task<SolarResourceView> ReadSourceAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Within(db.SolarGenerationReferences).AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        return View(row);
    }

    public async Task<IReadOnlyList<SolarEngineeringOption>> SourcesAsync(CancellationToken ct)
    {
        Require();
        var options = await Within(db.SolarGenerationReferences).AsNoTracking().Where(row => row.Active)
            .OrderBy(row => row.Location).ThenByDescending(row => row.Number)
            .Select(row => new { row.Id, row.Number, row.Location, row.Provider, row.Tilt, row.Azimuth, row.Loss }).ToListAsync(ct);
        return options.Select(row => new SolarEngineeringOption(row.Id, $"{RecordCode.Format(row.Number, "FG")} · {row.Location} · {row.Provider} · " +
            $"inclinação {row.Tilt:0.##}° · azimute {row.Azimuth:0.##}° · perdas {row.Loss:0.##}%")).ToArray();
    }

    public async Task<SolarResourcePreview> PreviewSourceAsync(Guid? id, SolarResourceInput input, CancellationToken ct)
    {
        Require(manage: true);
        var clean = SourceInputs(id, input);
        if (id is Guid key)
        {
            var old = await ReadSourceAsync(key, ct);
            CheckVersion(old.Version, clean.Version);
            if (!old.Active) throw new InvalidData("Restaure a fonte antes de editar.");
        }
        var now = DateTimeOffset.UtcNow;
        if (clean.Provider == Manual) return new(ManualValues(clean, now), null);
        SolarEstimate generated;
        try
        {
            generated = await estimates.SolarAsync(new((double)clean.Latitude!.Value, (double)clean.Longitude!.Value, 1, (double)clean.Loss!.Value,
                clean.Tilt, clean.Azimuth - 180), ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException)
        {
            throw new ExternalUnavailable("O PVGIS não retornou os dados. Tente novamente ou informe uma referência técnica manual.");
        }
        if (generated.AnnualKwh is <= 0 or > 10000 || generated.PlaneIrradiation is not (> 0 and <= 10000)
            || string.IsNullOrWhiteSpace(generated.RadiationDatabase))
            throw new ExternalUnavailable("A resposta do PVGIS ficou incompleta para o ponto informado.");
        var reference = CompanyService.Text(generated.Source + " · " + generated.RadiationDatabase, "Nome da fonte", 100);
        var values = new SolarResourceValues(clean.Location!, Pvgis, reference, clean.Note!, clean.Latitude!.Value, clean.Longitude!.Value,
            clean.Tilt!.Value, clean.Azimuth!.Value, clean.Loss!.Value, generated.AnnualKwh, generated.PlaneIrradiation.Value,
            clean.ReferenceDay!.Value, now, generated.HistoricalFrom, generated.HistoricalUntil);
        var proof = new SourceProof(Company, Branch, Actor, Fingerprint(clean), values);
        return new(values, PreviewProtector.Protect(JsonSerializer.Serialize(proof), TimeSpan.FromMinutes(20)));
    }

    public async Task<Guid> SaveSourceAsync(Guid? id, SolarResourceInput input, string? proof, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var clean = SourceInputs(id, input);
        var key = clean.Operation;
        var fingerprint = Fingerprint(clean);
        var previous = await Within(db.SolarGenerationReferences).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && previous is null) throw new MissingRecord();
        if (previous is not null && !id.HasValue) return Replay(key, fingerprint, previous.CreateHash);
        if (previous is not null)
        {
            CheckVersion(previous.Version, clean.Version);
            if (!previous.Active) throw new InvalidData("Restaure a fonte antes de editar.");
        }
        var values = clean.Provider == Manual ? ManualValues(clean, DateTimeOffset.UtcNow) : VerifiedSource(proof, fingerprint);
        var row = previous ?? new SolarGenerationReference { Id = key, CompanyId = Company, BranchId = Branch, CreateHash = fingerprint };
        if (previous is null) db.SolarGenerationReferences.Add(row);
        else row.Version++;
        row.Location = values.Location;
        row.Provider = values.Provider;
        row.SourceVersion = values.SourceVersion;
        row.Note = values.Note;
        row.Latitude = values.Latitude;
        row.Longitude = values.Longitude;
        row.Tilt = values.Tilt;
        row.Azimuth = values.Azimuth;
        row.Loss = values.Loss;
        row.SpecificYield = values.SpecificYield;
        row.Irradiation = values.Irradiation;
        row.DataFromYear = values.DataFromYear;
        row.DataUntilYear = values.DataUntilYear;
        row.ReferenceDay = values.ReferenceDay;
        row.Checked = values.Checked;
        audit.Log(key, id.HasValue ? "solar.fonte_editar" : "solar.fonte_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetSourceActiveAsync(Guid id, int version, bool active, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var row = await Within(db.SolarGenerationReferences).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        CheckVersion(row.Version, version);
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "solar.fonte_restaurar" : "solar.fonte_arquivar");
        await db.SaveChangesAsync(ct);
    }

    private SolarResourceValues VerifiedSource(string? proof, string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(proof) || proof.Length > 8192) throw new InvalidData("Consulte o PVGIS antes de salvar a referência.");
        try
        {
            var verified = JsonSerializer.Deserialize<SourceProof>(PreviewProtector.Unprotect(proof));
            if (verified is not null && verified.Company == Company && verified.Branch == Branch && verified.Actor == Actor && verified.Hash == fingerprint)
                return verified.Values;
        }
        catch (Exception error) when (error is CryptographicException or JsonException) { }
        throw new InvalidData("A prévia expirou ou os dados foram alterados. Consulte novamente o PVGIS.");
    }

    private static SolarResourceInput SourceInputs(Guid? id, SolarResourceInput input)
    {
        if (input.Provider is not (Manual or Pvgis)) throw new InvalidData("Selecione a fonte de geração.");
        var manual = input.Provider == Manual;
        var date = manual ? input.ReferenceDay ?? throw new InvalidData("Informe a data da referência manual.") : Today;
        if (date > Today || date.Year < 2000) throw new InvalidData("Confira a data da referência.");
        return input with
        {
            Operation = Key(id ?? input.Operation),
            Location = CompanyService.Text(input.Location, "Localidade", 150),
            SourceVersion = manual ? CompanyService.Text(input.SourceVersion, "Referência da fonte", 100) : null,
            Note = CompanyService.Text(input.Note, manual ? "Justificativa da fonte manual" : "Observação", 500, required: manual),
            Latitude = Measure(input.Latitude, -90, 90, 5, "a latitude"), Longitude = Measure(input.Longitude, -180, 180, 5, "a longitude"),
            Tilt = Measure(input.Tilt, 0, 90, 2, "a inclinação"), Azimuth = Measure(input.Azimuth, 0, 359.99m, 2, "o azimute"),
            Loss = Measure(input.Loss, 0, 60, 2, "as perdas"), ReferenceDay = date,
            SpecificYield = manual ? Measure(input.SpecificYield, .01m, 10000, 2, "a geração anual por kWp") : null,
            Irradiation = manual ? Measure(input.Irradiation, .01m, 10000, 2, "a irradiação anual no plano") : null
        };
    }

    private static SolarResourceValues ManualValues(SolarResourceInput input, DateTimeOffset now) =>
        new(input.Location!, Manual, input.SourceVersion!, input.Note!, input.Latitude!.Value, input.Longitude!.Value, input.Tilt!.Value,
            input.Azimuth!.Value, input.Loss!.Value, input.SpecificYield!.Value, input.Irradiation!.Value, input.ReferenceDay!.Value, now);

    private static SolarResourceView View(SolarGenerationReference row) => new(row.Id, row.Number, row.Version, row.Active,
        new(row.Location, row.Provider, row.SourceVersion, row.Note, row.Latitude, row.Longitude, row.Tilt, row.Azimuth, row.Loss,
            row.SpecificYield, row.Irradiation, row.ReferenceDay, row.Checked, row.DataFromYear, row.DataUntilYear));
}
