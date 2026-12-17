using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed partial class ClimateServiceVisits
{
    public async Task<Guid> SaveAsync(Guid? id, ClimateServiceVisitInput input, CancellationToken ct)
    {
        await LockAsync(ct, true);
        var key = id ?? input.Operation;
        var selectedOrders = input.Orders ?? [];
        var selectedEquipment = input.Equipment ?? [];
        if (id.HasValue || selectedOrders.Length > 0)
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        if (selectedEquipment.Length > 0)
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersCreate);
        var selection = selectedOrders.Concat(selectedEquipment).ToArray();
        if (key == Guid.Empty || input.Day.Year is < 2000 or > 2100)
            throw new InvalidData("Informe a data da visita e identifique o envio.");
        if (selection.Length is 0 or > SelectionLimit || selection.Any(item => item == Guid.Empty)
            || selectedOrders.Distinct().Count() != selectedOrders.Length || selectedEquipment.Distinct().Count() != selectedEquipment.Length)
            throw new InvalidData($"Selecione de 1 a {SelectionLimit} ordens ou equipamentos sem repetições.");
        DateTimeOffset? starts = null;
        DateTimeOffset? ends = null;
        if (input.Time is TimeOnly time)
        {
            var minutes = input.Minutes ?? 60;
            if (minutes is < 15 or > 480 || time.Ticks % TimeSpan.TicksPerMinute != 0
                || time.Ticks + TimeSpan.FromMinutes(minutes).Ticks >= TimeSpan.TicksPerDay)
                throw new InvalidData("Informe um horário com duração de 15 a 480 minutos no mesmo dia.");
            starts = ClimateAgenda.At(input.Day, time);
            ends = starts.Value.AddMinutes(minutes);
        }
        var note = CompanyService.Text(input.Note, "Observações", 1000, false);
        var fingerprint = Fingerprint(new { input.Client, input.Place, input.Technician, input.Day, starts, ends, note,
            Orders = selectedOrders.Order().ToArray(), Equipment = selectedEquipment.Order().ToArray() });
        var visit = await Local(db.ClimateServiceVisits).SingleOrDefaultAsync(row => row.Id == key, ct);
        if (id.HasValue && visit is null) throw new MissingRecord();
        if (id is null && visit is not null)
        {
            if (visit.Submission == fingerprint) return key;
            throw new ConcurrentEdit("Este identificador de visita já foi utilizado.");
        }
        if (visit is not null)
        {
            EnsurePlannable(visit, input.Version);
            if (visit.ClientUnitId != input.Client || visit.PlaceId != input.Place)
                throw new InvalidData("O cliente e o local foram definidos no cadastro da visita.");
        }
        if (!await (from place in Local(db.ClimatePlaces) join unit in Local(db.ClientUnits) on place.ClientUnitId equals unit.Id
                    where place.Id == input.Place && unit.Id == input.Client && place.Active && unit.Active select place.Id).AnyAsync(ct))
            throw new InvalidData("Selecione um local ativo do cliente na filial.");
        await work.ValidateAssignmentAsync(input.Technician, ct);
        if (input.Technician is Guid technician && starts.HasValue)
        {
            await CheckTimeAsync(db, Company, Branch, technician, starts.Value, ends!.Value, key, ct);
            if (await Local(db.ClimateVisits).AnyAsync(other => other.TechnicianId == technician && other.Cancelled == null
                && other.Starts < ends && other.Ends > starts, ct))
                throw new ConcurrentEdit("O profissional já tem uma visita nesse horário.");
        }

        var links = visit is null ? [] : await Local(db.ClimateServiceVisitOrders)
            .Where(row => row.VisitId == key && row.Released == null).ToArrayAsync(ct);
        var orderIds = selectedOrders.Union(links.Select(row => row.OrderId)).ToArray();
        var orderRows = await Local(db.Orders).AsNoTracking().Where(row => orderIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, ct);
        if (orderRows.Count != orderIds.Length) throw new MissingRecord();
        if (selectedOrders.Any(orderId => orderRows[orderId].AssignedId != input.Technician)
            || selectedEquipment.Length > 0 && input.Technician.HasValue)
            ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersAssign);
        foreach (var order in orderRows.Values)
        {
            if (!await work.MayScheduleStageAsync(order, "ordens", ct) ||
                await Local(db.ClimateRecordedVisits).AnyAsync(row => row.OrderId == order.Id, ct))
                throw new InvalidData("Uma das ordens selecionadas já iniciou a execução ou foi encerrada.");
        }
        if (await Local(db.ClimateServiceVisitOrders).AnyAsync(row => selectedOrders.Contains(row.OrderId)
                && row.VisitId != key && row.Released == null, ct) ||
            await Local(db.ClimateVisits).AnyAsync(row => selectedOrders.Contains(row.OrderId) && row.Cancelled == null, ct))
            throw new ConcurrentEdit("Uma das ordens selecionadas já está em outra visita.");

        var equipmentIds = new HashSet<Guid>();
        foreach (var orderId in selectedOrders)
            equipmentIds.Add(VerifyAsset(await ClimateAssets.OrderEquipmentAsync(db, Company, Branch, orderId, ct)).EquipmentId);
        var newAssets = new List<ClimateEquipmentSnapshot>(selectedEquipment.Length);
        foreach (var assetId in selectedEquipment)
        {
            var asset = await ClimateAssets.FindSnapshotAsync(db, Company, Branch, assetId, ct);
            if (!equipmentIds.Add(VerifyAsset(asset).EquipmentId))
                throw new InvalidData("O equipamento já está representado por uma ordem selecionada.");
            newAssets.Add(asset);
        }
        ClimateEquipmentSnapshot VerifyAsset(ClimateEquipmentSnapshot? snapshot)
        {
            if (snapshot is null || snapshot.PlaceId != input.Place || snapshot.ClientUnitId != input.Client)
                throw new InvalidData("Todas as ordens e equipamentos devem pertencer ao local selecionado.");
            return snapshot;
        }

        if (visit is null)
        {
            visit = new() { Id = key, CompanyId = Company, BranchId = Branch, ClientUnitId = input.Client,
                PlaceId = input.Place, Submission = fingerprint };
            db.ClimateServiceVisits.Add(visit);
        }
        else
        {
            if (visit.PlannedOn != input.Day || visit.TechnicianId != input.Technician) visit.Automatic = false;
            visit.Version++;
        }
        visit.PlannedOn = input.Day;
        visit.Starts = starts;
        visit.Ends = ends;
        visit.TechnicianId = input.Technician;
        visit.Note = note;
        foreach (var link in links.Where(row => !selectedOrders.Contains(row.OrderId))) link.Released = Now;
        await db.SaveChangesAsync(ct);

        foreach (var orderId in selectedOrders)
        {
            var order = orderRows[orderId];
            if (order.AssignedId != input.Technician || WorkService.DueDay(order.Due) != input.Day)
                await work.EditAsync(order.Id, new(order.Title, order.ClientUnitId, input.Technician, input.Day, order.Version),
                    ct, throughClimateAgenda: true);
        }
        var newOrders = new List<Guid>();
        foreach (var asset in newAssets)
            newOrders.Add(await work.CreateAsync(new($"Atendimento · {asset.Code}", input.Client, input.Technician, input.Day,
                asset.EquipmentId), ct));
        foreach (var orderId in selectedOrders.Except(links.Select(row => row.OrderId)).Concat(newOrders))
            AddLink(db, Company, Branch, key, orderId);
        audit.Log(key, id.HasValue ? "clima.visita_conjunta_editar" : "clima.visita_conjunta_criar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task ArriveAsync(Guid id, int version, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        await LockAsync(ct);
        var visit = await FindAsync(id, ct);
        if (visit.Arrived.HasValue && visit.ArrivalActorId == access.User.Id) return;
        EnsurePlannable(visit, version);
        if (visit.TechnicianId is not Guid technician) throw new InvalidData("Defina o técnico responsável antes da chegada.");
        await work.ValidateAssignmentAsync(technician, ct);
        if (await Local(db.ClimateServiceVisits).AnyAsync(row => row.Id != id && row.TechnicianId == technician &&
            row.Arrived != null && row.Closed == null && row.Cancelled == null, ct))
            throw new ConcurrentEdit("Encerre a visita em atendimento antes de registrar outra chegada.");
        var arrival = Now;
        visit.Arrived = arrival;
        var members = Local(db.ClimateServiceVisitOrders).Where(row => row.VisitId == id && row.Released == null);
        var timedOrders = await Local(db.Orders).Where(order => order.ClimateTimingPriority != null && order.ClimateArrivedAt == null &&
            order.ClimateResolvedAt == null && !order.Archived && order.Closed == null && members.Any(link => link.OrderId == order.Id)).ToListAsync(ct);
        foreach (var order in timedOrders)
        {
            order.ClimateArrivedAt = arrival;
            order.Version++;
        }
        visit.ArrivalActorId = access.User.Id;
        visit.Version++;
        audit.Log(id, "clima.visita_conjunta_chegada");
        await db.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(Guid id, int version, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        await LockAsync(ct, true);
        var visit = await FindAsync(id, ct);
        if (visit.Cancelled.HasValue) return;
        EnsurePlannable(visit, version);
        var links = await Local(db.ClimateServiceVisitOrders).Where(row => row.VisitId == id && row.Released == null).ToListAsync(ct);
        var at = Now;
        visit.Cancelled = at;
        visit.Version++;
        foreach (var link in links) link.Released = at;
        audit.Log(id, "clima.visita_conjunta_cancelar");
        await db.SaveChangesAsync(ct);
    }

    public async Task FinishAsync(Guid id, ClimateServiceVisitFinish input, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersEdit);
        await LockAsync(ct);
        var visit = await FindAsync(id, ct);
        var signer = CompanyService.Text(input.Signer, "Nome de quem assinou", 150);
        var conclusion = CompanyService.Text(input.Conclusion, "Resumo do atendimento", 1200);
        var drawing = ClimateVisitRegistration.DrawnSignature(input.Signature) ??
            throw new InvalidData("Colha a assinatura do responsável pelo local.");
        var hash = Fingerprint(new { signer, conclusion, Signature = Convert.ToHexString(SHA256.HashData(drawing.Content)) });
        if (visit.Closed.HasValue && visit.ClosingActorId == access.User.Id && visit.ClosingProof == hash) return;
        if (visit.Version != input.Version || visit.Closed.HasValue || visit.Cancelled.HasValue) throw new ConcurrentEdit();
        if (visit.Arrived is not DateTimeOffset arrived) throw new InvalidData("Registre a chegada antes de concluir a visita.");
        var members = await MembersAsync(id, null, ct);
        if (members.Length == 0 || members.Any(row => row.Execution is null))
            throw new InvalidData("Registre a execução de todas as ordens vinculadas antes de concluir a visita.");
        if (FileVerification.MediaType(drawing.Name, drawing.Content) != "image/png" || !ReportImage.ContainsDrawnSignature(drawing.Content) ||
            ReportImage.Normalize(drawing.Content, 650) is not { } picture)
            throw new InvalidData("Colha uma assinatura legível em PNG.");
        try
        {
            if (!await verification.CleanAsync(drawing.Content, ct)) throw new InvalidData("A verificação de segurança não liberou a assinatura.");
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
        {
            throw new InvalidData("A verificação de arquivos está indisponível. Repita o envio.");
        }
        var header = await HeaderAsync(id, ct);
        var closed = Now;
        var lines = new List<string>
        {
            $"{access.Unit.Company} · {access.Unit.Branch}", $"Cliente: {header.Client}", $"Local: {header.Place}",
            $"Técnico: {header.Technician}", $"Data planejada: {header.Day:dd/MM/yyyy}", $"Chegada registrada: {Stamp(arrived)}",
            $"Conclusão registrada: {Stamp(closed)}", $"Responsável pela assinatura: {signer}", "", conclusion, "",
            "Ordens executadas"
        };
        foreach (var item in members)
        {
            var values = WorkService.Parse(item.Execution!);
            lines.Add($"{AssetCode(item.Number)} · {item.Title} · {item.Equipment} · Vence em {WorkService.DueDay(item.Due):dd/MM/yyyy}");
            if (values.TryGetValue("servico", out var service) && !string.IsNullOrWhiteSpace(service)) lines.Add(service);
        }
        var identity = await ClimateCompanyIdentity.ForDocumentAsync(db, visit.CompanyId, ct);
        visit.Report = PdfReport.Create($"Relatório da visita {header.Code}", lines,
            figure: new("Assinatura do responsável pelo local", picture), brand: identity.Brand);
        visit.Closed = closed;
        visit.ClosingActorId = access.User.Id;
        visit.ClosingProof = hash;
        visit.Signer = signer;
        visit.Conclusion = conclusion;
        visit.Version++;
        audit.Log(id, "clima.visita_conjunta_concluir");
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Content, string Name)> DownloadAsync(Guid id, CancellationToken ct)
    {
        ClimatePermissions.RequireOrder(access.Unit, ClimatePermissions.OrdersRead);
        var document = await Visible().AsNoTracking().Where(row => row.Id == id && row.Closed != null)
            .Select(row => new { row.Report, row.SequenceNumber }).SingleOrDefaultAsync(ct);
        if (document?.Report is not { } content) throw new MissingRecord();
        audit.Log(id, "clima.visita_conjunta_relatorio");
        await db.SaveChangesAsync(ct);
        return (content, $"{RecordCode.Format(document.SequenceNumber, Prefix)}-relatorio.pdf");
    }

    private async Task<ClimateServiceVisit> FindAsync(Guid id, CancellationToken ct) =>
        await Visible().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private static void EnsurePlannable(ClimateServiceVisit visit, int version)
    {
        if (visit.Version != version) throw new ConcurrentEdit();
        if (visit.Arrived.HasValue || visit.Closed.HasValue || visit.Cancelled.HasValue)
            throw new InvalidData("Esta visita já saiu do planejamento.");
    }

    private static string Fingerprint<T>(T input) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
}
