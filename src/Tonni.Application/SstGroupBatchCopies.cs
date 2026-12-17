using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstGroupBatches
{
    private sealed record RoleCopy(SstRole Source, SstRole? Destination);
    private sealed record EnvironmentCopy(SstExternalEnvironment Source, SstExternalEnvironment? Destination);
    private sealed record CopyTarget(SstGroup Source, SstChoice Site, int Version, RoleCopy[] Roles, EnvironmentCopy? Environment, SstRisk[] Risks);

    private async Task<IReadOnlyList<SstChoice>> CopyDestinationsAsync(SelectedGroup[] groups, CancellationToken ct)
    {
        var sources = groups.Select(row => row.Record.EstablishmentId).ToHashSet();
        return (await structure.OptionsAsync(SstStructure.Groups, ct)).Where(site => !sources.Contains(site.Id)).ToArray();
    }

    private async Task<Plan> PlanCopiesAsync(SelectedGroup[] groups, Guid[] selected, CancellationToken ct)
    {
        var destinations = (await CopyDestinationsAsync(groups, ct)).Where(site => selected.Contains(site.Id))
            .OrderBy(site => site.Label).ThenBy(site => site.Id).ToArray();
        if (destinations.Length != selected.Length) throw new InvalidData("Escolha estabelecimentos ativos diferentes das origens e da mesma filial.");
        var names = groups.Select(row => row.Record.Name).ToArray();
        if (names.Select(ImportSheet.Key).Distinct().Count() < names.Length)
            throw new InvalidData("Selecione grupos com nomes distintos para copiar ao mesmo destino.");
        var roleIds = groups.SelectMany(group => group.Roles).Distinct().ToArray();
        var sourceRoles = await Local(db.SstRoles).AsNoTracking().Where(row => roleIds.Contains(row.Id) && row.Active)
            .OrderBy(row => row.Sector).ThenBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct);
        if (sourceRoles.Length != roleIds.Length) throw new InvalidData("Restaure as funções das origens antes de copiar.");
        var externalIds = groups.Select(row => row.Record.ExternalEnvironmentId).OfType<Guid>().Distinct().ToArray();
        var sourceEnvironments = await Local(db.SstExternalEnvironments).AsNoTracking()
            .Where(row => externalIds.Contains(row.Id) && row.Active).ToDictionaryAsync(row => row.Id, ct);
        if (sourceEnvironments.Count != externalIds.Length) throw new InvalidData("Restaure os ambientes externos das origens antes de copiar.");
        var risks = (await GroupRisksAsync(groups, ct)).ToLookup(row => row.GroupId);
        if (risks.SelectMany(row => row).Count() * destinations.Length > 400)
            throw new InvalidData("Divida a operação em lotes de até 400 riscos a copiar.");
        var result = new List<CopyTarget>();
        var changes = new List<SstGroupBatchChange>();
        foreach (var destination in destinations)
        {
            var parent = await structure.ActiveEstablishmentAsync(destination.Id, ct);
            if (await Local(db.SstGroups).AnyAsync(row => row.EstablishmentId == parent.Id && names.Contains(row.Name), ct))
                throw new InvalidData($"O estabelecimento “{destination.Label}” já possui um dos nomes de GHE selecionados.");
            var roles = (await Local(db.SstRoles).AsNoTracking().Where(role => role.EstablishmentId == parent.Id).ToArrayAsync(ct)).ToLookup(RoleKey);
            var environments = (await Local(db.SstExternalEnvironments).AsNoTracking().Where(row => row.EstablishmentId == parent.Id)
                .ToArrayAsync(ct)).ToLookup(row => ImportSheet.Key(row.Name));
            var resolvedRoles = sourceRoles.GroupBy(RoleKey).ToDictionary(rows => rows.Key, rows =>
            {
                var matching = roles[rows.Key].ToArray();
                var cbo = rows.Select(row => row.Cbo).Append(matching.FirstOrDefault()?.Cbo ?? "")
                    .Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
                if (matching.Length > 1 || matching.Any(row => !row.Active) || cbo.Length > 1)
                    throw new InvalidData($"Confira a função “{rows.First().Name}” e seu CBO no destino “{destination.Label}”.");
                var source = rows.OrderByDescending(row => row.Cbo.Length > 0).ThenBy(row => row.Id).First();
                return new RoleCopy(source, matching.SingleOrDefault());
            });
            var resolvedEnvironments = sourceEnvironments.Values.GroupBy(row => ImportSheet.Key(row.Name)).ToDictionary(rows => rows.Key, rows =>
            {
                var matching = environments[rows.Key].ToArray();
                var source = rows.OrderBy(row => row.Id).First();
                if (matching.Length > 1 || matching.Any(row => !row.Active) ||
                    matching.Concat(rows).Select(row => row.Kind).Distinct(StringComparer.Ordinal).Count() > 1)
                    throw new InvalidData($"Confira o cadastro de ambiente “{source.Name}” em “{destination.Label}”.");
                return new EnvironmentCopy(source, matching.SingleOrDefault());
            });
            var newRoles = new HashSet<(string, string)>();
            var newEnvironments = new HashSet<string>();
            foreach (var group in groups)
            {
                var source = group.Record;
                var roleCopies = sourceRoles.Where(role => group.Roles.Contains(role.Id)).Select(role => resolvedRoles[RoleKey(role)])
                    .DistinctBy(role => RoleKey(role.Source)).ToArray();
                if (roleCopies.Length != group.Roles.Length || roleCopies.Length is < 1 or > 100)
                    throw new InvalidData($"Confira as funções de “{source.Name}” antes de copiar.");
                var external = source.ExternalEnvironmentId is Guid externalId
                    ? resolvedEnvironments[ImportSheet.Key(sourceEnvironments[externalId].Name)] : null;
                var groupRisks = risks[source.Id].ToArray();
                result.Add(new(source, destination, parent.Version, roleCopies, external, groupRisks));
                var createdRoles = roleCopies.Where(role => role.Destination is null && newRoles.Add(RoleKey(role.Source))).ToArray();
                var createEnvironment = external is { Destination: null } && newEnvironments.Add(ImportSheet.Key(external.Source.Name));
                changes.Add(new(source.Name, destination.Label, $"Copiar grupo, ambientes, {roleCopies.Length} função(ões) e {groupRisks.Length} risco(s)"
                    + (createdRoles.Length == 0 ? "" : ". Cadastrar funções " + string.Join(", ", createdRoles.Select(role => role.Source.Name)))
                    + (createEnvironment ? $". Cadastrar ambiente externo {external!.Source.Name}" : "")));
            }
        }
        return new([], result.ToArray(), changes.ToArray());
    }

    private async Task CopyAsync(CopyTarget[] copies, CancellationToken ct)
    {
        var createdRoles = new Dictionary<(Guid Site, (string Sector, string Name) Role), Guid>();
        var createdEnvironments = new Dictionary<(Guid Site, string Name), Guid>();
        foreach (var copy in copies)
        {
            var site = copy.Site.Id;
            var roles = new List<Guid>(copy.Roles.Length);
            foreach (var entry in copy.Roles)
            {
                var source = entry.Source;
                var key = (site, RoleKey(source));
                if (entry.Destination is { } existing) roles.Add(existing.Id);
                else
                {
                    if (!createdRoles.TryGetValue(key, out var id))
                    {
                        id = await structure.SaveAsync(SstStructure.Roles, null, new()
                        {
                            Parent = site, Sector = source.Sector, Name = source.Name, Cbo = source.Cbo, Notes = source.Description
                        }, ct);
                        createdRoles.Add(key, id);
                    }
                    roles.Add(id);
                }
            }
            Guid? environment = copy.Environment?.Destination?.Id;
            if (copy.Environment is { Destination: null } entryEnvironment)
            {
                var source = entryEnvironment.Source;
                var key = (site, ImportSheet.Key(source.Name));
                if (!createdEnvironments.TryGetValue(key, out var id))
                {
                    id = await structure.SaveAsync(SstStructure.ExternalEnvironments, null, new()
                    {
                        Parent = site, Name = source.Name, ExternalKind = source.Kind, Address = source.Address, Notes = source.Notes
                    }, ct);
                    createdEnvironments.Add(key, id);
                }
                environment = id;
            }
            var group = await structure.SaveAsync(SstStructure.Groups, null, GroupForm(copy.Source) with
            {
                Parent = site, Roles = roles.ToArray(), ExternalEnvironmentId = environment
            }, ct);
            foreach (var risk in copy.Risks) await CreateRiskAsync(group, risk, ct);
        }
    }
}
