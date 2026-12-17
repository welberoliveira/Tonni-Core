using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ChargingDevice(Guid Company, Guid Branch, Guid Connector, int Port);
public sealed record ChargingReply(string Request, object Result);

public sealed class ExpansionCharging(TonniDb db)
{
    public async Task<ChargingReply> ReceiveAsync(ChargingDevice device, string message, CancellationToken ct)
    {
        using var payload = JsonDocument.Parse(message, new() { MaxDepth = 16 });
        var frame = payload.RootElement;
        if (frame.ValueKind != JsonValueKind.Array || frame.GetArrayLength() != 4
            || !frame[0].TryGetInt32(out var messageType) || messageType != 2
            || frame[1].ValueKind != JsonValueKind.String || frame[2].ValueKind != JsonValueKind.String
            || frame[3].ValueKind != JsonValueKind.Object)
            throw new InvalidData("Mensagem OCPP inválida.");
        var request = frame[1].GetString() ?? "";
        if (request.Length is < 1 or > 36) throw new InvalidData("Identificador OCPP inválido.");
        var action = frame[2].GetString();
        var data = frame[3];
        if (action == "Heartbeat") return Reply(new { currentTime = DateTimeOffset.UtcNow });
        if (action == "BootNotification") return Reply(new { status = "Accepted", currentTime = DateTimeOffset.UtcNow, interval = 60 });
        if (action is not ("Authorize" or "StartTransaction" or "MeterValues" or "StopTransaction" or "StatusNotification"))
            throw new InvalidData("Operação OCPP indisponível.");

        db.ChangeTracker.Clear();
        DbScope.Context(db, device.Company, [device.Branch], null);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (!await DbScope.LockActiveBranchAsync(db, device.Company, device.Branch, ct)) throw new AccessDenied();
        var connector = await db.ExpansionRecords.SingleOrDefaultAsync(row => row.BranchId == device.Branch
            && row.Kind == "conectores" && row.Id == device.Connector && !row.Archived, ct) ?? throw new MissingRecord();
        var connectorValues = ExpansionDirectory.Read(connector);
        var sessions = db.ExpansionRecords.Where(row => row.BranchId == device.Branch && row.Kind == "sessoes"
            && !row.Archived && row.Data.Contains(device.Connector.ToString()));
        object result;
        switch (action)
        {
            case "Authorize":
            case "StartTransaction":
                var tag = Text(data, "idTag");
                if (tag.Length is < 1 or > 20) throw new InvalidData("Identificação de recarga inválida.");
                var current = (await sessions.Where(row => row.State == "Solicitada" || row.State == "Em recarga")
                    .OrderByDescending(row => row.Changed).Take(10).ToListAsync(ct)).SingleOrDefault(row =>
                        ExpansionDirectory.Read(row).GetValueOrDefault("identificadorRecarga") == tag);
                var accepted = current is not null && current.Changed.AddHours(2) > DateTimeOffset.UtcNow
                    && connector.State is "Disponível" or "Em uso";
                if (action == "Authorize") { result = new { idTagInfo = new { status = accepted ? "Accepted" : "Invalid" } }; break; }
                if (!accepted || Integer(data, "connectorId") != device.Port)
                {
                    result = new { transactionId = 0, idTagInfo = new { status = "Invalid" } };
                    break;
                }
                var values = ExpansionDirectory.Read(current!);
                if (current!.State == "Solicitada")
                {
                    var meter = Integer(data, "meterStart");
                    if (meter < 0) throw new InvalidData("Medição inicial inválida.");
                    var id = RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(CultureInfo.InvariantCulture);
                    while (await sessions.AnyAsync(row => row.Data.Contains(id), ct))
                        id = RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(CultureInfo.InvariantCulture);
                    values["transacaoOcpp"] = id;
                    values["medidorInicialWh"] = Format(meter);
                    values["medidorWh"] = Format(meter);
                    values["inicio"] = Stamp(data);
                    current.State = "Em recarga";
                    Save(current, values);
                    connector.State = "Em uso";
                    Save(connector, connectorValues);
                }
                result = new { transactionId = int.Parse(values["transacaoOcpp"], CultureInfo.InvariantCulture), idTagInfo = new { status = "Accepted" } };
                break;
            case "MeterValues":
            case "StopTransaction":
                var transactionId = Integer(data, "transactionId").ToString(CultureInfo.InvariantCulture);
                var candidates = await sessions.Where(row => row.Data.Contains(transactionId))
                    .OrderByDescending(row => row.Changed).Take(20).ToListAsync(ct);
                var charging = candidates.SingleOrDefault(row => ExpansionDirectory.Read(row).GetValueOrDefault("transacaoOcpp") == transactionId)
                    ?? throw new MissingRecord();
                if (charging.State == "Encerrada")
                {
                    result = action == "StopTransaction" ? new { idTagInfo = new { status = "Accepted" } } : new { };
                    break;
                }
                if (charging.State != "Em recarga" || action == "MeterValues" && Integer(data,"connectorId") != device.Port)
                    throw new InvalidData("A sessão não corresponde ao conector informado.");
                var reading = ExpansionDirectory.Read(charging);
                var start = Decimal(reading, "medidorInicialWh");
                var maximum = Decimal(reading, "medidorWh");
                if (action == "MeterValues")
                {
                    var readingWh = Energy(data);
                    if (readingWh is decimal value && value > maximum && value - start <= 1_000_000)
                    {
                        reading["medidorWh"] = Format(value);
                        Save(charging, reading);
                    }
                    result = new { };
                    break;
                }
                var end = Integer(data,"meterStop");
                if (end < maximum || end - start > 1_000_000) throw new InvalidData("A medição final diverge da leitura da sessão.");
                var closedAt = Stamp(data);
                if (string.CompareOrdinal(closedAt, reading["inicio"]) < 0) throw new InvalidData("O término precede o início.");
                var kwh = (end - start) / 1000m;
                var total = decimal.Round(kwh * Decimal(reading,"tarifaContratada"), 2, MidpointRounding.AwayFromZero);
                reading["medidorWh"] = Format(end);
                reading["consumo"] = Format(kwh);
                reading["valor"] = Format(total);
                reading["fim"] = closedAt;
                var duration = DateTimeOffset.Parse(closedAt, CultureInfo.InvariantCulture)
                    - DateTimeOffset.Parse(reading["inicio"], CultureInfo.InvariantCulture);
                reading["duracao"] = Format(decimal.Round((decimal)duration.TotalMinutes, 2));
                charging.State = "Encerrada";
                var payment = new ExpansionRecord
                {
                    CompanyId = device.Company, BranchId = device.Branch, AuthorId = charging.AuthorId,
                    Kind = "transacoes", Name = charging.Name, State = total == 0m ? "Sem cobrança" : "Aguardando pagamento",
                };
                var paymentData = new Dictionary<string,string> { ["sessao"] = charging.Id.ToString(), ["consumo"] = Format(kwh),
                    ["valor"] = Format(total), ["nome"] = charging.Name };
                foreach (var key in new[] { "motorista", "cartaoRede", "estacao", "conector", "fim" })
                    if (reading.TryGetValue(key,out var reference)) paymentData[key] = reference;
                reading["carbono"]=Format(decimal.Round(kwh*Decimal(reading,"fator"),4,MidpointRounding.AwayFromZero));
                reading["adicional"]=Format(decimal.Round(kwh*Decimal(reading,"taxaRede"),2,MidpointRounding.AwayFromZero));
                await CloseManualAsync(payment,paymentData,reading,total,ct);
                Save(payment, paymentData, false);
                reading["transacao"] = payment.Id.ToString();
                Save(charging, reading);
                db.ExpansionRecords.Add(payment);
                if (connector.State == "Em uso")
                {
                    connector.State = "Disponível";
                    Save(connector, connectorValues);
                }
                result = new { idTagInfo = new { status = "Accepted" } };
                break;
            default:
                var reported = Integer(data, "connectorId");
                if (reported == device.Port)
                {
                    var reportedStatus = Text(data, "status");
                    var reportedAt = Text(data,"timestamp").Length == 0
                        ? DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture) : Stamp(data);
                    var order = string.CompareOrdinal(reportedAt, connectorValues.GetValueOrDefault("horarioEstadoOcpp"));
                    if (order < 0 || order == 0 && reportedStatus == connectorValues.GetValueOrDefault("estadoOcpp"))
                    {
                        result = new { };
                        break;
                    }
                    connectorValues["horarioEstadoOcpp"] = reportedAt;
                    connectorValues["estadoOcpp"] = reportedStatus;
                    var configured = connectorValues.GetValueOrDefault("status");
                    if (configured is not ("Em manutenção" or "Indisponível"))
                        connector.State = reportedStatus switch
                        {
                            "Faulted" or "Unavailable" => "Indisponível",
                            "Available" => await sessions.AnyAsync(row => row.State == "Em recarga", ct) ? "Em uso" : "Disponível",
                            _ => connector.State
                        };
                    Save(connector, connectorValues);
                }
                result = new { };
                break;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Reply(result);

        ChargingReply Reply(object value) => new(request, value);
    }

    // Chamado com a filial bloqueada e na mesma transação do encerramento OCPP.
    private async Task CloseManualAsync(ExpansionRecord payment,Dictionary<string,string> bill,
        Dictionary<string,string> session,decimal gross,CancellationToken ct)
    {
        var method=session.GetValueOrDefault("pagamento");
        if(method=="Manual em dinheiro")
        {
            payment.State="Sem cobrança";
            bill["meio"]="Dinheiro fora do sistema";
            session["resultadoManual"]="Pagamento em dinheiro fora do sistema. Sem débito de carteira.";
            return;
        }
        if(method!="Manual por e-mail" || gross<=0)return;
        var driver=bill["motorista"];
        var entries=await db.ExpansionRecords.AsNoTracking().Where(x=>x.CompanyId==payment.CompanyId && x.BranchId==payment.BranchId
            && x.Kind=="movimentos-carteira" && !x.Archived && x.Data.Contains(driver)).ToListAsync(ct);
        var balance=entries.Select(ExpansionDirectory.Read).Where(x=>x.GetValueOrDefault("motorista")==driver).Sum(x=>Decimal(x,"valor"));
        if(balance<gross && session.GetValueOrDefault("permitirDebito")!="true")
        {
            session["resultadoManual"]="Saldo insuficiente. Cobrança pendente sem débito parcial.";
            return;
        }
        var day=ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        payment.State="Paga";
        bill["meio"]="Carteira";
        bill["liquidacao"]=day;
        bill["desconto"]="0";
        bill["liquido"]=Format(gross);
        session["resultadoManual"]="Débito automático registrado na carteira.";
        void Post(string kind,string state,string name,Dictionary<string,string> values)
        {
            var entry=new ExpansionRecord {CompanyId=payment.CompanyId,BranchId=payment.BranchId,AuthorId=payment.AuthorId,
                Kind=kind,State=state,Name=name.Length<=240?name:name[..240]};
            Save(entry,values,false);
            db.ExpansionRecords.Add(entry);
        }
        Post("movimentos-carteira","Confirmado","Pagamento de recarga · "+payment.Name,new()
        {
            ["motorista"]=driver,["origem"]=payment.Id.ToString(),["origemTipo"]="transacoes",["tipo"]="Pagamento de recarga",
            ["data"]=day,["valor"]=Format(-gross),["saldo"]=Format(balance-gross),["motivo"]="Carga manual por e-mail"
        });
        Post("baixas-recarga","Recebimento",payment.Name,new(bill){["transacao"]=payment.Id.ToString(),["data"]=day});
    }

    private static void Save(ExpansionRecord row, Dictionary<string,string> value, bool version = true)
    {
        row.Data = JsonSerializer.Serialize(value);
        row.Changed = DateTimeOffset.UtcNow;
        if (version) row.Version++;
    }

    private static decimal? Energy(JsonElement data)
    {
        if (!data.TryGetProperty("meterValue", out var frames) || frames.ValueKind != JsonValueKind.Array) return null;
        decimal? largest = null;
        foreach (var frame in frames.EnumerateArray())
        {
            if (!frame.TryGetProperty("sampledValue", out var samples) || samples.ValueKind != JsonValueKind.Array) continue;
            foreach (var sample in samples.EnumerateArray())
            {
                if (Text(sample,"measurand") is not ("" or "Energy.Active.Import.Register")
                    || !decimal.TryParse(Text(sample,"value"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                    || value is < 0 or > 1_000_000_000
                    || Text(sample, "unit") is not ("" or "Wh" or "kWh")) continue;
                var wh = Text(sample,"unit") == "kWh" ? value * 1000m : value;
                largest = largest is null ? wh : Math.Max(largest.Value, wh);
            }
        }
        return largest;
    }

    private static string Stamp(JsonElement data)
        => DateTimeOffset.TryParse(Text(data,"timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var value)
            && value < DateTimeOffset.UtcNow.AddMinutes(10) && value > DateTimeOffset.UtcNow.AddDays(-4)
            ? value.UtcDateTime.ToString("O",CultureInfo.InvariantCulture) : throw new InvalidData("Horário do evento OCPP inválido.");

    private static int Integer(JsonElement element, string key)
        => element.TryGetProperty(key,out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number : throw new InvalidData("Informe " + key + ".");
    private static string Text(JsonElement element, string key)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key,out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
    private static decimal Decimal(Dictionary<string,string> data, string key)
        => decimal.TryParse(data.GetValueOrDefault(key), CultureInfo.InvariantCulture, out var value) ? value : 0;
    private static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
