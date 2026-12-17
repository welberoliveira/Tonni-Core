using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record PestIntakeFormInput(Guid Operation, string? Title, string? Introduction, int Version = 0);
public sealed record PestIntakePost(Guid Operation, int Version, string? Name, string? Phone, string? Email, string? Site, string? Demand);
public sealed record PestIntakeAcceptance(int Version, Guid? Client, bool NewClient, string? Address, string? Document,
    Guid? Seller, DateOnly? FollowUp, string? Site = null, string? ContactName = null, string? Demand = null);
public sealed record PestIntakePublicForm(string Title, string Introduction, int Version);
public sealed record PestIntakeFormRow(Guid Id, string Title, string Introduction, int Version, bool Active);
public sealed record PestIntakeFormDetail(PestIntakeFormRow Form, string? Key);
public sealed record PestWhatsAppContact(string? Phone, string? UserId, string? Profile);
public sealed record PestIntakeRow(Guid Id, string Code, Guid? FormId, string Title, string Name, string Phone, string? Email,
    string Site, DateTimeOffset Created, string Status)
{
    public string Origin => FormId.HasValue ? PestCommercial.FormOrigin : PestCommercial.WhatsAppOrigin;
}
public sealed record PestIntakeRequestDetail(PestIntakeRow Request, int FormVersion, string Demand, DateTimeOffset? Decided,
    Guid? Client, Guid? Opportunity, string? Reason, int Version, string? WhatsAppUserId);
public sealed record PestIntakePage<T>(IReadOnlyList<T> Rows, bool More);

public sealed class PestIntake(TonniDb db, Access access, AccessService audit, Product product, CompanyService clients,
    PestCommercial commercial, IDataProtectionProvider protection)
{
    public const string Path = "/captacao";
    public const string PublicPath = "/solicitar-orcamento";
    public const string Title = "Captação de orçamentos";
    public const string Pending = "Pendente";
    public const string Accepted = "Aproveitada";
    public const string Refused = "Recusada";
    public const string All = "Todas";
    private const int PageSize = 25;
    private const string Prefix = "SC";
    private readonly IDataProtector keys = protection.CreateProtector("Tonni.Dedetizacao.Captacao.v1");

    public static bool CanManage(AllowedUnit unit) => unit.Administrator && unit.Can(Permission.Operations) && unit.Can(Permission.Clients);

    public void Require()
    {
        RequireProduct();
        if (!CanManage(access.Unit)) throw new AccessDenied();
    }

    public async Task<PestIntakePage<PestIntakeFormRow>> FormsAsync(string? query, bool archived, int page, CancellationToken ct)
    {
        Require();
        var term = CompanyService.Text(query, "Busca", 150, false);
        var rows = Forms.AsNoTracking().Where(row => (row.KeyHash == null) == archived);
        if (term.Length > 0) rows = rows.Where(row => row.Title.Contains(term));
        var found = await rows.OrderBy(row => row.Title).ThenBy(row => row.Id)
            .Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        return new(found.Take(PageSize).Select(Summary).ToArray(), found.Length > PageSize);
    }

    public async Task<PestIntakeFormDetail> FormAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Forms.AsNoTracking().SingleOrDefaultAsync(form => form.Id == id, ct) ?? throw new MissingRecord();
        string? key = null;
        if (row.ProtectedKey is string encrypted)
        {
            try { key = keys.Unprotect(encrypted); }
            catch (CryptographicException) { key = null; }
        }
        await LogAsync(id, "dedet.captacao_formulario_consultar", ct);
        return new(Summary(row), key);
    }

    public async Task<Guid> SaveAsync(Guid? id, PestIntakeFormInput input, CancellationToken ct)
    {
        await LockAsync(ct);
        var title = CompanyService.Text(input.Title, "Nome do formulário", 120);
        var introduction = CompanyService.Text(input.Introduction, "Apresentação", 450, false);
        if (id is null && input.Operation == Guid.Empty) throw new InvalidData("Identifique a gravação do formulário.");
        var row = id.HasValue
            ? await Forms.SingleOrDefaultAsync(form => form.Id == id, ct)
            : await Forms.SingleOrDefaultAsync(form => form.OperationId == input.Operation, ct);
        if (id is null)
        {
            if (row is not null)
            {
                if (row.Title == title && row.Introduction == introduction && row.Version == 1) return row.Id;
                throw new ConcurrentEdit("Este envio já criou outro formulário.");
            }
            row = new() { OperationId = input.Operation, CompanyId = access.CompanyId, BranchId = access.BranchId };
            db.PestIntakeForms.Add(row);
            Issue(row);
        }
        else
        {
            if (row is null) throw new MissingRecord();
            if (row.Version != input.Version) throw new ConcurrentEdit();
            row.Version++;
        }
        row.Title = title;
        row.Introduction = introduction;
        await LogAsync(row.Id, id.HasValue ? "dedet.captacao_formulario_editar" : "dedet.captacao_formulario_criar", ct);
        return row.Id;
    }

    public async Task SetLinkAsync(Guid id, int version, bool active, bool rotate, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Forms.SingleOrDefaultAsync(form => form.Id == id, ct) ?? throw new MissingRecord();
        if (row.Version != version) throw new ConcurrentEdit();
        if (rotate && (!active || row.KeyHash is null)) throw new InvalidData("Restaure o formulário para renovar o link.");
        if (!rotate && active == (row.KeyHash is not null)) return;
        if (active) Issue(row);
        else
        {
            row.KeyHash = null;
            row.ProtectedKey = null;
        }
        row.Version++;
        await LogAsync(id, rotate ? "dedet.captacao_link_renovar" : active ? "dedet.captacao_formulario_restaurar" : "dedet.captacao_formulario_arquivar", ct);
    }

    public async Task<PestIntakePublicForm> PublicFormAsync(string? key, CancellationToken ct)
    {
        var row = await ReadPublicAsync(PublicHash(key), ct);
        return new(row.Title, row.Introduction, row.Version);
    }

    public async Task<string> SubmitAsync(string? key, PestIntakePost input, CancellationToken ct)
    {
        var hash = PublicHash(key);
        var form = await ReadPublicAsync(hash, ct);
        var data = Normalize(input);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, form.CompanyId, form.BranchId, ct)) throw new MissingRecord();
        form = await ReadPublicAsync(hash, ct);
        var scoped = IntakeInBranch(form.CompanyId, form.BranchId);
        var previous = await scoped.AsNoTracking().SingleOrDefaultAsync(row => row.FormId == form.Id && row.OperationId == data.Operation, ct);
        if (previous is not null)
        {
            if (previous.FormVersion != data.Version || previous.Name != data.Name || previous.Phone != data.Phone
                || previous.Email != data.Email || previous.Site != data.Site || previous.Demand != data.Demand)
                throw new ConcurrentEdit("Esta solicitação já foi enviada. Abra o formulário para enviar outra.");
            return Code(previous.SequenceNumber);
        }
        if (form.Version != data.Version) throw new ConcurrentEdit("O formulário foi atualizado. Reabra o link e confira os dados.");
        var request = new PestIntakeRequest
        {
            CompanyId = form.CompanyId, BranchId = form.BranchId, FormId = form.Id, OperationId = data.Operation,
            SequenceNumber = await NextSequenceAsync(scoped, ct), FormVersion = form.Version, FormTitle = form.Title,
            Name = data.Name!, Phone = data.Phone!, Email = data.Email, Site = data.Site!, Demand = data.Demand!,
            Created = DateTimeOffset.UtcNow
        };
        await RecordReceiptAsync(request, "dedet.captacao_receber", ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Code(request.SequenceNumber);
    }

    public async Task ReceiveWhatsAppAsync(Guid company, Guid branch, string providerMessage, PestWhatsAppContact sender, string body,
        DateTimeOffset sent, CancellationToken ct)
    {
        RequireProduct();
        if (sender.Phone is null && sender.UserId is null) throw new InvalidData("Identifique o remetente da mensagem.");
        if (sender.Phone is { } from && (from.Length is < 8 or > 15 || !from.All(char.IsAsciiDigit)))
            throw new InvalidData("Telefone de origem inválido.");
        var phone = sender.Phone is null ? "" : "+" + sender.Phone;
        var messageKey = Hash(CompanyService.Text(providerMessage, "Identificador da mensagem", 400));
        var userId = CompanyService.Text(sender.UserId, "Identificador do WhatsApp", 64, false);
        var name = CompanyService.Text(sender.Profile, "Nome do perfil", 150, false);
        var demand = CompanyService.Text(body, "Mensagem", 8192);
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : null;
        if (!await DbScope.LockActiveBranchAsync(db, company, branch, ct)) return;
        if (await db.PestIntakeRequests.IgnoreQueryFilters().AnyAsync(row => row.ExternalMessageKey == messageKey, ct)) return;
        var request = new PestIntakeRequest
        {
            CompanyId = company, BranchId = branch, ExternalMessageKey = messageKey, OperationId = Guid.NewGuid(),
            WhatsAppUserId = userId.Length > 0 ? userId : null,
            SequenceNumber = await NextSequenceAsync(IntakeInBranch(company, branch), ct), FormTitle = PestCommercial.WhatsAppOrigin,
            Name = name.Length > 0 ? name : phone.Length > 0 ? phone : "Contato do WhatsApp", Phone = phone, Demand = demand, Created = sent
        };
        await RecordReceiptAsync(request, "dedet.captacao_whatsapp_receber", ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
    }

    public async Task<PestIntakePage<PestIntakeRow>> InboxAsync(string? query, string? status, Guid? form, int page, CancellationToken ct,
        string? origin = null)
    {
        Require();
        var term = CompanyService.Text(query, "Busca", 150, false);
        var rows = Requests.AsNoTracking();
        rows = status switch
        {
            null or "" or Pending => rows.Where(row => row.Decided == null),
            Accepted => rows.Where(row => row.OpportunityId != null),
            Refused => rows.Where(row => row.Decided != null && row.OpportunityId == null),
            All => rows,
            _ => throw new InvalidData("Selecione uma situação válida.")
        };
        if (form.HasValue) rows = rows.Where(row => row.FormId == form);
        rows = origin switch
        {
            null or "" => rows,
            PestCommercial.FormOrigin => rows.Where(row => row.FormId != null),
            PestCommercial.WhatsAppOrigin => rows.Where(row => row.FormId == null),
            _ => throw new InvalidData("Selecione uma origem válida.")
        };
        if (term.Length > 0)
        {
            var code = RecordCode.Parse(term, Prefix);
            rows = rows.Where(row => row.SequenceNumber == code || row.Name.Contains(term)
                || row.Phone.Contains(term) || row.Site.Contains(term) || row.FormTitle.Contains(term));
        }
        var found = await rows.OrderByDescending(row => row.SequenceNumber).Skip(Offset(page)).Take(PageSize + 1).ToArrayAsync(ct);
        await LogAsync(access.BranchId, "dedet.captacao_consultar_fila", ct);
        return new(found.Take(PageSize).Select(Summary).ToArray(), found.Length > PageSize);
    }

    public async Task<PestIntakeRequestDetail> RequestAsync(Guid id, CancellationToken ct)
    {
        Require();
        var row = await Requests.AsNoTracking().SingleOrDefaultAsync(request => request.Id == id, ct) ?? throw new MissingRecord();
        await LogAsync(id, "dedet.captacao_consultar_solicitacao", ct);
        return new(Summary(row), row.FormVersion, row.Demand, row.Decided, row.ClientUnitId, row.OpportunityId, row.Reason, row.Version,
            row.WhatsAppUserId);
    }

    public async Task<Guid> AcceptAsync(Guid id, PestIntakeAcceptance input, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(request => request.Id == id, ct) ?? throw new MissingRecord();
        if (input.Client.HasValue == input.NewClient || input.Client == Guid.Empty)
            throw new InvalidData("Selecione um cliente da filial ou confirme a criação de uma ficha.");
        var address = input.NewClient ? CompanyService.Text(input.Address, "Endereço principal", 250) : null;
        var document = input.NewClient ? CompanyService.TaxId(input.Document) : null;
        var whatsApp = row.FormId is null;
        var site = whatsApp ? CompanyService.Text(input.Site, "Local do atendimento", 240) : row.Site;
        var contact = whatsApp ? CompanyService.Text(input.ContactName ?? row.Name, "Nome do contato", 150) : row.Name;
        var demand = whatsApp ? CompanyService.Text(input.Demand ?? row.Demand, "Demanda da oportunidade", 2400) : row.Demand;
        var stamp = whatsApp
            ? Hash(JsonSerializer.Serialize(new { input.Client, input.NewClient, address, document, input.Seller, input.FollowUp, site, contact, demand }))
            : Hash(JsonSerializer.Serialize(new { input.Client, input.NewClient, address, document, input.Seller, input.FollowUp }));
        if (row.OpportunityId is Guid existing && row.DecisionStamp == stamp) return existing;
        CheckPending(row, input.Version);
        var customer = input.Client ?? await CreateClientAsync(row, contact, address!, document, ct);
        var opportunity = await commercial.CaptureOpportunityAsync(new(row.Id, customer, contact,
            whatsApp ? PestCommercial.WhatsAppOrigin : PestCommercial.FormOrigin, site, null, demand,
            input.FollowUp, SellerId: input.Seller, Phone: row.Phone), row.Created, ct);
        if (whatsApp) row.Site = site;
        row.ClientUnitId = customer;
        row.OpportunityId = opportunity;
        row.DecisionStamp = stamp;
        await DecideAsync(row, "dedet.captacao_aproveitar", ct);
        return opportunity;
    }

    public async Task RefuseAsync(Guid id, int version, string? reason, CancellationToken ct)
    {
        await LockAsync(ct);
        var row = await Requests.SingleOrDefaultAsync(request => request.Id == id, ct) ?? throw new MissingRecord();
        var text = CompanyService.Text(reason, "Motivo da recusa", 350);
        if (row.Decided.HasValue && row.OpportunityId is null && row.Reason == text) return;
        CheckPending(row, version);
        row.Reason = text;
        await DecideAsync(row, "dedet.captacao_recusar", ct);
    }

    public Task<Guid?> SourceAsync(Guid opportunity, CancellationToken ct)
    {
        if (product.Slug != "dedetizacao" || !CanManage(access.Unit)) return Task.FromResult<Guid?>(null);
        return Requests.AsNoTracking().Where(row => row.OpportunityId == opportunity).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    }

    private async Task<Guid> CreateClientAsync(PestIntakeRequest row, string contact, string address, string? document, CancellationToken ct)
    {
        if (!await DbScope.LockCompanyAsync(db, access.CompanyId, ct)) throw new MissingRecord();
        var people = db.Clients.AsNoTracking().Where(client => client.CompanyId == access.CompanyId);
        var match = document is null
            ? await people.AnyAsync(client => client.Name.ToLower() == contact.ToLower(), ct)
            : await people.AnyAsync(client => client.TaxId == document, ct);
        if (match) throw new InvalidData("Já existe uma ficha correspondente na empresa. Vincule o cliente existente à filial e selecione a ficha.");
        return await clients.AddClientAsync(new(contact, document, address, row.Phone, row.Email ?? ""), ct, preserveExistingBranchDetails: true);
    }

    private IQueryable<PestIntakeRequest> IntakeInBranch(Guid company, Guid branch) => db.PestIntakeRequests.IgnoreQueryFilters()
        .Where(row => row.CompanyId == company && row.BranchId == branch);

    private static async Task<ushort> NextSequenceAsync(IQueryable<PestIntakeRequest> requests, CancellationToken ct)
    {
        var last = await requests.MaxAsync(row => (ushort?)row.SequenceNumber, ct);
        if (last == ushort.MaxValue) throw new InvalidData("A filial atingiu o limite de protocolos de captação.");
        return (ushort)(last.GetValueOrDefault() + 1);
    }

    private async Task RecordReceiptAsync(PestIntakeRequest request, string action, CancellationToken ct)
    {
        db.PestIntakeRequests.Add(request);
        db.Audit.Add(new Audit { CompanyId = request.CompanyId, BranchId = request.BranchId, EntityId = request.Id, ActorId = Guid.Empty,
            Action = action, Result = "permitido", Created = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<PestIntakeForm> Forms => db.PestIntakeForms.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);
    private IQueryable<PestIntakeRequest> Requests => db.PestIntakeRequests.Where(row => row.CompanyId == access.CompanyId && row.BranchId == access.BranchId);

    private async Task<PestIntakeForm> ReadPublicAsync(string hash, CancellationToken ct) =>
        await (from form in db.PestIntakeForms.IgnoreQueryFilters().AsNoTracking()
               join branch in db.Branches.IgnoreQueryFilters().AsNoTracking()
                   on new { form.CompanyId, Id = form.BranchId } equals new { branch.CompanyId, branch.Id }
               where form.KeyHash == hash && form.ProtectedKey != null && branch.Active
               select form).SingleOrDefaultAsync(ct) ?? throw new MissingRecord();

    private void Issue(PestIntakeForm row)
    {
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        row.KeyHash = Hash(key);
        row.ProtectedKey = keys.Protect(key);
    }

    private string PublicHash(string? key)
    {
        RequireProduct();
        if (key is not { Length: 64 } || !key.All(char.IsAsciiHexDigit)) throw new MissingRecord();
        return Hash(key.ToLowerInvariant());
    }

    private void RequireProduct()
    {
        if (product.Slug != "dedetizacao") throw new MissingRecord();
    }

    private async Task LockAsync(CancellationToken ct)
    {
        Require();
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A captação exige uma transação.");
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
    }

    private static PestIntakePost Normalize(PestIntakePost form)
    {
        if (form.Operation == Guid.Empty || form.Version < 1) throw new InvalidData("Reabra o formulário para enviar a solicitação.");
        var phone = CompanyService.Text(form.Phone, "Telefone", 35, false);
        if (phone.Length > 0 && (phone.Count(char.IsAsciiDigit) is < 10 or > 15
            || phone.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or '(' or ')' or '-' or '.' or ' '))))
            throw new InvalidData("Informe um telefone com DDD.");
        var email = CompanyService.Email(form.Email, required: false);
        if (phone.Length == 0 && email.Length == 0) throw new InvalidData("Informe telefone ou e-mail para receber o retorno.");
        return form with { Name = CompanyService.Text(form.Name, "Nome", 150), Phone = phone, Email = email.Length == 0 ? null : email,
            Site = CompanyService.Text(form.Site, "Local do atendimento", 240), Demand = CompanyService.Text(form.Demand, "Necessidade de atendimento", 1800) };
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Code(ushort number) => RecordCode.Format(number, Prefix);
    private static int Offset(int page) => (Math.Clamp(page, 1, 10000) - 1) * PageSize;
    private static PestIntakeFormRow Summary(PestIntakeForm row) => new(row.Id, row.Title, row.Introduction, row.Version, row.KeyHash is not null);
    private static PestIntakeRow Summary(PestIntakeRequest row) => new(row.Id, Code(row.SequenceNumber), row.FormId, row.FormTitle, row.Name,
        row.Phone, row.Email, row.Site, row.Created, row.Decided is null ? Pending : row.OpportunityId.HasValue ? Accepted : Refused);

    private static void CheckPending(PestIntakeRequest row, int version)
    {
        if (row.Version != version) throw new ConcurrentEdit();
        if (row.Decided.HasValue) throw new InvalidData("Esta solicitação já passou pela triagem.");
    }

    private Task DecideAsync(PestIntakeRequest row, string action, CancellationToken ct)
    {
        row.Decided = DateTimeOffset.UtcNow;
        row.DecidedBy = access.User.Id;
        row.Version++;
        return LogAsync(row.Id, action, ct);
    }

    private Task LogAsync(Guid id, string action, CancellationToken ct)
    {
        audit.Log(id, action);
        return db.SaveChangesAsync(ct);
    }
}
