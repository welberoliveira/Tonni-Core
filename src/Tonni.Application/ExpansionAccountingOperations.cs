using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    internal Task CheckBankPeriodAsync(Dictionary<string,string> data, CancellationToken ct) =>
        RequireOpenPeriodAsync(data["empresa"],data["data"][..7],ct);

    private async Task SaveAccountingAsync(string key, ExpansionRecord row, Dictionary<string,string> data, bool editing, CancellationToken ct)
    {
        var original = editing ? Read(row) : [];
        if(key=="financeiro")
        {
            data["saldo"]=data["valor"];
            data.TryAdd("origem","Financeiro");
        }
        var company = Value(data,"empresa");
        switch (key)
        {
            case "terceiros":
                if (data.TryGetValue("uf",out var uf))
                {
                    Need(uf.Length == 2 && uf.All(char.IsAsciiLetter),"Use a sigla de duas letras da UF.");
                    data["uf"] = uf.ToUpperInvariant();
                }
                if (editing && (company != Value(original,"empresa") || data["tipo"] != original["tipo"]))
                    Need(!await InUseAsync("financeiro","terceiro",row.Id,ct),
                        "Há títulos vinculados. Preserve a empresa e o tipo do terceiro.");
                break;
            case "contas-bancarias":
                data.TryAdd("inicial","0");
                var identity = new[] {"empresa","tipo","agencia","numero","codigo","nome"};
                if (editing && (identity.Any(field => Value(data,field) != Value(original,field))
                    || Number(data,"inicial") != Number(original,"inicial")))
                    Need(!await InUseAsync("conciliacao","contaBancaria",row.Id,ct) &&
                         !await InUseAsync("importacoes","contaBancaria",row.Id,ct),
                        "Uma conta com extratos ou movimentos não pode mudar de titular, identificação ou saldo inicial.");
                var accounts = await directory.Scope(key).AsNoTracking().Where(item => item.Id != row.Id && !item.Archived
                    && item.Data.Contains(company)).ToListAsync(ct);
                Need(!accounts.Select(Read).Any(other => identity.All(field =>
                    string.Equals(Value(other,field),Value(data,field),StringComparison.OrdinalIgnoreCase))),
                    "Esta conta já está cadastrada para a empresa.");
                break;
            case "financeiro" when data.ContainsKey("terceiro"):
                var party = Read(await RefAsync("terceiros",data,"terceiro",ct));
                Need(!party.ContainsKey("empresa") || company == party["empresa"],"O terceiro pertence a outra empresa.");
                Need(party["tipo"] == "Ambos" || party["tipo"] == (data["tipo"] == "A pagar" ? "Fornecedor" : "Cliente"),
                    "Confira se o terceiro é fornecedor para pagar ou cliente para receber.");
                break;
            case "conciliacao":
                if (editing) await CheckBankPeriodAsync(original,ct);
                await CheckBankPeriodAsync(data,ct);
                Need(Value(data,"identificador").Length <= 100,"Use um identificador bancário de até 100 caracteres.");
                var line = AccountingStatementLine.From(data);
                var others = await BankMovementsAsync(data["contaBancaria"],ct);
                Need(!others.Where(other => other.Id != row.Id).Any(other => line.Conflicts(AccountingStatementLine.From(Read(other)))),
                    "Movimento já registrado nesta conta. Confira o identificador bancário.");
                if (original.TryGetValue("motivo",out var reason)) data["motivo"] = reason;
                row.State = "Pendente";
                break;
            case "provisoes":
                Need(!data.ContainsKey("vencimento") || string.CompareOrdinal(data["vencimento"],data["data"]) >= 0,
                    "O vencimento não pode ser anterior à data base.");
                if (data.ContainsKey("debito")) await ProvisionAccountAsync(data,ct);
                break;
            case "impostos":
                var gross = decimal.Round(Number(data,"base") * Number(data,"aliquota") / 100m,2,MidpointRounding.AwayFromZero);
                Need(Number(data,"deducao") <= gross,"As deduções não podem exceder o cálculo bruto.");
                data["valor"] = Format(gross - Number(data,"deducao"));
                break;
        }
    }

    private async Task<bool> InUseAsync(string kind,string field,Guid id,CancellationToken ct)
    {
        var key = id.ToString();
        var rows = await directory.Scope(kind).AsNoTracking().Where(item => !item.Archived && item.Data.Contains(key)).ToListAsync(ct);
        return rows.Any(row => Value(Read(row),field) == key);
    }

    private async Task<ExpansionRecord> ProvisionAccountAsync(Dictionary<string,string> data, CancellationToken ct)
    {
        Need(data.ContainsKey("debito"),"Edite a provisão para selecionar a conta de despesa ou custo.");
        var account = await RefAsync("contas",data,"debito",ct);
        Need(account.State == "Ativo" && Value(Read(account),"natureza") is "Despesa" or "Custo",
            "Selecione uma conta analítica de despesa ou custo.");
        return account;
    }

    private async Task<List<ExpansionRecord>> BankMovementsAsync(string account,CancellationToken ct)
    {
        var matches = await directory.Scope("conciliacao").Where(r => !r.Archived && r.Data.Contains(account)).ToListAsync(ct);
        return matches.Where(r => Value(Read(r),"contaBancaria") == account).ToList();
    }

    private async Task ActAccountingAsync(ExpansionRecord row, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var company = data["empresa"];
        switch (action)
        {
            case "liquidar-titulo":
                await RequireOpenPeriodAsync(company,fields["liquidacao"][..7],ct);
                Need(!data.ContainsKey("emissao") || string.CompareOrdinal(fields["liquidacao"],data["emissao"])>=0,
                    "A liquidação não pode anteceder a emissão do título.");
                data["liquidacao"] = fields["liquidacao"];
                data["valorLiquidado"]=Format(Number(data,"valor")-Number(data,"compensado"));
                data["saldo"]="0";
                row.State = "Liquidado";
                break;
            case "reabrir-titulo":
                Need(!data.ContainsKey("conciliacao"),"Desfaça a conciliação antes de reabrir.");
                await RequireOpenPeriodAsync(company,data["liquidacao"][..7],ct);
                data.Remove("liquidacao");
                data["motivo"] = fields["motivo"];
                data.Remove("valorLiquidado");
                data["saldo"]=Format(Number(data,"valor")-Number(data,"compensado"));
                row.State = Number(data,"compensado")>0?"Parcial":"Em aberto";
                break;
            case "conciliar-titulo":
            case "desconciliar":
                await CheckBankPeriodAsync(data,ct);
                var undo = action == "desconciliar";
                var title = await RefAsync("financeiro",undo ? data : fields,"titulo",ct);
                var payment = Read(title);
                Need(title.State == "Liquidado" && company == payment["empresa"] && Number(payment,"valor")-Number(payment,"compensado") == Number(data,"valor"),
                    "Confira empresa, situação e valor do título.");
                await RequireOpenPeriodAsync(company,payment["liquidacao"][..7],ct);
                if (undo)
                {
                    Need(Value(payment,"conciliacao") == row.Id.ToString(),"O título não está vinculado a este movimento.");
                    payment.Remove("conciliacao");
                    data.Remove("titulo");
                    data["motivo"] = fields["motivo"];
                    row.State = "Pendente";
                }
                else
                {
                    Need(data.ContainsKey("contaBancaria") && Value(data,"tipo") == (payment["tipo"] == "A receber" ? "Crédito" : "Débito"),
                        "Confira a conta e o sentido do movimento. Crédito exige recebimento e débito exige pagamento.");
                    Need(!payment.ContainsKey("conciliacao"),"O título já está conciliado.");
                    payment["conciliacao"] = row.Id.ToString();
                    data["titulo"] = title.Id.ToString();
                    row.State = "Conciliado";
                }
                directory.Write(title,payment,true);
                directory.RecordLinkedEvent(title,undo ? "Conciliação desfeita" : "Conciliação bancária");
                break;
            case "importar":
            case "cancelar-importacao":
                await PostStatementAsync(row,data,action == "importar",fields,ct);
                break;
            case "provisionar":
                await CheckBankPeriodAsync(data,ct);
                var debit = await ProvisionAccountAsync(data,ct);
                var credit = await RefAsync("contas",fields,"credito",ct);
                Need(credit.State == "Ativo" && Read(credit)["natureza"] == "Passivo","A contrapartida exige uma conta analítica de passivo.");
                var entry = Add("lancamentos",row.Name,"Contabilizado",new()
                {
                    ["nome"]=row.Name, ["empresa"]=company, ["data"]=data["data"], ["competencia"]=data["data"][..7],
                    ["debito"]=data["debito"], ["credito"]=fields["credito"], ["provisao"]=row.Id.ToString(),
                    ["valorDebito"]=data["valor"], ["valorCredito"]=data["valor"], ["totalPartidas"]=data["valor"],
                    ["superioresDebito"]=await AccountAncestorsAsync(debit,ct), ["superioresCredito"]=await AccountAncestorsAsync(credit,ct)
                });
                directory.RecordLinkedEvent(entry,"Constituição de provisão");
                data["credito"] = fields["credito"];
                data["lancamento"] = entry.Id.ToString();
                row.State = "Contabilizada";
                break;
            case "apurar":
                await RequireOpenPeriodAsync(company,data["competencia"],ct);
                Need(Number(data,"valor") > 0,"O valor deve ser positivo para gerar uma obrigação.");
                var existing = await directory.Scope("impostos").AsNoTracking().Where(r => !r.Archived && r.State == "Apurado"
                    && r.Data.Contains(company) && r.Name == row.Name).ToListAsync(ct);
                Need(!existing.Select(Read).Any(d => d["empresa"] == company && d["competencia"] == data["competencia"]),
                    "Já existe uma apuração com este nome na empresa e competência.");
                var obligation = Add("obrigacoes",row.Name,"Pendente",new()
                {
                    ["nome"]=row.Name,["empresa"]=company,["competencia"]=data["competencia"],
                    ["valor"]=data["valor"],["data"]=data["vencimento"],["imposto"]=row.Id.ToString()
                });
                directory.RecordLinkedEvent(obligation,"Apuração confirmada");
                data["obrigacao"] = obligation.Id.ToString();
                row.State = "Apurado";
                break;
            default: throw new InvalidData("Operação contábil desconhecida.");
        }
    }

    private async Task PostStatementAsync(ExpansionRecord row,Dictionary<string,string> data,bool post,
        Dictionary<string,string> fields,CancellationToken ct)
    {
        var bank = await RefAsync("contas-bancarias",data,"contaBancaria",ct);
        Need(Read(bank)["empresa"] == data["empresa"],"A conta pertence a outra empresa.");
        var lines = AccountingStatementLine.Preview(data);
        var movements = await BankMovementsAsync(bank.Id.ToString(),ct);
        foreach (var period in lines.Select(line => line.Date[..7]).Distinct())
            await RequireOpenPeriodAsync(data["empresa"],period,ct);
        if (post)
        {
            var previous = movements.Select(item => AccountingStatementLine.From(Read(item))).ToArray();
            Need(!lines.Any(line => previous.Any(line.Conflicts)),
                "Movimento já registrado nesta conta. Nenhuma linha foi importada.");
            foreach (var line in lines)
            {
                var movement = Add("conciliacao",line.Description,"Pendente",new()
                {
                    ["nome"]=line.Description,["data"]=line.Date,["valor"]=Format(line.Amount),
                    ["tipo"]=line.Direction,["identificador"]=line.Identifier,["importacao"]=row.Id.ToString(),
                    ["empresa"]=data["empresa"],["contaBancaria"]=bank.Id.ToString()
                });
                directory.RecordLinkedEvent(movement,"Importação de extrato");
            }
            row.State = "Importado";
        }
        else
        {
            var batch = movements.Where(item => Value(Read(item),"importacao") == row.Id.ToString()).ToArray();
            Need(batch.Length == lines.Count && batch.All(item => item.State == "Pendente"),
                "Desfaça as conciliações do extrato antes do cancelamento.");
            foreach (var movement in batch)
            {
                movement.Archived = true;
                movement.State = "Cancelado";
                directory.Write(movement,Read(movement),true);
                directory.RecordLinkedEvent(movement,"Cancelamento da importação");
            }
            data["motivo"] = fields["motivo"];
            row.State = "Cancelado";
        }
    }
}
