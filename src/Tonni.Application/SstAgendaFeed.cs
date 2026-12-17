using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstAgenda
{
    private const int MaxItems = 5000;
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private sealed class Candidate
    {
        public Guid Id { get; init; }
        public Guid Site { get; init; }
        public Guid? Group { get; init; }
        public Guid? Owner { get; init; }
        public string Responsible { get; init; } = "";
        public string Source { get; init; } = "";
        public string Kind { get; init; } = "";
        public string Title { get; init; } = "";
        public ushort Number { get; init; }
        public string Prefix { get; init; } = "";
        public DateOnly Day { get; init; }
        public string Status { get; init; } = "";
        public string Subject { get; init; } = "";
        public DateOnly? LegalReferenceDay { get; init; }
        public Guid? RelatedProgram { get; init; }
        public EsocialPreparationLink? EsocialPreparation { get; init; }
        public bool ResolvedRecently { get; init; }
    }

    public async Task<SstAgendaPageResult> ListAsync(SstAgendaFilter filter, bool obligations, int page, CancellationToken ct)
    {
        if (obligations)
        {
            var result = await ObligationsAsync(filter, page, PageSize, ct);
            return new(result.Rows, result.HasNext);
        }
        return Paginate(await FilterAsync(filter, false, ct), page, PageSize);
    }

    public async Task<SstObligationPage> ObligationsAsync(SstAgendaFilter filter, int page, int pageSize, CancellationToken ct)
    {
        Require();
        if (!ObligationPageSizes.Contains(pageSize))
            throw new InvalidData("Selecione 25, 50, 100 ou 250 obrigações por página.");
        var status = string.IsNullOrEmpty(filter.Status) ? "abertas" : filter.Status;
        if (!ObligationStates.Any(state => state.Key == status))
            throw new InvalidData("Selecione um recorte válido de obrigações.");
        var today = Today;
        var untilSeven = today.AddDays(7);
        var untilThirty = today.AddDays(30);
        var rows = await FilterAsync(filter, true, ct, today);
        var open = rows.Where(row => row.Status == Planned && !row.Ignored).ToArray();
        bool IsOverdue(SstAgendaItem row) => row.Day < today;
        bool IsNextSeven(SstAgendaItem row) => row.Day >= today && row.Day <= untilSeven;
        bool IsEightToThirty(SstAgendaItem row) => row.Day > untilSeven && row.Day <= untilThirty;
        var counts = new SstObligationCounts(open.Count(IsOverdue), open.Count(IsNextSeven), open.Count(IsEightToThirty));
        var filtered = status switch
        {
            Overdue => open.Where(IsOverdue).ToArray(),
            NextSeven => open.Where(IsNextSeven).ToArray(),
            DaysEightToThirty => open.Where(IsEightToThirty).ToArray(),
            "sete" => open.Where(row => row.Day <= untilSeven).ToArray(),
            "trinta" => open.Where(row => row.Day <= untilThirty).ToArray(),
            "ignoradas" => rows.Where(row => row.Status == Planned && row.Ignored).ToArray(),
            RecentlyResolved => rows.Where(row => row.Status == Held && row.ResolvedRecently).ToArray(),
            "resolvidas" => rows.Where(row => row.Status == Held).ToArray(),
            "todas" => rows,
            _ => open
        };
        var slice = Paginate(filtered, page, pageSize);
        return new(slice.Rows, slice.HasNext, filtered.Count, counts);
    }

    private static SstAgendaPageResult Paginate(IReadOnlyList<SstAgendaItem> rows, int page, int size)
    {
        var offset = (Math.Clamp(page, 1, 10000) - 1) * size;
        return new(rows.Skip(offset).Take(size).ToArray(), rows.Count > offset + size);
    }

    public async Task<IReadOnlyList<SstAgendaItem>> CalendarAsync(SstAgendaFilter filter, CancellationToken ct)
    {
        if (!filter.From.HasValue || !filter.To.HasValue || filter.To.Value.DayNumber - filter.From.Value.DayNumber > 31)
            throw new InvalidData("Selecione até 32 dias para o calendário.");
        var rows = await FilterAsync(filter, false, ct);
        if (rows.Count > 500) throw new InvalidData("Use a lista ou selecione um estabelecimento para reduzir o número de atividades.");
        return rows;
    }

    private async Task<IReadOnlyList<SstAgendaItem>> FilterAsync(SstAgendaFilter filter, bool obligations, CancellationToken ct, DateOnly? today = null)
    {
        Require();
        var term = CompanyService.Text(filter.Search, "Busca", 150, false);
        var rows = await GatherAsync(filter, obligations, ct, today: today);
        if (obligations && rows.Count > 0)
        {
            var ids = rows.Select(item => item.Id).Distinct().ToArray();
            var ignored = await Local(db.SstObligationDismissals).AsNoTracking().Where(row => ids.Contains(row.SourceId)
                && (!filter.From.HasValue || row.DueOn >= filter.From) && (!filter.To.HasValue || row.DueOn <= filter.To)).ToArrayAsync(ct);
            var overrides = ignored.ToDictionary(item => (item.Source, item.SourceId, item.DueOn));
            rows = rows.Select(item => item with { Dismissal = overrides.GetValueOrDefault((item.Source, item.Id, item.Day)) }).ToArray();
        }
        IEnumerable<SstAgendaItem> filtered = rows;
        if (term.Length > 0)
        {
            bool Matches(string value) => value.Contains(term, StringComparison.CurrentCultureIgnoreCase);
            filtered = filtered.Where(row => Matches(row.Code) || Matches(row.Title) || Matches(row.Employer)
                || Matches(row.Establishment) || Matches(row.Responsible) || Matches(row.Subject));
        }
        return filtered.OrderBy(row => row.Day).ThenBy(row => row.Kind).ThenBy(row => row.Employer).ThenBy(row => row.Number).ThenBy(row => row.Id).ToArray();
    }

    private async Task<IReadOnlyList<SstAgendaItem>> GatherAsync(SstAgendaFilter filter, bool obligations, CancellationToken ct,
        string? source = null, Guid? id = null, DateOnly? today = null)
    {
        if (filter.From is { Year: < 1000 } || filter.To is { Year: < 1000 } || filter.From > filter.To)
            throw new InvalidData("Informe um período válido.");
        if (!obligations && !string.IsNullOrEmpty(filter.Status) && !Statuses.Contains(filter.Status))
            throw new InvalidData("Selecione uma situação de atividade válida.");
        if (!string.IsNullOrEmpty(filter.Kind) && !AllKinds.Contains(filter.Kind))
            throw new InvalidData("Selecione um tipo de atividade válido.");
        var sites = (await SitesAsync(false, ct)).Where(site => (!filter.Site.HasValue || filter.Site == site.Id)
            && (!filter.Employer.HasValue || filter.Employer == site.EmployerId)).ToDictionary(site => site.Id);
        if (sites.Count == 0) return [];
        var siteIds = sites.Keys.ToArray();
        var found = new List<Candidate>();
        var owner = filter.Mine ? CurrentUser : filter.Responsible;
        var recent = obligations && filter.Status == RecentlyResolved && today.HasValue;
        var firstDay = (today ?? Today).AddDays(-89);
        var nextDay = (today ?? Today).AddDays(1);
        var recentFrom = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(firstDay.ToDateTime(TimeOnly.MinValue), SaoPaulo));
        var recentUntil = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(nextDay.ToDateTime(TimeOnly.MinValue), SaoPaulo));
        async Task Read(IQueryable<Candidate> query)
        {
            query = query.Where(row => siteIds.Contains(row.Site));
            if (id.HasValue) query = query.Where(row => row.Id == id);
            if (owner.HasValue) query = query.Where(row => row.Owner == owner);
            if (filter.Group.HasValue) query = query.Where(row => row.Group == filter.Group);
            if (!string.IsNullOrEmpty(filter.Kind)) query = query.Where(row => row.Kind == filter.Kind);
            if (!obligations && !string.IsNullOrEmpty(filter.Status)) query = query.Where(row => row.Status == filter.Status);
            if (filter.From.HasValue) query = query.Where(row => row.Day >= filter.From);
            if (filter.To.HasValue) query = query.Where(row => row.Day <= filter.To);
            found.AddRange(await query.OrderBy(row => row.Day).ThenBy(row => row.Id).Take(MaxItems - found.Count + 1).ToArrayAsync(ct));
            if (found.Count > MaxItems) throw new InvalidData("Selecione um estabelecimento ou período menor para reduzir o número de atividades.");
        }
        if (source is null or Manual)
            await Read(Visible.AsNoTracking().Select(row => new Candidate
            {
                Id = row.Id, Site = row.EstablishmentId, Group = row.GroupId, Owner = row.ResponsibleId, Responsible = row.Responsible, Source = Manual,
                Kind = row.Kind, Title = row.Title, Number = row.Number, Prefix = Prefix, Day = obligations ? row.DueOn ?? row.Day : row.Day,
                Status = row.Status, Subject = row.Worker, ResolvedRecently = recent && row.ClosedAt >= recentFrom && row.ClosedAt < recentUntil
            }));
        if (source is null or Action)
            await Read(prevention.VisibleActions().AsNoTracking().Where(row => row.Active).Select(row => new Candidate
            {
                Id = row.Id, Site = row.EstablishmentId, Group = row.GroupId, Owner = row.ResponsibleId, Responsible = row.ResponsibleName, Source = Action,
                Kind = "Ação preventiva", Title = row.Title, Number = row.Number, Prefix = "AP", Day = row.DueOn, Status = row.Status == "Concluído" ? Held : Planned,
                ResolvedRecently = recent && Local(db.Audit).Any(entry => entry.EntityId == row.Id && entry.Action == SstPrevention.ActionCompleted
                    && entry.Created >= recentFrom && entry.Created < recentUntil)
            }));
        if (source is null or Exam)
            await Read(SstExams.VisibleRows(db, access).AsNoTracking()
                .Where(row => !filter.Group.HasValue || Local(db.SstGroupWorkers).Any(member => member.GroupId == filter.Group && member.WorkerId == row.WorkerId))
                .Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Group = filter.Group,
                    Owner = row.OrderId.HasValue ? Local(db.Orders).Where(order => order.Id == row.OrderId).Select(order => order.AssignedId).FirstOrDefault()
                        : row.RecorderId,
                    Responsible = row.Professional, Source = Exam, Kind = ExamKind, Title = row.Kind + " · " + row.Worker,
                    Number = row.Number, Prefix = SstExams.Prefix, Day = row.PerformedOn ?? row.Day,
                    Subject = row.Worker, ResolvedRecently = recent && row.PerformedOn >= firstDay && row.PerformedOn < nextDay,
                    Status = row.Status == SstExams.Performed ? Held : row.Status == SstExams.Canceled || row.Status == SstExams.Absent ? Canceled : Planned
                }));
        if (obligations)
        {
            if (!owner.HasValue && (source is null or Pcmso))
                await Read(from revision in SstPcmso.Latest(db).AsNoTracking()
                           join program in Local(db.SstPcmsoPrograms) on revision.ProgramId equals program.Id
                           where revision.CompanyId == Company && revision.BranchId == Branch && program.Active
                           select new Candidate
                           {
                               Id = program.Id, Site = program.EstablishmentId, Group = program.GroupId, Responsible = revision.Doctor, Source = Pcmso,
                               Kind = "Revisão do PCMSO", Title = revision.Title, Number = program.Number, Prefix = SstPcmso.Prefix, Day = revision.EndsOn, Status = Planned
                           });
            if (!owner.HasValue && (source is null or Program))
                await Read(Local(db.SstRiskPrograms).AsNoTracking().Where(row => row.Active && row.ValidUntil.HasValue
                    && Local(db.SstProgramRevisions).Any(revision => revision.ProgramId == row.Id)).Select(row => new Candidate
                    {
                        Id = row.Id, Site = row.EstablishmentId, Group = row.GroupId, Owner = null, Responsible = row.Responsible, Source = Program,
                        Kind = "Revisão do PGR", Title = "Revisar o PGR", Number = row.Number, Prefix = "PR", Day = row.ValidUntil!.Value, Status = Planned
                    }));
            if (!owner.HasValue && (source is null or RiskReview))
            {
                var revisions = Local(db.SstProgramRevisions).AsNoTracking();
                await Read(from revision in revisions
                           join program in Local(db.SstRiskPrograms).AsNoTracking() on revision.ProgramId equals program.Id
                           where program.Active && revision.RiskReviewDueOn.HasValue
                              && !revisions.Any(later => later.ProgramId == program.Id && later.Number > revision.Number
                                  && later.RiskReviewDueOn.HasValue)
                           select new Candidate
                           {
                               Id = program.Id, Site = program.EstablishmentId, Group = program.GroupId, Responsible = program.Responsible,
                               Source = RiskReview, Kind = RiskReviewKind, Title = "Revisão periódica da avaliação de riscos · NR-1",
                               Number = program.Number, Prefix = "PR", Day = revision.RiskReviewDueOn!.Value, Status = Planned,
                               LegalReferenceDay = revision.RiskAssessmentOn
                           });
            }
            if (!owner.HasValue && prevention.MayReviewOccurrences && (source is null or ReviewOccurrence)
                && (string.IsNullOrEmpty(filter.Kind) || filter.Kind == ReviewOccurrenceKind))
            {
                var reviews = await prevention.ReadReviewOccurrencesAsync(siteIds, null, filter.From, filter.To, ct);
                foreach (var review in reviews)
                {
                    if (id.HasValue && review.EventId != id || filter.Group.HasValue && review.Group != filter.Group) continue;
                    if (found.Count >= MaxItems)
                        throw new InvalidData("Selecione um estabelecimento ou período menor para reduzir o número de atividades.");
                    found.Add(new Candidate
                    {
                        Id = review.EventId, Site = review.Site, Group = review.Group, Responsible = review.Responsible,
                        Source = ReviewOccurrence, Kind = ReviewOccurrenceKind, Title = review.Reason, Number = review.ProgramNumber, Prefix = "PR",
                        Day = review.Day, LegalReferenceDay = review.Day, RelatedProgram = review.ProgramId,
                        Subject = review.RevisionNumber is int edition ? $"Revisão {edition}" : "",
                        Status = review.Pending ? Planned : review.RevisionId.HasValue ? Held : Canceled,
                        ResolvedRecently = recent && review.CompletedAt >= recentFrom && review.CompletedAt < recentUntil
                    });
                }
            }
            if (!owner.HasValue && esocial is not null && access.Unit.Can(Permission.Clinical) && (source is null or EsocialDeadlineSource)
                && (string.IsNullOrEmpty(filter.Kind) || filter.Kind == EsocialDeadlineKind))
            {
                var preparations = await esocial.PreparationItemsAsync(siteIds, filter.Group, filter.From, filter.To, ct);
                foreach (var preparation in preparations)
                {
                    var origin = preparation.Origin;
                    var itemId = preparation.Link.EventId ?? origin.Id;
                    if (id.HasValue && itemId != id) continue;
                    if (found.Count >= MaxItems)
                        throw new InvalidData("Selecione um estabelecimento ou período menor para reduzir o número de atividades.");
                    found.Add(new Candidate
                    {
                        Id = itemId, Site = origin.Site, Group = origin.Group, Source = EsocialDeadlineSource, Kind = EsocialDeadlineKind,
                        Title = preparation.Ending ? "S-2230 · Término do afastamento" : origin.Kind + " · " + SstEsocialSources.Kinds[origin.Kind],
                        Number = origin.Number, Prefix = origin.Prefix, Day = preparation.Deadline.Day!.Value,
                        Status = preparation.AcceptedAt.HasValue ? Held : Planned,
                        Subject = "Produção · " + preparation.Status + " · " + preparation.Deadline.Basis,
                        LegalReferenceDay = preparation.Deadline.ReferenceDay, EsocialPreparation = preparation.Link,
                        ResolvedRecently = recent && preparation.AcceptedAt >= recentFrom && preparation.AcceptedAt < recentUntil
                    });
                }
            }
            if (!owner.HasValue && access.Unit.Can(Permission.Reports) && (source is null or PcmsoAnnual)
                && (string.IsNullOrEmpty(filter.Kind) || filter.Kind == PcmsoAnnualKind))
                await AddPcmsoAnnualDeadlinesAsync(filter, siteIds, id, found, ct);
            if (source is null or Training)
                await Read(Trainings(filter.Group).Where(row => row.Status == SstTrainings.Held && row.ExpiresOn.HasValue).Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Group = filter.Group, Owner = row.ResponsibleId, Responsible = row.Responsible, Source = Training,
                    Kind = "Renovação de treinamento", Title = row.Title, Number = row.Number, Prefix = SstTrainings.Prefix,
                    Day = row.ExpiresOn!.Value, Status = Planned
                }));
            if (source is null or Equipment)
                await Read(Local(db.SstPpeDeliveries).AsNoTracking().Where(row => row.Status == SstPpe.InUse && row.ReplacementOn.HasValue
                    && (!filter.Group.HasValue || Local(db.SstGroupWorkers).Any(member => member.GroupId == filter.Group && member.WorkerId == row.WorkerId)))
                    .Select(row => new Candidate
                    {
                        Id = row.Id, Site = row.EstablishmentId, Group = filter.Group, Owner = row.AuthorId, Responsible = row.Author, Source = Equipment,
                        Kind = "Troca de EPI", Title = row.Equipment, Number = row.Number, Prefix = SstPpe.DeliveryPrefix, Day = row.ReplacementOn!.Value,
                        Status = Planned, Subject = row.Worker
                    }));
        }
        else
        {
            if (!filter.Group.HasValue && (source is null or Cipa))
            {
                var cipa = Local(db.SstCipaCycles).AsNoTracking().Where(row => row.Active && (Administrator || row.OwnerId == CurrentUser));
                await Read(cipa.Where(row => row.Status != SstCipa.Draft).Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Owner = row.OwnerId, Responsible = row.Commission, Source = Cipa,
                    Kind = CipaElection, Title = row.Title, Number = row.Number, Prefix = "CI", Day = row.ElectionDay.AddDays(row.Round - 1),
                    Status = row.Status == SstCipa.Canceled ? Canceled : row.Status == SstCipa.Ready || row.Status == SstCipa.Counted || row.Status == SstCipa.Seated ? Held : Planned
                }));
                await Read(cipa.Where(row => row.Status == SstCipa.Seated && row.MandateStart.HasValue).Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Owner = row.OwnerId, Responsible = row.Commission, Source = Cipa,
                    Kind = CipaPossession, Title = row.Title, Number = row.Number, Prefix = "CI", Day = row.MandateStart!.Value,
                    Status = row.MandateStart <= Today ? Held : Planned
                }));
            }
            if (source is null or Inspection)
                await Read(inspections.Visible.AsNoTracking().Where(row => row.Active && row.Day.HasValue).Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Group = row.GroupId, Owner = row.ResponsibleId, Responsible = row.Responsible, Source = Inspection,
                    Kind = "Inspeção", Title = row.Location, Number = row.Number, Prefix = "IN", Day = row.Day!.Value, Status = row.Completed.HasValue ? Held : Planned
                }));
            if (source is null or Training)
                await Read(Trainings(filter.Group).Where(row => row.Hours > 0 && row.Status != SstTrainings.Requested).Select(row => new Candidate
                {
                    Id = row.Id, Site = row.EstablishmentId, Group = filter.Group, Owner = row.ResponsibleId, Responsible = row.Responsible, Source = Training,
                    Kind = "Treinamento", Title = row.Title, Number = row.Number, Prefix = SstTrainings.Prefix, Day = row.Day,
                    Status = row.Status == SstTrainings.Held ? Held : row.Status == SstTrainings.Canceled ? Canceled : Planned
                }));
        }
        return found.Select(row =>
        {
            var site = sites[row.Site];
            return new SstAgendaItem(row.Id, row.Site, row.Group, row.Owner, row.Responsible, row.Source, row.Kind, row.Title, row.Number,
                row.Prefix, row.Day, row.Status, site.EmployerId, site.Employer, site.Establishment, Subject: row.Subject,
                LegalReferenceDay: row.LegalReferenceDay, RelatedProgram: row.RelatedProgram, EsocialPreparation: row.EsocialPreparation)
                { ResolvedRecently = row.ResolvedRecently };
        }).ToArray();
    }

    private async Task AddPcmsoAnnualDeadlinesAsync(SstAgendaFilter filter, Guid[] sites, Guid? id, List<Candidate> found,
        CancellationToken ct)
    {
        var revisions = Local(db.SstPcmsoRevisions).AsNoTracking();
        var issues = Local(db.SstPcmsoAnnualIssues).AsNoTracking().Where(row => row.SupersedesId == null);
        var programs = from revision in SstPcmso.Latest(db).AsNoTracking()
                       join program in Local(db.SstPcmsoPrograms).AsNoTracking() on revision.ProgramId equals program.Id
                       where revision.CompanyId == Company && revision.BranchId == Branch && program.Active
                           && sites.Contains(program.EstablishmentId) && (!id.HasValue || program.Id == id)
                           && (!filter.Group.HasValue || program.GroupId == filter.Group)
                       select new
                       {
                           program.Id, Site = program.EstablishmentId, Group = program.GroupId, program.Number, revision.Doctor,
                           FirstStart = revisions.Where(row => row.ProgramId == program.Id).OrderBy(row => row.Number)
                               .Select(row => (DateOnly?)row.StartsOn).FirstOrDefault() ?? revision.StartsOn,
                           LastIssued = issues.Where(row => row.ProgramId == program.Id).OrderByDescending(row => row.To)
                               .ThenByDescending(row => row.Number).Select(row => (DateTimeOffset?)row.Issued).FirstOrDefault()
                       };

        await foreach (var program in programs.AsAsyncEnumerable().WithCancellation(ct))
        {
            var reference = program.LastIssued is DateTimeOffset issued
                ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(issued, SaoPaulo).DateTime)
                : program.FirstStart;
            if (reference.Year == DateOnly.MaxValue.Year) continue;
            var due = reference.AddYears(1);
            if (due < filter.From || due > filter.To) continue;
            if (found.Count == MaxItems)
                throw new InvalidData("Selecione um estabelecimento ou período menor para reduzir o número de atividades.");
            found.Add(new Candidate
            {
                Id = program.Id, Site = program.Site, Group = program.Group, Responsible = program.Doctor, Source = PcmsoAnnual,
                Kind = PcmsoAnnualKind, Title = program.LastIssued.HasValue ? "Próximo relatório analítico do PCMSO · NR-7"
                    : "Previsão do primeiro relatório analítico do PCMSO · NR-7",
                Number = program.Number, Prefix = SstPcmso.Prefix, Day = due, Status = Planned, LegalReferenceDay = reference
            });
        }
    }

    private IQueryable<SstTraining> Trainings(Guid? group) => Local(db.SstTrainings).AsNoTracking()
        .Where(row => (!group.HasValue || Local(db.SstTrainingParticipants).Any(person => person.TrainingId == row.Id && person.Active
            && Local(db.SstGroupWorkers).Any(member => member.GroupId == group && member.WorkerId == person.WorkerId))));
}
