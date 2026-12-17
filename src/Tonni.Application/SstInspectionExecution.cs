using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class SstInspections
{
    public async Task<Guid> SaveAsync(Guid? id, SstInspectionInput input, Upload? upload, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var operation = Operation(input.Operation);
        if (!id.HasValue && await Assigned.Where(row => row.OperationId == operation).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct) is Guid repeated)
            return repeated;
        var row = id.HasValue ? await FindAsync(Assigned, id.Value, ct) : new SstInspection { CompanyId = access.CompanyId,
            BranchId = access.BranchId, OperationId = operation };
        if (row.Completed.HasValue && input.Complete && row.CompletionOperation == operation) return row.Id;
        if (id.HasValue) CheckDraft(row, input.Version);

        var parent = await structure.ActiveEstablishmentAsync(input.Establishment, ct);
        var kind = Choice(input.Kind, Kinds, "Selecione o tipo de inspeção.");
        if (id.HasValue && (row.EstablishmentId != parent.Id || row.Kind != kind || row.ChecklistId != input.Checklist))
            throw new InvalidData("Estabelecimento, tipo e checklist são definidos na abertura da inspeção.");
        await RequireGroupAsync(input.Group, parent.Id, ct);
        SstChecklistRevision? pinned = null;
        if (input.Checklist is Guid checklist)
        {
            var number = row.ChecklistRevision ?? await TemplateRevisionAsync(checklist, kind, ct);
            pinned = await RevisionAsync(checklist, number, ct);
        }
        else if (kind == "Checklist") throw new InvalidData("Selecione um checklist de campo para esta inspeção.");

        var owner = (await prevention.AssigneesAsync(ct)).SingleOrDefault(person => person.Id == input.Responsible)
            ?? throw new InvalidData("Selecione um responsável com permissão operacional na filial.");
        var location = CompanyService.Text(input.Location, "Local", 150);
        if (input.Day is DateOnly date && date.Year < 1000) throw new InvalidData("Informe uma data de inspeção válida.");
        var deviation = CompanyService.Text(input.Deviation, "Não conformidade", 1500, false);
        var classification = input.UpdateDeviationContext ? input.DeviationCategory : input.DeviationCategory ?? row.DeviationCategoryId;
        var employment = input.UpdateDeviationContext ? input.ObservedEmployment : input.ObservedEmployment ?? row.ObservedEmployment;
        var contractor = input.UpdateDeviationContext ? input.ObservedContractor : input.ObservedContractor ?? row.ObservedContractorId;
        if (deviation.Length == 0 && input.DeviationCategory.HasValue)
            throw new InvalidData("Descreva a não conformidade antes de selecionar a categoria.");
        if (deviation.Length == 0) classification = null;
        if (classification is Guid category && category != row.DeviationCategoryId
            && !await Local(db.SstDeviationCategories).AnyAsync(item => item.Id == category && item.Active, ct))
            throw new InvalidData("Selecione uma categoria de desvio ativa desta filial.");
        if (string.IsNullOrWhiteSpace(employment)) employment = null;
        if (employment is not null && !SstStructure.EmploymentKinds.Contains(employment))
            throw new InvalidData("Selecione o vínculo observado na inspeção.");
        if (contractor.HasValue && employment != "Terceiro")
            throw new InvalidData("Selecione o vínculo Terceiro para identificar a empresa prestadora.");
        if (contractor is Guid thirdParty && contractor != row.ObservedContractorId
            && !await DbScope.ActiveClientAsync(db, access.CompanyId, access.BranchId, thirdParty, ct))
            throw new InvalidData("Selecione uma prestadora cadastrada e ativa nesta filial.");
        var answers = input.Answers ?? JsonSerializer.Deserialize<Dictionary<int, string?>>(row.Answers) ?? [];
        var questions = pinned is null ? [] : JsonSerializer.Deserialize<string[]>(pinned.Questions) ?? [];
        if (answers.Any(pair => pair.Key < 1 || pair.Key > questions.Length || pair.Value is not null && !Answers.Contains(pair.Value)))
            throw new InvalidData("Confira as respostas permitidas para a revisão selecionada.");
        if (input.Complete)
        {
            if (input.Day is null || input.Day > SstTrainings.Today) throw new InvalidData("Informe a data em que a inspeção foi realizada.");
            if (answers.Count(pair => pair.Value is not null) != questions.Length) throw new InvalidData("Responda todas as perguntas do checklist antes de concluir.");
            if (answers.ContainsValue("Não") && deviation.Length == 0) throw new InvalidData("Descreva a não conformidade das respostas negativas.");
            if ((kind == "Fotográfica" || pinned?.EvidenceRequired == true) && upload is null && !await Files.AnyAsync(file => file.InspectionId == row.Id, ct))
                throw new InvalidData(kind == "Fotográfica" ? "Anexe uma foto antes de concluir." : "Anexe a evidência obrigatória do checklist antes de concluir.");
        }
        var fileData = upload is null ? null : await SstPrevention.ReadEvidenceAsync(upload, verifier, kind == "Fotográfica", ct);

        row.EstablishmentId = parent.Id;
        row.GroupId = input.Group;
        row.ChecklistId = input.Checklist;
        row.ChecklistRevision = pinned?.Revision;
        row.ResponsibleId = owner.Id;
        row.Responsible = owner.Label;
        row.Kind = kind;
        row.Location = location;
        row.Day = input.Day;
        row.Deviation = deviation;
        row.DeviationCategoryId = classification;
        row.ObservedEmployment = employment;
        row.ObservedContractorId = contractor;
        row.Answers = JsonSerializer.Serialize(answers);
        if (id.HasValue) row.Version++;
        else
        {
            row.Number = await NextAsync(Local(db.SstInspections).Select(record => (int?)record.Number), ct);
            db.SstInspections.Add(row);
        }
        if (input.Complete)
        {
            row.Completed = DateTimeOffset.UtcNow;
            row.CompletionOperation = operation;
        }
        SstInspectionEvidence? evidence = null;
        if (fileData is not null && !await Files.AnyAsync(file => file.InspectionId == row.Id && file.OperationId == operation, ct))
            evidence = await StoreAsync(row.Id, operation, fileData, ct);
        try
        {
            await AuditAsync(row.Id, input.Complete ? "sst.inspecao_concluir" : id.HasValue ? "sst.inspecao_editar" : "sst.inspecao_cadastrar", ct);
        }
        catch
        {
            if (evidence is not null) await CleanObjectAsync(evidence.ObjectKey);
            throw;
        }
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        Require();
        access.RequireAdmin();
        await LockAsync(ct);
        var row = await FindAsync(Assigned, id, ct);
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        if (active)
        {
            await structure.ActiveEstablishmentAsync(row.EstablishmentId, ct);
            await RequireGroupAsync(row.GroupId, row.EstablishmentId, ct);
        }
        else if (await Local(db.SstPreventionActions).AnyAsync(action => action.InspectionId == id && action.Active, ct))
            throw new InvalidData("Arquive as ações ativas originadas nesta inspeção primeiro.");
        row.Active = active;
        row.Version++;
        await AuditAsync(id, active ? "sst.inspecao_restaurar" : "sst.inspecao_arquivar", ct);
    }

    public async Task<Guid> AddEvidenceAsync(Guid id, int version, Guid? requestedOperation, Upload upload, CancellationToken ct)
    {
        Require();
        await LockAsync(ct);
        var row = await FindAsync(Assigned, id, ct);
        var operation = Operation(requestedOperation);
        var previous = await Files.AsNoTracking().Where(file => file.InspectionId == id && file.OperationId == operation)
            .Select(file => (Guid?)file.Id).SingleOrDefaultAsync(ct);
        if (previous.HasValue) return previous.Value;
        CheckDraft(row, version);
        var data = await SstPrevention.ReadEvidenceAsync(upload, verifier, row.Kind == "Fotográfica", ct);
        var file = await StoreAsync(id, operation, data, ct);
        try { await db.SaveChangesAsync(ct); }
        catch { await CleanObjectAsync(file.ObjectKey); throw; }
        return file.Id;
    }

    public async Task<SstPreventionFile> EvidenceFileAsync(Guid id, Guid file, CancellationToken ct)
    {
        Require();
        if (!await Visible.AnyAsync(row => row.Id == id, ct)) throw new MissingRecord();
        var evidence = await Files.AsNoTracking().SingleOrDefaultAsync(row => row.InspectionId == id && row.Id == file, ct) ?? throw new MissingRecord();
        var bytes = await storage.GetAsync(evidence.ObjectKey, ct) ?? throw new MissingRecord();
        await AuditAsync(file, "sst.inspecao_baixar", ct);
        return new(bytes, evidence.Name, evidence.MediaType);
    }

    public async Task<SstPreventionFile> ExportAsync(Guid id, CancellationToken ct)
    {
        Require();
        access.Require(Permission.Reports);
        var view = await ReadAsync(id, ct);
        var row = view.Record;
        var data = new List<string> { $"{view.Code} · {row.Kind} · {view.Situation}", $"{view.Employer} · {view.Establishment}",
            $"Local: {row.Location}", $"Responsável: {row.Responsible}", $"Data da inspeção: {row.Day:dd/MM/yyyy}" };
        if (view.Group is not null) data.Add($"Grupo de exposição: {view.Group}");
        if (view.Checklist is { } checklist)
        {
            data.Add($"{checklist.Name} · Revisão {checklist.Revision}");
            var answers = view.Answers;
            data.AddRange(view.Questions.Select((question, index) => $"{index + 1}. {question} · {answers.GetValueOrDefault(index + 1) ?? "Pendente"}"));
        }
        data.AddRange(["", $"Não conformidade: {row.Deviation}"]);
        if (view.DeviationParent is not null) data.Add($"Categoria principal: {view.DeviationParent}");
        if (view.DeviationCategory is not null) data.Add($"Classificação: {view.DeviationCategory}");
        if (row.ObservedEmployment is not null) data.Add($"Vínculo observado: {row.ObservedEmployment}");
        if (view.Contractor is not null) data.Add($"Terceira: {view.Contractor}");
        data.AddRange(view.Evidence.Select(file => $"Evidência: {file.Name} · {file.Author}"));
        await AuditAsync(id, "sst.inspecao_exportar", ct);
        return new(PdfReport.Create("Inspeção de SST", data), $"{view.Code}.pdf");
    }

    private async Task<int> TemplateRevisionAsync(Guid checklist, string kind, CancellationToken ct)
    {
        var matching = kind switch { "Visual" => "Inspeção visual", "Fotográfica" => "Inspeção fotográfica", _ => "Inspeção de campo" };
        return await Templates.Where(row => row.Id == checklist && row.Active && row.Kind == matching).Select(row => (int?)row.Revision)
            .SingleOrDefaultAsync(ct) ?? throw new InvalidData("Escolha um checklist ativo para o tipo de inspeção nesta filial.");
    }

    private async Task RequireGroupAsync(Guid? group, Guid establishment, CancellationToken ct)
    {
        if (group.HasValue && !await Local(db.SstGroups).AnyAsync(row => row.Id == group && row.EstablishmentId == establishment && row.Active, ct))
            throw new InvalidData("Selecione um grupo ativo deste estabelecimento.");
    }

    private static void CheckDraft(SstInspection row, int version)
    {
        CheckVersion(row, version);
        if (row.Completed.HasValue) throw new InvalidData("A inspeção concluída preserva as respostas e as evidências registradas.");
    }

    private async Task<SstInspectionEvidence> StoreAsync(Guid id, Guid operation, SstValidatedEvidence data, CancellationToken ct)
    {
        var key = $"{access.CompanyId:N}/{access.BranchId:N}/sst-inspecoes/{Guid.NewGuid():N}";
        await storage.PutAsync(key, data.Bytes, data.Media, ct);
        var file = new SstInspectionEvidence { CompanyId = access.CompanyId, BranchId = access.BranchId, InspectionId = id,
            OperationId = operation, Name = data.Name, MediaType = data.Media, ObjectKey = key, Author = Author(), Created = DateTimeOffset.UtcNow };
        db.SstInspectionEvidence.Add(file);
        audit.Log(file.Id, "sst.inspecao_anexar");
        return file;
    }

    private async Task CleanObjectAsync(string key)
    {
        try { await storage.DeleteAsync(key, CancellationToken.None); }
        catch (Amazon.Runtime.AmazonServiceException) { /* Objects without a database link remain private. */ }
    }
}
