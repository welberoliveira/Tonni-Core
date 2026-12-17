using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstWorkerDirectoryFilter(string? Search, Guid? Establishment, Guid? Role, Guid? Group, string? Name,
    string? Registration, string? EstablishmentName, string? RoleName, string? State, string? Order, int? Page, int? Size,
    bool AbsentToday = false, bool PendingExams = false, string? Employment = null, bool ExposureReview = false,
    string? ExposureEnvironment = null, [property: JsonIgnore] string? CpfFilter = null, bool Supervisors = false, Guid? ThirdParty = null,
    string? BiometricStatus = null);
public sealed record SstWorkerDirectoryRow(SstStructureRow Worker, IReadOnlyList<SstChoice> Groups);

public sealed partial class SstStructure
{
    public static IReadOnlyList<int> WorkerDirectoryPageSizes { get; } = [10, 25, 50, 100, 200, 500, 700];
    public const string UnknownBiometricStatus = "nao-informada";
    public static IReadOnlyDictionary<string, string> WorkerBiometricStatuses { get; } = new Dictionary<string, string>
    {
        [UnknownBiometricStatus] = "Não informada",
        ["cadastrada"] = "Com biometria cadastrada",
        ["sem-cadastro"] = "Sem biometria cadastrada"
    };
    public bool MayManageWorkerBiometrics => access.Unit.Administrator;

    private static void ValidateWorkerBiometricStatus(string status)
    {
        if (!WorkerBiometricStatuses.ContainsKey(status)) throw new InvalidData("Selecione uma situação biométrica válida.");
    }

    public async Task<string> CreateWorkerCpfFilterAsync(string? cpf, CancellationToken ct)
    {
        Require(Workers);
        if (string.IsNullOrWhiteSpace(cpf) || cpf.Length > 20) throw new InvalidData("Informe um CPF completo e válido.");
        var hash = await LookupCpfHashAsync(cpf, create: false, ct);
        var filter = WorkerCpfProtector().Protect(hash ?? "sem-indice", TimeSpan.FromMinutes(20));
        await ReadAuditAsync(Branch, "sst.trabalhador_buscar_cpf", Workers, ct);
        return filter;
    }

    public async Task<SstDirectoryPage<SstWorkerDirectoryFilter, SstWorkerDirectoryRow>> WorkerDirectoryAsync(
        SstWorkerDirectoryFilter input, CancellationToken ct)
    {
        Require(Workers);
        var filter = input with
        {
            Search = CompanyService.Text(input.Search, "Busca", 150, false),
            Name = CompanyService.Text(input.Name, "Nome", 150, false),
            Registration = CompanyService.Text(input.Registration, "Matrícula", 150, false),
            EstablishmentName = CompanyService.Text(input.EstablishmentName, "Estabelecimento", 150, false),
            RoleName = CompanyService.Text(input.RoleName, "Função", 120, false),
            State = input.State ?? "ativos",
            Order = input.Order ?? "nome",
            BiometricStatus = CompanyService.Text(input.BiometricStatus, "Situação biométrica", 15, false)
        };
        var size = filter.Size ?? PageSize;
        if (!WorkerDirectoryPageSizes.Contains(size)) throw new InvalidData("Selecione uma quantidade de linhas por página.");
        var rows = Rows(Workers);
        rows = filter.State switch
        {
            "ativos" => rows.Where(row => row.Active),
            "arquivados" => rows.Where(row => !row.Active),
            "todos" => rows,
            _ => throw new InvalidData("Selecione uma situação de trabalhador.")
        };

        var groupLinks = from link in Local(db.SstGroupWorkers).AsNoTracking()
                         join exposure in Local(db.SstGroups).AsNoTracking() on link.GroupId equals exposure.Id
                         where exposure.Active
                         select new { link.WorkerId, exposure.Id, exposure.Name, exposure.SequenceNumber, exposure.EstablishmentId };
        if (filter.Group is Guid group) rows = rows.Where(row => groupLinks.Any(link => link.WorkerId == row.Id && link.Id == group));
        if (filter.Supervisors) rows = rows.Where(row => row.Form.Supervisor == true);
        if (filter.BiometricStatus is { Length: > 0 } biometricStatus)
        {
            access.RequireAdmin();
            ValidateWorkerBiometricStatus(biometricStatus);
            rows = rows.Where(row => row.Form.BiometricStatus == biometricStatus);
        }
        if (filter.ThirdParty is Guid party) rows = rows.Where(row => row.Form.ThirdPartyId == party);
        if (filter.Name is { Length: > 0 } name) rows = rows.Where(row => row.Title.Contains(name));
        if (filter.Registration is { Length: > 0 } registration) rows = rows.Where(row => row.Form.Code!.Contains(registration));
        if (filter.EstablishmentName is { Length: > 0 } establishment) rows = rows.Where(row => row.EstablishmentName!.Contains(establishment));
        if (filter.RoleName is { Length: > 0 } role) rows = rows.Where(row => row.WorkerRoleName!.Contains(role));
        if (!string.IsNullOrEmpty(filter.CpfFilter))
        {
            var hash = ReadWorkerCpfFilter(filter.CpfFilter);
            rows = rows.Where(row => Local(db.SstWorkers).Any(worker => worker.Id == row.Id && worker.CpfHash == hash));
        }
        rows = await ApplyStructureFiltersAsync(rows, Workers, filter.Search, filter.Establishment, filter.AbsentToday, filter.PendingExams,
            filter.Employment, filter.ExposureReview, filter.ExposureEnvironment, filter.Role, ct);
        var sorted = filter.Order switch
        {
            "nome" => rows.OrderBy(row => row.Title),
            "-nome" => rows.OrderByDescending(row => row.Title),
            "estabelecimento" => rows.OrderBy(row => row.EstablishmentName).ThenBy(row => row.Title),
            "-estabelecimento" => rows.OrderByDescending(row => row.EstablishmentName).ThenBy(row => row.Title),
            "matricula" => rows.OrderBy(row => row.Form.Code).ThenBy(row => row.Title),
            "-matricula" => rows.OrderByDescending(row => row.Form.Code).ThenBy(row => row.Title),
            "funcao" => rows.OrderBy(row => row.WorkerRoleName).ThenBy(row => row.Title),
            "-funcao" => rows.OrderByDescending(row => row.WorkerRoleName).ThenBy(row => row.Title),
            "ghe" => rows.OrderBy(row => groupLinks.Where(link => link.WorkerId == row.Id).OrderBy(link => link.Name)
                .Select(link => link.Name).FirstOrDefault()).ThenBy(row => row.Title),
            "-ghe" => rows.OrderByDescending(row => groupLinks.Where(link => link.WorkerId == row.Id).OrderBy(link => link.Name)
                .Select(link => link.Name).FirstOrDefault()).ThenBy(row => row.Title),
            _ => throw new InvalidData("Selecione uma ordenação de trabalhadores.")
        };
        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Page ?? 1, 1, SstDirectoryPagination.Pages(total, size));
        var selected = await sorted.ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var workerIds = selected.Select(row => row.Id).ToArray();
        var links = await groupLinks.Where(link => workerIds.Contains(link.WorkerId)).OrderBy(link => link.Name).ThenBy(link => link.Id).ToArrayAsync(ct);
        var groups = links.ToLookup(link => link.WorkerId, link => new SstChoice(link.Id,
            RecordCode.Format(link.SequenceNumber, "GH") + " · " + link.Name, link.EstablishmentId));
        await ReadAuditAsync(Branch, string.IsNullOrEmpty(filter.BiometricStatus)
            ? "sst.estrutura_listar" : "sst.trabalhador_biometria_filtrar", Workers, ct);
        return new(filter, page, size, total, selected.Select(row => new SstWorkerDirectoryRow(row, groups[row.Id].ToArray())).ToArray());
    }

    public async Task<IReadOnlyList<SstChoice>> WorkerDirectoryGroupsAsync(Guid? establishment, CancellationToken ct)
    {
        Require(Workers);
        var groups = await (from exposure in Local(db.SstGroups).AsNoTracking()
                            join site in Local(db.SstEstablishments).AsNoTracking() on exposure.EstablishmentId equals site.Id
                            where exposure.Active && (!establishment.HasValue || exposure.EstablishmentId == establishment)
                            orderby site.Name, exposure.Name, exposure.Id
                            select new { exposure.Id, exposure.Name, exposure.SequenceNumber, exposure.EstablishmentId, Site = site.Name }).ToArrayAsync(ct);
        return groups.Select(group => new SstChoice(group.Id, $"{RecordCode.Format(group.SequenceNumber, "GH")} · {group.Name} · {group.Site}",
            group.EstablishmentId)).ToArray();
    }

    private string ReadWorkerCpfFilter(string filter)
    {
        if (filter.Length > 512) throw ExpiredWorkerCpfFilter();
        try { return WorkerCpfProtector().Unprotect(filter); }
        catch (CryptographicException) { throw ExpiredWorkerCpfFilter(); }
    }

    private ITimeLimitedDataProtector WorkerCpfProtector() => protection?.CreateProtector("Tonni.SST.Trabalhadores.BuscaCpf.v1",
        Company.ToString("D"), Branch.ToString("D"), access.User.Id.ToString("D")).ToTimeLimitedDataProtector()
        ?? throw new ExternalUnavailable("A proteção da busca por CPF está indisponível.");

    private static InvalidData ExpiredWorkerCpfFilter() => new("A busca por CPF expirou. Informe o CPF novamente.");
}
