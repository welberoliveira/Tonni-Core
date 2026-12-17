using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstStructure
{
    private const string ThirdPartyPrefix = "TR";

    public async Task<IReadOnlyList<SstChoice>> ThirdPartyOptionsAsync(Guid? employer, bool includeArchived, CancellationToken ct, Guid? id = null)
    {
        Require(ThirdParties);
        var rows = await (from party in Local(db.SstThirdParties).AsNoTracking()
                          join unit in Local(db.ClientUnits) on party.ClientUnitId equals unit.Id
                          where (!id.HasValue || party.Id == id) && (includeArchived || party.Active && unit.Active)
                              && (!employer.HasValue || unit.Id == employer)
                          orderby party.Name, party.SequenceNumber
                          select new { party.Id, party.Name, party.SequenceNumber, party.Active, party.ClientUnitId }).ToArrayAsync(ct);
        return rows.Select(party => new SstChoice(party.Id, $"{RecordCode.Format(party.SequenceNumber, ThirdPartyPrefix)} · {party.Name}" +
            (party.Active ? "" : " (arquivado)")) { Employer = party.ClientUnitId }).ToArray();
    }

    internal async Task<SstThirdParty?> ResolveWorkerThirdPartyAsync(Guid employer, string? employment, Guid? requested, Guid? current, CancellationToken ct)
    {
        if (employment != ThirdPartyEmployment)
        {
            if (requested is Guid selected && selected != Guid.Empty)
                throw new InvalidData("Selecione o vínculo Terceiro para informar um prestador.");
            return null;
        }
        var id = requested ?? current;
        if (id is null || id == Guid.Empty) return null;
        return await Local(db.SstThirdParties).AsNoTracking().SingleOrDefaultAsync(party => party.Id == id &&
            party.ClientUnitId == employer && party.Active, ct)
            ?? throw new InvalidData("Selecione um terceiro ativo do empregador no estabelecimento escolhido.");
    }

    private IQueryable<SstStructureRow> ThirdPartyRows() =>
        from thirdParty in Local(db.SstThirdParties).AsNoTracking()
        join unit in Local(db.ClientUnits) on thirdParty.ClientUnitId equals unit.Id
        join employer in db.Clients on unit.ClientId equals employer.Id
        select new SstStructureRow
        {
            Id = thirdParty.Id, Title = thirdParty.Name, Context = employer.Name, Active = thirdParty.Active,
            SequenceNumber = thirdParty.SequenceNumber, SequencePrefix = ThirdPartyPrefix,
            Form = new SstStructureInput
            {
                Parent = thirdParty.ClientUnitId, Name = thirdParty.Name, TaxId = thirdParty.TaxId, Version = thirdParty.Version
            }
        };

    private static SstStructureRow MaskThirdPartyTaxId(SstStructureRow row)
    {
        var document = row.Form.TaxId!;
        return row with { Form = row.Form with { TaxId = new string('•', document.Length - 4) + document[^4..] } };
    }

    public async Task<IReadOnlyList<SstChoice>> ThirdPartyEmployersAsync(bool archived, CancellationToken ct)
    {
        Require(ThirdParties);
        var ids = Local(db.SstThirdParties).Where(row => row.Active != archived).Select(row => row.ClientUnitId);
        return await (from unit in Local(db.ClientUnits).AsNoTracking()
                      join employer in db.Clients on unit.ClientId equals employer.Id
                      where unit.Active || ids.Contains(unit.Id)
                      orderby employer.Name, unit.Id
                      select new SstChoice(unit.Id, employer.Name, null)).ToListAsync(ct);
    }

    private async Task<Guid> SaveThirdPartyAsync(Guid? id, SstStructureInput input, CancellationToken ct)
    {
        var current = id.HasValue ? await FindAsync(db.SstThirdParties, id.Value, ct) : null;
        if (input.Parent is not Guid employer || !await DbScope.ActiveClientAsync(db, Company, Branch, employer, ct))
            throw new InvalidData("Escolha um empregador ativo da filial.");
        var name = CompanyService.Text(input.Name, "Nome do terceiro", 150);
        var document = CompanyService.SstTaxId(input.TaxId) ?? throw new InvalidData("Informe o CPF ou o CNPJ do terceiro.");
        if (document.Length == 11 && (document.All(character => character == document[0]) || !SstEsocialEvents.ValidCpf(document)))
            throw new InvalidData("Informe um CPF válido.");
        if (current is not null)
        {
            CheckEdit(current.Active, current.Version, input.Version);
            RequireSameParent(current.ClientUnitId, employer);
        }
        var row = current ?? new SstThirdParty { CompanyId = Company, BranchId = Branch, ClientUnitId = employer };
        if (await Local(db.SstThirdParties).AnyAsync(other => other.ClientUnitId == employer && other.TaxId == document && other.Id != row.Id, ct))
            throw new InvalidData("Já existe um terceiro com essa inscrição para o empregador. Confira também os arquivados.");
        row.Name = name;
        row.TaxId = document;
        if (current is not null) row.Version++;
        else db.SstThirdParties.Add(row);
        return row.Id;
    }
}
