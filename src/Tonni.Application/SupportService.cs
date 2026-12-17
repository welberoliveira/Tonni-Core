using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record Upload(string Name, Stream Content, long Length);
public sealed record NewTicket(string Subject, string Category, string Priority, string Text, Guid? Operation = null);
public sealed record EditTicket(string Subject, string Category, string Priority, int Version);
public sealed record TicketEntry(Ticket Ticket, string Company, string Branch);
public sealed record ConversationMessage(TicketMessage Message, IReadOnlyList<TicketFile> Files);
public sealed record Conversation(TicketEntry Header, IReadOnlyList<ConversationMessage> Messages, IReadOnlyList<TicketHistory> StatusHistory, bool MayReply, bool MayManage);
public sealed record Attachment(TicketFile File, byte[] Data);
public sealed record WorkshopTicketSummary(Ticket Ticket, string? LastMessage);
public sealed record WorkshopSupportPage(IReadOnlyList<WorkshopTicketSummary> Tickets, int Total, int Page, int Pages);

public sealed class SupportService(TonniDb db, Access access, AccessService security, IObjectStore storage, FileVerification verifier)
{
    public const int UploadLimit = 3 * 1024 * 1024;
    public static readonly string[] Categories = ["Funcionamento do sistema", "Dúvida de uso", "Acesso e permissões", "Sugestão"];
    public static readonly string[] Priorities = ["Baixa", "Normal", "Alta"];

    private IQueryable<Ticket> Visible(bool queue)
    {
        if (queue)
        {
            if (!access.Support) throw new AccessDenied();
            return db.ProductSlug == "energia-solar"
                ? db.Tickets.Where(ticket => db.Companies.IgnoreQueryFilters().Any(company => company.Id == ticket.CompanyId && company.SolarClosedAt == null))
                : db.ProductSlug == "locacao"
                    ? db.Tickets.Where(ticket => db.Companies.IgnoreQueryFilters().Any(company => company.Id == ticket.CompanyId && company.RentalClosedAt == null))
                    : db.Tickets;
        }
        access.Require(Permission.Support);
        var scoped = db.Tickets.Where(item => item.CompanyId == access.CompanyId && item.BranchId == access.BranchId);
        return access.Unit.Administrator ? scoped : scoped.Where(item => item.AuthorId == access.User.Id);
    }

    public async Task<IReadOnlyList<TicketEntry>> ListAsync(bool queue, string? query, string? status, int offset, int take, CancellationToken ct) =>
        await Entries(Filtered(queue, query, status).OrderByDescending(item => item.Updated).ThenBy(item => item.Id)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(take, 1, 100))).ToListAsync(ct);

    public async Task<WorkshopSupportPage> WorkshopListAsync(string? query, string? status, int page, int size, CancellationToken ct)
    {
        RequireWorkshopHelp();
        var term = CompanyService.Text(query, "Busca do chamado", 100, required: false);
        var rows = Filtered(false, term, status);
        var total = await rows.CountAsync(ct);
        var take = Math.Clamp(size, 1, 100);
        var pages = Math.Max(1, (total + take - 1) / take);
        page = Math.Clamp(page, 1, pages);
        var pageRows = rows.OrderByDescending(ticket => ticket.Updated).ThenBy(ticket => ticket.Id)
            .Skip((page - 1) * take).Take(take);
        var tickets = db.ProductSlug == "extintores"
            ? await pageRows.Select(ticket => new WorkshopTicketSummary(ticket,
                db.Messages.AsNoTracking().Where(message => message.CompanyId == ticket.CompanyId
                    && message.BranchId == ticket.BranchId && message.TicketId == ticket.Id)
                    .OrderByDescending(message => message.Sequence)
                    .Select(message => message.Text.Length > 160 ? message.Text.Substring(0, 160) + "…" : message.Text)
                    .FirstOrDefault())).ToListAsync(ct)
            : await pageRows.Select(ticket => new WorkshopTicketSummary(ticket, null)).ToListAsync(ct);
        if (tickets.Any(ticket => ticket.LastMessage is not null))
        {
            security.Log(access.BranchId, "suporte.lista_resumo");
            await db.SaveChangesAsync(ct);
        }
        return new(tickets, total, page, pages);
    }

    public void RequireWorkshopHelp()
    {
        if (!WorkshopSupportGuide.Supports(db.ProductSlug)) throw new MissingRecord();
        access.Require(Permission.Support);
    }

    private IQueryable<Ticket> Filtered(bool queue, string? query, string? status)
    {
        var rows = Visible(queue).AsNoTracking();
        if (TicketStates.All.Contains(status)) rows = rows.Where(item => item.Status == status);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var text = query.Trim();
            var sequence = RecordCode.Parse(text, RecordCode.TicketPrefix).GetValueOrDefault();
            var legacyPattern = RecordCode.LegacyIdPrefix(text, "SUP", minimumLength: 1) is { } fragment ? fragment + "%" : null;
            rows = legacyPattern is not null
                ? rows.Where(item => EF.Functions.Like(item.Id.ToString().Replace("-", ""), legacyPattern))
                : rows.Where(item => item.SequenceNumber == sequence
                    || EF.Functions.Like(item.Subject, "%" + text + "%"));
        }
        return rows;
    }

    public async Task<Conversation> GetAsync(Guid id, bool queue, CancellationToken ct)
    {
        var header = await Entries(Visible(queue).AsNoTracking().Where(item => item.Id == id)).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        await RequireAvailableAsync(header.Ticket, ct);
        var messages = await db.Messages.AsNoTracking().Where(item => item.TicketId == id).OrderBy(item => item.Sequence).ToListAsync(ct);
        var files = await db.Files.AsNoTracking().Where(item => db.Messages.Any(message => message.TicketId == id && message.Id == item.MessageId)).ToListAsync(ct);
        var statuses = await db.TicketHistory.AsNoTracking().Where(item => item.TicketId == id).OrderBy(item => item.Created).ToListAsync(ct);
        security.Log(id, "suporte.consultar", company: header.Ticket.CompanyId, branch: header.Ticket.BranchId);
        await db.SaveChangesAsync(ct);
        var mayManage = queue || header.Ticket.AuthorId == access.User.Id;
        return new Conversation(header, messages.Select(item => new ConversationMessage(item, files.Where(file => file.MessageId == item.Id).ToArray())).ToArray(),
            statuses, mayManage && header.Ticket.Status != TicketStates.Cancelled, mayManage);
    }

    private IQueryable<TicketEntry> Entries(IQueryable<Ticket> tickets) =>
        from ticket in tickets
        join company in db.Companies on ticket.CompanyId equals company.Id
        join branch in db.Branches on ticket.BranchId equals branch.Id
        orderby ticket.Updated descending, ticket.Id
        select new TicketEntry(ticket, company.Name, branch.Name);

    public async Task<Guid> OpenAsync(NewTicket input, IReadOnlyList<Upload> uploads, CancellationToken ct)
    {
        access.Require(Permission.Support);
        ValidateClassification(input.Category, input.Priority);
        if (input.Operation == Guid.Empty) throw new InvalidData("Informe uma chave de abertura válida.");
        var subject = CompanyService.Text(input.Subject, "Assunto", 100);
        var text = CompanyService.Text(input.Text, "Mensagem", 1200);
        var attachments = await ReadUploadsAsync(uploads, ct);

        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        string? openingHash = null;
        if (input.Operation is Guid operation)
        {
            openingHash = HashOpening(subject, input.Category, input.Priority, text, attachments);
            var prior = await db.Tickets.AsNoTracking().SingleOrDefaultAsync(ticket => ticket.CompanyId == access.CompanyId
                && ticket.BranchId == access.BranchId && ticket.AuthorId == access.User.Id && ticket.OpeningOperationId == operation, ct);
            if (prior is not null)
            {
                if (prior.OpeningHash != openingHash) throw new ConcurrentEdit("Esta abertura já foi usada com outros dados. Consulte o chamado original.");
                return prior.Id;
            }
        }

        await VerifyUploadsAsync(attachments, ct);
        var now = DateTimeOffset.UtcNow;
        var ticket = new Ticket { CompanyId = access.CompanyId, BranchId = access.BranchId, Subject = subject, Category = input.Category,
            Priority = input.Priority, AuthorId = access.User.Id, Created = now, Updated = now, OpeningOperationId = input.Operation, OpeningHash = openingHash };
        db.Tickets.Add(ticket);
        AddHistory(ticket, now);
        await AppendMessageAsync(ticket, false, text, attachments, now, ct);
        return ticket.Id;
    }

    public async Task EditAsync(Guid id, bool queue, EditTicket input, CancellationToken ct)
    {
        var ticket = await ManageAsync(id, queue, input.Version, ct);
        if (ticket.Status is TicketStates.Cancelled or TicketStates.Closed) throw new InvalidData("Reabra o chamado antes de editar.");
        ValidateClassification(input.Category, input.Priority);
        ticket.Subject = CompanyService.Text(input.Subject, "Assunto", 100);
        ticket.Category = input.Category;
        ticket.Priority = input.Priority;
        ticket.Version++;
        ticket.Updated = DateTimeOffset.UtcNow;
        security.Log(id, "suporte.editar", company: ticket.CompanyId, branch: ticket.BranchId);
        await SaveAsync(ct);
    }

    public async Task SetCancelledAsync(Guid id, bool queue, bool cancelled, int version, CancellationToken ct)
    {
        var ticket = await ManageAsync(id, queue, version, ct);
        if (!cancelled && ticket.Status is not (TicketStates.Cancelled or TicketStates.Closed))
            throw new InvalidData("Selecione um chamado cancelado ou resolvido para reabrir.");
        await UpdateStatusAsync(ticket, cancelled ? TicketStates.Cancelled : TicketStates.Open, ct);
    }

    private async Task<Ticket> ManageAsync(Guid id, bool queue, int version, CancellationToken ct)
    {
        var ticket = await Visible(queue).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await RequireAvailableAsync(ticket, ct);
        if (!queue && ticket.AuthorId != access.User.Id) throw new AccessDenied();
        if (ticket.Version != version) throw new ConcurrentEdit("O chamado recebeu uma atualização.");
        return ticket;
    }

    private static void ValidateClassification(string category, string priority)
    {
        if (!Categories.Contains(category) || !Priorities.Contains(priority))
            throw new InvalidData("Selecione a categoria e a prioridade do chamado.");
    }

    public async Task ReplyAsync(Guid id, bool queue, string text, IReadOnlyList<Upload> uploads, int version, CancellationToken ct)
    {
        var ticket = await Visible(queue).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await RequireAvailableAsync(ticket, ct);
        if (!queue && ticket.AuthorId != access.User.Id) throw new AccessDenied();
        if (ticket.Version != version) throw new ConcurrentEdit("O chamado recebeu uma atualização. Confira o histórico e responda novamente.");
        if (ticket.Status == TicketStates.Cancelled) throw new InvalidData("Reabra o chamado antes de responder.");
        var message = CompanyService.Text(text, "Mensagem", 1200);
        var attachments = await ReadUploadsAsync(uploads, ct);
        await VerifyUploadsAsync(attachments, ct);
        var now = DateTimeOffset.UtcNow;
        ticket.Updated = now;
        ticket.Version++;
        await AppendMessageAsync(ticket, queue, message, attachments, now, ct);
    }

    public async Task ChangeStatusAsync(Guid id, string status, int version, CancellationToken ct)
    {
        var ticket = await Visible(true).SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        await RequireAvailableAsync(ticket, ct);
        if (!TicketStates.All.Contains(status)) throw new InvalidData("Selecione uma situação válida.");
        if (ticket.Version != version) throw new ConcurrentEdit("O chamado recebeu uma atualização.");
        await UpdateStatusAsync(ticket, status, ct);
    }

    private async Task UpdateStatusAsync(Ticket ticket, string status, CancellationToken ct)
    {
        if (ticket.Status == status) return;
        if (status is TicketStates.Open or TicketStates.Active
            && !await DbScope.LockActiveBranchAsync(db, ticket.CompanyId, ticket.BranchId, ct))
            throw new InvalidData("Restaure a filial antes de reabrir o chamado.");
        ticket.Status = status;
        ticket.Updated = DateTimeOffset.UtcNow;
        ticket.Version++;
        AddHistory(ticket, ticket.Updated);
        security.Log(ticket.Id, "suporte.situacao", company: ticket.CompanyId, branch: ticket.BranchId);
        await SaveAsync(ct);
    }

    public async Task<Attachment> GetFileAsync(Guid ticketId, Guid fileId, bool queue, CancellationToken ct)
    {
        var ticket = await Visible(queue).AsNoTracking().SingleOrDefaultAsync(item => item.Id == ticketId, ct) ?? throw new MissingRecord();
        await RequireAvailableAsync(ticket, ct);
        var file = await (from item in db.Files.AsNoTracking() join message in db.Messages.AsNoTracking() on item.MessageId equals message.Id
            where message.TicketId == ticket.Id && item.Id == fileId select item).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();
        var content = await storage.GetAsync(file.ObjectKey, ct) ?? throw new MissingRecord();
        security.Log(file.Id, "suporte.arquivo", company: ticket.CompanyId, branch: ticket.BranchId);
        await db.SaveChangesAsync(ct);
        return new Attachment(file, content);
    }

    private async Task RequireAvailableAsync(Ticket ticket, CancellationToken ct)
    {
        if (db.ProductSlug == "energia-solar" && !await DbScope.LockOpenSolarCompanyAsync(db, ticket.CompanyId, ct)) throw new MissingRecord();
        if (db.ProductSlug == "locacao" && !await DbScope.LockOpenRentalCompanyAsync(db, ticket.CompanyId, ct)) throw new MissingRecord();
    }

    private sealed record PreparedUpload(string Name, string MediaType, byte[] Bytes);

    private static async Task<IReadOnlyList<PreparedUpload>> ReadUploadsAsync(IReadOnlyList<Upload> uploads, CancellationToken ct)
    {
        if (uploads.Count > 12 || uploads.Any(item => item.Length > UploadLimit) || uploads.Sum(item => item.Length) > UploadLimit)
            throw new InvalidData("Anexe até 12 arquivos somando no máximo 3 MB por envio.");

        var ready = new List<PreparedUpload>(uploads.Count);
        foreach (var upload in uploads)
        {
            if (upload.Length < 1) throw new InvalidData("Selecione um arquivo com conteúdo.");
            var bytes = new byte[(int)upload.Length];
            try { await upload.Content.ReadExactlyAsync(bytes, ct); }
            catch (EndOfStreamException) { throw new InvalidData("A verificação do anexo impediu o envio."); }
            var extra = new byte[1];
            if (await upload.Content.ReadAsync(extra.AsMemory(), ct) != 0)
                throw new InvalidData("A verificação do anexo impediu o envio.");
            var name = CompanyService.Text(Path.GetFileName(upload.Name.Replace('\\', '/')), "Nome do arquivo", 120);
            var media = FileVerification.MediaType(name, bytes)
                ?? throw new InvalidData("Envie imagens PNG, JPEG ou WebP, documentos PDF, TXT ou CSV compatíveis.");
            ready.Add(new(name, media, bytes));
        }
        return ready;
    }

    private async Task VerifyUploadsAsync(IReadOnlyList<PreparedUpload> attachments, CancellationToken ct)
    {
        foreach (var file in attachments)
            if (!await verifier.CleanAsync(file.Bytes, ct))
                throw new InvalidData("A verificação do anexo impediu o envio.");
    }

    private static string HashOpening(string subject, string category, string priority, string text, IReadOnlyList<PreparedUpload> attachments) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            subject, category, priority, text,
            attachments = attachments.Select(file => new { file.Name, file.MediaType, Hash = Convert.ToHexString(SHA256.HashData(file.Bytes)) })
        })));

    private async Task AppendMessageAsync(Ticket ticket, bool fromSupport, string text, IReadOnlyList<PreparedUpload> attachments,
        DateTimeOffset now, CancellationToken ct)
    {
        var message = new TicketMessage { CompanyId = ticket.CompanyId, BranchId = ticket.BranchId, TicketId = ticket.Id,
            AuthorId = access.User.Id, Author = access.User.Name, Sequence = ticket.Version, Support = fromSupport, Text = text, Created = now };
        var ready = attachments.Select(item => (File: new TicketFile { CompanyId = ticket.CompanyId, BranchId = ticket.BranchId,
            MessageId = message.Id, Name = item.Name, MediaType = item.MediaType, Length = item.Bytes.Length,
            ObjectKey = $"{ticket.CompanyId:N}/{ticket.BranchId:N}/{Guid.NewGuid():N}" }, item.Bytes)).ToArray();

        var written = new List<string>();
        try
        {
            foreach (var (file, bytes) in ready)
            {
                await storage.PutAsync(file.ObjectKey, bytes, file.MediaType, ct);
                written.Add(file.ObjectKey);
            }
            db.Messages.Add(message);
            db.Files.AddRange(ready.Select(item => item.File));
            security.Log(ticket.Id, fromSupport ? "suporte.resposta_equipe" : "suporte.mensagem", company: ticket.CompanyId, branch: ticket.BranchId);
            await SaveAsync(ct);
        }
        catch
        {
            foreach (var key in written)
            {
                try { await storage.DeleteAsync(key, CancellationToken.None); }
                catch (Amazon.Runtime.AmazonServiceException) { /* Orphaned objects remain private and unreferenced. */ }
            }
            throw;
        }
    }

    private void AddHistory(Ticket ticket, DateTimeOffset now) => db.TicketHistory.Add(new TicketHistory
    {
        CompanyId = ticket.CompanyId, BranchId = ticket.BranchId, TicketId = ticket.Id, ActorId = access.User.Id, Status = ticket.Status, Created = now
    });

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit("O chamado foi atualizado por outro usuário."); }
        catch (DbUpdateException ex) when (ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("O chamado foi atualizado por outro usuário."); }
    }
}
