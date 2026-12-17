using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstInssInput(Guid Operation, Guid Company, Guid Branch, Guid? Worker = null, string? Kind = null, DateOnly? StartsOn = null,
    DateOnly? EndsOn = null, string? BenefitNumber = null, int Version = 0);
public sealed record SstInssStatusInput(Guid Operation, Guid Company, Guid Branch, int Version, bool Archived);
public sealed record SstInssFilter(string? EmployerGroup = null, Guid? Employer = null, Guid? Establishment = null, Guid? Worker = null,
    string? Kind = null, DateOnly? From = null, DateOnly? To = null, bool Archived = false, string? Search = null);
public sealed record SstInssScope(Guid Company, string CompanyName, Guid Branch, string BranchName);
public sealed record SstInssBenefitRow(Guid Id, ushort Number, Guid Worker, string WorkerName, string Registration, string Site, string Employer,
    string Kind, DateOnly StartsOn, DateOnly? EndsOn, bool Archived, int Version, bool HasNumber)
{
    public string Code => RecordCode.Format(Number, SstInssBenefits.Prefix);
}
public sealed record SstInssHistoryRow(int Version, string Change, string Kind, DateOnly StartsOn, DateOnly? EndsOn, string? MaskedNumber,
    string Author, DateTimeOffset Created);
public sealed record SstInssBenefitDetail(SstInssBenefitRow Current, IReadOnlyList<SstInssHistoryRow> History);
public sealed record SstInssDirectoryPage(IReadOnlyList<SstInssBenefitRow> Rows, bool HasNext);
public sealed record SstInssCount(string Kind, int Count);
public sealed record SstInssSummary(int Total, IReadOnlyList<SstInssCount> Counts);

public sealed class SstInssBenefits(TonniDb db, Access access, AccessService audit, SstStructure structure, SstAgenda agenda,
    IDataProtectionProvider protection)
{
    public const string Path = "/beneficios-inss";
    public const string Title = "Benefícios do INSS";
    public const string Prefix = "BI";
    private const int PageSize = 25;
    private const string Created = "Cadastro";
    private const string Corrected = "Correção";
    private const string Archived = "Arquivamento";
    private const string Restored = "Restauração";

    public static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>
    {
        ["B91"] = "Auxílio por incapacidade temporária acidentário",
        ["B92"] = "Aposentadoria por incapacidade permanente acidentária",
        ["B93"] = "Pensão por morte por acidente do trabalho",
        ["B94"] = "Auxílio-acidente por acidente do trabalho",
        ["B95"] = "Auxílio-suplementar (histórico)"
    };

    public static bool CanUse(AllowedUnit unit) => unit.Can(Permission.Clinical) && unit.Can(Permission.Operations);
    public SstInssScope Scope => new(access.CompanyId, access.Unit.Company, access.BranchId, access.Unit.Branch);

    public void Require()
    {
        structure.Require();
        access.Require(Permission.Clinical);
    }

    public Task<IReadOnlyList<SstChoice>> WorkersAsync(CancellationToken ct)
    {
        Require();
        return structure.WorkerChoicesAsync(null, ct, activeOnly: false);
    }

    public async Task<IReadOnlyList<SstEmployerSiteOption>> SitesAsync(CancellationToken ct)
    {
        Require();
        return (await agenda.SitesAsync(false, ct)).Select(site =>
            new SstEmployerSiteOption(site.Id, site.EmployerId, site.Employer, site.EmployerGroup, site.Establishment)).ToArray();
    }

    public async Task<SstInssDirectoryPage> ListAsync(SstInssFilter filter, int page, CancellationToken ct)
    {
        Require();
        var records = Directory(Filtered(filter));
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            records = code.HasValue ? records.Where(item => item.Benefit.Number == code)
                : records.Where(item => item.WorkerName.Contains(term) || item.Registration.Contains(term));
        }
        var rows = await records.OrderByDescending(item => item.Revision.StartsOn).ThenByDescending(item => item.Benefit.Number)
            .Skip((Math.Clamp(page, 1, 10000) - 1) * PageSize).Take(PageSize + 1).Select(ProjectRow).ToArrayAsync(ct);
        await LogAsync(filter.Worker ?? access.BranchId, "sst.beneficio_inss_listar", ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize);
    }

    public async Task<SstInssSummary> ReportAsync(SstInssFilter filter, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var counts = await Filtered(filter with { Archived = false, Kind = null, Search = null })
            .GroupBy(item => item.Revision.Kind).Select(items => new SstInssCount(items.Key, items.Count())).ToArrayAsync(ct);
        await LogAsync(filter.Establishment ?? access.BranchId, "sst.beneficio_inss_indicadores", ct);
        return new(counts.Sum(row => row.Count), counts.OrderBy(row => row.Kind, StringComparer.Ordinal).ToArray());
    }

    public async Task<SstInssBenefitDetail> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var current = await Directory(Current(access.Unit.Administrator).Where(item => item.Benefit.Id == id))
            .Select(ProjectRow).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var revisions = await Local(db.SstInssBenefitRevisions).Where(row => row.BenefitId == id)
            .OrderByDescending(row => row.Version).ToArrayAsync(ct);
        var history = revisions.Select(row => new SstInssHistoryRow(row.Version, row.Change, row.Kind, row.StartsOn, row.EndsOn,
            Mask(ReadNumber(row.BenefitId, row.ProtectedNumber)), row.Author, row.Created)).ToArray();
        await LogAsync(id, "sst.beneficio_inss_consultar", ct);
        return new(current, history);
    }

    public async Task<SstInssInput> EditAsync(Guid id, CancellationToken ct)
    {
        Require();
        var item = await FindCurrentAsync(id, access.Unit.Administrator, ct);
        if (item.Revision.Archived) throw new InvalidData("Restaure o benefício antes de editar.");
        var version = item.Revision;
        var number = ReadNumber(id, version.ProtectedNumber);
        await LogAsync(id, "sst.beneficio_inss_edicao_consultar", ct);
        return new(Guid.NewGuid(), access.CompanyId, access.BranchId, item.Benefit.WorkerId, version.Kind,
            version.StartsOn, version.EndsOn, number, version.Version);
    }

    public async Task<Guid> SaveAsync(Guid? id, SstInssInput input, CancellationToken ct)
    {
        var admin = await LockAsync(input.Operation, input.Company, input.Branch, ct);
        var change = id.HasValue ? Corrected : Created;
        if (input.Worker is not Guid worker || worker == Guid.Empty) throw new InvalidData("Selecione o trabalhador.");
        if (input.Kind is not { } kind || !Kinds.ContainsKey(kind)) throw new InvalidData("Selecione a espécie do benefício.");
        if (input.StartsOn is not { Year: >= 1000 } from || input.EndsOn is { Year: < 1000 } || input.EndsOn < from)
            throw new InvalidData("Informe a data de início e um término igual ou posterior, quando disponível.");
        var number = NormalizeNumber(input.BenefitNumber);
        var repeated = await RepeatedAsync(input.Operation, id, admin, input.Version, change, ct);
        if (repeated is not null)
        {
            if (repeated.Benefit.WorkerId != worker || repeated.Revision.Kind != kind || repeated.Revision.StartsOn != from
                || repeated.Revision.EndsOn != input.EndsOn || ReadNumber(repeated.Benefit.Id, repeated.Revision.ProtectedNumber) != number)
                throw new ConcurrentEdit("Esse envio já foi usado com outros dados.");
            return repeated.Benefit.Id;
        }
        SstInssBenefit benefit;
        if (id is Guid existing)
        {
            var current = await FindCurrentAsync(existing, admin, ct);
            if (current.Revision.Version != input.Version) throw new ConcurrentEdit();
            if (current.Revision.Archived) throw new InvalidData("Restaure o benefício antes de editar.");
            if (current.Benefit.WorkerId != worker) throw new InvalidData("O trabalhador é definido no cadastro.");
            benefit = current.Benefit;
        }
        else
        {
            if (input.Version != 0) throw new ConcurrentEdit();
            var person = await Local(db.SstWorkers).SingleOrDefaultAsync(row => row.Id == worker, ct) ?? throw new MissingRecord();
            var next = (await Local(db.SstInssBenefits).Select(row => (int?)row.Number).MaxAsync(ct) ?? 0) + 1;
            if (next > ushort.MaxValue) throw new InvalidData("A sequência de benefícios chegou ao limite.");
            benefit = new() { CompanyId = access.CompanyId, BranchId = access.BranchId, EstablishmentId = person.EstablishmentId,
                WorkerId = worker, RecorderId = access.User.Id, Number = (ushort)next };
            db.SstInssBenefits.Add(benefit);
        }
        var revision = Revision(benefit.Id, input.Operation, input.Version, change);
        revision.Kind = kind;
        revision.StartsOn = from;
        revision.EndsOn = input.EndsOn;
        revision.ProtectedNumber = number is null ? null : Protector(benefit.Id).Protect(number);
        db.SstInssBenefitRevisions.Add(revision);
        await LogAsync(benefit.Id, id.HasValue ? "sst.beneficio_inss_corrigir" : "sst.beneficio_inss_registrar", ct);
        return benefit.Id;
    }

    public async Task ChangeStatusAsync(Guid id, SstInssStatusInput input, CancellationToken ct)
    {
        var admin = await LockAsync(input.Operation, input.Company, input.Branch, ct);
        var change = input.Archived ? Archived : Restored;
        if (await RepeatedAsync(input.Operation, id, admin, input.Version, change, ct) is not null) return;
        var current = (await FindCurrentAsync(id, admin, ct)).Revision;
        if (current.Version != input.Version) throw new ConcurrentEdit();
        if (current.Archived == input.Archived) return;
        var revision = Revision(id, input.Operation, input.Version, change);
        revision.Kind = current.Kind;
        revision.StartsOn = current.StartsOn;
        revision.EndsOn = current.EndsOn;
        revision.ProtectedNumber = current.ProtectedNumber;
        revision.Archived = input.Archived;
        db.SstInssBenefitRevisions.Add(revision);
        await LogAsync(id, input.Archived ? "sst.beneficio_inss_arquivar" : "sst.beneficio_inss_restaurar", ct);
    }

    private IQueryable<BenefitSnapshot> Filtered(SstInssFilter filter)
    {
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.From > filter.To)
            throw new InvalidData("Confira o período da consulta.");
        if (!string.IsNullOrEmpty(filter.Kind) && !Kinds.ContainsKey(filter.Kind)) throw new InvalidData("Selecione uma espécie de benefício válida.");
        var sites = SstEmployerScope.Sites(db, access, filter.Employer, filter.EmployerGroup, filter.Establishment).Select(site => site.Id);
        return Current(access.Unit.Administrator).Where(row => row.Revision.Archived == filter.Archived && sites.Contains(row.Benefit.EstablishmentId)
            && (!filter.Worker.HasValue || row.Benefit.WorkerId == filter.Worker)
            && (string.IsNullOrEmpty(filter.Kind) || row.Revision.Kind == filter.Kind)
            && (!filter.From.HasValue || row.Revision.EndsOn == null || row.Revision.EndsOn >= filter.From)
            && (!filter.To.HasValue || row.Revision.StartsOn <= filter.To));
    }

    private IQueryable<SstInssBenefit> Visible(bool administrator) =>
        Local(db.SstInssBenefits).Where(row => administrator || row.RecorderId == access.User.Id);

    private IQueryable<BenefitSnapshot> Current(bool administrator)
    {
        var revisions = Local(db.SstInssBenefitRevisions);
        return from benefit in Visible(administrator)
               join revision in revisions on benefit.Id equals revision.BenefitId
               where !revisions.Any(other => other.BenefitId == benefit.Id && other.Version > revision.Version)
               select new BenefitSnapshot { Benefit = benefit, Revision = revision };
    }

    private async Task<BenefitSnapshot> FindCurrentAsync(Guid id, bool administrator, CancellationToken ct) =>
        await Current(administrator).SingleOrDefaultAsync(item => item.Benefit.Id == id, ct) ?? throw new MissingRecord();

    private async Task<BenefitSnapshot?> RepeatedAsync(Guid operation, Guid? id, bool administrator, int version, string change, CancellationToken ct)
    {
        var saved = await Local(db.SstInssBenefitRevisions).SingleOrDefaultAsync(row => row.OperationId == operation, ct);
        if (saved is null) return null;
        if (saved.ActorId != access.User.Id || id.HasValue && id != saved.BenefitId || saved.Version - 1 != version || saved.Change != change)
            throw new ConcurrentEdit("Esse envio já foi usado com outros dados.");
        var benefit = await Visible(administrator).SingleOrDefaultAsync(row => row.Id == saved.BenefitId, ct) ?? throw new MissingRecord();
        return new() { Benefit = benefit, Revision = saved };
    }

    private IQueryable<DirectoryRow> Directory(IQueryable<BenefitSnapshot> rows) =>
        from row in rows
        join worker in Local(db.Catalog) on row.Benefit.WorkerId equals worker.Id
        join site in Local(db.SstEstablishments) on row.Benefit.EstablishmentId equals site.Id
        join unit in Local(db.ClientUnits) on site.ClientUnitId equals unit.Id
        join employer in db.Clients on unit.ClientId equals employer.Id
        select new DirectoryRow { Benefit = row.Benefit, Revision = row.Revision, WorkerName = worker.Name, Registration = worker.Code,
            Site = site.Name, Employer = employer.Name };

    private sealed class BenefitSnapshot
    {
        public required SstInssBenefit Benefit { get; init; }
        public required SstInssBenefitRevision Revision { get; init; }
    }

    private sealed class DirectoryRow
    {
        public required SstInssBenefit Benefit { get; init; }
        public required SstInssBenefitRevision Revision { get; init; }
        public required string WorkerName { get; init; }
        public required string Registration { get; init; }
        public required string Site { get; init; }
        public required string Employer { get; init; }
    }

    private static readonly Expression<Func<DirectoryRow, SstInssBenefitRow>> ProjectRow = item => new(item.Benefit.Id, item.Benefit.Number,
        item.Benefit.WorkerId, item.WorkerName, item.Registration, item.Site, item.Employer, item.Revision.Kind, item.Revision.StartsOn,
        item.Revision.EndsOn, item.Revision.Archived, item.Revision.Version, item.Revision.ProtectedNumber != null);

    private SstInssBenefitRevision Revision(Guid id, Guid operation, int version, string change) => new()
    {
        BenefitId = id, CompanyId = access.CompanyId, BranchId = access.BranchId, OperationId = operation, Version = checked(version + 1),
        Change = change, Author = access.User.Name, ActorId = access.User.Id, Created = DateTimeOffset.UtcNow
    };

    private async Task<bool> LockAsync(Guid operation, Guid company, Guid branch, CancellationToken ct)
    {
        Require();
        if (company != access.CompanyId || branch != access.BranchId)
            throw new ConcurrentEdit("Reabra o formulário na empresa e na filial em que ele foi iniciado.");
        if (operation == Guid.Empty) throw new InvalidData("Reabra o formulário antes de gravar.");
        await SstEncounters.LockClinicalWriteAsync(db, access, ct);
        return await DbScope.BranchAdministratorAsync(db, company, branch, access.User.Id, ct);
    }

    private static string? NormalizeNumber(string? input)
    {
        var value = CompanyService.Text(input, "Número do benefício", 13, false);
        if (value.Length == 0) return null;
        if (!Regex.IsMatch(value, @"\A(?:[0-9]{10}|[0-9]{3}\.[0-9]{3}\.[0-9]{3}-[0-9])\z"))
            throw new InvalidData("Informe os dez dígitos do número do benefício.");
        return value.Replace(".", "").Replace("-", "");
    }

    private static string? Mask(string? number) => number is null ? null : "••••••" + number[^4..];

    private IDataProtector Protector(Guid id) =>
        protection.CreateProtector("Tonni.Sst.BeneficioInss.Numero.v1", $"{access.CompanyId:D}/{access.BranchId:D}/{id:D}");

    private string? ReadNumber(Guid id, string? token)
    {
        if (token is null) return null;
        try { return Protector(id).Unprotect(token); }
        catch (CryptographicException) { throw new ExternalUnavailable("Não foi possível conferir o número protegido do benefício."); }
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        SstEsocialProfiles.Scope(rows.AsNoTracking(), access.CompanyId, access.BranchId);

    private async Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        await db.SaveChangesAsync(ct);
    }
}
