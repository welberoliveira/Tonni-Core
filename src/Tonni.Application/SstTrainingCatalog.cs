using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstTrainingGroupInput(Guid? Site, Guid? Role, string? Name, int Version = 0);
public sealed record SstTrainingCourseInput(Guid? Group, string? Acronym, string? Title, string? Curriculum, decimal? Hours,
    int? RenewalMonths, int Version = 0);

public sealed partial class SstTrainings
{
    public async Task<IReadOnlyList<SstTrainingGroup>> GroupsAsync(Guid? site, bool archived, CancellationToken ct)
    {
        Require();
        return await Local(db.SstTrainingGroups).AsNoTracking().Where(row => row.Active != archived && (!site.HasValue || row.EstablishmentId == site))
            .OrderBy(row => row.Name).ToArrayAsync(ct);
    }
    public async Task<IReadOnlyList<SstTrainingCourse>> CoursesAsync(Guid? site, bool archived, CancellationToken ct)
    {
        Require();
        return await Local(db.SstTrainingCourses).AsNoTracking().Where(row => row.Active != archived && (!site.HasValue || row.EstablishmentId == site))
            .OrderBy(row => row.Acronym).ThenBy(row => row.Title).ToArrayAsync(ct);
    }
    public async Task<SstTrainingGroup> GroupAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Local(db.SstTrainingGroups).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }
    public async Task<SstTrainingCourse> CourseAsync(Guid id, CancellationToken ct)
    {
        Require();
        return await Local(db.SstTrainingCourses).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    }

    public async Task<Guid> SaveGroupAsync(Guid? id, SstTrainingGroupInput input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var site = await structure.ActiveEstablishmentAsync(input.Site, ct);
        var row = id.HasValue ? await EditGroupAsync(id.Value, ct) : new SstTrainingGroup { CompanyId = Company, BranchId = Branch, EstablishmentId = site.Id };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active || row.EstablishmentId != site.Id) throw new InvalidData("Edite um grupo ativo no estabelecimento original.");
        if (input.Role is Guid role)
        {
            var found = await structure.GetAsync(SstStructure.Roles, role, ct);
            if (!found.Active || found.Form.Parent != site.Id) throw new InvalidData("Selecione uma função ativa do estabelecimento.");
        }
        var name = CompanyService.Text(input.Name, "Grupo de treinamento", 120);
        if (await Local(db.SstTrainingGroups).AnyAsync(item => item.Id != row.Id && item.EstablishmentId == site.Id && item.Name == name, ct))
            throw new InvalidData("Já existe um grupo com esse nome no estabelecimento.");
        row.Name = name;
        row.RoleId = input.Role;
        if (id.HasValue) row.Version++;
        else db.SstTrainingGroups.Add(row);
        await AuditAsync(row.Id, id.HasValue ? "sst.treinamento_grupo_editar" : "sst.treinamento_grupo_registrar", ct);
        return row.Id;
    }

    public async Task<Guid> SaveCourseAsync(Guid? id, SstTrainingCourseInput input, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        var group = await GroupAsync(input.Group ?? Guid.Empty, ct);
        if (!group.Active) throw new InvalidData("Selecione um grupo ativo.");
        await structure.ActiveEstablishmentAsync(group.EstablishmentId, ct);
        var row = id.HasValue ? await EditCourseAsync(id.Value, ct) : new SstTrainingCourse { CompanyId = Company, BranchId = Branch,
            EstablishmentId = group.EstablishmentId };
        if (id.HasValue && row.Version != input.Version) throw new ConcurrentEdit();
        if (!row.Active || row.EstablishmentId != group.EstablishmentId) throw new InvalidData("Edite um modelo ativo no estabelecimento original.");
        var acronym = CompanyService.Text(input.Acronym, "Sigla", 25).ToUpperInvariant();
        if (await Local(db.SstTrainingCourses).AnyAsync(item => item.Id != row.Id && item.EstablishmentId == group.EstablishmentId && item.Acronym == acronym, ct))
            throw new InvalidData("Já existe um modelo com essa sigla no estabelecimento.");
        if (input.RenewalMonths is < 1 or > 120) throw new InvalidData("Informe entre 1 e 120 meses para renovação.");
        row.GroupId = group.Id;
        row.Acronym = acronym;
        row.Title = CompanyService.Text(input.Title, "Título", 150);
        row.Curriculum = CompanyService.Text(input.Curriculum, "Conteúdo", 2200, false);
        row.Hours = CheckHours(input.Hours);
        row.RenewalMonths = input.RenewalMonths;
        if (id.HasValue) row.Version++;
        else db.SstTrainingCourses.Add(row);
        await AuditAsync(row.Id, id.HasValue ? "sst.treinamento_modelo_editar" : "sst.treinamento_modelo_registrar", ct);
        return row.Id;
    }

    public async Task SetCatalogActiveAsync(Guid id, bool course, int version, bool active, CancellationToken ct)
    {
        RequireAdmin();
        await LockAsync(ct);
        ISstActiveRecord row;
        if (course)
        {
            var model = await EditCourseAsync(id, ct);
            if (active && !(await GroupAsync(model.GroupId, ct)).Active) throw new InvalidData("Restaure o grupo de treinamento primeiro.");
            row = model;
        }
        else
        {
            var group = await EditGroupAsync(id, ct);
            if (!active && await Local(db.SstTrainingCourses).AnyAsync(model => model.GroupId == id && model.Active, ct))
                throw new InvalidData("Arquive os modelos ativos deste grupo primeiro.");
            if (active) await structure.ActiveEstablishmentAsync(group.EstablishmentId, ct);
            row = group;
        }
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.treinamento_catalogo_restaurar" : "sst.treinamento_catalogo_arquivar", ct);
    }

    private async Task<SstTrainingGroup> EditGroupAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstTrainingGroups).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
    private async Task<SstTrainingCourse> EditCourseAsync(Guid id, CancellationToken ct) =>
        await Local(db.SstTrainingCourses).SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
}
