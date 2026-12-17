using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityInitialEquipment(SecurityAssetInput Asset, string SystemKind, SecuritySiteAddress? Address = null);
public sealed record SecurityClientRegistrationInput(Guid OperationId, ClientInput Client, SecurityInitialEquipment[] Equipment);
public sealed record SecurityClientRegistrationResult(Guid ClientId, Guid[] EquipmentIds);

public sealed class SecurityClientEquipmentRegistration(TonniDb db, Access access, AccessService audit,
    CompanyService clients, SecurityOperations operations, SecurityAssets assets)
{
    public const int MaxEquipment = 10;
    private const string AuditAction = "seguranca.cliente_equipamentos_criar";
    private const string Savepoint = "cadastro_cliente_equipamentos";
    private sealed record Receipt(Guid ClientId, string Fingerprint, string[] EquipmentIds);

    public async Task<SecurityClientRegistrationResult> RegisterAsync(SecurityClientRegistrationInput input, CancellationToken ct,
        bool preserveExistingBranchDetails = false)
    {
        operations.Require();
        access.Require(Permission.Clients);
        if (input.OperationId == Guid.Empty || input.Client is null || input.Equipment is not { Length: >= 1 and <= MaxEquipment })
            throw new InvalidData($"Informe a identificação do envio, o cliente e de 1 a {MaxEquipment} equipamentos.");
        if (input.Client.Active == false) throw new InvalidData("Cadastre o cliente como ativo para incluir equipamentos.");

        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { input, preserveExistingBranchDetails })));
        await using var own = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        var transaction = db.Database.CurrentTransaction!;
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var previous = await db.Audit.AsNoTracking().Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId &&
            row.ActorId == access.User.Id && row.EntityId == input.OperationId && row.Action == AuditAction).Select(row => row.Detail)
            .SingleOrDefaultAsync(ct);
        if (previous is not null)
        {
            var receipt = JsonSerializer.Deserialize<Receipt>(previous)!;
            if (receipt.Fingerprint != fingerprint)
                throw new ConcurrentEdit("Este envio já registrou outros dados. Abra um novo cadastro para alterá-los.");
            return new(receipt.ClientId, receipt.EquipmentIds.Select(Guid.Parse).ToArray());
        }

        if (own is null) await transaction.CreateSavepointAsync(Savepoint, ct);
        try
        {
            var client = await clients.AddClientAsync(input.Client, ct, preserveExistingBranchDetails);
            var address = (await clients.ClientAsync(client, ct)).Address;
            var details = CompanyService.PrepareSecurityClientAddress(input.Client.InitialAddress);
            var copied = details is null ? null : new SecuritySiteAddress(details.PostalCode, details.Street, details.Number, details.Complement,
                details.District, details.City, details.State);
            var sites = new Dictionary<(string Address, SecuritySiteAddress? Details), Guid>();
            var existingNames = await db.SecuritySites.AsNoTracking().Where(site => site.CompanyId == access.CompanyId &&
                site.BranchId == access.BranchId && site.ClientUnitId == client).Select(site => site.Name).ToListAsync(ct);
            var siteNames = existingNames.ToHashSet(CultureInfo.GetCultureInfo("pt-BR").CompareInfo.GetStringComparer(
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace));
            var nextSite = 1;
            var systems = new Dictionary<(Guid Site, string Kind), Guid>();
            var result = new List<Guid>(input.Equipment.Length);
            foreach (var item in input.Equipment)
            {
                try
                {
                    if (item?.Asset is not { } equipment || equipment.SiteId != Guid.Empty || equipment.SystemId != Guid.Empty || equipment.Version != 0)
                        throw new InvalidData("Informe os dados do equipamento e o tipo de sistema para a instalação inicial.");
                    var kind = CompanyService.Text(item.SystemKind, "Sistema", 60);
                    if (!SecurityOperations.Kinds.Contains(kind, StringComparer.Ordinal))
                        throw new InvalidData("Escolha um tipo de sistema válido.");
                    var structured = item.Address is null
                        ? copied is null ? null : SecuritySiteLocations.Normalize(copied, copiedFromClient: true)
                        : SecuritySiteLocations.Normalize(item.Address) ?? throw new InvalidData("Informe o endereço da instalação.");
                    var reference = structured is null ? address : SecuritySiteLocations.Format(structured);
                    var location = (reference, structured);
                    if (!sites.TryGetValue(location, out var site))
                    {
                        var name = "Instalação inicial";
                        while (!siteNames.Add(name)) name = $"Instalação inicial {++nextSite}";
                        site = await operations.SaveSiteAsync(null, new(client, name, reference, null, null, null,
                            AddressDetails: structured), ct, copiedFromClient: item.Address is null);
                        sites.Add(location, site);
                    }
                    if (!systems.TryGetValue((site, kind), out var system))
                    {
                        system = await operations.SaveSystemAsync(null, new(site, kind, kind, null, null, null, null, null), ct, client);
                        systems.Add((site, kind), system);
                    }
                    result.Add(await assets.SaveAsync(null, equipment with { SiteId = site, SystemId = system }, ct, client));
                }
                catch (InvalidData error) { throw new InvalidData($"Equipamento {result.Count + 1} · {error.Message}"); }
                catch (ConcurrentEdit error) { throw new ConcurrentEdit($"Equipamento {result.Count + 1} · {error.Message}"); }
            }
            audit.Log(input.OperationId, AuditAction, detail: JsonSerializer.Serialize(
                new Receipt(client, fingerprint, result.Select(id => id.ToString("N")).ToArray())));
            await db.SaveChangesAsync(ct);
            if (own is null) await transaction.ReleaseSavepointAsync(Savepoint, ct);
            else await own.CommitAsync(ct);
            return new(client, result.ToArray());
        }
        catch (Exception error) when (error is InvalidData or ConcurrentEdit or MissingRecord or AccessDenied)
        {
            if (own is null)
            {
                await transaction.RollbackToSavepointAsync(Savepoint, CancellationToken.None);
                await transaction.ReleaseSavepointAsync(Savepoint, CancellationToken.None);
            }
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
