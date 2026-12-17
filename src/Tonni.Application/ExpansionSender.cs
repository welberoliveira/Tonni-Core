using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SenderPreview(Guid Document, int Version, int ClientVersion, string Recipient, string Subject, string Body);
public sealed record SenderDispatch(string Type, string State, DateTimeOffset Time);
public sealed record SenderPanel(int Version, string Email, string State, string Host, string Record,
    bool Configured, bool CanSend, SenderPreview? Preview, SenderDispatch[] History);
public sealed record SenderMail(string From, string To, string Subject, string Body);

public sealed partial class ExpansionDirectory
{
    // Somente os manipuladores específicos têm acesso ao desafio e à fila.
    private const string SenderSettings = "remetente.dominio";
    private sealed record PendingSender(Guid Account, Guid Settings, string Revision, Guid? Document,
        int Version, int ClientVersion, DateTimeOffset Requested);
    private static readonly CultureInfo SenderBrazilian = CultureInfo.GetCultureInfo("pt-BR");

    private ExpansionResource ResolveSender()
    {
        if (!SenderDomain.Supports(product.Slug)) throw new MissingRecord();
        if (!access.CanManageCompany) throw new AccessDenied();
        return Resolve(SenderDomain.Key);
    }

    private static decimal QuoteTotal(Dictionary<string,string> data)
    {
        static decimal Amount(Dictionary<string,string> row,string key) =>
            decimal.TryParse(row.GetValueOrDefault(key), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
                ? amount : 0;
        decimal subtotal = 0;
        var items = JsonSerializer.Deserialize<List<Dictionary<string,string>>>(data.GetValueOrDefault("itensOrcamento") ?? "[]");
        if (items is not { Count: > 0 })
            throw new InvalidData("Para enviar o orçamento, inclua os itens com quantidade e preço de venda.");
        foreach (var item in items)
        {
            var quantity = Amount(item, "quantidade");
            var price = Amount(item, "preco");
            if (quantity <= 0 || price <= 0 || quantity > 999_999_999m || price > 999_999_999_999m)
                throw new InvalidData("Confira a quantidade e o preço dos itens antes de enviar.");
            var net = decimal.Round(quantity * price + Amount(item,"acrescimo") - Amount(item,"desconto"), 2, MidpointRounding.AwayFromZero);
            if (net < 0 || net > 999_999_999_999m) throw new InvalidData("Confira os ajustes de cada item do orçamento.");
            subtotal += net;
        }
        decimal Adjustment(string key) => Amount(data,key) +
            decimal.Round(subtotal * Amount(data,key + "Pct") / 100, 2, MidpointRounding.AwayFromZero);
        var discount = Adjustment("desconto");
        var total = subtotal + Adjustment("acrescimo") - discount;
        if (discount > subtotal || total is <= 0 or > 999_999_999_999m) throw new InvalidData("Confira o valor do orçamento.");
        return total;
    }

    private async Task<SenderPreview> PreviewSenderAsync(Guid id, CancellationToken ct)
    {
        var origin = Resolve(SenderDomain.Source(product.Slug));
        var customers = Resolve("clientes");
        var document = await GetAsync(origin.Kind, id, ct);
        var data = Read(document);
        if (!Guid.TryParse(data.GetValueOrDefault("cliente"), out var customerId))
            throw new InvalidData("Associe um cliente cadastrado à proposta.");
        var customer = await GetAsync(customers.Kind, customerId, ct);
        if (product.Slug == "oticas" && customer.State != "Ativo")
            throw new InvalidData("O cliente precisa estar ativo para receber a proposta.");
        var address = Read(customer).GetValueOrDefault("email");
        if (string.IsNullOrWhiteSpace(address)) throw new InvalidData("Informe o e-mail na ficha do cliente.");
        var recipient = SenderDomain.Address(address);
        string subject, details;
        if (product.Slug == "oticas")
        {
            if (document.State is not ("Rascunho" or "Enviado") ||
                data.GetValueOrDefault("status") is not ("Rascunho" or "Enviado"))
                throw new InvalidData("Somente orçamentos em rascunho ou enviados podem ser compartilhados.");
            if (!DateOnly.TryParseExact(data.GetValueOrDefault("validade"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var expiry) || expiry < DateOnly.FromDateTime(DateTime.Today))
                throw new InvalidData("Confira a validade do orçamento antes de enviar.");
            subject = "Orçamento da ótica";
            details = $"Valor total {QuoteTotal(data).ToString("C2", SenderBrazilian)}. Validade até {expiry:dd/MM/yyyy}.";
        }
        else
        {
            if (document.State != "Aberto" || !decimal.TryParse(data.GetValueOrDefault("valor"),
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                throw new InvalidData("Selecione honorários em aberto com um valor válido.");
            subject = "Proposta de honorários";
            details = $"Valor dos honorários {amount.ToString("C2", SenderBrazilian)}.";
            if (int.TryParse(data.GetValueOrDefault("parcelas"), out var count) && count > 1) details += $" Parcelas previstas: {count}.";
        }
        // Não incluir relato, processo, dados clínicos, custos de laboratório ou observações internas.
        return new(id, document.Version, customer.Version, recipient, subject,
            $"Olá, {customer.Name}.\r\n\r\n{details}\r\nPara esclarecer dúvidas, responda a este e-mail.\r\n\r\n{access.Unit.Company}");
    }

    public async Task<SenderPanel> SenderAsync(Guid? document, ISenderDns dns, CancellationToken ct)
    {
        ResolveSender();
        var settings = await Scope(SenderSettings).AsNoTracking().SingleOrDefaultAsync(ct);
        var proof = settings == null ? "" : Read(settings).GetValueOrDefault("txt") ?? "";
        var jobs = await db.Jobs.AsNoTracking().Where(j => j.CompanyId == access.CompanyId && j.BranchId == access.BranchId &&
            j.Kind == SenderDomain.Job).OrderByDescending(j => j.Available).Take(12).ToArrayAsync(ct);
        var history = jobs.Select(j =>
        {
            var pending = JsonSerializer.Deserialize<PendingSender>(j.Payload)!;
            return new SenderDispatch(pending.Document == null ? "Teste de envio" : "Proposta",
                j.Failed != null ? "Falhou" : j.Done != null ? "Processado" : "Na fila", pending.Requested);
        }).OrderByDescending(row => row.Time).ToArray();
        return new(settings?.Version ?? 0, settings?.Name ?? "", settings?.State ?? "Sem remetente",
            proof == "" ? "" : SenderDomain.Host(settings!.Name), proof, dns.Configured, dns.CanSend,
            document is Guid id ? await PreviewSenderAsync(id, ct) : null, history);
    }

    public async Task ChangeSenderAsync(string action, Guid? document, ExpansionInput input, ISenderDns dns, CancellationToken ct)
    {
        var resource = ResolveSender();
        await PrepareWriteAsync(resource, input, ct);
        var fingerprint = Fingerprint(action, resource.Key, document, input, []);
        if (await ReplayAsync(input.Operation, fingerprint, ct) != null) return;
        var current = await Scope(SenderSettings).SingleOrDefaultAsync(ct);
        if ((current?.Version ?? 0) != input.Version) throw new ConcurrentEdit("A configuração mudou. Atualize a página.");
        var data = current == null ? new Dictionary<string,string>() : Read(current);
        var row = current ?? Draft(SenderSettings, "", SenderDomain.Pending);
        string label;
        switch (action)
        {
            case "salvar":
                var email = SenderDomain.Address(input.Fields?.GetValueOrDefault("email"));
                if (current is { State: not SenderDomain.Disabled } && email == row.Name)
                    throw new InvalidData("O remetente já está cadastrado. Use a verificação de DNS.");
                row.Name = email;
                row.State = SenderDomain.Pending;
                data["txt"] = "tonni=" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
                label = "Configurar remetente";
                break;
            case "verificar" when current != null && row.State != SenderDomain.Disabled:
                var valid = await dns.MatchesAsync(SenderDomain.Host(row.Name), data["txt"], ct);
                row.State = valid ? SenderDomain.Active : SenderDomain.Pending;
                label = valid ? "Confirmar domínio" : "Registro TXT ausente";
                break;
            case "desativar" when current != null && row.State != SenderDomain.Disabled:
                row.State = SenderDomain.Disabled;
                data.Remove("txt");
                label = "Desativar remetente";
                break;
            case "teste" when document == null:
            case "enviar" when document != null:
                if (row.State != SenderDomain.Active || !dns.CanSend)
                    throw new InvalidData("Verifique o domínio e habilite o serviço de envio no servidor.");
                if (input.Fields?.GetValueOrDefault("confirmar") != "sim")
                    throw new InvalidData("Confirme o destinatário e o conteúdo antes de enviar.");
                var preview = document is Guid id ? await PreviewSenderAsync(id, ct) : null;
                if (preview != null && (input.Fields?.GetValueOrDefault("documento") != preview.Version.ToString() ||
                    input.Fields?.GetValueOrDefault("cliente") != preview.ClientVersion.ToString()))
                    throw new ConcurrentEdit("O cliente ou a proposta mudou. Confira a prévia novamente.");
                var now = DateTimeOffset.UtcNow;
                var pending = new PendingSender(access.User.Id, row.Id, Revision(data["txt"]), document,
                    preview?.Version ?? 0, preview?.ClientVersion ?? 0, now);
                db.Jobs.Add(new QueuedJob { CompanyId = row.CompanyId, BranchId = row.BranchId, Kind = SenderDomain.Job,
                    Available = now, Payload = JsonSerializer.Serialize(pending) });
                label = preview == null ? "Agendar teste de e-mail" : "Agendar proposta";
                break;
            default: throw new InvalidData("Confira a operação solicitada.");
        }
        if (current == null) db.ExpansionRecords.Add(row);
        Write(row, data, current != null);
        RecordEvent(row, label, input.Operation, fingerprint);
        await db.SaveChangesAsync(ct);
    }

    private static string Revision(string proof) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(proof)));

    public async Task<Guid?> DeliverSenderAsync(QueuedJob job, ISenderDns dns, Func<SenderMail,CancellationToken,Task> deliver,
        CancellationToken ct)
    {
        if (job.Kind != SenderDomain.Job || !SenderDomain.Supports(product.Slug) || !dns.CanSend) throw new AccessDenied();
        var pending = JsonSerializer.Deserialize<PendingSender>(job.Payload) ?? throw new InvalidData("Envio sem origem.");
        if (pending.Requested.AddHours(1) <= DateTimeOffset.UtcNow) throw new InvalidData("Envio expirado.");
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) throw new AccessDenied();
        await new AccessService(db, access).ResolveSenderAsync(pending.Account, job.CompanyId, job.BranchId, ct);
        ResolveSender();
        var row = await Scope(SenderSettings).AsNoTracking().SingleOrDefaultAsync(r => r.Id == pending.Settings, ct);
        if (row?.State != SenderDomain.Active) throw new InvalidData("Remetente desativado.");
        var proof = Read(row)["txt"];
        if (Revision(proof) != pending.Revision || !await dns.MatchesAsync(SenderDomain.Host(row.Name), proof, ct))
            throw new InvalidData("A confirmação do domínio perdeu a validade.");
        SenderMail mail;
        if (pending.Document is Guid document)
        {
            var preview = await PreviewSenderAsync(document, ct);
            if (pending.Version != preview.Version || pending.ClientVersion != preview.ClientVersion)
                throw new InvalidData("A proposta ou o cliente mudou após a confirmação.");
            mail = new(row.Name, preview.Recipient, preview.Subject, preview.Body);
        }
        else mail = new(row.Name, row.Name, "Teste do remetente", "O domínio e o remetente foram verificados no Tonni.");
        await deliver(mail, ct);
        return row.Id;
    }
}
