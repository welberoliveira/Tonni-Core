using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record IssuedDocumentRow(Guid Id, Guid Source, string Kind, string Name, string Author, DateTimeOffset Issued, Guid? Revision);
public sealed record DocumentReadiness(StageDocumentDefinition Definition, Guid? Source, bool CanIssue, DateTimeOffset? Registered,
    int? SourceVersion, string? SourceLabel);
public sealed record StageDocumentOverview(string Number, string Title, IReadOnlyList<DocumentReadiness> Options, IReadOnlyList<IssuedDocumentRow> Issued);
public sealed record StageDocumentSetting(StageDocumentDefinition Definition, Guid? Selected, IReadOnlyList<DocumentOption> Choices);
public sealed record StageDocumentConfiguration(int Version, IReadOnlyList<StageDocumentSetting> Documents);
public sealed record StageDocumentInput(string Kind, Guid Source);
public sealed record StageDocumentResult(Guid Id, bool Repeated);

public sealed class StageDocuments(TonniDb db, WorkService work, DocumentTemplates templates, Access access, AccessService audit, Product product)
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static string Local(DateTimeOffset date) => TimeZoneInfo.ConvertTime(date, SaoPaulo).ToString("dd/MM/yyyy HH:mm", Portuguese);
    private IQueryable<IssuedStageDocument> Rows(Guid id) => db.IssuedStageDocuments.AsNoTracking().Where(row => row.CompanyId == access.CompanyId
        && row.BranchId == access.BranchId && row.OrderId == id);

    public static bool CanView(AllowedUnit unit, Product product, StageDocumentDefinition definition) =>
        (!definition.Finance || unit.Can(Permission.Finance)) && WorkService.CanViewStage(unit, product.StageOf(definition.Stage)!);

    public bool HasStage(string stage) => StageDocumentCatalog.For(product).Any(item => item.Stage == stage && CanView(access.Unit, product, item));

    private static string? SourceLabel(StageDocumentDefinition definition, WorkEvent? source)
    {
        if (source is null) return null;
        if (definition.Key == "termo-vistoria-locacao") return WorkService.Parse(source.Values).GetValueOrDefault("equipamento");
        if (definition.Key != "aso") return null;
        var fields = WorkService.Parse(source.Values);
        return DateOnly.TryParseExact(fields.GetValueOrDefault("emissao"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issued)
            && SstAsoValidity.Recorded(fields, issued) is DateOnly until ? $"Vence em {until:dd/MM/yyyy}" : null;
    }

    private StageDocumentDefinition RequireDocument(string kind)
    {
        var definition = StageDocumentCatalog.For(product).SingleOrDefault(item => item.Key == kind) ?? throw new MissingRecord();
        if (!CanView(access.Unit, product, definition)) throw new AccessDenied();
        return definition;
    }

    public async Task<StageDocumentOverview> ReadAsync(Guid order, string? stage, CancellationToken ct)
    {
        var view = await work.GetAsync(order, true, ct);
        var definitions = StageDocumentCatalog.For(product).Where(item => stage is null || item.Stage == stage).ToArray();
        if (definitions.Length == 0) throw new MissingRecord();
        var allowed = definitions.Where(item => CanView(access.Unit, product, item)).ToArray();
        if (stage is not null && allowed.Length == 0) throw new AccessDenied();
        var keys = allowed.Select(item => item.Key).ToArray();
        var issued = await Rows(order).Where(row => keys.Contains(row.Kind)).OrderByDescending(row => row.Issued)
            .Select(row => new IssuedDocumentRow(row.Id, row.EventId, row.Kind, row.Name, row.Author, row.Issued, row.RevisionId)).ToListAsync(ct);
        var options = new List<DocumentReadiness>();
        foreach (var definition in allowed)
        {
            var sources = view.History.Reverse().Where(item => Eligible(view, definition, item));
            if (definition.Key is not ("recibo-devolucao" or "proposta-solar" or "termo-vistoria-locacao")) sources = sources.Take(1);
            options.AddRange(sources.DefaultIfEmpty().Select(source => new DocumentReadiness(definition, source?.Id,
                source is not null && !view.Order.Archived && !issued.Any(row => row.Kind == definition.Key && row.Source == source.Id),
                source?.Created, source?.ResultVersion, SourceLabel(definition, source))));
        }
        return new(view.Order.Number, view.Order.Title, options, issued);
    }

    public async Task<byte[]> PreviewAsync(Guid order, StageDocumentInput input, CancellationToken ct)
    {
        var definition = RequireDocument(input.Kind);
        var view = await work.GetAsync(order, false, ct);
        var source = RequireSource(view, definition, input.Source);
        var rendered = await RenderAsync(view, definition, source, DateTimeOffset.UtcNow, true, ct);
        audit.Log(order, "ordem.documento_prever");
        await db.SaveChangesAsync(ct);
        return rendered.Pdf;
    }

    public Task<StageDocumentResult> IssueAsync(Guid order, StageDocumentInput input, CancellationToken ct) =>
        IssueAsync(order, input, null, ct);

    internal async Task<StageDocumentResult> IssueAsync(Guid order, StageDocumentInput input, ClimateReportLayout? reportLayout, CancellationToken ct)
    {
        var definition = RequireDocument(input.Kind);
        var view = await work.GetAsync(order, false, ct);
        var source = RequireSource(view, definition, input.Source);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var current = await DbScope.LockDocumentOrderAsync(db, access.CompanyId, access.BranchId, order, ct) ?? throw new MissingRecord();
        if (!access.Unit.Administrator && current.Assigned != access.User.Id) throw new MissingRecord();
        var repeated = await DbScope.FindIssuedDocumentAsync(db, access.CompanyId, access.BranchId, order, source.Id, definition.Key, ct);
        if (repeated is Guid existing) return new(existing, true);
        if (current.Archived) throw new InvalidData("Restaure a operação para registrar uma nova emissão.");
        if (current.Version != view.Order.Version) throw new ConcurrentEdit("A ordem foi atualizada. Confira os dados antes de emitir.");
        var when = DateTimeOffset.UtcNow;
        var termCode = definition.Key == SolarEngineering.HandoverTermKind
            ? await SolarTermNumbering.AssignAsync(db, access.CompanyId, access.BranchId, order, source.Id, ct) : null;
        var rendered = await RenderAsync(view, definition, source, when, false, ct, termCode, reportLayout);
        var record = new IssuedStageDocument { CompanyId = access.CompanyId, BranchId = access.BranchId, OrderId = order, EventId = source.Id,
            Kind = definition.Key, Name = definition.Title, RevisionId = rendered.Revision, AuthorId = access.User.Id, Author = access.User.Name,
            Content = rendered.Pdf, Issued = when, ClimateReportLayout = rendered.Layout?.Serialize() };
        db.IssuedStageDocuments.Add(record);
        audit.Log(record.Id, "ordem.documento_emitir");
        await db.SaveChangesAsync(ct);
        return new(record.Id, false);
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(Guid order, Guid document, CancellationToken ct)
    {
        var view = await work.GetAsync(order, false, ct);
        var key = await Rows(order).Where(row => row.Id == document).Select(row => row.Kind).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var definition = RequireDocument(key);
        var record = await Rows(order).SingleAsync(row => row.Id == document, ct);
        if (product.Slug == "climatizacao" && ClimateReportLayout.Read(record.ClimateReportLayout)?.IncludesValue == true)
            access.Require(Permission.Finance);
        var source = RequireSource(view, definition, record.EventId);
        audit.Log(document, "ordem.documento_exportar");
        await db.SaveChangesAsync(ct);
        var termCode = key == SolarEngineering.HandoverTermKind
            ? await SolarTermNumbering.IssuedCodeAsync(db, access.CompanyId, access.BranchId, order, source.Id, ct) : null;
        return (record.Content, termCode is null ? $"{view.Order.Number}-{key}-{source.ResultVersion}.pdf" : termCode + "-termo.pdf");
    }

    public async Task<StageDocumentConfiguration> SettingsAsync(CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var current = await work.CurrentSettingsAsync(ct);
        var rules = WorkService.ReadRules(current);
        var options = await templates.OptionsAsync(null, ct);
        var documents = new List<StageDocumentSetting>();
        foreach (var definition in StageDocumentCatalog.For(product))
        {
            var chosen = rules.GetValueOrDefault(definition.Stage)?.StageDocumentRevisionId;
            var available = options.Where(option => option.Kind == definition.Kind).ToList();
            if (chosen is Guid revision && available.All(item => item.Id != revision))
            {
                var historical = await templates.PublishedAsync(revision, ct) ?? throw new MissingRecord();
                available.Add(new(revision, historical.Name, historical.Number, false, definition.Kind));
            }
            documents.Add(new(definition, chosen, available));
        }
        return new(current?.Version ?? 1, documents);
    }

    public async Task ConfigureAsync(string kind, Guid? revision, int version, CancellationToken ct)
    {
        RequireEditor();
        var definition = StageDocumentCatalog.For(product).SingleOrDefault(document => document.Key == kind) ?? throw new MissingRecord();
        var settings = await work.CurrentSettingsAsync(ct);
        if ((settings?.Version ?? 1) != version) throw new ConcurrentEdit();
        var rules = WorkService.ReadRules(settings);
        var current = rules.GetValueOrDefault(definition.Stage) ?? new FlowRule(null, [], false);
        if (current.StageDocumentRevisionId == revision) return;
        rules[definition.Stage] = current with { StageDocumentRevisionId = revision };
        await work.ConfigureAsync(new(rules, settings?.DocumentTitle ?? product.CaseName, settings?.DocumentRevisionId), ct, version);
    }

    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }

    private WorkEvent RequireSource(WorkView view, StageDocumentDefinition definition, Guid id)
    {
        var source = view.History.SingleOrDefault(item => item.Id == id);
        if (source is null || !Eligible(view, definition, source))
            throw new InvalidData("Finalize a etapa e suas dependências antes de emitir este documento.");
        return source;
    }

    private bool Eligible(WorkView view, StageDocumentDefinition definition, WorkEvent source)
    {
        if (source.Held || source.Stage != definition.Stage) return false;
        var position = Array.FindIndex(view.Workflow?.ToArray() ?? [], stage => stage.Key == definition.Stage);
        if (definition.Key is not ("recibo-devolucao" or "termo-vistoria-locacao") && (source.ResultStep ?? view.Order.Step) <= position) return false;
        if (definition.Key == "termo-vistoria-locacao" && !WorkService.Parse(source.Values).ContainsKey("equipamento")) return false;
        return Sources(view, definition, source).All(item => SourceAt(view, item.Stage, source) is not null);
    }

    private static IEnumerable<DocumentSource> Sources(WorkView view, StageDocumentDefinition definition, WorkEvent source)
    {
        var historicalRepair = definition.Key == "relatorio-manutencao" && view.ClimateRecord is not null
            && (view.ClimateRecord.Repair is not null || view.ClimateOpening is not null)
            && source.ResultCompleted == true && WorkService.Parse(source.Values).GetValueOrDefault(ClimateRecordedRepair.HistoricalReport) == "true";
        return historicalRepair ? definition.Sources.Where(input => input.Stage is "ordens" or "historico") : definition.Sources;
    }

    private static WorkEvent? SourceAt(WorkView view, string stage, WorkEvent anchor)
    {
        if (stage == WorkService.RentalReturnStage && anchor.Stage == WorkService.RentalInspectionStage
            && Guid.TryParse(WorkService.Parse(anchor.Values).GetValueOrDefault(WorkService.RentalReturnOrigin), out var returnId))
            return view.History.SingleOrDefault(item => item.Id == returnId && item.Stage == stage && !item.Held && item.ResultVersion <= anchor.ResultVersion);
        return view.History.LastOrDefault(item => item.Stage == stage && !item.Held && item.ResultVersion <= anchor.ResultVersion);
    }

    private async Task<(Guid? Revision, byte[] Pdf, ClimateReportLayout? Layout)> RenderAsync(WorkView view, StageDocumentDefinition definition,
        WorkEvent source, DateTimeOffset when, bool preview, CancellationToken ct, string? termCode = null,
        ClimateReportLayout? reportLayout = null)
    {
        var issued = Local(when);
        var stage = view.StageDefinitions![definition.Stage];
        var proposal = definition.Key == "proposta-solar" ? await (from revision in db.SolarProposalRevisions.AsNoTracking()
            join root in db.SolarProposals.AsNoTracking() on revision.ProposalId equals root.Id
            where revision.CompanyId == access.CompanyId && revision.BranchId == access.BranchId && revision.OrderId == view.Order.Id
                && revision.RegisteredEventId == source.Id
            select new { revision.Number, revision.Title, revision.ValidUntil, revision.Snapshot, Sequence = root.Number }).SingleOrDefaultAsync(ct) : null;
        var commercial = proposal is null ? null : SolarEngineering.ReadProposalSnapshot(proposal.Snapshot);
        var handover = product.Slug == "energia-solar" && definition.Key == "termo-entrega" ? WorkService.SolarHandoverAt(source) : null;
        var orderTitle = commercial?.Basis.OrderTitle ?? view.Order.Title;
        var lines = new List<string> { product.Name, $"{view.Order.Number} · {orderTitle}", $"{access.Unit.Company} · {access.Unit.Branch}",
            "Cliente: " + (commercial?.Basis.Client ?? view.Client), "Etapa registrada em " + Local(source.Created),
            preview ? "Prévia para conferência" : $"Emissão registrada em {issued} por {access.User.Name}", "" };
        if (product.Slug == "dedetizacao" && definition.Key is ("certificado-servico" or "contrato-servico"))
            lines.AddRange(await PestIssuer.DocumentLinesAsync(db, view.Order.CompanyId, view.Order.BranchId, ct));
        if (product.Slug == "seguranca" && definition.Key == "relatorio-visita" && view.SecurityEquipment is { } securityEquipment)
        {
            if (securityEquipment.ServiceWithoutEquipment) lines.Add("Atendimento sem equipamento vinculado");
            if (securityEquipment.Primary is { } primary) lines.Add("Equipamento principal: " + primary.Label);
            foreach (var asset in securityEquipment.Additional)
                lines.Add("Equipamento adicional: " + asset.Label + (asset.Serial is null ? "" : " · Série " + asset.Serial));
        }
        if (product.Slug == "seguranca" && definition.Key == "relatorio-visita" && view.SecurityItems?.Services is { Length: > 0 } planned)
        {
            lines.Add("Serviços previstos no atendimento");
            lines.AddRange(planned.Select(service => service.Code + " · " + service.Name));
            lines.Add("");
        }
        if (product.Slug == "seguranca" && definition.Key == "relatorio-visita" && view.SecurityQuote is { } quote)
        {
            lines.Add("Escopo aprovado · " + quote.Code);
            lines.Add(quote.Services);
            lines.AddRange(quote.Equipment.Select(item => "Equipamento do orçamento · " + item.Name));
            lines.Add("");
        }
        var title = definition.Title;
        ReportFigure? figure = null;
        var revisionId = commercial is null
            ? handover?.Term?.Template ?? view.StageDocumentRevisions?.GetValueOrDefault(definition.Stage)
            : commercial.Template?.Id;
        SolarProposalTemplate? model = commercial?.Template;
        if (model?.Commercial == true) revisionId = null;
        else if (revisionId is Guid id && id != Guid.Empty)
        {
            var revision = await templates.PublishedAsync(id, ct) ?? throw new MissingRecord();
            model = new(revision.Id, revision.Name, revision.Number, revision.Heading, revision.Body);
        }
        else revisionId = null;
        var templateLines = new List<string>();
        if (model is not null)
        {
            var fields = new Dictionary<string, string>
            {
                ["segmento"] = product.Name, ["empresa"] = access.Unit.Company, ["filial"] = access.Unit.Branch, ["cliente"] = commercial?.Basis.Client ?? view.Client,
                ["ordem"] = orderTitle, ["protocolo"] = view.Order.Number, ["conclusao"] = Local(source.Created), ["etapa"] = stage.Title, ["emissao"] = issued
            };
            if (commercial is not null) SolarEngineering.AddProposalSellerFields(fields, commercial.Seller);
            var document = DocumentTemplates.Render(new(model.Name, model.Heading, model.Body), fields);
            title = document.Heading;
            templateLines.AddRange([model.Name + " · revisão " + model.Number, document.Body, ""]);
            lines.AddRange(templateLines);
        }

        if (product.Slug == "climatizacao" && definition.Key == ClimateReportLayout.DocumentKind)
        {
            var layout = reportLayout ?? (await ClimateReportPolicy.ForCompanyAsync(db, view.Order.CompanyId, ct))?.Layout;
            if (layout is not null)
            {
                if (layout.IncludesValue) access.Require(Permission.Finance);
                var identityBrand = (await ClimateCompanyIdentity.ForDocumentAsync(db, view.Order.CompanyId, ct)).Brand;
                var brand = ClimateOrderReport.Brand(identityBrand, access.Unit.Company);
                var status = preview ? "Prévia para conferência" : $"Emissão registrada em {issued} por {access.User.Name}";
                var pdf = await ClimateOrderReport.CreateAsync(db, view, source, layout, title, [status, .. templateLines], brand, ct);
                return (revisionId, pdf, layout);
            }
        }

        if (definition.Key == "aso" || definition.Kind == "Contrato")
            lines.Add("Documento para revisão e assinatura do responsável.");
        if (definition.Key == "contrato-locacao" && await RentalIndemnities.ContractAsync(db, view.Order, ct) is { Length: > 0 } rentalFees)
        {
            lines.Add("");
            lines.Add("Valores de indenização por unidade");
            foreach (var item in rentalFees)
            {
                lines.Add(item.Code);
                if (item.Damage > 0) lines.Add($"Avaria: {item.Damage.ToString("C", Portuguese)}");
                if (item.Cleaning > 0) lines.Add($"Limpeza adicional: {item.Cleaning.ToString("C", Portuguese)}");
            }
            lines.Add("");
        }
        if (view.ClimateEquipment is { } equipment)
        {
            lines.Add($"Local: {equipment.Place} · {equipment.Address}");
            lines.Add($"Ambiente: {equipment.Room} · {equipment.Usage}");
            if (equipment.Area.HasValue) lines.Add($"Área: {equipment.Area.Value.ToString("0.##", Portuguese)} m²");
            if (equipment.Occupants.HasValue) lines.Add($"Ocupação simultânea: {equipment.Occupants.Value}");
            lines.Add($"Equipamento: {equipment.Code} · {equipment.Model} · {equipment.Manufacturer}");
            if (equipment.ModelCode is not null) lines.Add($"Código do modelo: {equipment.ModelCode}");
            lines.Add($"Identificação: {equipment.Serial} · {ClimateAssets.EquipmentSpecification(equipment.Capacity, equipment.MinimumTemperature, equipment.MaximumTemperature)}");
            if (equipment.Refrigerant.Length > 0) lines.Add($"Refrigerante: {equipment.Refrigerant}");
            if (equipment.PmocNotes.Length > 0) lines.Add($"Dados do PMOC: {equipment.PmocNotes}");
            lines.Add("");
        }
        if (view.ClimateRoutine is { } routine)
        {
            lines.Add($"Rotina: {routine.Name} · execução prevista em {routine.PlannedDay:dd/MM/yyyy}");
            if (routine.Contract is not null) lines.Add("Contrato: " + routine.Contract);
            if (routine.Procedure.Length > 0) lines.Add("Procedimento da rotina: " + routine.Procedure);
            lines.Add("");
        }
        if (view.ClimateProcedure is { } procedure)
        {
            lines.Add($"Procedimento: {procedure.Name} · {procedure.Kind} · revisão {procedure.Revision}");
            lines.Add($"Serviço: {procedure.Service}");
            if (procedure.Source.Length > 0) lines.Add("Fonte: " + procedure.Source);
            if (procedure.Instructions.Length > 0) lines.Add(procedure.Instructions);
            if (definition.Stage == "pmoc")
                foreach (var step in procedure.Fields) lines.Add(step.DisplayLabel);
            lines.Add("");
        }
        if (view.ClimateOpening is { } opening && definition.Key == "relatorio-manutencao")
        {
            var location = opening.Location;
            lines.Add("Local: " + location.Place + (location.Room is null ? "" : " · " + location.Room));
            lines.Add($"{opening.Category} · Prioridade {opening.Priority}");
            lines.Add("Descrição do problema: " + opening.Problem);
            lines.Add("");
        }
        if (view.ClimateRecord is { } visit && definition.Key == "relatorio-manutencao")
        {
            lines.Add($"Data da visita: {visit.Day:dd/MM/yyyy} · {visit.TimeLabel}");
            lines.Add($"Responsável pela execução: {visit.Performer}");
            if (visit.CleaningProduct.Length > 0) lines.Add("Produto de limpeza: " + visit.CleaningProduct);
            if (visit.Parts.Length > 0) lines.Add("Peças utilizadas: " + visit.Parts);
            if (visit.Repair is { } repair)
            {
                lines.Add("Causa do defeito: " + repair.Cause);
                lines.AddRange(repair.Parts.Select(part => "Peça: " + part.Label));
            }
            var signatureFile = await db.ClimateVisitEvidence.AsNoTracking().Where(file => file.CompanyId == view.Order.CompanyId
                && file.BranchId == view.Order.BranchId && file.VisitId == visit.Id && file.Signature)
                .Select(file => file.Content).SingleOrDefaultAsync(ct);
            if (signatureFile is not null)
            {
                var image = ReportImage.Normalize(signatureFile, 650, allowWebp: true);
                if (image is not null)
                    figure = new($"Assinatura da visita · {view.Order.Number}" + (preview ? " · Prévia" : ""), image);
                else lines.Add("Assinatura disponível nos arquivos da visita.");
            }
            lines.Add("");
        }
        if (commercial is null && view.SolarSource?.Layout is { } arrangement)
        {
            lines.Add($"Arranjo fotovoltaico: {arrangement.Reference}");
            lines.Add($"Módulos: {arrangement.Modules} · Inversor: {arrangement.Inverter} · Quantidade: {arrangement.InverterCount}");
            lines.Add("");
        }
        if (product.Slug == "energia-solar" && definition.Key == "termo-entrega")
        {
            if (handover is not null)
            {
                if (preview) termCode = await SolarTermNumbering.IssuedCodeAsync(db, access.CompanyId, access.BranchId, view.Order.Id, source.Id, ct);
                if (termCode is not null) lines.Add($"Termo de entrega {termCode}");
                lines.Add($"Entrega {handover.Code} · Responsável: {handover.Responsible}");
                if (handover.Notes.Length > 0) lines.Add("Observações da entrega: " + handover.Notes);
                if (handover.ProofName is not null) lines.Add("Comprovante: " + handover.ProofName);
                lines.Add("");
            }
            if (SourceAt(view, SolarEngineering.ConnectionStage, source) is { } approved && WorkService.SolarConnectionAt(approved) is { } connection)
            {
                lines.Add($"Homologação {connection.Code} · {connection.Distributor}");
                lines.Add($"Protocolo {connection.Protocol} em {connection.Submitted:dd/MM/yyyy} · aprovado em {connection.Approved:dd/MM/yyyy}");
                lines.Add("");
            }
            var delivered = WorkService.SolarTechnicalDocumentsAt(source);
            if (delivered.Count > 0)
            {
                lines.Add("Documentação entregue");
                foreach (var item in delivered)
                    lines.Add($"{item.Code} · revisão {item.Revision} · {item.Kind} · {item.Title}");
                lines.Add("");
            }
        }
        if (commercial is null && definition.Stage == "propostas" && view.SolarSource?.Comparison is { } comparison)
        {
            lines.Add($"Comparação de cenários: {comparison.Code} · revisão {comparison.Version} · cenário {comparison.Scenario}");
            lines.Add($"Economia mensal bruta no primeiro ano: {comparison.MonthlyEconomy.ToString("C", Portuguese)} · horizonte de {comparison.Years} anos");
            lines.Add("");
        }
        if (commercial is not null && proposal is not null)
        {
            lines.AddRange(SolarEngineering.PublicProposalLines(RecordCode.Format(proposal.Sequence, "PS"), proposal.Number,
                proposal.Title, proposal.ValidUntil, commercial));
            lines.Add("");
        }
        foreach (var input in Sources(view, definition, source))
        {
            var record = SourceAt(view, input.Stage, source)!;
            var spec = view.StageDefinitions[input.Stage];
            var data = WorkService.Parse(record.Values);
            lines.Add(spec.Title);
            if (product.Slug == "extintores" && input.Stage == "selos")
            {
                var seals = await work.SealsForEventAsync(view.Order.Id, record.Id, ct);
                foreach (var seal in seals)
                    lines.Add($"{seal.Serial} · Selo {seal.Number} · {seal.Status} · lote {seal.Batch} · {seal.Date.ToString("dd/MM/yyyy", Portuguese)} · {seal.Actor}");
                if (seals.Count > 0) data.Remove("selo");
            }
            foreach (var field in spec.Fields.Where(field => input.Fields.Contains(field.Key)
                || input.Stage == "checklists" && (field.Key.StartsWith("item_", StringComparison.Ordinal)
                    || field.Key.StartsWith(SecurityOrderContent.CheckPrefix, StringComparison.Ordinal))
                || input.Stage == "ordens" && view.ClimateProcedure is not null && field.Key.StartsWith("procedimento_", StringComparison.Ordinal)
                || product.Slug == "extintores" && input.Stage == "inspecoes" && field.Group is not null && field.Kind != "file"))
            {
                if (data.TryGetValue(field.Key, out var value)) lines.Add(field.DisplayLabel + ": " + Format(field, value));
            }
            if (input.Stage == "checklists" && view.Checklist is { } checklist) lines.Add($"Checklist {checklist.Name} · revisão {checklist.Revision}");
            if (record.Evidence is { Length: > 0 })
            {
                using var evidence = JsonDocument.Parse(record.Evidence);
                var root = evidence.RootElement;
                if (root.TryGetProperty("photo", out var photo) && photo.ValueKind == JsonValueKind.String) lines.Add("Foto disponível no histórico da ordem.");
                if (root.TryGetProperty("signature", out var signature) && signature.ValueKind == JsonValueKind.String) lines.Add("Assinatura coletada disponível no histórico da ordem.");
            }
            lines.Add("");
        }
        handover?.Term?.AppendSections(lines);
        var footer = handover?.Term?.PageInitials == true ? SolarHandoverTermDefaults.InitialsLine : null;
        var documentBrand = product.Slug switch
        {
            "extintores" => await WorkshopCompanyAccount.DocumentBrandAsync(db, view.Order.CompanyId, access.Unit.Company, ct),
            "agua-e-gas" => await WaterDocumentBrand.CurrentAsync(db, view.Order.CompanyId, access.Unit.Company, ct),
            _ => (await ClimateCompanyIdentity.ForDocumentAsync(db, view.Order.CompanyId, ct)).Brand
        };
        return (revisionId, PdfReport.Create(title, lines, figure: figure, footerLine: footer, brand: documentBrand), null);
    }

    private static string Format(Field field, string value) => field.Kind switch
    {
        "date" when DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) => day.ToString("dd/MM/yyyy", Portuguese),
        "money" when decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) => amount.ToString("C", Portuguese),
        "decimal" when field.Key.StartsWith("item_", StringComparison.Ordinal)
            && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var measurement) => measurement.ToString(Portuguese),
        "flag" or "check" => value is "true" or "on" ? "Sim" : "Não",
        _ => value
    };
}
