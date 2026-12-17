using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record StoreReminder(Guid Id, int Version, Guid Title, string Name, string Client, decimal Balance,
    DateOnly Due, string Status, string? Phone, string? Payload, string? Message);
public sealed record StoreBilling(int Version, string KeyType, string Receiver, string City, int Days, bool Enabled,
    int Due, int Waiting, StoreReminder[] Queue, StoreReminder? Selected)
{
    public const string Key = "regua-pix";
}

public sealed partial class ExpansionDirectory
{
    private const string BillingConfig = "otica.pix";
    private const string BillingQueue = "otica.lembrete";
    private sealed record OpenTitle(ExpansionRecord Row, ExpansionRecord Client, decimal Balance, DateOnly Due);

    private IDataProtector BillingKey(IDataProtectionProvider protection) =>
        protection.CreateProtector("Tonni.Oticas.Pix", access.CompanyId.ToString("D"), access.BranchId.ToString("D"));

    private string UnsealBillingKey(IDataProtectionProvider protection, Dictionary<string,string> config)
    {
        try { return BillingKey(protection).Unprotect(config["chave"]); }
        catch (CryptographicException) { throw new InvalidData("Cadastre novamente a chave Pix desta filial."); }
    }

    private async Task<List<OpenTitle>> OpenTitlesAsync(int days, CancellationToken ct)
    {
        var customers = await Scope("clientes").AsNoTracking().Where(r => !r.Archived && r.State == "Ativo")
            .ToDictionaryAsync(r => r.Id, ct);
        var titles = await Scope("receber").AsNoTracking().Where(r => !r.Archived && (r.State == "Em aberto" || r.State == "Parcial"))
            .ToListAsync(ct);
        var limit = DateOnly.FromDateTime(DateTime.Today).AddDays(days);
        var result = new List<OpenTitle>();
        foreach (var title in titles)
        {
            var data = Read(title);
            if (!Guid.TryParse(data.GetValueOrDefault("cliente"),out var id) || !customers.TryGetValue(id,out var customer) ||
                !DateOnly.TryParseExact(data.GetValueOrDefault("prazo"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var due)
                || due > limit || !decimal.TryParse(data.GetValueOrDefault("saldo") ?? data.GetValueOrDefault("valor"),
                    NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,out var balance) || balance <= 0 || balance > 9999999999.99m)
                continue;
            result.Add(new(title,customer,balance,due));
        }
        return result.OrderBy(t => t.Due).ThenBy(t => t.Row.Id).ToList();
    }

    private static string BillingReference(OpenTitle title, int revision) =>
        $"{title.Row.Id:N}/{title.Row.Version}/{title.Client.Version}/{revision}";

    public async Task<StoreBilling> StoreBillingAsync(Guid? selected, IDataProtectionProvider protection, CancellationToken ct)
    {
        Resolve(StoreBilling.Key);
        var settings = await Scope(BillingConfig).AsNoTracking().SingleOrDefaultAsync(ct);
        var config = settings == null ? [] : Read(settings);
        var version = settings?.Version ?? 0;
        var enabled = settings?.State == "Ativa";
        var days = int.TryParse(config.GetValueOrDefault("dias"), out var ahead) ? ahead : 0;
        var titles = enabled ? await OpenTitlesAsync(days,ct) : [];
        var reminders = enabled ? await Scope(BillingQueue).AsNoTracking().ToDictionaryAsync(r => r.Name,ct) : [];
        var lines = new List<StoreReminder>();
        var waiting = 0;
        StoreReminder? selectedLine = null;
        foreach (var title in titles)
        {
            if (!reminders.TryGetValue(BillingReference(title,version),out var row)) { waiting++; continue; }
            var client = Read(title.Client);
            var phone = new string((client.GetValueOrDefault("whatsapp") ?? client.GetValueOrDefault("telefone") ?? "")
                .Where(char.IsAsciiDigit).ToArray());
            if (phone.Length is 10 or 11) phone = "55"+phone;
            string? payload = null, message = null;
            if (row.Id == selected && row.State == "Pendente")
            {
                var key = UnsealBillingKey(protection,config);
                payload = ReceivablePix.Payload(key,config["recebedor"],config["cidade"],title.Balance,row.Id.ToString("N")[..25]);
                var amount = title.Balance.ToString("C2",CultureInfo.GetCultureInfo("pt-BR"));
                message = $"Olá, {title.Client.Name}. O saldo de {amount} vence em {title.Due:dd/MM/yyyy}. " +
                    $"Se já pagou, desconsidere este aviso. Pix Copia e Cola de {config["recebedor"]}:\n{payload}";
            }
            var line = new StoreReminder(row.Id,row.Version,title.Row.Id,title.Row.Name,title.Client.Name,title.Balance,
                title.Due,row.State,phone.Length is 12 or 13 && phone.StartsWith("55",StringComparison.Ordinal) ? phone : null,
                payload,message);
            if (row.Id == selected) selectedLine = line;
            lines.Add(line);
        }
        if (selected.HasValue && selectedLine == null)
            throw new InvalidData("O lembrete perdeu a validade. Confira o saldo, o cadastro do cliente e a configuração da loja.");
        return new(version,config.GetValueOrDefault("tipo") ?? "EMAIL",config.GetValueOrDefault("recebedor") ?? "",
            config.GetValueOrDefault("cidade") ?? "",days,enabled,titles.Count,waiting,
            lines.OrderByDescending(t => t.Status == "Pendente").ToArray(),selectedLine);
    }

    public async Task<int> ChangeStoreBillingAsync(string mode, Guid? reminder, ExpansionInput input,
        IDataProtectionProvider protection, CancellationToken ct)
    {
        var resource = Resolve(StoreBilling.Key);
        await PrepareWriteAsync(resource,input,ct);
        var fingerprint = Fingerprint(mode,resource.Key,reminder,input,[]);
        if (await ReplayAsync(input.Operation,fingerprint,ct) != null) return -1;
        var config = await Scope(BillingConfig).SingleOrDefaultAsync(ct);
        if (input.Version != (config?.Version ?? 0)) throw new ConcurrentEdit("A configuração da régua mudou. Atualize a página.");
        var values = input.Fields ?? [];
        var count = 0;
        if (mode is "salvar" or "desativar")
        {
            var data = config == null ? [] : Read(config);
            if (mode == "salvar")
            {
                var type = values.GetValueOrDefault("tipo") ?? "";
                if (!ReceivablePix.KeyTypes.ContainsKey(type)) throw new InvalidData("Escolha um tipo de chave Pix.");
                var key = values.GetValueOrDefault("chave");
                if (!string.IsNullOrWhiteSpace(key))
                    data["chave"] = BillingKey(protection).Protect(ReceivablePix.FormatKey(type,key));
                else if (!data.ContainsKey("chave") || type != data.GetValueOrDefault("tipo"))
                    throw new InvalidData("Informe uma chave Pix para o tipo escolhido.");
                else UnsealBillingKey(protection,data);
                if (!int.TryParse(values.GetValueOrDefault("dias"),out var ahead) || ahead is < 0 or > 30)
                    throw new InvalidData("Escolha uma antecedência de zero a 30 dias.");
                data["dias"] = ahead.ToString(CultureInfo.InvariantCulture);
                data["tipo"] = type;
                data["recebedor"] = ReceivablePix.Text(values.GetValueOrDefault("recebedor"),"Recebedor",25);
                data["cidade"] = ReceivablePix.Text(values.GetValueOrDefault("cidade"),"Cidade",15);
            }
            else
            {
                if (config?.State != "Ativa") throw new InvalidData("A régua já está desligada.");
                data.Remove("chave");
            }
            var settings = config ?? NewRecord(BillingConfig,"Cobranças Pix","Ativa");
            settings.State = mode == "salvar" ? "Ativa" : "Desativada";
            Write(settings,data,config != null);
            RecordEvent(settings,mode == "salvar" ? "Configurar régua Pix" : "Desativar régua Pix",input.Operation,fingerprint);
        }
        else
        {
            if (config?.State != "Ativa") throw new InvalidData("Ative a régua antes de preparar a fila.");
            var data = Read(config);
            var titles = await OpenTitlesAsync(int.Parse(data["dias"],CultureInfo.InvariantCulture),ct);
            if (mode == "rodar" && !reminder.HasValue)
            {
                UnsealBillingKey(protection,data);
                var existing = (await Scope(BillingQueue).Select(r => r.Name).ToListAsync(ct)).ToHashSet();
                foreach (var title in titles)
                {
                    var reference = BillingReference(title,config.Version);
                    if (!existing.Add(reference)) continue;
                    var line = NewRecord(BillingQueue,reference,"Pendente");
                    Write(line,new() { ["titulo"]=title.Row.Id.ToString() });
                    RecordLinkedEvent(line,"Preparar lembrete");
                    if (++count == 100) break;
                }
                RecordEvent(config,"Rodar régua Pix",input.Operation,fingerprint);
            }
            else if (mode is "concluir" or "ignorar" && reminder.HasValue)
            {
                var row = await GetAsync(BillingQueue,reminder.Value,ct);
                if (row.State != "Pendente" || !int.TryParse(values.GetValueOrDefault("revisao"),out var revision) ||
                    revision != row.Version || !titles.Any(t => BillingReference(t,config.Version)==row.Name))
                    throw new ConcurrentEdit("A cobrança mudou. Confira a fila antes de continuar.");
                row.State = mode == "concluir" ? "Tratado" : "Ignorado";
                Write(row,Read(row),true);
                RecordEvent(row,row.State,input.Operation,fingerprint);
            }
            else throw new InvalidData("Ação de cobrança desconhecida.");
        }
        await db.SaveChangesAsync(ct);
        return count;
    }
}
