using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateTechnicianInput(Guid Operation, int Version, string? Name, string? Email, string? Phone,
    string? Registration, string? Specialty, string? Cpf, bool RemoveCpf, DateOnly? HiredOn, Guid? AccountId, bool Active,
    bool ApplyCommission = false, decimal? Rate = null, int CommissionVersion = 0);

public sealed record ClimateTechnicianEntry(Guid Id, string Name, string? Email, string? Phone, string? Registration,
    string? Specialty, string? CpfEnding, DateOnly? HiredOn, bool Active, int Version, Guid? AccountId, Guid? MembershipId,
    string? Login, string AccessStatus, bool InvitationPending, decimal? Commission, string? CommissionMode, int CommissionVersion);

public sealed record ClimateTechnicianDirectory(IReadOnlyList<ClimateTechnicianEntry> Rows, int Active, int Inactive,
    int Matched, int Page, int Size, string State);

public sealed class ClimateTechnicians(TonniDb db, Access access, AccessService audit, TeamAdministration team,
    IDataProtectionProvider protection, ClimateCosts costs, Product product)
{
    public const string Path = "/tecnicos";
    public const string Title = "Carteira de técnicos";
    public static IReadOnlyList<string> Specialties { get; } = ["Refrigeração", "Elétrica", "Montagem", "Ar-condicionado", "Multi-especialidade"];
    public bool MayManage => product.Slug == "climatizacao" && team.MayManageUsers();
    public bool MayReadFinance => access.Unit.Can(Permission.Finance);
    public bool MayManageFinance => ClimatePermissions.CanManageFinance(access.Unit);
    public string Branch => access.Unit.Branch;

    public void Require(bool write = false)
    {
        if (product.Slug != "climatizacao") throw new MissingRecord();
        if (!ClimatePermissions.CanTeam(access.Unit, ClimatePermissions.TeamRead) || write && !MayManage) throw new AccessDenied();
    }

    private IQueryable<T> Local<T>(IQueryable<T> rows) where T : class, IBranchRecord =>
        rows.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private IQueryable<Membership> Members => Local(db.Memberships).AsNoTracking();
    private IQueryable<ClimateTechnician> Profiles => Local(db.ClimateTechnicians);
    private IQueryable<ClimateCommissionRule> Rules => Local(db.ClimateCommissionRules).AsNoTracking();

    private IQueryable<ClimateTechnician> Unregistered =>
        from member in Members
        join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
        where member.Role == Roles.Technician && !Profiles.Any(item => item.AccountId == member.AccountId)
        select new ClimateTechnician { Id = member.Id, AccountId = member.AccountId, Name = account.Name,
            Email = account.Email, Specialty = null, Phone = null, Active = member.Active && account.Active, Version = 0 };

    public async Task<ClimateTechnicianDirectory> DirectoryAsync(string? search, string? state, int page, int size, CancellationToken ct)
    {
        Require();
        state = string.IsNullOrWhiteSpace(state) ? "todos" : state;
        if (state is not ("todos" or "ativos" or "inativos")) throw new InvalidData("Selecione a situação dos técnicos.");
        var q = CompanyService.Text(search, "Busca", 150, false);
        var profiles = Search(Profiles.AsNoTracking(), q);
        var accounts = Search(Unregistered, q);
        var summary = profiles.Select(row => new { row.Id, row.Name, row.Active })
            .Concat(accounts.Select(row => new { row.Id, row.Name, row.Active }));
        var active = await summary.CountAsync(row => row.Active, ct);
        var inactive = await summary.CountAsync(row => !row.Active, ct);
        var filter = state switch
        {
            "ativos" => summary.Where(row => row.Active),
            "inativos" => summary.Where(row => !row.Active),
            _ => summary
        };
        var matched = state == "ativos" ? active : state == "inativos" ? inactive : active + inactive;
        size = Math.Clamp(size, 10, 100);
        page = Math.Clamp(page, 1, Math.Max(1, (matched + size - 1) / size));
        var ids = await filter.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size)
            .Select(row => row.Id).ToArrayAsync(ct);
        var saved = await Profiles.AsNoTracking().Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        var legacy = await Unregistered.Where(row => ids.Contains(row.Id)).ToArrayAsync(ct);
        var rows = saved.Concat(legacy).ToDictionary(row => row.Id);
        var entries = await DescribeAsync(ids.Where(rows.ContainsKey).Select(id => rows[id]).ToArray(), ct);
        audit.Log(access.BranchId, "clima.tecnico_listar");
        await db.SaveChangesAsync(ct);
        return new(entries, active, inactive, matched, page, size, state);
    }

    private IQueryable<ClimateTechnician> Search(IQueryable<ClimateTechnician> rows, string q) => q.Length == 0 ? rows :
        rows.Where(row => row.Name.Contains(q) || row.Email != null && row.Email.Contains(q)
            || row.Specialty != null && row.Specialty.Contains(q) || row.Phone != null && row.Phone.Contains(q)
            || db.Credentials.Any(credential => credential.AccountId == row.AccountId && credential.Login.Contains(q)));

    public async Task<ClimateTechnicianEntry> ReadAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await FindAsync(id, ct);
        var result = (await DescribeAsync([row], ct)).Single();
        audit.Log(id, "clima.tecnico_consultar");
        await db.SaveChangesAsync(ct);
        return result;
    }

    private async Task<ClimateTechnician> FindAsync(Guid id, CancellationToken ct) =>
        await Profiles.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? await Unregistered.SingleOrDefaultAsync(row => row.Id == id, ct)
        ?? throw new MissingRecord();

    private async Task<IReadOnlyList<ClimateTechnicianEntry>> DescribeAsync(ClimateTechnician[] rows, CancellationToken ct)
    {
        var ids = rows.Where(row => row.AccountId.HasValue).Select(row => row.AccountId!.Value).ToHashSet();
        var invites = rows.Where(row => row.InvitationId.HasValue).Select(row => row.InvitationId!.Value).ToHashSet();
        var linked = await (from member in Members
                            join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                            join credential in db.Credentials.AsNoTracking() on member.AccountId equals credential.AccountId into credentials
                            from credential in credentials.DefaultIfEmpty()
                            where ids.Contains(member.AccountId)
                            select new { member.AccountId, member.Id, member.Role, Active = member.Active && account.Active,
                                Login = credential == null ? null : credential.Login,
                                HasPassword = credential != null && credential.PasswordHash != null }).ToDictionaryAsync(row => row.AccountId, ct);
        var now = DateTimeOffset.UtcNow;
        var pending = await Local(db.Invitations.AsNoTracking()).Where(row => invites.Contains(row.Id) && row.Accepted == null
            && row.Revoked == null && row.Expires > now).Select(row => row.Id).ToListAsync(ct);
        var finance = MayReadFinance;
        var rules = finance ? await Rules.Where(rule => ids.Contains(rule.TechnicianId)).ToDictionaryAsync(rule => rule.TechnicianId, ct) : [];
        return rows.Select(row =>
        {
            var member = row.AccountId is Guid account ? linked.GetValueOrDefault(account) : null;
            var rule = row.AccountId is Guid technician ? rules.GetValueOrDefault(technician) : null;
            var awaiting = row.InvitationId is Guid invite && pending.Contains(invite);
            var commission = !finance ? null : rule is { Active: true } ? rule.Rate : row.PlannedCommission;
            var mode = !finance ? null : rule is { Active: true } ? rule.Mode : row.PlannedCommission.HasValue ? "Percentual previsto" : null;
            var status = member is null ? awaiting ? "Convite pendente" : "Sem acesso"
                : !member.Active ? "Vínculo inativo" : member.Role != Roles.Technician ? "Perfil alterado"
                : member.Login is null ? "Conta sem credencial" : !member.HasPassword ? "Ativação pendente" : "Acesso ativo";
            return new ClimateTechnicianEntry(row.Id, row.Name, row.Email, row.Phone, row.Registration, row.Specialty,
                row.CpfEnding, row.HiredOn, row.Active, row.Version, row.AccountId, member?.Id, member?.Login, status, awaiting,
                commission, mode, rule?.Version ?? 0);
        }).ToArray();
    }

    public async Task<IReadOnlyList<ClimateChoice>> AvailableAccountsAsync(Guid? current, CancellationToken ct)
    {
        Require(true);
        return await (from member in Members
                      join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                      where member.AccountId == current || member.Role == Roles.Technician && member.Active && account.Active
                          && !Profiles.Any(row => row.AccountId == member.AccountId)
                      orderby account.Name, account.Id
                      select new ClimateChoice(account.Id, account.Name)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, ClimateTechnicianInput input, CancellationToken ct)
    {
        Require(true);
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do técnico.");
        var name = CompanyService.Text(input.Name, "Nome", 150);
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : CompanyService.Email(input.Email);
        var phone = TeamAdministration.NormalizeTechnicianMobile(input.Phone);
        var registration = CompanyService.Text(input.Registration, "Registro profissional", 60, false);
        var specialty = CompanyService.Text(input.Specialty, "Especialidade", 30, false);
        if (specialty.Length > 0 && !Specialties.Contains(specialty)) throw new InvalidData("Selecione uma especialidade.");
        var cpf = TeamAdministration.NormalizeTechnicianCpf(input.Cpf);
        if (cpf is not null && input.RemoveCpf) throw new InvalidData("Escolha entre substituir ou remover o CPF.");
        if (input.HiredOn is { Year: < 1000 }) throw new InvalidData("Informe uma data de contratação válida.");

        var grants = await team.LockClimateTechnicianChangeAsync(ct);
        var row = await Profiles.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (row is null && id.HasValue) row = await Unregistered.SingleOrDefaultAsync(item => item.Id == key, ct) ?? throw new MissingRecord();
        if (row is not null && !id.HasValue || (row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row?.InvitationId is Guid invite && (row.Email != email || row.AccountId != input.AccountId || row.Active != input.Active)
            && await IsPendingAsync(invite, ct))
            throw new InvalidData("Revogue o convite pendente em Equipe antes de alterar o e-mail, o vínculo ou a situação.");

        var originalAccount = row?.AccountId;
        if (input.AccountId is Guid technician && technician != originalAccount && !(await AvailableAccountsAsync(null, ct)).Any(choice => choice.Id == technician))
            throw new InvalidData("Selecione uma conta de técnico disponível nesta filial.");

        ClimateCommissionRule? rule = null;
        if (input.ApplyCommission)
        {
            if (!ClimatePermissions.CanManageFinance(grants)) throw new AccessDenied();
            if (input.Rate is { } rate && (rate < 0m || rate > 100m || rate != decimal.Round(rate, 2)))
                throw new InvalidData("Informe um percentual de 0 a 100 com até duas casas decimais.");
            if (input.AccountId is Guid linked)
            {
                if (originalAccount != linked) throw new InvalidData("Salve o vínculo da conta antes de aplicar a comissão.");
                rule = await Rules.SingleOrDefaultAsync(item => item.TechnicianId == linked, ct);
                if ((rule?.Version ?? 0) != input.CommissionVersion) throw new ConcurrentEdit("A regra de comissão mudou. Reabra a ficha.");
                if (rule?.Mode == ClimateCosts.CommissionFixed) throw new InvalidData("Altere a regra de valor fixo em Custos e comissões.");
            }
        }

        row ??= new ClimateTechnician { Id = key, Version = 0 };
        var isNew = row.Version == 0;
        row.CompanyId = access.CompanyId;
        row.BranchId = access.BranchId;
        row.Name = name;
        row.Email = email;
        row.Phone = phone;
        row.Registration = registration.Length == 0 ? null : registration;
        row.Specialty = specialty.Length == 0 ? null : specialty;
        row.HiredOn = input.HiredOn;
        row.AccountId = input.AccountId;
        row.Active = input.Active;
        if (input.RemoveCpf || cpf is not null)
        {
            row.ProtectedCpf = cpf is null ? null : protection.CreateProtector("Tonni.Clima.Tecnico.Cpf.v1",
                access.CompanyId.ToString("D"), access.BranchId.ToString("D"), key.ToString("D")).Protect(cpf);
            row.CpfEnding = cpf?[^4..];
        }
        if (input.ApplyCommission) row.PlannedCommission = input.AccountId is null && input.Rate > 0m ? input.Rate : null;
        row.Version++;
        if (isNew) db.ClimateTechnicians.Add(row);
        audit.Log(key, isNew ? "clima.tecnico_cadastrar" : "clima.tecnico_editar");

        try
        {
            if (input.ApplyCommission && input.AccountId is Guid linked)
            {
                var rate = input.Rate ?? 0m;
                if (rate > 0m && (rule is not { Active: true } || rule.Rate != rate) || rate == 0m && rule is { Active: true })
                {
                    await costs.SaveCommissionRuleAsync(rule?.Id, new(Guid.NewGuid(), linked, ClimateCosts.CommissionPercent,
                        rate > 0m ? rate : rule!.Rate, rate > 0m, rule?.Version ?? 0), ct);
                    return key;
                }
            }
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return key;
    }

    private Task<bool> IsPendingAsync(Guid id, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        return Local(db.Invitations.AsNoTracking()).AnyAsync(row => row.Id == id && row.Accepted == null
            && row.Revoked == null && row.Expires > now, ct);
    }

    public static async Task AttachAcceptedAsync(TonniDb db, Invitation invite, Guid account, Guid[] branches, CancellationToken ct)
    {
        if (db.ProductSlug != "climatizacao" || invite.Role != Roles.Technician || !branches.Contains(invite.BranchId)) return;
        var row = await db.ClimateTechnicians.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.CompanyId == invite.CompanyId
            && item.BranchId == invite.BranchId && item.InvitationId == invite.Id, ct);
        if (row is null) return;
        if (row.AccountId.HasValue || !row.Active || row.Email != invite.Email) throw new ConcurrentEdit("A ficha do técnico mudou.");
        row.AccountId = account;
        row.Version++;
    }
}
