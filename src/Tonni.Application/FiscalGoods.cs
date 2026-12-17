using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class FiscalDocuments
{
    internal async Task<FiscalDraft> NfeDraftAsync(Guid id, CancellationToken ct, int? version = null)
    {
        Require();
        if (!Nfe.Supports(product.Slug)) throw new MissingRecord();
        var row = await FindAsync(id, version.HasValue, ct);
        if (row.Kind != Goods) throw new MissingRecord();
        if (!version.HasValue) return row;
        CheckVersion(row, version.Value);
        if (row.Environment != Sandbox || row.ArchivedAt.HasValue)
            throw new InvalidData("Selecione uma NF-e de produto ativa em Homologação.");
        await RequireNoActiveTransmissionAsync(row, ct);
        return row;
    }

    internal async Task<(NfeSource Source, string Hash)> CheckNfeSourceAsync(FiscalDraft row, CancellationToken ct)
    {
        var saved = Read(row.Snapshot);
        var fingerprint = AccessService.Hash(row.Snapshot);
        var current = await PrepareAsync(new(Guid.Empty, row.Kind, saved.Item.Source, row.Environment, row.Version), ct);
        if (current.Fingerprint != fingerprint) throw new ConcurrentEdit("A operação mudou. Salve uma nova prévia da NF-e.");
        var buyer = Esocial.NormalizeDocument(saved.Item.ClientTaxId);
        if (buyer is not { Length: 11 or 14 } || !buyer.All(char.IsAsciiDigit))
            throw new InvalidData("A origem precisa identificar o destinatário com CPF ou CNPJ para enviar a NF-e.");
        var issuer = await IssuerAsync(ct);
        if (issuer.Version == 0 || issuer.Cnpj is not { Length: 14 } || !issuer.Cnpj.All(char.IsAsciiDigit)
            || !issuer.Municipality.StartsWith("31", StringComparison.Ordinal))
            throw new InvalidData("Configure uma filial emissora de Minas Gerais com CNPJ numérico para a homologação da NF-e.");

        var item = saved.Item;
        IReadOnlyList<NfeLine> lines;
        if (IsWorkshop)
        {
            lines = await Local(db.WorkshopCounterItems).AsNoTracking().Where(line => line.SaleId == row.SaleId && line.MaterialId != null)
                .OrderBy(line => line.Number).Select(line => new NfeLine(line.MaterialCode, line.Quantity, line.UnitPrice, line.Total)).ToArrayAsync(ct);
        }
        else
        {
            var code = row.SaleId is Guid sale ? await Local(db.WaterCounterSales).AsNoTracking().Where(line => line.Id == sale)
                .Select(line => line.ProductCode).SingleAsync(ct) : item.Product;
            lines = [new(code, item.Quantity, item.UnitPrice, item.Quantity * item.UnitPrice)];
        }
        if (lines.Count == 0 || lines.Any(line => line.Code.Length is < 1 or > 60))
            throw new InvalidData("Confira os códigos de produto da origem. Cada código fiscal pode ter até 60 caracteres.");
        var source = new NfeSource(issuer, buyer, item.Date, item.DeliveryFee, item.Discount ?? 0, item.Total, lines);
        return (source, AccessService.Hash(fingerprint + JsonSerializer.Serialize(source)));
    }

    internal static async Task<Access?> ResolveWorkerAsync(TonniDb db, Guid company, Guid branch, Guid actor, CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct, shared: true)) return null;
        var unit = await (from member in db.Memberships.IgnoreQueryFilters().AsNoTracking()
                          join account in db.Accounts.IgnoreQueryFilters().AsNoTracking() on member.AccountId equals account.Id
                          where member.CompanyId == company && member.BranchId == branch && member.AccountId == actor && member.Active && account.Active
                          select new AllowedUnit(company, "", branch, "", member.Role, member.Permissions, false)).SingleOrDefaultAsync(ct);
        if (unit is null || !(db.ProductSlug == "climatizacao" ? ClimatePermissions.CanFiscal(unit, ClimatePermissions.FiscalIssue) : CanManage(unit)))
            return null;
        DbScope.Actor(db, actor, false, "");
        DbScope.Context(db, company, [branch], null);
        return new Access { Account = new Account { Id = actor }, Current = unit };
    }
}
