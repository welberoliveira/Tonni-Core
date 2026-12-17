using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record WorkshopEmployeeInput(Guid Operation, int Version, string? Name, string? Job, bool Technician = false,
    string? City = null, string? Address = null, string? Phone = null, string? AlternatePhone = null, string? Email = null,
    string? Cpf = null, bool RemoveCpf = false, bool SetCommission = false, decimal? Commission = null, Guid? Account = null, bool Active = true, bool? Seller = null);
public sealed record WorkshopEmployeeRow(Guid Id, ushort Number, string Name, string Job, bool Technician, string City, string Address,
    string Phone, string AlternatePhone, string? Email, string? CpfEnding, decimal? Commission, Guid? Account, Guid? Membership,
    string? User, string AccessStatus, bool InvitationPending, bool Active, int Version, bool Seller = false)
{
    public string Code => RecordCode.Format(Number, "FU");
}
public sealed record WorkshopEmployeePage(IReadOnlyList<WorkshopEmployeeRow> Rows, bool More, int Total);
public sealed record WorkshopEmployeeAccount(Guid Id, string Name, string Email, string Role);

public sealed class WorkshopEmployees(TonniDb db, Access access, AccessService audit, IDataProtectionProvider protection, Product product)
{
    public const string Path = "/funcionarios";
    public const string TechnicianPath = "/tecnicos";
    public const string SellerPath = "/vendedores";
    public const string Title = "Funcionários";
    private const int PageSize = 25;
    public bool HasWorkshopFields => product.Slug == "extintores";
    public bool MayReadCommission => access.Unit.Can(Permission.Finance);
    public string Branch => access.Unit.Branch;

    private IQueryable<WorkshopEmployee> Rows => db.WorkshopEmployees.Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<Membership> Members => db.Memberships.AsNoTracking().Where(row =>
        row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    public void Require()
    {
        if (!WorkshopEmployee.Supports(product.Slug)) throw new MissingRecord();
        access.RequireAdmin();
    }

    public async Task<WorkshopEmployeePage> BrowseAsync(string? search, string? city, string? status, bool technicians, int page, CancellationToken ct,
        bool sellers = false, string? sort = null)
    {
        Require();
        if (!HasWorkshopFields && (technicians || sellers || !string.IsNullOrWhiteSpace(city) || !string.IsNullOrWhiteSpace(sort)))
            throw new MissingRecord();
        var term = CompanyService.Text(search, "Busca", 150, false);
        var town = CompanyService.Text(city, "Cidade", 100, false);
        var rows = Rows.AsNoTracking();
        if (technicians) rows = rows.Where(row => row.Technician);
        if (sellers) rows = rows.Where(row => row.Seller);
        if (town.Length > 0) rows = rows.Where(row => row.City.Contains(town));
        rows = status switch
        {
            null or "" => rows,
            "ativos" => rows.Where(row => row.Active),
            "inativos" => rows.Where(row => !row.Active),
            _ => throw new InvalidData("Selecione a situação dos funcionários.")
        };
        if (term.Length > 0)
        {
            var number = RecordCode.Parse(term, "FU");
            rows = rows.Where(row => row.Number == number || row.Name.Contains(term) || row.Job.Contains(term)
                || row.Email != null && row.Email.Contains(term) || row.Phone.Contains(term) || row.AlternatePhone.Contains(term));
        }
        var ordered = sort switch
        {
            null or "" or "nome" => rows.OrderBy(row => row.Name),
            "nome-desc" => rows.OrderByDescending(row => row.Name),
            "cidade" => rows.OrderBy(row => row.City).ThenBy(row => row.Name),
            "cidade-desc" => rows.OrderByDescending(row => row.City).ThenBy(row => row.Name),
            _ => throw new InvalidData("Selecione uma ordenação válida.")
        };
        var total = await rows.CountAsync(ct);
        var offset = (Math.Clamp(page, 1, 10000) - 1) * PageSize;
        var result = await Describe(ordered.ThenBy(row => row.Number).Skip(offset).Take(PageSize)).ToArrayAsync(ct);
        audit.Log(Guid.Empty, sellers ? "oficina.vendedor_listar" : technicians ? "oficina.tecnico_listar" : Event("listar"));
        await db.SaveChangesAsync(ct);
        return new(result, offset + result.Length < total, total);
    }

    public async Task<WorkshopEmployeeRow> ReadAsync(Guid id, CancellationToken ct, bool sellers = false)
    {
        Require();
        var row = await Describe(Rows.AsNoTracking().Where(item => item.Id == id && (!sellers || item.Seller))).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        audit.Log(id, Event("consultar"));
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<IReadOnlyList<WorkshopEmployeeAccount>> AvailableAccountsAsync(Guid? employee, CancellationToken ct)
    {
        Require();
        return await (from member in Members
                      join account in db.Accounts.AsNoTracking() on member.AccountId equals account.Id
                      where Rows.Any(row => row.AccountId == account.Id && row.Id == employee)
                          || member.Active && account.Active && !Rows.Any(row => row.AccountId == account.Id)
                      orderby account.Name, account.Id
                      select new WorkshopEmployeeAccount(account.Id, account.Name, account.Email, member.Role)).ToArrayAsync(ct);
    }

    public async Task<Guid> SaveAsync(Guid? id, WorkshopEmployeeInput input, CancellationToken ct)
    {
        Require();
        if (!HasWorkshopFields && (input.Technician || input.Seller == true || !string.IsNullOrWhiteSpace(input.City)
            || !string.IsNullOrWhiteSpace(input.Address) || !string.IsNullOrWhiteSpace(input.AlternatePhone)))
            throw new InvalidData("Confira os campos disponíveis na ficha de Água e Gás.");
        var key = id ?? input.Operation;
        if (key == Guid.Empty) throw new InvalidData("Identifique o cadastro do funcionário.");
        var name = CompanyService.Text(input.Name, "Nome", 150);
        var job = CompanyService.Text(input.Job, "Função", 100);
        var city = CompanyService.Text(input.City, "Cidade", 100, false);
        var address = CompanyService.Text(input.Address, "Endereço", 250, false);
        var phone = WorkshopSuppliers.Phone(input.Phone, "Telefone");
        var alternate = WorkshopSuppliers.Phone(input.AlternatePhone, "Outro telefone");
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : CompanyService.Email(input.Email);
        var cpf = TeamAdministration.NormalizeTechnicianCpf(input.Cpf);
        if (cpf is not null && input.RemoveCpf) throw new InvalidData("Escolha entre substituir ou remover o CPF.");
        if (input.SetCommission && input.Commission is { } rate && (rate < 0m || rate > 100m || rate != decimal.Round(rate, 2)))
            throw new InvalidData("Informe um percentual de 0 a 100 com até duas casas decimais.");

        await LockAsync(ct);
        if (input.SetCommission && !await MayWriteCommissionAsync(ct)) throw new AccessDenied();
        var row = await Rows.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (id.HasValue && row is null) throw new MissingRecord();
        if (!id.HasValue && row is not null)
        {
            if (row.Version == 1 && input.Version == 0 && row.Name == name && row.Job == job && row.Technician == input.Technician && row.Seller == (input.Seller ?? false)
                && row.City == city && row.Address == address && row.Phone == phone && row.AlternatePhone == alternate && row.Email == email
                && row.AccountId == input.Account && row.Active == input.Active && row.Commission == (input.SetCommission ? input.Commission : null)
                && (row.ProtectedCpf is null ? cpf is null : cpf is not null && CpfProtection(key).Unprotect(row.ProtectedCpf) == cpf))
                return key;
            throw new ConcurrentEdit("Este envio já cadastrou um funcionário. Reabra a ficha.");
        }
        if ((row?.Version ?? 0) != input.Version) throw new ConcurrentEdit();
        if (row?.InvitationId is Guid invitation && (email != row.Email || input.Account != row.AccountId || input.Active != row.Active)
            && await PendingAsync(invitation, ct))
            throw new InvalidData("Revogue o convite em Equipe antes de alterar e-mail, situação ou vínculo.");
        if (input.Account is Guid account && row?.AccountId != account &&
            !(await AvailableAccountsAsync(key, ct)).Any(item => item.Id == account))
            throw new InvalidData("Selecione um usuário ativo, disponível e vinculado à filial.");

        if (row is null)
        {
            var last = await Rows.MaxAsync(item => (ushort?)item.Number, ct) ?? 0;
            if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de fichas de funcionários.");
            row = new() { Id = key, CompanyId = access.CompanyId, BranchId = access.BranchId, Number = (ushort)(last + 1) };
            db.WorkshopEmployees.Add(row);
        }
        else row.Version++;
        var linkChanged = row.AccountId != input.Account;
        var statusChanged = row.Active != input.Active;
        row.Name = name;
        row.Job = job;
        row.Technician = input.Technician;
        var sellerChanged = input.Seller.HasValue && row.Seller != input.Seller.Value;
        if (input.Seller.HasValue) row.Seller = input.Seller.Value;
        row.City = city;
        row.Address = address;
        row.Phone = phone;
        row.AlternatePhone = alternate;
        row.Email = email;
        row.AccountId = input.Account;
        row.Active = input.Active;
        if (cpf is not null || input.RemoveCpf)
        {
            row.ProtectedCpf = cpf is null ? null : CpfProtection(key).Protect(cpf);
            row.CpfEnding = cpf?[^4..];
        }
        var commissionChanged = input.SetCommission && row.Commission != input.Commission;
        if (input.SetCommission) row.Commission = input.Commission;
        audit.Log(key, Event(id.HasValue ? "editar" : "criar"));
        if (linkChanged) audit.Log(key, Event(input.Account.HasValue ? "vincular" : "desvincular"));
        if (statusChanged) audit.Log(key, Event(input.Active ? "reativar" : "inativar"));
        if (commissionChanged || HasWorkshopFields && input.SetCommission) audit.Log(key, Event("comissao"));
        if (sellerChanged) audit.Log(key, Event("vendedor"));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException ex) when (ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit(); }
        return key;
    }

    private string Event(string action) => WorkshopEmployee.AuditAction(product.Slug, action);

    private IDataProtector CpfProtection(Guid id) => protection.CreateProtector(
        HasWorkshopFields ? "Tonni.Oficina.Funcionario.Cpf.v1" : "Tonni.AguaGas.Funcionario.Cpf.v1",
        access.CompanyId.ToString("D"), access.BranchId.ToString("D"), id.ToString("D"));

    private async Task LockAsync(CancellationToken ct)
    {
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)
            || !await DbScope.BranchAdministratorAsync(db, access.CompanyId, access.BranchId, access.User.Id, ct))
            throw new AccessDenied();
    }

    private async Task<bool> MayWriteCommissionAsync(CancellationToken ct)
    {
        var granted = await Members.Where(row => row.AccountId == access.User.Id && row.Active && row.Role == Roles.Administrator)
            .Select(row => row.Permissions).SingleOrDefaultAsync(ct);
        return granted?.Contains(Permission.Finance) == true;
    }

    private Task<bool> PendingAsync(Guid invitation, CancellationToken ct) => db.Invitations.AnyAsync(item => item.Id == invitation
        && item.CompanyId == access.CompanyId && item.BranchId == access.BranchId && item.Accepted == null
        && item.Revoked == null && item.Expires > DateTimeOffset.UtcNow, ct);

    private IQueryable<WorkshopEmployeeRow> Describe(IQueryable<WorkshopEmployee> rows)
    {
        var finance = MayReadCommission;
        var now = DateTimeOffset.UtcNow;
        return from row in rows
               join member in Members on row.AccountId equals (Guid?)member.AccountId into memberships
               from member in memberships.DefaultIfEmpty()
               join account in db.Accounts.AsNoTracking() on row.AccountId equals (Guid?)account.Id into accounts
               from account in accounts.DefaultIfEmpty()
               let pending = db.Invitations.Any(invite => invite.Id == row.InvitationId && invite.CompanyId == row.CompanyId
                   && invite.BranchId == row.BranchId && invite.Accepted == null && invite.Revoked == null && invite.Expires > now)
               select new WorkshopEmployeeRow(row.Id, row.Number, row.Name, row.Job, row.Technician, row.City, row.Address, row.Phone,
                   row.AlternatePhone, row.Email, row.CpfEnding, finance ? row.Commission : null, row.AccountId, member == null ? null : member.Id,
                   account == null ? null : account.Name, member == null ? pending ? "Convite pendente" : "Sem acesso"
                       : member.Active && account != null && account.Active ? "Vínculo ativo" : "Vínculo inativo",
                   pending, row.Active, row.Version, row.Seller);
    }

    public static async Task AttachAcceptedAsync(TonniDb db, AccessService audit, Invitation invite, Guid account, Guid[] branches, CancellationToken ct)
    {
        if (!WorkshopEmployee.Supports(db.ProductSlug) || branches.Length != 1) return;
        var row = await db.WorkshopEmployees.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.CompanyId == invite.CompanyId
            && item.BranchId == invite.BranchId && item.InvitationId == invite.Id, ct);
        if (row is null) return;
        if (row.AccountId.HasValue || !row.Active || row.Email != invite.Email) throw new ConcurrentEdit("A ficha do funcionário mudou.");
        row.AccountId = account;
        row.Version++;
        audit.Log(row.Id, WorkshopEmployee.AuditAction(db.ProductSlug, "vincular_convite"), company: invite.CompanyId, branch: invite.BranchId);
    }
}
