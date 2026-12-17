using System.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [SolarCompanyExportFact]
    public async Task ClimateSettingsSeparateConsultationFromPublicationAndCompanyChanges()
    {
        var product = Products.Find("climatizacao")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var manager = (await SignIn(db, "admin")).User.Id;
        var technician = (await SignIn(db, "tecnico")).User.Id;
        var company = new Company { Name = "Configurações fictícias" };
        var other = new Company { Name = "Configurações de outra empresa" };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = other.Id, Name = "Matriz independente", Headquarters = true };
        var managerLink = Link(matrix, manager, Roles.Administrator, Permission.Standard);
        db.AddRange(company, other, matrix, branch, outside, managerLink,
            Link(branch, manager, Roles.Administrator, Permission.Standard),
            Link(outside, manager, Roles.Administrator, Permission.Standard),
            Link(matrix, technician, Roles.Technician, [Permission.Operations, ClimatePermissions.SettingsReadOnly]),
            Link(branch, technician, Roles.Technician, [Permission.Operations, ClimatePermissions.SettingsDenied]));
        await db.SaveChangesAsync(ct);

        var administrator = await SignIn(db, "admin", company.Id, matrix.Id);
        var adminAudit = new AccessService(db, administrator);
        var adminWork = new WorkService(db, administrator, adminAudit, product);
        var docInput = new DocumentInput("Modelo fictício", "Relatório", "Cabeçalho", "Texto para {{cliente}}.", "Primeira revisão");
        var model = await new DocumentTemplates(db, administrator, adminAudit, product).SaveAsync(null, docInput, true, ct);
        await adminWork.ConfigureAsync(new([], "Documento fictício"), ct, 1);
        var verifier = new FileVerification(null, 0, requireScanner: false);
        var adminAppearance = new AppearanceService(db, administrator, adminAudit, product, verifier);
        await adminAppearance.SaveAsync(new("Marca fictícia", null, "#13586B", null), null, false, ct);

        var reader = await SignIn(db, "tecnico", company.Id, matrix.Id);
        var audit = new AccessService(db, reader);
        var work = new WorkService(db, reader, audit, product);
        var templates = new DocumentTemplates(db, reader, audit, product);
        var appearance = new AppearanceService(db, reader, audit, product, verifier);
        var fields = new WorkflowFields(work, reader, product);
        var transitions = new StageTransitions(work, reader, product);
        var approvals = new ApprovalPolicies(work, reader, product);
        var documents = new StageDocuments(db, work, templates, reader, audit, product);
        var identity = new ClimateCompanyIdentity(db, reader, audit, new(db, reader, audit), appearance);

        Assert.True(reader.CanReadSettings(product.Slug, companyOnly: true));
        Assert.False(reader.CanManageSettings(product.Slug));
        Assert.Equal(2, Assert.Single(await work.WorkflowVersionsAsync(ct)).Version);
        Assert.Equal(2, (await transitions.ReadAsync(ct)).Version);
        Assert.Equal(2, (await fields.ReadAsync(null, null, ct)).Version);
        Assert.Equal(2, (await approvals.ReadAsync(ct)).Version);
        Assert.Equal(2, (await documents.SettingsAsync(ct)).Version);
        Assert.Equal("Marca fictícia", (await identity.ReadAsync(ct)).Brand.Name);
        var revision = (await templates.GetAsync(model, 1, ct)).Revision!;
        Assert.NotEmpty(templates.PreviewPdf(new(revision.Name, revision.Heading, revision.Body)));
        await Assert.ThrowsAsync<AccessDenied>(() => work.RestoreSettingsAsync(1, 2, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => work.ConfigureAsync(new([], "Alteração bloqueada"), ct, 2));
        await Assert.ThrowsAsync<AccessDenied>(() => templates.SaveAsync(null, docInput, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => transitions.SetActiveAsync(product.Stages[0].Key, false, 2, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => fields.SetActiveAsync(Guid.NewGuid(), true, 2, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => approvals.SetActiveAsync(Guid.NewGuid(), true, 2, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => documents.ConfigureAsync("relatorio", null, 2, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => identity.SaveDataAsync(new("Alteração bloqueada", null, company.Version), ct));

        var blocked = await SignIn(db, "tecnico", company.Id, branch.Id);
        Assert.False(blocked.CanReadSettings(product.Slug));
        Assert.Throws<AccessDenied>(() => new AppearanceService(db, blocked, new(db, blocked), product, verifier).RequireViewer());
        Assert.Equal("Marca fictícia", (await new AppearanceService(db, blocked, new(db, blocked), product, verifier).ReadAsync(ct)).DisplayName);
        managerLink.Permissions = [.. Permission.Standard, ClimatePermissions.SettingsReadOnly];
        await db.SaveChangesAsync(ct);
        var branchAdministrator = await SignIn(db, "admin", company.Id, branch.Id);
        Assert.True(branchAdministrator.CanReadSettings(product.Slug, companyOnly: true));
        Assert.False(branchAdministrator.CanManageSettings(product.Slug));
        Assert.False(new CompanyService(db, branchAdministrator, new(db, branchAdministrator)).MayEditCompany);
        var separate = await SignIn(db, "admin", other.Id, outside.Id);
        Assert.True(separate.CanManageSettings(product.Slug, companyOnly: true));
        var separateTemplates = new DocumentTemplates(db, separate, new(db, separate), product);
        await Assert.ThrowsAsync<MissingRecord>(() => separateTemplates.GetAsync(model, 1, ct));
        await transaction.RollbackAsync(ct);

        static Membership Link(Branch unit, Guid actor, string role, string[] permissions) =>
            new() { CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = actor, Role = role, Permissions = permissions };
    }

    [SolarCompanyExportFact]
    public async Task ClimateTeamSeparatesDirectoryInvitationsAndRolePoliciesByBranch()
    {
        var product = Products.Find("climatizacao")!;
        var options = TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),
            Environment.GetEnvironmentVariable("TONNI_TEST_BILLING_DATABASE")!).Options;
        await using var db = new TonniDb((DbContextOptions<TonniDb>)options, product);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var owner = (await SignIn(db, "admin")).User.Id;
        var delegateAccount = (await SignIn(db, "tecnico")).User.Id;
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var company = new Company { Name = "Empresa fictícia " + stamp };
        var other = new Company { Name = "Empresa independente " + stamp };
        var matrix = new Branch { CompanyId = company.Id, Name = "Matriz fictícia", Headquarters = true };
        var branch = new Branch { CompanyId = company.Id, Name = "Filial fictícia" };
        var outside = new Branch { CompanyId = other.Id, Name = "Matriz de outra empresa", Headquarters = true };
        var employee = new Account { Issuer = "teste-clima-equipe", Subject = stamp, Name = "Técnico fictício " + stamp,
            Email = $"equipe-{stamp}@example.invalid" };
        var delegated = Link(matrix, delegateAccount, Roles.Technician, [Permission.Operations, ClimatePermissions.TeamCustom, ClimatePermissions.TeamRead]);
        var target = Link(matrix, employee.Id, Roles.Technician, [Permission.Operations]);
        var ownerMatrix = Link(matrix, owner, Roles.Administrator, Permission.Standard);
        var ownerOutside = Link(outside, owner, Roles.Administrator, Permission.Standard);
        db.AddRange(company, other, matrix, branch, outside, employee, delegated, target, ownerMatrix, ownerOutside,
            Link(branch, owner, Roles.Administrator, Permission.Standard),
            Link(branch, delegateAccount, Roles.Administrator, [Permission.Operations, ClimatePermissions.TeamCustom, ClimatePermissions.TeamRead]),
            Link(outside, employee.Id, Roles.Technician, [Permission.Operations]));
        await db.SaveChangesAsync(ct);
        var keys = new EphemeralDataProtectionProvider();
        var full = await ForAsync("admin", matrix);
        var draft = new TeamAccessModelInput(matrix.Id, "Técnico aprovado", null, Roles.Technician, [Permission.Operations, Permission.Reports]);
        await Assert.ThrowsAsync<InvalidData>(() => full.SaveAccessModelAsync(null, draft with
        {
            Permissions = [ClimatePermissions.TeamCustom, ClimatePermissions.TeamRoles]
        }, ct));
        var technicianModel = await full.SaveAccessModelAsync(null, draft, ct);
        var administratorModel = await full.SaveAccessModelAsync(null, draft with { Name = "Administrador aprovado", Role = Roles.Administrator }, ct);
        var protectedInvite = await full.InviteAsync(new($"gestor-{stamp}@example.invalid", Roles.Administrator, Permission.Standard,
            [matrix.Id], Operation: Guid.NewGuid()), "http://localhost/climatizacao/ativar", ct);
        var invitation = new TeamInviteInput($"convite-{stamp}@example.invalid", Roles.Technician, null, [matrix.Id], Operation: Guid.NewGuid());

        var read = await ForAsync("tecnico", matrix);
        Assert.Single(read.Units());
        Assert.Equal(target.Id, Assert.Single(await read.MembersAsync(matrix.Id, employee.Email, null, null, 0, 25, ct)).Id);
        Assert.Equal(technicianModel, (await read.AccessModelAsync(technicianModel, ct)).Id);
        Assert.Single(await read.InvitesAsync(matrix.Id, null, "Pendente", 0, 25, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => read.MembersAsync(branch.Id, null, null, null, 0, 25, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => read.InviteAsync(invitation, "http://localhost/climatizacao/ativar", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => read.RevokeAsync(protectedInvite, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => read.UpdateMemberAsync(target.Id, new(null, null, false, target.Version, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => read.SaveAccessModelAsync(null, draft with { Name = "Proibido" }, ct));

        await SetDelegateAsync(ClimatePermissions.TeamManage);
        var users = await ForAsync("tecnico", matrix);
        var available = await users.AccessModelOptionsAsync(matrix.Id, ct);
        Assert.Contains(available, row => row.Id == technicianModel);
        Assert.DoesNotContain(available, row => row.Id == administratorModel);
        await Assert.ThrowsAsync<AccessDenied>(() => users.InviteAsync(invitation with { Role = Roles.Administrator }, "http://localhost/climatizacao/ativar", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.InviteAsync(invitation with { Permissions = [Permission.Finance] }, "http://localhost/climatizacao/ativar", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.InviteAsync(invitation with { Model = new(administratorModel, 1) }, "http://localhost/climatizacao/ativar", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.InviteAsync(invitation with { Branches = [branch.Id] }, "http://localhost/climatizacao/ativar", ct));
        var pending = await users.InviteAsync(invitation, "http://localhost/climatizacao/ativar", ct);
        var snapshot = await db.Invitations.AsNoTracking().SingleAsync(row => row.Id == pending, ct);
        Assert.Equal(new[] { Permission.Clients, Permission.Operations, Permission.Reports }.Order(), snapshot.Permissions.Order());
        Assert.Equal(pending, await users.InviteAsync(invitation, "http://localhost/climatizacao/ativar", ct));
        await users.RevokeAsync(pending, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => users.RevokeAsync(protectedInvite, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.UpdateMemberAsync(ownerMatrix.Id, new(null, null, false, 1, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.UpdateMemberAsync(target.Id, new(Roles.Administrator, null, true, 1, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Finance], true, 1, null), ct));
        await users.UpdateMemberAsync(target.Id, new(null, null, false, 1, null), ct);
        Assert.False((await users.MemberAsync(target.Id, ct)).Active);
        await users.UpdateMemberAsync(target.Id, new(null, null, true, 2, null, Model: new(technicianModel, 1)), ct);
        Assert.Equal(new[] { Permission.Operations, Permission.Reports }.Order(), (await users.MemberAsync(target.Id, ct)).Permissions.Order());
        await Assert.ThrowsAsync<AccessDenied>(() => users.SaveAccessModelAsync(null, draft with { Name = "Proibido" }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => users.SaveProfileAsync(matrix.Id, Roles.Technician, new([], 0, null), ct));

        await SetDelegateAsync(ClimatePermissions.TeamRoles);
        var roles = await ForAsync("tecnico", matrix);
        var editing = await roles.SaveAccessModelAsync(technicianModel, draft with { Version = 1, Description = "Revisão de acesso" }, ct);
        Assert.Equal(2, (await roles.AccessModelAsync(editing, ct)).Version);
        await roles.SaveProfileAsync(matrix.Id, Roles.Technician, new([Permission.Operations], 0, null), ct);
        await Assert.ThrowsAsync<AccessDenied>(() => roles.UpdateMemberAsync(target.Id, new(null, null, false, 3, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => roles.InviteAsync(invitation with { Operation = Guid.NewGuid() }, "http://localhost/climatizacao/ativar", ct));
        // O vínculo de gestão foi revogado depois de a sessão anterior carregar suas permissões.
        await Assert.ThrowsAsync<AccessDenied>(() => users.UpdateMemberAsync(target.Id, new(null, null, false, 3, null), ct));

        var anotherCompany = await ForAsync("admin", outside);
        await Assert.ThrowsAsync<MissingRecord>(() => anotherCompany.MemberAsync(target.Id, ct));
        await tx.RollbackAsync(ct);

        static Membership Link(Branch unit, Guid account, string role, string[] permissions) => new()
        {
            CompanyId = unit.CompanyId, BranchId = unit.Id, AccountId = account, Role = role, Permissions = permissions
        };

        async Task<TeamAdministration> ForAsync(string login, Branch unit)
        {
            var actor = await SignIn(db, login, unit.CompanyId, unit.Id);
            return new(db, actor, new(db, actor), product, keys);
        }

        async Task SetDelegateAsync(string action)
        {
            delegated.Role = Roles.Administrator;
            delegated.Permissions = [Permission.Operations, ClimatePermissions.TeamCustom, ClimatePermissions.TeamRead, action];
            await db.SaveChangesAsync(ct);
        }
    }

    [Fact]
    public async Task ClimateAgendaConsultationAndManagementAreScopedIndependentlyFromOrders()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var company = tech.CompanyId;
        var branch = tech.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var original = Services(admin);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var day = ClimatePortal.Today.AddDays(71);
        var input = new ClimateVisitInput(Guid.NewGuid(), null, fixture.Client, fixture.Assets[0], null, tech.User.Id,
            "Preventiva", day, new(9, 15), 30, null);
        var visit = await original.Agenda.SaveAsync(null, input, ct);
        var appointment = await original.Agenda.GetAsync(visit, ct);
        var joint = await original.Groups.SaveAsync(null, new(Guid.NewGuid(), fixture.Client, fixture.Place, tech.User.Id,
            day.AddDays(1), new(9, 15), 30, [], [fixture.Assets[1]], null), ct);

        var technician = await SetPermissions("tecnico", [Permission.Operations, ClimatePermissions.OrdersCustom, ClimatePermissions.AgendaReadOnly]);
        var reader = Services(technician);
        Assert.False((await reader.Agenda.GetAsync(visit, ct)).CanOpenOrder);
        Assert.Single(await reader.Agenda.WeekAsync(day, day, null, null, null, ct));
        Assert.False(Assert.Single((await reader.Groups.DetailAsync(joint, ct)).Members).CanOpenOrder);
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Work.GetAsync(appointment.Visit.OrderId, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Groups.DownloadAsync(joint, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Agenda.CancelAsync(visit, appointment.Visit.Version, ct));

        var noAgenda = await SetPermissions("admin", [Permission.Operations, ClimatePermissions.AgendaDenied]);
        var blocked = Services(noAgenda);
        var stillVisible = await blocked.Work.GetAsync(appointment.Visit.OrderId, false, ct);
        Assert.False(await blocked.Agenda.CanBookAsync(stillVisible.Order, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => blocked.Agenda.GetAsync(visit, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => blocked.Groups.DetailAsync(joint, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => blocked.Agenda.SaveAsync(null, input, ct));

        var readOnlyAdmin = await SetPermissions("admin", [Permission.Operations, ClimatePermissions.AgendaReadOnly]);
        var consultation = Services(readOnlyAdmin);
        Assert.True((await consultation.Agenda.GetAsync(visit, ct)).CanOpenOrder);
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.Agenda.SaveAsync(visit, input with { Version = appointment.Visit.Version }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.Groups.CancelAsync(joint, 1, ct));

        var agendaOnly = await SetPermissions("admin", [Permission.Operations, ClimatePermissions.AgendaManage,
            ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead]);
        var lackingOrderEdit = Services(agendaOnly);
        Assert.True((await lackingOrderEdit.Agenda.GetAsync(visit, ct)).CanOpenOrder);
        await Assert.ThrowsAsync<AccessDenied>(() => lackingOrderEdit.Agenda.SaveAsync(visit, input with { Version = appointment.Visit.Version }, ct));

        var manager = Services(await SetPermissions("admin", [Permission.Operations, ClimatePermissions.AgendaManage]));
        await manager.Agenda.SaveAsync(visit, input with { Version = appointment.Visit.Version, Time = new(10, 45) }, ct);
        var moved = await manager.Agenda.GetAsync(visit, ct);
        Assert.Equal(new TimeOnly(10, 45), ClimateAgenda.LocalTime(moved.Visit.Starts));
        await manager.Agenda.CancelAsync(visit, moved.Visit.Version, ct);
        Assert.NotNull((await manager.Agenda.GetAsync(visit, ct)).Visit.Cancelled);
        await tx.RollbackAsync(ct);

        async Task<Access> SetPermissions(string login, string[] permissions)
        {
            var actor = await SignIn(db, login, company, branch);
            var membership = await db.Memberships.SingleAsync(row => row.AccountId == actor.User.Id && row.BranchId == branch, ct);
            membership.Permissions = permissions;
            await db.SaveChangesAsync(ct);
            return await SignIn(db, login, company, branch);
        }

        (WorkService Work, ClimateAgenda Agenda, ClimateServiceVisits Groups) Services(Access actor)
        {
            var audit = new AccessService(db, actor);
            var work = new WorkService(db, actor, audit, product);
            var plans = new ClimatePlans(db, actor, audit, work, product);
            var agenda = new ClimateAgenda(db, actor, audit, work, plans);
            var files = new FileVerification(null, 0, requireScanner: false);
            return (work, agenda, new(db, actor, audit, product, work, plans, agenda, new(db, actor, audit, product, work, files), files));
        }
    }

    [Fact]
    public async Task ClimateOrdersSeparateCreationAssignmentEditingRetentionAndFieldExecution()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var tech = await SignIn(db, "tecnico");
        var branch = tech.BranchId;
        var company = tech.CompanyId;
        var admin = await SignIn(db, "admin", company, branch);
        var team = new TeamAdministration(db, admin, new(db, admin), product, new EphemeralDataProtectionProvider());
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var due = ClimatePortal.Today.AddDays(2);
        var input = new NewWork("Ordem fictícia " + fixture.Unique, fixture.Client, null, due);
        var created = await Work(admin).CreateAsync(input, ct);
        var original = (await Work(admin).GetAsync(created, false, ct)).Order;

        var role = new TeamAccessModelInput(branch, "Modelo ordens " + fixture.Unique, null, Roles.Technician,
            [Permission.Operations, ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersEdit]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null, role, ct));
        var readOnly = await team.SaveAccessModelAsync(null,
            role with { Permissions = [Permission.Operations, ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead] }, ct);
        var techMembership = await db.Memberships.AsNoTracking().SingleAsync(row => row.AccountId == tech.User.Id && row.BranchId == branch, ct);
        await team.UpdateMemberAsync(techMembership.Id, new(Roles.Technician, [], true, techMembership.Version, null, Model: new(readOnly, 1)), ct);

        var assignment = await AdminWith(ClimatePermissions.OrdersAssign);
        await Assert.ThrowsAsync<AccessDenied>(() => assignment.CreateAsync(input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => assignment.EditAsync(created, new("Outra descrição", fixture.Client, null, due, original.Version), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => assignment.SetArchivedAsync(created, true, original.Version, ct));
        await assignment.AssignClimateOrderAsync(created, new(tech.User.Id, original.Version), ct);
        var assigned = (await assignment.GetAsync(created, false, ct)).Order;
        Assert.Equal(tech.User.Id, assigned.AssignedId);
        Assert.Equal(original.Title, assigned.Title);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => assignment.AssignClimateOrderAsync(created, new(null, original.Version), ct));

        var reader = Work(await SignIn(db, "tecnico", company, branch));
        Assert.False((await reader.GetAsync(created, false, ct)).CanAdvance);
        await Assert.ThrowsAsync<AccessDenied>(() => reader.AdvanceAsync(created,
            new(Guid.NewGuid(), assigned.Version, "ordens", []), true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.FieldQueueAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.AssignClimateOrderAsync(created, new(null, assigned.Version), ct));

        var editor = await AdminWith(ClimatePermissions.OrdersEdit);
        await Assert.ThrowsAsync<AccessDenied>(() => editor.EditAsync(created,
            new("Tentativa de desatribuição", fixture.Client, null, due, assigned.Version), ct));
        await editor.EditAsync(created, new("Assunto revisado " + fixture.Unique, fixture.Client, tech.User.Id, due, assigned.Version), ct);
        var revised = (await editor.GetAsync(created, false, ct)).Order;
        Assert.Equal(tech.User.Id, revised.AssignedId);

        var archive = await AdminWith(ClimatePermissions.OrdersArchive);
        await archive.SetArchivedAsync(created, true, revised.Version, ct);
        var archived = (await archive.GetAsync(created, false, ct)).Order;
        Assert.True(archived.Archived);
        await archive.SetArchivedAsync(created, false, archived.Version, ct);
        Assert.False((await archive.GetAsync(created, false, ct)).Order.Archived);

        var creator = await AdminWith(ClimatePermissions.OrdersCreate);
        await Assert.ThrowsAsync<AccessDenied>(() => creator.CreateAsync(input with { Assigned = tech.User.Id }, ct));
        Assert.NotEqual(Guid.Empty, await creator.CreateAsync(input, ct));

        var blocked = await AdminWith(null);
        await Assert.ThrowsAsync<AccessDenied>(() => blocked.GetAsync(created, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => blocked.ListAsync(null, 0, 10, ct));
        await tx.RollbackAsync(ct);

        WorkService Work(Access actor) => new(db, actor, new(db, actor), product);

        async Task<WorkService> AdminWith(string? action)
        {
            var session = await SignIn(db, "admin", company, branch);
            var member = await db.Memberships.SingleAsync(row => row.AccountId == session.User.Id && row.BranchId == branch, ct);
            member.Permissions = action is null
                ? [Permission.Operations, ClimatePermissions.OrdersCustom]
                : [Permission.Operations, ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead, action];
            await db.SaveChangesAsync(ct);
            return Work(await SignIn(db, "admin", company, branch));
        }
    }

    [Fact]
    public async Task ClimateAssetLevelsApplyToTheMemberWithoutChangingOtherOperations()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var company = technician.CompanyId;
        var branch = technician.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var adminAudit = new AccessService(db, admin);
        var team = new TeamAdministration(db, admin, adminAudit, product, new EphemeralDataProtectionProvider());
        var target = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == technician.User.Id, ct);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var asset = fixture.Assets[0];
        var input = new TeamAccessModelInput(branch, "Consulta " + fixture.Unique, "", Roles.Technician,
            [Permission.Operations, Permission.Clients, ClimatePermissions.AssetsReadOnly]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            input with { Permissions = [Permission.Operations, ClimatePermissions.AssetsReadOnly, ClimatePermissions.AssetsDenied] }, ct));
        var model = await team.SaveAccessModelAsync(null, input, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [], true, target.Version, null, Model: new(model, 1)), ct);

        var read = await SignIn(db, "tecnico", company, branch);
        var readerAudit = new AccessService(db, read);
        var assets = new ClimateAssets(db, read, readerAudit, product);
        var detail = await assets.GetAsync(ClimateAssets.EquipmentPath, asset, ct);
        Assert.NotEmpty((await assets.EquipmentPdfAsync(asset, ct)).Content);
        await Assert.ThrowsAsync<AccessDenied>(() => assets.SaveAsync(ClimateAssets.EquipmentPath, asset, detail.Form, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => assets.SetActiveAsync(ClimateAssets.EquipmentPath, asset, false, detail.Form.Version, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => new CatalogService(db, read, readerAudit, product).SetActiveAsync(asset, false, detail.Form.Version, ct));
        Assert.True(read.Unit.Can(Permission.Operations));
        Assert.True(read.Unit.Can(Permission.Clients));

        await SignIn(db, "admin", company, branch);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Operations, Permission.Clients], true, 0, null), legacy: true, ct);
        var kept = await team.MemberAsync(target.Id, ct);
        Assert.Contains(ClimatePermissions.AssetsReadOnly, kept.Permissions);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Operations, Permission.Clients, ClimatePermissions.AssetsDenied],
            true, kept.Version, null), ct);
        var blocked = await SignIn(db, "tecnico", company, branch);
        var audit = new AccessService(db, blocked);
        var hidden = new ClimateAssets(db, blocked, audit, product);
        await Assert.ThrowsAsync<AccessDenied>(() => hidden.GetAsync(ClimateAssets.EquipmentPath, asset, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => hidden.EquipmentPdfAsync(asset, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => new CatalogService(db, blocked, audit, product).GetAsync(asset, ct));
        await new WorkService(db, blocked, audit, product).ListAsync(null, 0, 1, ct);
        Assert.False(ClimatePermissions.CanManageAssets(blocked.Unit));

        await SignIn(db, "admin", company, branch);
        var updated = await team.MemberAsync(target.Id, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Operations, ClimatePermissions.AssetsDefault],
            true, updated.Version, null), ct);
        var normal = await SignIn(db, "tecnico", company, branch);
        Assert.True(ClimatePermissions.CanManageAssets(normal.Unit));
        Assert.DoesNotContain(ClimatePermissions.AssetsDefault, normal.Unit.Permissions);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateIoTPermissionsSeparateMonitoringPairingAndDecommissioning()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var company = technician.CompanyId;
        var branch = technician.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var team = new TeamAdministration(db, admin, audit, product, protection);
        var target = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == technician.User.Id, ct);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var equipment = await new ClimateAssets(db, admin, audit, product).GetAsync("equipamentos", fixture.Assets[0], ct);
        var manager = Services(admin);
        var sensorInput = new ClimateSensorInput { Room = equipment.Form.ParentId!.Value, Equipment = equipment.Id, Name = "Sensor " + fixture.Unique,
            Connection = ClimateMonitoring.Manual, Minimum = 2, Maximum = 8, SampleMinutes = 1 };
        var local = await manager.Monitoring.SaveSensorAsync(null, sensorInput, ct);
        var external = await manager.Monitoring.SaveSensorAsync(null, sensorInput with
        {
            Name = "Controlador " + fixture.Unique, Connection = ClimateMonitoring.Controller, Hardware = "QA-" + fixture.Unique
        }, ct);
        var board = await manager.Monitoring.SaveBoardAsync(null, new(external, "Controlador fictício", fixture.Unique, true, 0), ct);
        var sitrad = await manager.Sitrad.SaveAsync(null,
            new("Conexão " + fixture.Unique, fixture.Client, "https://sitrad.example.invalid:8002", "leitor-ficticio", "senha de teste", null), ct);
        var rule = new ClimateAlarmRuleInput { Sensor = local, Name = "Limite fictício", Minimum = 2, Maximum = 8, DelayMinutes = 0 };
        await manager.Monitoring.SaveRuleAsync(null, rule, ct);
        var reading = new ClimateReadingInput(Guid.NewGuid(), 12, DateTimeOffset.UtcNow.AddMinutes(-5));
        await manager.Monitoring.RecordLocalAsync(local, reading, ct);
        var alarm = Assert.Single((await manager.Monitoring.ListAlarmsAsync(local, null, null, null, 1, ct)).Rows);
        var profile = new TeamAccessModelInput(branch, "Consulta de IoT " + fixture.Unique, "", Roles.Technician,
            [Permission.Operations, ClimatePermissions.IoTCustom, ClimatePermissions.ModulesRead, ClimatePermissions.AlarmsRead]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            profile with { Permissions = [Permission.Operations, ClimatePermissions.IoTCustom, ClimatePermissions.ModulesPair] }, ct));
        var model = await team.SaveAccessModelAsync(null, profile, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [], true, target.Version, null, Model: new(model, 1)), ct);

        var reader = Services(await SignIn(db, "tecnico", company, branch));
        Assert.Equal(board, (await reader.Monitoring.ReadBoardAsync(board, ct)).Id);
        var connection = (await reader.Sitrad.ReadAsync(sitrad, ct)).Connection;
        Assert.Equal("", connection.Server);
        Assert.Equal("", connection.Username);
        Assert.Null(connection.CertificateSha256);
        Assert.Equal(alarm.Alarm.Id, (await reader.Monitoring.ReadAlarmAsync(alarm.Alarm.Id, ct)).Alarm.Id);
        Assert.Single(await reader.Monitoring.RulesAsync(local, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Monitoring.ReadSensorAsync(local, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Monitoring.SaveSensorAsync(null, sensorInput, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Monitoring.ChangeBoardKeyAsync(board, 1, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Sitrad.ChangeKeyAsync(sitrad, 1, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Monitoring.AcknowledgeAsync(alarm.Alarm.Id, alarm.Alarm.Version, null, ct));

        var provisioner = Services(await ApplyAdmin([ClimatePermissions.ModulesRead, ClimatePermissions.ModulesPair]));
        var key = Assert.IsType<string>(await provisioner.Monitoring.ChangeBoardKeyAsync(board, 1, true, ct));
        var sitradKey = Assert.IsType<string>(await provisioner.Sitrad.ChangeKeyAsync(sitrad, 1, true, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => provisioner.Monitoring.SaveBoardAsync(board, new(external, "Revisão", fixture.Unique, true, 2), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => provisioner.Monitoring.ChangeBoardKeyAsync(board, 2, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => provisioner.Monitoring.AcknowledgeAsync(alarm.Alarm.Id, alarm.Alarm.Version, null, ct));

        var ruleManager = Services(await ApplyAdmin([ClimatePermissions.AlarmsRead, ClimatePermissions.AlarmsManage,
            ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead]));
        await Assert.ThrowsAsync<AccessDenied>(() => ruleManager.Monitoring.OpenOrderAsync(alarm.Alarm.Id, alarm.Alarm.Version, technician.User.Id, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => ruleManager.Monitoring.SaveRuleAsync(null,
            rule with { AutomaticOrder = true, Assignee = technician.User.Id }, ct));
        await ruleManager.Monitoring.AcknowledgeAsync(alarm.Alarm.Id, alarm.Alarm.Version, "Revisão fictícia", ct);
        Assert.NotNull((await ruleManager.Monitoring.ReadAlarmAsync(alarm.Alarm.Id, ct)).Alarm.Acknowledged);

        var telemetryActor = await ApplyAdmin([]);
        var telemetry = Services(telemetryActor);
        var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
        var receipt = await telemetry.Monitoring.ReceiveGatewayAsync(external, company, branch, admin.User.Id, "QA-" + fixture.Unique,
            reading with { Operation = Guid.NewGuid() }, ct, credential: digest, registeredBoard: true);
        Assert.True(receipt.Evaluated);
        var connectionDigest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sitradKey));
        Assert.Equal("leitor-ficticio", (await telemetry.Sitrad.CollectorConfigurationAsync(sitrad, connectionDigest, ct)).Username);
        await Assert.ThrowsAsync<AccessDenied>(() => telemetry.Monitoring.ReadBoardAsync(board, ct));

        var retire = Services(await ApplyAdmin([ClimatePermissions.ModulesRead, ClimatePermissions.DevicesRead, ClimatePermissions.DevicesRetire]));
        await Assert.ThrowsAsync<AccessDenied>(() => retire.Monitoring.SaveSensorAsync(local, sensorInput with { Version = 1 }, ct));
        await retire.Monitoring.SetSensorActiveAsync(local, false, 1, ct);
        await retire.Monitoring.SetBoardActiveAsync(board, false, 2, ct);
        await retire.Sitrad.SetActiveAsync(sitrad, false, 2, ct);
        Assert.False((await retire.Monitoring.ReadSensorAsync(local, ct)).Sensor.Active);
        Assert.False((await retire.Monitoring.ReadBoardAsync(board, ct)).HasKey);
        Assert.False((await retire.Sitrad.ReadAsync(sitrad, ct)).Connection.HasCollector);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => retire.Monitoring.SetBoardActiveAsync(board, true, 2, ct));
        await Assert.ThrowsAsync<ClimateGatewayKeyRejected>(() => retire.Sitrad.CollectorConfigurationAsync(sitrad, connectionDigest, ct));
        await tx.RollbackAsync(ct);

        async Task<Access> ApplyAdmin(string[] actions)
        {
            var actor = await SignIn(db, "admin", company, branch);
            var membership = await db.Memberships.SingleAsync(row => row.AccountId == actor.User.Id && row.BranchId == branch, ct);
            membership.Permissions = [Permission.Operations, ClimatePermissions.IoTCustom, .. actions];
            await db.SaveChangesAsync(ct);
            return await SignIn(db, "admin", company, branch);
        }

        (ClimateMonitoring Monitoring, ClimateSitradConnections Sitrad) Services(Access actor)
        {
            var logger = new AccessService(db, actor);
            return (new(db, actor, logger, new(db, actor, logger, product), product), new(db, actor, logger, protection));
        }
    }

    [Fact]
    public async Task ClimateStockLevelsSeparateReadingWithdrawalsAndFieldConsumption()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var company = technician.CompanyId;
        var branch = technician.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var audit = new AccessService(db, admin);
        var team = new TeamAdministration(db, admin, audit, product, new EphemeralDataProtectionProvider());
        var member = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == technician.User.Id, ct);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var inventory = new ClimateInventory(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var input = new ClimatePartInput(Guid.NewGuid(), "Filtro fictício " + fixture.Unique, "Depósito", "un",
            null, fixture.Client, null, 4m, Opening: 7);
        var part = await inventory.SaveAsync(null, input, ct);
        var original = await inventory.GetAsync(part, ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var day = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var order = await work.CreateAsync(new("Ordem de estoque " + fixture.Unique, fixture.Client, technician.User.Id, today, fixture.Assets[0]), ct);
        foreach (var stage in product.Stages.TakeWhile(stage => stage.Key != "ordens"))
        {
            var view = await work.GetAsync(order, false, ct);
            var fields = stage.Key switch
            {
                "contratos" => new Dictionary<string, string?> { ["contrato"] = "Avulso", ["frequencia"] = "0" },
                "pmoc" => new Dictionary<string, string?> { ["responsavel"] = "Equipe", ["atividade"] = "Inspeção", ["revisao"] = day },
                "agenda" => new Dictionary<string, string?> { ["visita"] = day, ["janela"] = "Manhã" },
                _ => []
            };
            await work.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, stage.Key, fields), false, ct);
        }

        var basePermissions = new[] { Permission.Operations, Permission.Clients };
        var profile = new TeamAccessModelInput(branch, "Consulta de estoque " + fixture.Unique, "", Roles.Technician,
            [.. basePermissions, ClimatePermissions.StockReadOnly]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            profile with { Permissions = [.. basePermissions, ClimatePermissions.StockReadOnly, ClimatePermissions.StockWithdrawal] }, ct));
        var model = await team.SaveAccessModelAsync(null, profile, ct);
        await team.UpdateMemberAsync(member.Id, new(Roles.Technician, [], true, member.Version, null, Model: new(model, 1)), ct);

        var reader = Services(await SignIn(db, "tecnico", company, branch));
        Assert.Equal(7m, (await reader.Inventory.GetAsync(part, ct)).Balance);
        Assert.Null((await reader.Inventory.GetAsync(part, ct)).UnitCost);
        Assert.Single(await reader.Inventory.HistoryAsync(part, null, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Inventory.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Inventory.MoveAsync(part,
            new(Guid.NewGuid(), ClimateInventory.ManualWithdrawal, 1, "Uso fictício", original.Version), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Inventory.WithdrawalOptionsAsync(fixture.Client, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Inventory.PreviewAsync(order, $"{original.Code}: 2", ct));
        var queued = Assert.Single(await reader.Work.FieldQueueAsync(ct), row => row.Order.Id == order);
        Assert.DoesNotContain(queued.Next!.Fields, field => field.Key == ClimateInventory.UsageField);
        var execution = new WorkAction(Guid.NewGuid(), queued.Order.Version, "ordens",
            new() { ["servico"] = "Troca de filtro", ["temperatura"] = "21", [ClimateInventory.UsageField] = $"{original.Code}: 2" });
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Work.AdvanceAsync(order, execution, false, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Work.AdvanceAsync(order, execution, true, ct));
        Assert.Equal(queued.Order.Version, (await reader.Work.GetAsync(order, false, ct)).Order.Version);

        var withdrawal = await ApplyMode(ClimatePermissions.StockWithdrawal);
        var movement = new ClimateCustomerWithdrawalInput(Guid.NewGuid(), part, original.Location, 1, null, "Uso de balcão", original.Version);
        Assert.Equal(part, Assert.Single((await withdrawal.Inventory.WithdrawalOptionsAsync(fixture.Client, ct)).Parts).Id);
        await Assert.ThrowsAsync<AccessDenied>(() => withdrawal.Inventory.WithdrawAsync(fixture.Client, movement with { UnitCost = 5 }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => withdrawal.Inventory.MoveAsync(part,
            new(Guid.NewGuid(), "Entrada", 1, "Reposição fictícia", original.Version), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => withdrawal.Inventory.SetActiveAsync(part, false, original.Version, ct));
        var decreased = await withdrawal.Inventory.WithdrawAsync(fixture.Client, movement, ct);
        Assert.Equal(decreased, await withdrawal.Inventory.WithdrawAsync(fixture.Client, movement, ct));
        Assert.Equal(6m, (await withdrawal.Inventory.GetAsync(part, ct)).Balance);
        Assert.True(Assert.Single(await withdrawal.Inventory.PreviewAsync(order, $"{original.Code}: 2", ct)).Available);
        Assert.Contains(Assert.Single(await withdrawal.Work.FieldQueueAsync(ct), row => row.Order.Id == order).Next!.Fields,
            field => field.Key == ClimateInventory.UsageField);
        await withdrawal.Work.AdvanceAsync(order, execution, true, ct);
        Assert.True((await withdrawal.Work.AdvanceAsync(order, execution, true, ct)).Repeated);
        Assert.Equal(4m, (await withdrawal.Inventory.GetAsync(part, ct)).Balance);
        Assert.Equal(-2m, Assert.Single(await withdrawal.Inventory.HistoryAsync(part, order, 1, ct)).Quantity);

        var denied = await ApplyMode(ClimatePermissions.StockDenied);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Inventory.GetAsync(part, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Inventory.HistoryAsync(part, order, 1, ct));
        Assert.Equal("historico", (await denied.Work.GetAsync(order, false, ct)).Next?.Key);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Parts.OptionsAsync(order, null, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Parts.OpenAsync(order,
            new(Guid.NewGuid(), part, null, 1, null, "Pendência fictícia"), ct));
        var untracked = await denied.Parts.OpenAsync(order, new(Guid.NewGuid(), null, "Peça externa", 1, "un", "Pendência fictícia"), ct);
        Assert.Equal(untracked, Assert.Single((await denied.Parts.ReadAsync(order, 1, ct)).Rows).Id);
        await tx.RollbackAsync(ct);

        async Task<(ClimateInventory Inventory, WorkService Work, ClimateOrderParts Parts)> ApplyMode(string mode)
        {
            await SignIn(db, "admin", company, branch);
            var current = await team.MemberAsync(member.Id, ct);
            await team.UpdateMemberAsync(member.Id, new(Roles.Technician, [.. basePermissions, mode], true, current.Version, null), ct);
            return Services(await SignIn(db, "tecnico", company, branch));
        }

        (ClimateInventory Inventory, WorkService Work, ClimateOrderParts Parts) Services(Access actor)
        {
            var logger = new AccessService(db, actor);
            var stock = new ClimateInventory(db, actor, logger, product);
            var orders = new WorkService(db, actor, logger, product);
            return (stock, orders, new(db, actor, logger, orders, product, stock));
        }
    }

    [Fact]
    public async Task ClimateQuoteLevelsSeparateReadingSharingAndAutomaticConversion()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var company = technician.CompanyId;
        var branch = technician.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var audit = new AccessService(db, admin);
        var protection = new EphemeralDataProtectionProvider();
        var team = new TeamAdministration(db, admin, audit, product, protection);
        var target = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == technician.User.Id, ct);
        var fixture = await PrepareJointVisitAsync(db, product, admin, ct);
        var manager = Services(admin);
        var lead = await manager.Commercial.SaveOpportunityAsync(null,
            new(Guid.NewGuid(), fixture.Client, "Oportunidade " + fixture.Unique, "Manutenção fictícia", null, null, "Normal", null, null), ct);
        var today = ClimatePortal.Today;
        var input = new ClimateQuoteInput(Guid.NewGuid(), fixture.Client, lead, fixture.Assets[0], "Orçamento " + fixture.Unique,
            "Manutenção de demonstração", [new("Serviço", "Visita", 1, 135)], 0, 0, today.AddDays(12), "Pix",
            null, null, null, ClimateCommercial.WorkOrderDestination, today.AddDays(3), null, true, PlaceId: fixture.Place);
        var quote = await manager.Commercial.SaveQuoteAsync(null, input, ct);
        await manager.Commercial.DecideAsync(quote, new(1, ClimateCommercial.Presented, null), ct);
        var presentation = new ClimatePortalInput(Guid.NewGuid(), fixture.Client, fixture.Place, ClimatePortal.QuoteOrigin, quote, today.AddDays(7));
        var link = (await manager.Portal.SaveAsync(null, presentation, ct))!;
        var basePermissions = new[] { Permission.Operations, Permission.Finance, Permission.Clients };
        var profile = new TeamAccessModelInput(branch, "Consulta comercial " + fixture.Unique, "", Roles.Technician,
            [.. basePermissions, ClimatePermissions.QuotesReadOnly]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            profile with { Permissions = [.. basePermissions, ClimatePermissions.QuotesReadOnly, ClimatePermissions.QuotesDenied] }, ct));
        var model = await team.SaveAccessModelAsync(null, profile, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [], true, target.Version, null, Model: new(model, 1)), ct);

        var reader = Services(await SignIn(db, "tecnico", company, branch));
        Assert.Equal(quote, Assert.Single((await reader.Commercial.QuotesAsync(new(input.Title), null, ct)).Rows).Id);
        var detail = await reader.Commercial.QuoteAsync(quote, ct);
        Assert.Equal(135m, detail.Record.Total);
        Assert.Null(detail.OpportunityCode);
        Assert.NotEmpty((await reader.Commercial.QuotePdfAsync(quote, ct)).Content);
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Commercial.SaveQuoteAsync(null, input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Commercial.QuotePartsAsync(ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Commercial.DecideAsync(quote, new(2, ClimateCommercial.Approved, "Aceite fictício"), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Commercial.ConvertAsync(quote, new(Guid.NewGuid(), 2, today, null, 0, null), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reader.Payments.SettingsAsync(ct));

        var readAdmin = Services(await ApplyAdmin([.. basePermissions, ClimatePermissions.QuotesReadOnly]));
        Assert.Equal(quote, (await readAdmin.Portal.ReadAsync(link.Id, ct)).QuoteId);
        Assert.DoesNotContain(await readAdmin.Portal.DocumentsAsync(fixture.Client, fixture.Place, null, null, null, ct), row => row.Id == quote);
        await Assert.ThrowsAsync<AccessDenied>(() => readAdmin.Portal.OriginAsync(ClimatePortal.QuoteOrigin, quote, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readAdmin.Portal.SaveAsync(null, presentation with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readAdmin.Portal.RotateAsync(link.Id, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readAdmin.Portal.RevokeAsync(link.Id, 1, ct));

        var withoutOrderCreation = Services(await ApplyAdmin([.. basePermissions, ClimatePermissions.OrdersCustom, ClimatePermissions.OrdersRead]));
        Assert.True(withoutOrderCreation.Commercial.MayManageQuotes);
        await Assert.ThrowsAsync<AccessDenied>(() => withoutOrderCreation.Commercial.DecideAsync(quote,
            new(2, ClimateCommercial.Approved, "Aceite fictício"), ct));
        Assert.Equal(ClimateCommercial.Presented, (await withoutOrderCreation.Commercial.QuoteAsync(quote, ct)).Record.Status);

        var restored = Services(await ApplyAdmin(basePermissions));
        var accepted = await restored.Commercial.DecideAsync(quote, new(2, ClimateCommercial.Approved, "Aceite fictício"), ct);
        var order = Assert.IsType<Guid>(accepted.OrderId);
        Assert.Equal(135m, (await restored.Work.GetAsync(order, false, ct)).ClimateQuote?.Amount);
        var deniedActor = await ApplyAdmin([.. basePermissions, ClimatePermissions.QuotesDenied]);
        var denied = Services(deniedActor);
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Commercial.QuotesAsync(new(), null, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => denied.Commercial.QuotePdfAsync(quote, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => denied.Portal.ReadAsync(link.Id, ct));
        Assert.DoesNotContain((await denied.Portal.ListAsync(null, null, fixture.Client, null, 1, ct)).Rows, row => row.Id == link.Id);
        var fieldOrder = await denied.Work.GetAsync(order, false, ct);
        Assert.Null(fieldOrder.ClimateQuote?.Amount);
        Assert.Single(fieldOrder.ClimateQuote!.PlannedItems!);
        var restrictedAudit = AuditDirectory(db, deniedActor);
        var commercial = await restrictedAudit.ReadAsync(new(Kind: "comercial", Size: 100), false, ct);
        Assert.Contains(commercial.Rows, row => row.Action == "clima.orcamento_consultar");
        Assert.Contains(commercial.Rows, row => row.Action == "clima.orcamento_exportar");
        Assert.All(commercial.Rows.Where(row => row.Action.StartsWith("clima.orcamento_")), row =>
        {
            Assert.Null(row.Item);
            Assert.Null(row.Detail);
            Assert.Null(row.Client);
            Assert.Null(row.ClientName);
        });
        Assert.NotEmpty((await denied.Portal.DownloadAsync(link.Secret, ct)).Content);
        await tx.RollbackAsync(ct);

        async Task<Access> ApplyAdmin(string[] permissions)
        {
            var actor = await SignIn(db, "admin", company, branch);
            var member = await db.Memberships.SingleAsync(row => row.AccountId == actor.User.Id && row.BranchId == branch, ct);
            member.Permissions = permissions;
            await db.SaveChangesAsync(ct);
            return await SignIn(db, "admin", company, branch);
        }

        (ClimateCommercial Commercial, ClimatePortal Portal, ClimateQuotePayments Payments, WorkService Work) Services(Access actor)
        {
            var logger = new AccessService(db, actor);
            var work = new WorkService(db, actor, logger, product);
            var companies = new CompanyService(db, actor, logger);
            var plans = new ClimatePlans(db, actor, logger, work, product);
            var payments = new ClimateQuotePayments(db, actor, logger, product, protection);
            var commercial = new ClimateCommercial(db, actor, logger, product, work, plans, companies, payments);
            var documents = new StageDocuments(db, work, new(db, actor, logger, product), actor, logger, product);
            return (commercial, new(db, actor, logger, product, companies, documents, commercial, payments), payments, work);
        }
    }

    [Fact]
    public async Task ClimateClientLevelsSeparateDirectoryWritesFromAssignedOperations()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var company = technician.CompanyId;
        var branch = technician.BranchId;
        var admin = await SignIn(db, "admin", company, branch);
        var protection = new EphemeralDataProtectionProvider();
        var audit = new AccessService(db, admin);
        var team = new TeamAdministration(db, admin, audit, product, protection);
        var clients = new CompanyService(db, admin, audit);
        var entries = new ClientDirectory(db, admin, audit);
        var target = await db.Memberships.AsNoTracking().SingleAsync(row => row.CompanyId == company && row.BranchId == branch
            && row.AccountId == technician.User.Id, ct);
        var name = $"Carteira fictícia {Guid.NewGuid():N}";
        var input = new ClientInput(name, null, "Rua fictícia", "", "");
        var client = await clients.AddClientAsync(input, ct);
        var record = await clients.ClientAsync(client, ct);
        var contactInput = new ContactInput(client, "Contato fictício", null, "contato@example.invalid", null, null);
        var addressInput = new AddressInput(client, "Endereço fictício", null, "Rua fictícia", "20", "Centro", "Contagem", "MG");
        var contact = await entries.SaveContactAsync(null, contactInput, ct);
        var address = await entries.SaveAddressAsync(null, addressInput, ct);
        var modelInput = new TeamAccessModelInput(branch, name, "", Roles.Technician,
            [Permission.Clients, Permission.Operations, ClimatePermissions.ClientsReadOnly]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            modelInput with { Permissions = [Permission.Clients, ClimatePermissions.ClientsReadOnly, ClimatePermissions.ClientsDenied] }, ct));
        var model = await team.SaveAccessModelAsync(null, modelInput, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [], true, target.Version, null, Model: new(model, 1)), ct);

        var read = await SignIn(db, "tecnico", company, branch);
        var readAudit = new AccessService(db, read);
        var readClients = new CompanyService(db, read, readAudit);
        var readEntries = new ClientDirectory(db, read, readAudit);
        var assets = new ClimateAssets(db, read, readAudit, product);
        var registration = new ClimateClientRegistration(db, read, readAudit, readClients, readEntries, assets, product, protection);
        var imports = new ClimateAssetImports(db, assets, readClients, read, readAudit, protection, new(null, "", null, new(null, 0, false)));
        var initial = new ClimateInitialClientInput(Guid.NewGuid(), input, null, null, null, []);
        var status = new ClimateClientStatusInput(false, [new(client, record.Version)]);
        Assert.Equal(client, Assert.Single((await readClients.ClimateClientsAsync(new(name), ct)).Rows).Client.LocalId);
        Assert.Equal(name, (await readClients.ClientAsync(client, ct)).Name);
        Assert.Equal(contactInput.Name, (await readEntries.GetAsync<ClientContact>(contact, ct)).Entry.Name);
        Assert.Equal(addressInput.Name, (await readEntries.GetAsync<ClientAddress>(address, ct)).Entry.Name);
        await Assert.ThrowsAsync<AccessDenied>(() => readClients.AddClientAsync(input, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readClients.EditClientAsync(client, input, record.Version, record.CompanyVersion, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readClients.SetClientActiveAsync(client, true, record.Version, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readClients.SetClimateClientStatusesAsync(status, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readEntries.SaveContactAsync(null, contactInput, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readEntries.SaveAddressAsync(null, addressInput, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => readEntries.SetActiveAsync<ClientContact>(contact, false, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => registration.PreviewAsync(initial, ct));
        var known = await imports.PreviewAsync(new(), ClimateAssetImports.Text, null, $"Cliente: {name}", null, false, ct);
        Assert.NotNull(known.Token);
        var unknown = await imports.PreviewAsync(new(), ClimateAssetImports.Text, null, $"Cliente: {name} novo", null, false, ct);
        Assert.Null(unknown.Token);
        Assert.Contains("gestão de clientes", Assert.Single(unknown.Lines).Error);

        await SignIn(db, "admin", company, branch);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Clients, Permission.Operations], true, 0, null),
            legacy: true, ct);
        var kept = await team.MemberAsync(target.Id, ct);
        Assert.Contains(ClimatePermissions.ClientsReadOnly, kept.Permissions);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Clients, Permission.Operations, ClimatePermissions.ClientsDenied],
            true, kept.Version, null), ct);
        var denied = await SignIn(db, "tecnico", company, branch);
        var deniedAudit = new AccessService(db, denied);
        var deniedClients = new CompanyService(db, denied, deniedAudit);
        var deniedEntries = new ClientDirectory(db, denied, deniedAudit);
        await Assert.ThrowsAsync<AccessDenied>(() => deniedClients.ClimateClientsAsync(new(), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => deniedClients.ClientAsync(client, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => deniedEntries.GetAsync<ClientContact>(contact, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => deniedEntries.GetAsync<ClientAddress>(address, ct));
        Assert.Contains(await deniedClients.OperationClientsAsync(ct), choice => choice.LocalId == client && choice.Name == name);

        await SignIn(db, "admin", company, branch);
        var changed = await team.MemberAsync(target.Id, ct);
        await team.UpdateMemberAsync(target.Id, new(Roles.Technician, [Permission.Clients, Permission.Operations, ClimatePermissions.ClientsDefault],
            true, changed.Version, null), ct);
        var manager = await SignIn(db, "tecnico", company, branch);
        Assert.DoesNotContain(ClimatePermissions.ClientsDefault, manager.Unit.Permissions);
        var managedClients = new CompanyService(db, manager, new(db, manager));
        Assert.Equal(1, await managedClients.SetClimateClientStatusesAsync(status, ct));
        var archived = await managedClients.ClientAsync(client, ct);
        await managedClients.SetClientActiveAsync(client, true, archived.Version, ct);
        Assert.True((await managedClients.ClientAsync(client, ct)).Active);
        Assert.False(ClimatePermissions.CanReadClients(manager.Unit with { Permissions = [Permission.Operations] }));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ClimateAccessModelHonorsBranchScopeAndKeepsTheInvitedRevision()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var protection = new EphemeralDataProtectionProvider();
        var admin = await SignIn(db, "admin");
        var team = Service(admin);
        var unit = team.Units().Single(item => item.Id == team.CurrentBranch);
        var second = team.Units().First(item => item.Id != unit.Id);
        var otherUnit = admin.Units.First(item => item.CompanyId != admin.CompanyId && item.Active && item.Administrator);
        var stamp = Guid.NewGuid().ToString("N");
        var input = new TeamAccessModelInput(unit.Id, "Modelo " + stamp, "Equipe de demonstração", Roles.Technician,
            [Permission.Clients, Permission.Reports]);
        var id = await team.SaveAccessModelAsync(null, input, ct);
        var model = await team.AccessModelAsync(id, ct);
        Assert.Matches("^PA[0-9]+$", model.Code);
        Assert.Equal(id, Assert.Single((await team.AccessModelsAsync(unit.Id, stamp, true, 1, ct)).Rows).Id);
        Assert.Empty((await team.AccessModelsAsync(second.Id, stamp, null, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null, input, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null, input with { Permissions = ["publicar-tudo"] }, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => team.SaveAccessModelAsync(id, input with { Branch = second.Id, Version = 1 }, ct));

        var reference = new TeamModelReference(id, model.Version);
        var invite = new TeamInviteInput($"clima-{stamp}@example.invalid", Roles.Administrator, Permission.Standard, [unit.Id, second.Id],
            Name: "Técnico de demonstração", Operation: Guid.NewGuid(), Model: reference);
        const string url = "http://localhost/climatizacao/ativar";
        await Assert.ThrowsAsync<MissingRecord>(() => team.InviteAsync(invite with { Branches = [second.Id] }, url, ct));
        var invitation = await team.InviteAsync(invite, url, ct);
        Assert.Equal(invitation, await team.InviteAsync(invite, url, ct));
        var persisted = await db.Invitations.AsNoTracking().SingleAsync(row => row.Id == invitation, ct);
        Assert.Equal(Roles.Technician, persisted.Role);
        Assert.Equal(new[] { Permission.Clients, Permission.Reports }, persisted.Permissions);
        Assert.Equal(new[] { unit.Id, second.Id }.Order(), await db.InvitationUnits.AsNoTracking()
            .Where(row => row.InvitationId == invitation).OrderBy(row => row.BranchId).Select(row => row.BranchId).ToArrayAsync(ct));

        var person = new Account { Issuer = "teste", Subject = stamp, Name = "Técnico de teste", Email = $"tecnico-{stamp}@example.invalid" };
        db.Accounts.Add(person);
        db.Memberships.Add(new Membership { CompanyId = admin.CompanyId, BranchId = unit.Id, AccountId = person.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);
        var worker = Assert.Single(await team.MembersAsync(unit.Id, person.Email, Roles.Technician, true, 0, 10, ct));
        await team.UpdateMemberAsync(worker.Id, new(Roles.Administrator, Permission.Standard, true, worker.Version,
            "Aplicação fictícia", Model: reference), ct);
        var applied = await team.MemberAsync(worker.Id, ct);
        Assert.Equal(model.Role, applied.Role);
        Assert.Equal(model.Permissions, applied.Permissions);
        Assert.True(await db.Audit.AsNoTracking().AnyAsync(row => row.EntityId == worker.Id && row.Action == "permissao.modelo_aplicar", ct));

        await team.SaveAccessModelAsync(id, input with { Version = model.Version, Name = "Revisado " + stamp,
            Permissions = [Permission.Operations], Active = false }, ct);
        var updated = await team.AccessModelAsync(id, ct);
        Assert.False(updated.Active);
        Assert.Equal(2, updated.Version);
        Assert.DoesNotContain(await team.AccessModelOptionsAsync(unit.Id, ct), row => row.Id == id);
        Assert.Equal(invitation, await team.InviteAsync(invite, url, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.InviteAsync(invite with { Operation = Guid.NewGuid() }, url, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.InviteAsync(invite with { Operation = Guid.NewGuid(), Model = new(id, updated.Version) }, url, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => team.SaveAccessModelAsync(id, input with { Version = model.Version }, ct));
        var shown = Assert.Single(await team.InvitesAsync(second.Id, invite.Email, "Pendente", 0, 5, ct));
        Assert.Equal(new TeamAppliedInviteModel(id, model.Name, model.Version), shown.Model);
        var kept = await db.Invitations.AsNoTracking().SingleAsync(row => row.Id == invitation, ct);
        Assert.Equal(model.Permissions, kept.Permissions);
        Assert.Equal(model.Permissions, (await team.MemberAsync(worker.Id, ct)).Permissions);

        var foreign = Service(await SignIn(db, "admin", otherUnit.CompanyId, otherUnit.BranchId));
        await Assert.ThrowsAsync<MissingRecord>(() => foreign.AccessModelAsync(id, ct));
        var technician = Service(await SignIn(db, "tecnico"));
        await Assert.ThrowsAsync<AccessDenied>(() => technician.AccessModelAsync(id, ct));
        await tx.RollbackAsync(ct);

        TeamAdministration Service(Access access) => new(db, access, new(db, access), product, protection);
    }
}
