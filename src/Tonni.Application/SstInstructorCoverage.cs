using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SstInstructorCoverage(string[] States, Guid[] Courses);
public sealed record SstInstructorChoice(Guid Id, string Name, string Category, Guid? Employer, DateOnly? Expiry, bool Active, SstInstructorCoverage Coverage)
{
    public bool Covers(Guid employer, string? state, Guid? course, DateOnly day) => Active
        && (!Employer.HasValue || Employer == employer) && (!Expiry.HasValue || Expiry >= day)
        && (Coverage.States.Length == 0 || state is not null && Coverage.States.Contains(state))
        && (Coverage.Courses.Length == 0 || course.HasValue && Coverage.Courses.Contains(course.Value));
}
public sealed record SstInstructorModel(Guid Id, string Label, Guid Employer, bool Active);

public sealed partial class SstRelationships
{
    public async Task<IReadOnlyList<SstInstructorChoice>> InstructorChoicesAsync(Guid? selected, CancellationToken ct)
    {
        Require();
        var people = Local(db.SstProfessionals).AsNoTracking().Where(row => row.Active || row.Id == selected);
        var records = await people.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Name, row.Category, row.ClientUnitId, row.ExpiresOn, row.Active }).ToArrayAsync(ct);
        var byState = await (from state in Local(db.SstInstructorStates).AsNoTracking()
                             join person in people on state.ProfessionalId equals person.Id
                             orderby state.StateCode
                             select new { state.ProfessionalId, state.StateCode }).ToArrayAsync(ct);
        var byCourse = await (from course in Local(db.SstInstructorCourses).AsNoTracking()
                              join person in people on course.ProfessionalId equals person.Id
                              select new { course.ProfessionalId, course.CourseId }).ToArrayAsync(ct);
        var states = byState.ToLookup(row => row.ProfessionalId, row => row.StateCode);
        var courses = byCourse.ToLookup(row => row.ProfessionalId, row => row.CourseId);
        return records.Select(row => new SstInstructorChoice(row.Id, row.Name, row.Category, row.ClientUnitId, row.ExpiresOn, row.Active,
            new(states[row.Id].ToArray(), courses[row.Id].ToArray()))).ToArray();
    }

    public async Task<IReadOnlyList<SstInstructorModel>> InstructorModelsAsync(Guid[]? selected, CancellationToken ct)
    {
        Require();
        selected ??= [];
        return await (from course in Local(db.SstTrainingCourses).AsNoTracking()
                      join site in Local(db.SstEstablishments).AsNoTracking() on course.EstablishmentId equals site.Id
                      join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                      where course.Active && site.Active && unit.Active || selected.Contains(course.Id)
                      orderby site.Name, course.Acronym, course.Title, course.Id
                      select new SstInstructorModel(course.Id, site.Name + " · " + course.Acronym + " · " + course.Title,
                          site.ClientUnitId, course.Active && site.Active && unit.Active)).ToArrayAsync(ct);
    }

    internal async Task<string> ResolveInstructorAsync(Guid id, SstEstablishment site, Guid? course, DateOnly day, CancellationToken ct)
    {
        var name = await ResolveAsync(id, site.ClientUnitId, day, ct);
        var rules = await InstructorCoverageAsync(id, ct);
        if (rules.States.Length > 0 && site.StateCode is null)
            throw new InvalidData("Informe a UF do estabelecimento para escolher um instrutor com atuação por estado.");
        if (rules.States.Length > 0 && !rules.States.Contains(site.StateCode))
            throw new InvalidData("O instrutor não está habilitado para a UF do estabelecimento.");
        if (rules.Courses.Length > 0 && (!course.HasValue || !rules.Courses.Contains(course.Value)))
            throw new InvalidData("Selecione um modelo de treinamento habilitado para o instrutor.");
        return name;
    }

    private async Task<SstInstructorCoverage> InstructorCoverageAsync(Guid id, CancellationToken ct) =>
        new(await Local(db.SstInstructorStates).AsNoTracking().Where(row => row.ProfessionalId == id).OrderBy(row => row.StateCode)
            .Select(row => row.StateCode).ToArrayAsync(ct),
            await Local(db.SstInstructorCourses).AsNoTracking().Where(row => row.ProfessionalId == id).OrderBy(row => row.CourseId)
                .Select(row => row.CourseId).ToArrayAsync(ct));

    private async Task SaveInstructorCoverageAsync(SstProfessional person, SstProfessionalInput input, CancellationToken ct)
    {
        var states = input.InstructorStates?.Select(value => value?.Trim().ToUpperInvariant() ?? "").Distinct(StringComparer.Ordinal).ToArray();
        if (states?.Any(state => !BrazilianStates.Codes.Contains(state)) == true) throw new InvalidData("Selecione UFs válidas de atuação.");

        if (input.InstructorCourses is not null || input.Employer != person.ClientUnitId)
        {
            var current = await Local(db.SstInstructorCourses).Where(row => row.ProfessionalId == person.Id).ToArrayAsync(ct);
            var retained = current.Select(row => row.CourseId).ToArray();
            var ids = input.InstructorCourses?.Distinct().ToArray() ?? retained;
            var courses = ids.Length == 0 ? [] : await (from course in Local(db.SstTrainingCourses).AsNoTracking()
                join site in Local(db.SstEstablishments).AsNoTracking() on course.EstablishmentId equals site.Id
                join unit in Local(db.ClientUnits).AsNoTracking() on site.ClientUnitId equals unit.Id
                where ids.Contains(course.Id) && (course.Active && site.Active && unit.Active || retained.Contains(course.Id))
                    && (input.Employer == null || site.ClientUnitId == input.Employer)
                select new { course.Id, course.EstablishmentId }).ToArrayAsync(ct);
            if (courses.Length != ids.Length) throw new InvalidData("Selecione modelos ativos do empregador e da filial do instrutor.");
            db.SstInstructorCourses.RemoveRange(current.Where(row => !ids.Contains(row.CourseId)));
            db.SstInstructorCourses.AddRange(courses.Where(row => !retained.Contains(row.Id)).Select(row => new SstInstructorCourse
            {
                CompanyId = Company, BranchId = Branch, ProfessionalId = person.Id, EstablishmentId = row.EstablishmentId, CourseId = row.Id
            }));
        }
        if (states is null) return;
        var existing = await Local(db.SstInstructorStates).Where(row => row.ProfessionalId == person.Id).ToArrayAsync(ct);
        db.SstInstructorStates.RemoveRange(existing.Where(row => !states.Contains(row.StateCode)));
        db.SstInstructorStates.AddRange(states.Except(existing.Select(row => row.StateCode)).Select(state => new SstInstructorState
        {
            CompanyId = Company, BranchId = Branch, ProfessionalId = person.Id, StateCode = state
        }));
    }
}
