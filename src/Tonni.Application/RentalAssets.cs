using System.Data;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record RentalFeeSchedule(decimal Damage, decimal Cleaning);
public sealed record RentalAssetInput(string Code, string Name, string? Category, string? Notes, int Quantity, int Version = 0,
    string? AdditionalCodes = null, bool RemovePhoto = false, RentalFeeSchedule? Fees = null);
public sealed record RentalAssetRow
{
    public required CatalogRow Item { get; init; }
    public required string Category { get; init; }
    public required string Situation { get; init; }
    public bool HasPhoto { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RentalFeeSchedule? Fees { get; init; }
}
public sealed record RentalAssetHistory(DateTimeOffset At, string Action, Guid? Order = null, Guid? Maintenance = null, string? Reference = null);
public sealed record RentalAssetDetail(RentalAssetRow Asset, IReadOnlyList<RentalAssetHistory> History);
public sealed record RentalAssetPhoto(byte[] Content, string MediaType, string Hash);

public sealed class RentalAssets(TonniDb db, Access access, AccessService audit, Product product, CatalogService catalog, FileVerification verifier)
{
    public const int MaximumQuantity = 25;
    public const int MaximumPhotoBytes = 3 * 1024 * 1024;
    public const decimal MaximumFee = 999_999_999_999m;
    public const string Available = "Disponível";
    public const string Reserved = "Reservado";
    public const string Rented = "Em locação";
    public const string Returned = "Aguardando vistoria";
    public const string Maintained = "Em manutenção";
    public const string Archived = "Arquivado";
    public static IReadOnlyList<string> Situations { get; } = [Available, Reserved, Rented, Returned, Maintained];
    public bool MayEditFees => product.Slug == "locacao" && access.Unit.Administrator && access.Unit.Can(Permission.Finance);

    private IQueryable<CatalogItem> Items => db.Catalog.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<RentalAssetProfile> Profiles => db.RentalAssetProfiles.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<Reservation> Reservations => db.Reservations.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<WorkEvent> Events => db.WorkEvents.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId && !row.Held);
    private IQueryable<RentalMaintenance> Maintenance => db.RentalMaintenance.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require()
    {
        if (product.Slug != "locacao") throw new MissingRecord();
        access.Require(Permission.Operations);
    }

    public async Task<IReadOnlyList<RentalAssetRow>> ListAsync(string? search, string? category, string? situation, bool archived, int offset, int size,
        CancellationToken ct)
    {
        Require();
        var name = CompanyService.Text(search, "Busca", 150, false);
        var group = CompanyService.Text(category, "Categoria", 80, false);
        var rows = Rows().Where(row => row.Item.Active != archived);
        if (name.Length > 0) rows = rows.Where(row => row.Item.Code.Contains(name) || row.Item.Name.Contains(name) || row.Category.Contains(name));
        if (group.Length > 0) rows = rows.Where(row => row.Category == group);
        if (!string.IsNullOrWhiteSpace(situation))
        {
            if (!Situations.Contains(situation)) throw new InvalidData("Selecione uma situação do acervo.");
            if (!archived) rows = rows.Where(row => row.Situation == situation);
        }
        return await rows.OrderBy(row => row.Item.Code).ThenBy(row => row.Item.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(size, 1, 100))
            .ToArrayAsync(ct);
    }

    public async Task<RentalAssetRow> GetAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Rows().SingleOrDefaultAsync(row => row.Item.Id == id, ct) ?? throw new MissingRecord();
    }

    public Task<string[]> CategoriesAsync(CancellationToken ct)
    {
        Require();
        return RentalAssetCategories.Within(db, access.CompanyId, access.BranchId).AsNoTracking().Where(row => row.Active)
            .OrderBy(row => row.Name).Select(row => row.Name).Take(300).ToArrayAsync(ct);
    }

    public async Task<RentalAssetDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        var row = await GetAsync(id, ct);
        var edits = await db.Audit.AsNoTracking().Where(entry => entry.CompanyId == access.CompanyId && entry.BranchId == access.BranchId
            && entry.EntityId == id && entry.Action.StartsWith("cadastro."))
            .OrderByDescending(entry => entry.Created).Take(20).Select(entry => new { entry.Created, entry.Action }).ToArrayAsync(ct);
        var visits = await Maintenance.AsNoTracking().Where(entry => entry.AssetId == id)
            .OrderByDescending(entry => entry.Created).Take(20)
            .Select(entry => new { entry.Id, entry.Created, entry.Finished, entry.Cancelled, entry.Reason }).ToArrayAsync(ct);
        var reservations = await (from unit in Reservations.AsNoTracking()
                                  join order in db.Orders.AsNoTracking() on unit.OrderId equals order.Id
                                  join entry in Events.AsNoTracking() on order.Id equals entry.OrderId
                                  where unit.Asset == row.Item.Code && order.CompanyId == access.CompanyId && order.BranchId == access.BranchId
                                      && (access.Unit.Administrator || order.AssignedId == access.User.Id)
                                      && (entry.Stage == "reservas" || entry.Stage == "saidas"
                                          || db.RentalReturnedUnits.Any(returned => returned.Id == unit.Id
                                              && (returned.ReturnEventId == entry.Id || returned.InspectionEventId == entry.Id)))
                                  orderby entry.Created descending
                                  select new { entry.Created, entry.Stage, Order = order.Id, order.SequenceNumber })
            .Take(20).ToArrayAsync(ct);
        var history = edits.Select(entry => new RentalAssetHistory(entry.Created, entry.Action switch
        {
            "cadastro.criar" => "Equipamento cadastrado", "cadastro.editar" => "Ficha atualizada",
            "cadastro.arquivar" => "Equipamento arquivado", "cadastro.restaurar" => "Equipamento restaurado", _ => "Cadastro atualizado"
        })).Concat(visits.Select(entry => new RentalAssetHistory(entry.Created, "Manutenção cadastrada", Maintenance: entry.Id, Reference: entry.Reason)))
            .Concat(visits.Where(entry => entry.Finished.HasValue).Select(entry => new RentalAssetHistory(entry.Finished!.Value,
                entry.Cancelled ? "Manutenção cancelada" : "Manutenção concluída", Maintenance: entry.Id)))
            .Concat(reservations.Select(entry => new RentalAssetHistory(entry.Created, entry.Stage switch
            {
                "reservas" => "Equipamento reservado", "saidas" => "Equipamento retirado", WorkService.RentalReturnStage => "Equipamento devolvido",
                WorkService.RentalInspectionStage => "Equipamento vistoriado", _ => "Movimento da locação"
            }, Order: entry.Order, Reference: RecordCode.Format(entry.SequenceNumber, RecordCode.OrderPrefix))))
            .OrderByDescending(entry => entry.At).Take(20).ToArray();
        return new(row, history);
    }

    public async Task<Guid[]> SaveAsync(Guid? id, RentalAssetInput input, Upload? photo, CancellationToken ct)
    {
        Require();
        if (input.Fees is { } fees)
        {
            if (!MayEditFees) throw new AccessDenied();
            if (!ValidFee(fees.Damage) || !ValidFee(fees.Cleaning))
                throw new InvalidData("Informe valores de indenização não negativos, com até duas casas decimais e dentro do limite aceito.");
        }
        if (input.RemovePhoto && (photo is not null || id is null)) throw new InvalidData("Envie uma nova foto ou remova a atual.");
        var details = NormalizeDetails(input);
        var (code, name, category, notes) = (details.Code, details.Name, details.Category!, details.Notes!);
        var others = (input.AdditionalCodes ?? "").Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (input.Quantity is < 1 or > MaximumQuantity || input.Quantity != others.Length + 1 || id is not null && input.Quantity != 1)
            throw new InvalidData($"Informe de 1 a {MaximumQuantity} unidades e um código patrimonial diferente para cada uma.");
        var codes = new[] { code }.Concat(others.Select(Code)).ToArray();
        if (codes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != codes.Length)
            throw new InvalidData("Os códigos patrimoniais precisam ser distintos.");
        var image = photo is null ? null : await VerifyPhotoAsync(photo, ct);

        await using var own = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var managed = await RentalAssetCategories.Within(db, access.CompanyId, access.BranchId)
            .SingleOrDefaultAsync(row => row.Name == category, ct);
        if (managed is { Active: false } && (!id.HasValue
            || !await Profiles.AnyAsync(row => row.Id == id && row.AssetCategoryId == managed.Id, ct)))
            throw new InvalidData("A categoria está arquivada. Escolha uma categoria ativa da filial.");
        var ids = new List<Guid>(codes.Length);
        if (id is Guid existing)
        {
            var current = await catalog.GetAsync(existing, ct);
            if (current.Code != code) throw new InvalidData("Mantenha o código patrimonial registrado para esta unidade.");
            await catalog.EditAsync(existing, new(name, notes, null, null, input.Version), ct);
            ids.Add(existing);
        }
        else
        {
            if (await Items.AnyAsync(row => codes.Contains(row.Code), ct))
                throw new ConcurrentEdit("Um dos códigos patrimoniais já está cadastrado nesta filial.");
            foreach (var unitCode in codes)
                ids.Add(await catalog.CreateAsync(new(unitCode, name, notes, null, null), ct));
        }
        if (managed is null)
        {
            managed = new() { CompanyId = access.CompanyId, BranchId = access.BranchId, Name = category };
            db.RentalAssetCategories.Add(managed);
            audit.Log(managed.Id, "locacao.acervo_categoria_criar");
        }
        foreach (var asset in ids)
        {
            var profile = id.HasValue ? await Profiles.SingleOrDefaultAsync(row => row.Id == asset, ct) : null;
            if (profile is null)
            {
                profile = new RentalAssetProfile { Id = asset, CompanyId = access.CompanyId, BranchId = access.BranchId };
                db.RentalAssetProfiles.Add(profile);
            }
            profile.Category = managed.Name;
            profile.AssetCategoryId = managed.Id;
            if (input.Fees is { } configured)
            {
                if (profile.DamageFee != configured.Damage || profile.CleaningFee != configured.Cleaning)
                    audit.Log(asset, "locacao.acervo_indenizacoes_atualizar");
                profile.DamageFee = configured.Damage;
                profile.CleaningFee = configured.Cleaning;
            }
            if (image is not null || input.RemovePhoto)
            {
                profile.Photo = image?.Content;
                profile.PhotoMedia = image?.MediaType ?? "";
                profile.PhotoHash = image?.Hash ?? "";
            }
        }
        await db.SaveChangesAsync(ct);
        if (own is not null) await own.CommitAsync(ct);
        return ids.ToArray();
    }

    public async Task<RentalAssetPhoto> PhotoAsync(Guid id, CancellationToken ct)
    {
        Require();
        var file = await Profiles.AsNoTracking().Where(row => row.Id == id && row.Photo != null)
            .Select(row => new RentalAssetPhoto(row.Photo!, row.PhotoMedia, row.PhotoHash)).SingleOrDefaultAsync(ct);
        if (file is null || file.Hash != Digest(file.Content)) throw new MissingRecord();
        audit.Log(id, "locacao.acervo_foto_consultar");
        await db.SaveChangesAsync(ct);
        return file;
    }

    private IQueryable<RentalAssetRow> Rows()
    {
        var today = RentalAvailability.Today;
        var until = today.AddDays(1);
        var maintenance = RentalAvailability.MaintenanceDuring(db, access.CompanyId, access.BranchId, today, until);
        var holds = RentalAvailability.HoldsDuring(db, access.CompanyId, access.BranchId, today, today, until);
        var custody = Reservations.Where(row => row.Active);
        var showFees = access.Unit.Can(Permission.Finance);
        return from item in Items.AsNoTracking()
               join profile in Profiles.AsNoTracking() on item.Id equals profile.Id into matches
               from profile in matches.DefaultIfEmpty()
               select new RentalAssetRow
               {
                   Item = new CatalogRow { Id = item.Id, Code = item.Code, Name = item.Name, Detail = item.Detail, Active = item.Active, Version = item.Version },
                   Category = profile == null ? "" : profile.ManagedCategory == null ? profile.Category : profile.ManagedCategory.Name,
                   Situation = !item.Active ? Archived : maintenance.Any(row => row.AssetId == item.Id) ? Maintained
                       : custody.Any(row => row.Asset == item.Code && db.RentalReturnedUnits.Any(returned => returned.Id == row.Id)) ? Returned
                       : custody.Any(row => row.Asset == item.Code && Events.Any(entry => entry.OrderId == row.OrderId && entry.Stage == "saidas")) ? Rented
                       : custody.Any(row => row.Asset == item.Code && row.Starts <= today && row.Ends > today)
                           || holds.Any(row => row.Code == item.Code) ? Reserved
                       : Available,
                   HasPhoto = profile != null && profile.PhotoHash != "",
                   Fees = showFees ? new RentalFeeSchedule(profile == null ? 0 : profile.DamageFee, profile == null ? 0 : profile.CleaningFee) : null
               };
    }

    private Task<RentalAssetPhoto> VerifyPhotoAsync(Upload upload, CancellationToken ct) => ReadPhotoAsync(upload, verifier, ct);

    internal static async Task<RentalAssetPhoto> ReadPhotoAsync(Upload upload, FileVerification verification, CancellationToken ct)
    {
        if (upload.Length is < 16 or > MaximumPhotoBytes) throw new InvalidData("Envie uma imagem de até 3 MB.");
        var bytes = new byte[(int)upload.Length];
        try { await upload.Content.ReadExactlyAsync(bytes, ct); }
        catch (EndOfStreamException) { throw new InvalidData("O arquivo da foto está incompleto."); }
        var type = FileVerification.MediaType(upload.Name, bytes);
        if (type is not ("image/png" or "image/jpeg" or "image/webp")) throw new InvalidData("Use uma imagem PNG, JPEG ou WebP.");
        if (!await verification.CleanAsync(bytes, ct)) throw new InvalidData("A verificação da foto impediu o envio.");
        return new(bytes, type, Digest(bytes));
    }

    internal static RentalAssetInput NormalizeDetails(RentalAssetInput input) => input with
    {
        Code = Code(input.Code),
        Name = CompanyService.Text(input.Name, "Nome do equipamento", 150),
        Category = CompanyService.Text(input.Category, "Categoria", 80),
        Notes = CompanyService.Text(input.Notes, "Observações e histórico", 300, false)
    };

    private static string Code(string? value)
    {
        var code = CompanyService.Text(value, "Código patrimonial", 150).ToUpperInvariant();
        if (code.Contains(',') || code.Any(char.IsControl)) throw new InvalidData("Use um código patrimonial sem vírgulas nem quebras de linha.");
        return code;
    }

    private static string Digest(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
    private static bool ValidFee(decimal amount) => amount >= 0 && amount <= MaximumFee && amount == decimal.Round(amount, 2);
}
