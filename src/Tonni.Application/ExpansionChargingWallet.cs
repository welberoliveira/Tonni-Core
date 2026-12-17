using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private static string ChargingDay() => ClimateAgenda.LocalDay(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task CheckConnectorEditAsync(ExpansionRecord row, Dictionary<string,string> values, CancellationToken ct)
    {
        // Operadores diferentes podem ter sessões abertas. A trava é do conector inteiro.
        Need(!await directory.Db.ExpansionRecords.AnyAsync(item => item.Kind == "sessoes" && item.BranchId == row.BranchId
            && !item.Archived && (item.State == "Solicitada" || item.State == "Em recarga")
            && item.Data.Contains(row.Id.ToString()),ct), "Cancele ou resolva a sessão antes de alterar o conector.");
        var old = Read(row);
        foreach (var key in new[] { "estadoOcpp", "horarioEstadoOcpp" })
            if (old.TryGetValue(key,out var previous)) values[key] = previous;
        if (Value(values,"estacao") != Value(old,"estacao"))
            Need(!await directory.Db.ExpansionRecords.AnyAsync(x => x.BranchId == row.BranchId && x.Kind == "sessoes"
                && x.Data.Contains(row.Id.ToString()),ct), "O conector já tem histórico nesta estação.");
    }

    private async Task ValidateChargingAccountAsync(Dictionary<string,string> data, CancellationToken ct)
    {
        if (data.ContainsKey("motorista"))
            Need((await RefAsync("motoristas",data,"motorista",ct)).State == "Ativo","O motorista está inativo.");
        if (!data.ContainsKey("cartaoRede")) return;
        var card = await RefAsync("cartoes-recarga",data,"cartaoRede",ct);
        Need(card.State == "Ativo" && Value(Read(card),"motorista") == Value(data,"motorista"),
            "Selecione um cartão ativo do motorista.");
    }

    private async Task SaveChargingAsync(ExpansionRecord row, Dictionary<string,string> data, bool editing, CancellationToken ct)
    {
        if (row.Kind is "cartoes-recarga" or "grupos-motoristas" or "cupons" or "saques" or "carteira")
            Need(!await directory.Scope(row.Kind).AnyAsync(x => !x.Archived && x.Id != row.Id && x.Name == row.Name,ct),
                "Esta referência já está cadastrada na filial.");
        if (row.Kind is "modelos-recarga" or "estacoes" && data.TryGetValue("codigo",out var code))
        {
            var others = await directory.Scope(row.Kind).AsNoTracking().Where(x => !x.Archived && x.Id != row.Id).ToListAsync(ct);
            Need(!others.Any(x => string.Equals(Value(Read(x),"codigo"),code,StringComparison.OrdinalIgnoreCase)),
                "Este código já está cadastrado na filial.");
        }
        switch (row.Kind)
        {
            case "estacoes":
                Need(data.ContainsKey("latitude") == data.ContainsKey("longitude"),"Preencha as duas coordenadas da estação.");
                break;
            case "cartoes-recarga":
                Need(row.Name.Length <= 40, "Use o identificador da rede com no máximo 40 caracteres.");
                if (editing) Need(Value(Read(row),"motorista") == Value(data,"motorista"),
                    "O cartão pertence ao motorista original. Desative-o para cadastrar outro.");
                row.State = data["status"];
                break;
            case "motoristas":
                var otherDrivers = await directory.Scope("motoristas").AsNoTracking().Where(x => !x.Archived && x.Id != row.Id).ToListAsync(ct);
                Need(!otherDrivers.Any(x => string.Equals(Value(Read(x),"email"),data["email"],StringComparison.OrdinalIgnoreCase)),
                    "Já existe um motorista com este e-mail na filial.");
                row.State = data["status"];
                break;
            case "grupos-motoristas" or "modelos-recarga":
                row.State = data["status"];
                break;
            case "cupons":
                Need(string.CompareOrdinal(data["validade"],ChargingDay()) >= 0,"A validade do cupom já passou.");
                data["emitidos"] = "0";
                break;
            case "saques" or "carteira":
                if(row.Kind=="carteira")await CheckNetworkCreditAsync(row,data,ct);
                await ValidateChargingAccountAsync(data,ct);
                data["data"] = editing ? Value(Read(row),"data",ChargingDay()) : ChargingDay();
                break;
        }
    }

    private async Task ActChargingAsync(ExpansionRecord row, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields, CancellationToken ct)
    {
        directory.Access.Require(Permission.Finance);
        var date = ChargingDay();
        var value = Number(data,"valor");
        switch (row.Kind,action)
        {
            case ("carteira","creditar"):
                await CheckNetworkCreditAsync(row,data,ct);
                await ValidateChargingAccountAsync(data,ct);
                await MoveWalletAsync(row,data,value,"Crédito","",ct);
                data["data"] = date;
                row.State = "Confirmado";
                break;
            case ("carteira","reverter-credito"):
                await MoveWalletAsync(row,data,-value,"Estorno de crédito",fields["motivo"],ct);
                data["motivo"] = fields["motivo"];
                row.State = "Estornado";
                break;
            case ("saques","reservar"):
                await ValidateChargingAccountAsync(data,ct);
                await MoveWalletAsync(row,data,-value,"Reserva de saque","",ct);
                data["data"] = date;
                row.State = "Em análise";
                break;
            case ("saques","aprovar" or "rejeitar"):
                // A reserva já saiu do disponível. Só a recusa devolve o valor.
                var approved = action == "aprovar";
                if (approved) await ValidateChargingAccountAsync(data,ct);
                await MoveWalletAsync(row,data,approved ? 0m : value,approved ? "Saque aprovado" : "Saque devolvido",fields["motivo"],ct);
                row.State = approved ? "Aprovado" : "Rejeitado";
                data["decisao"] = date;
                data["motivo"] = fields["motivo"];
                break;
            case ("cupons","emitir"):
                var issued = Number(data,"emitidos");
                Need(issued < Number(data,"limite"),"O limite de emissões foi atingido.");
                Need(string.CompareOrdinal(data["validade"],date) >= 0,"Este cupom venceu.");
                var customer = await RefAsync("motoristas",fields,"motorista",ct);
                var grant = Add("emissoes",row.Name + " · " + customer.Name + " · " + Format(issued + 1), "Disponível",new()
                {
                    ["cupom"] = row.Id.ToString(), ["motorista"] = customer.Id.ToString(), ["valor"] = data["valor"],
                    ["validade"] = data["validade"], ["data"] = date
                });
                data["ultimaEmissao"] = grant.Id.ToString();
                data["emitidos"] = Format(++issued);
                row.State = issued == Number(data,"limite") ? "Esgotado" : "Em distribuição";
                break;
            case ("transacoes","baixar"):
                await SettleChargeAsync(row,data,fields,date,ct);
                break;
            case ("transacoes","estornar"):
                await ReverseChargeAsync(row,data,fields["motivo"],date,ct);
                break;
            case ("faturas","liquidar-fatura"):
                data["liquidacao"] = date;
                data["comprovante"] = fields["comprovante"];
                row.State = "Paga";
                break;
            default: throw new InvalidData("Operação de recarga indisponível.");
        }
    }

    private async Task SettleChargeAsync(ExpansionRecord row, Dictionary<string,string> data, Dictionary<string,string> fields,
        string date, CancellationToken ct)
    {
        var gross = Number(data,"valor");
        Need(gross > 0, "Não há valor a receber.");
        var useWallet = fields["meio"] == "Carteira";
        var reference = Value(fields,"comprovante");
        Need(useWallet || reference.Length > 0,"Informe a referência do pagamento externo já realizado.");
        if (useWallet || fields.ContainsKey("emissao"))
        {
            Need(data.ContainsKey("motorista"),"A sessão precisa de motorista vinculado para usar saldo ou cupom.");
            await ValidateChargingAccountAsync(data,ct);
        }
        ExpansionRecord? coupon = null;
        var discount = 0m;
        if (fields.ContainsKey("emissao"))
        {
            coupon = await RefAsync("emissoes",fields,"emissao",ct);
            var issued = Read(coupon);
            Need(coupon.State == "Disponível" && issued["motorista"] == data["motorista"],"Selecione um cupom disponível do motorista.");
            Need(string.CompareOrdinal(issued["validade"],date) >= 0,"A emissão está vencida.");
            discount = Math.Min(gross,Number(issued,"valor"));
        }
        var net = gross - discount;
        if (useWallet && net > 0) await MoveWalletAsync(row,data,-net,"Pagamento de recarga","",ct);
        if (coupon is not null)
        {
            var issued = Read(coupon);
            issued["transacao"] = row.Id.ToString();
            coupon.State = "Utilizada";
            directory.Write(coupon,issued,true);
            data["emissao"] = coupon.Id.ToString();
        }
        else data.Remove("emissao");
        data.Remove("motivo");
        data.Remove("estornadoEm");
        if (useWallet) data.Remove("comprovante");
        else data["comprovante"] = reference;
        data["desconto"] = Format(discount);
        data["liquido"] = Format(net);
        data["meio"] = fields["meio"];
        data["liquidacao"] = date;
        row.State = "Paga";
        RecordPayment(row,data,date,false);
    }

    private async Task ReverseChargeAsync(ExpansionRecord row, Dictionary<string,string> data, string reason, string date, CancellationToken ct)
    {
        var net = Number(data,"liquido");
        if (data.ContainsKey("emissao"))
        {
            var coupon = await RefAsync("emissoes",data,"emissao",ct);
            var issued = Read(coupon);
            Need(coupon.State == "Utilizada" && Value(issued,"transacao") == row.Id.ToString(),"A emissão pertence a outra transação.");
            issued.Remove("transacao");
            coupon.State = string.CompareOrdinal(issued["validade"],date) < 0 ? "Vencida" : "Disponível";
            directory.Write(coupon,issued,true);
        }
        if (Value(data,"meio") == "Carteira" && net > 0)
            await MoveWalletAsync(row,data,net,"Estorno de recarga",reason,ct);
        data["motivo"] = reason;
        data["estornadoEm"] = date;
        RecordPayment(row,data,date,true);
        data["liquido"] = data["desconto"] = "0";
        data.Remove("emissao");
        row.State = "Estornada";
    }

    private void RecordPayment(ExpansionRecord payment, Dictionary<string,string> data, string date, bool reverse)
    {
        var snapshot = new Dictionary<string,string>(data)
        {
            ["transacao"] = payment.Id.ToString(), ["data"] = date,
            ["liquido"] = Format(Number(data,"liquido") * (reverse ? -1 : 1)),
            ["desconto"] = Format(Number(data,"desconto") * (reverse ? -1 : 1))
        };
        Add("baixas-recarga",payment.Name,reverse ? "Estorno" : "Recebimento",snapshot);
    }

    private async Task MoveWalletAsync(ExpansionRecord source, Dictionary<string,string> data, decimal amount,
        string label, string reason, CancellationToken ct)
    {
        var driver = Key(data,"motorista").ToString();
        // PrepareWriteAsync serializa os comandos da filial antes de apurar o saldo disponível.
        var history = await directory.Scope("movimentos-carteira").AsNoTracking().Where(x => !x.Archived && x.Data.Contains(driver)).ToListAsync(ct);
        var balance = history.Select(Read).Where(x => Value(x,"motorista") == driver).Sum(x => Number(x,"valor")) + amount;
        Need(amount>=0 || balance >= 0,"Saldo insuficiente na carteira do motorista.");
        var fields = new Dictionary<string,string>
        {
            ["motorista"] = driver, ["origem"] = source.Id.ToString(), ["origemTipo"] = source.Kind, ["tipo"] = label,
            ["data"] = ChargingDay(), ["valor"] = Format(amount), ["saldo"] = Format(balance), ["motivo"] = reason
        };
        if (data.TryGetValue("cartaoRede",out var card)) fields["cartaoRede"] = card;
        Add("movimentos-carteira",label + " · " + source.Name,"Confirmado",fields);
    }
}
