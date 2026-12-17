using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private async Task SaveLawAsync(string kind, ExpansionRecord row, Dictionary<string,string> data, bool editing, CancellationToken ct)
    {
        if (kind is "ordens-atendimento" or LegalRoutes.Bases)
            RouteCoordinates.Normalize(data,kind==LegalRoutes.Bases);
        if (kind==LegalRoutes.Bases)
        {
            Need(data["provedor"]!="Local" || data["otimizador"]=="Heurístico","Para o cálculo local, selecione o otimizador heurístico.");
            row.State=data["status"];
            return;
        }
        if (LegalAutomation.Supports(kind))
        {
            await SaveAutomationAsync(row,data,editing,ct);
            return;
        }
        if (kind is "agenda" or "honorarios" && data.ContainsKey("processo"))
            await AssociateClientAsync(data, ct, kind == "honorarios");
        await SavePracticeAsync(row,data,editing,ct);
        switch (kind)
        {
            case "agenda":
                if (editing && Read(row) is var previous && previous.TryGetValue("publicacao", out var publication))
                {
                    Need(Value(data, "processo") == previous["processo"] && Value(data, "publicado") == Value(previous, "publicado"),
                        "O processo e a data de publicação devem corresponder à publicação de origem.");
                    data["publicacao"] = publication;
                }
                ValidateHearing(data);
                row.State = "Pendente";
                break;
            case "processos" when editing:
                if (Value(Read(row), "cliente") != Value(data, "cliente"))
                    foreach (var target in new[] { "agenda", "honorarios", "publicacoes", "monitoramentos", "projetos" })
                        Need(!await directory.Scope(target).AnyAsync(x => !x.Archived && x.Data.Contains(row.Id.ToString()), ct),
                            "Há registros vinculados. Mantenha o cliente do processo.");
                break;
            case "honorarios":
                Need(data.ContainsKey("cliente") || data.ContainsKey("processo"), "Informe o cliente ou o processo do contrato.");
                data.TryAdd("periodicidade", "Mensal");
                _ = FeePlan(data);
                data["repasses"] = "0";
                goto case "receber";
            case "receber":
            case "pagar":
            case "cobrancas":
                data["liquidado"] = "0";
                data["saldo"] = data["valor"];
                row.State = "Aberto";
                break;
            case "caixa":
                Need((Value(data, "tipo") == "Entrada" || !data.ContainsKey("cliente")) &&
                    (Value(data, "tipo") == "Saída" || !data.ContainsKey("fornecedor")),
                    "Vincule cliente somente na entrada e fornecedor somente na saída. Sangria não usa esses vínculos.");
                break;
            case "custo-hora":
                var cost = Number(data,"equipe") + Number(data,"aluguel") + Number(data,"sistemas") + Number(data,"retirada");
                var hour = cost / (Number(data,"advogados") * Number(data,"horasDia") * Number(data,"dias"));
                var retained = (1 - Number(data,"inad") / 100) * (1 - (Number(data,"imposto") + Number(data,"margem")) / 100);
                Need(retained > 0, "A soma de impostos e margem precisa ser menor que 100%.");
                var price = decimal.Ceiling(hour / retained * 100) / 100;
                data["custoMes"] = Format(cost);
                data["custoHora"] = Format(decimal.Round(hour, 2, MidpointRounding.AwayFromZero));
                data["horaAlvo"] = Format(price);
                data["totalCaso"] = Format(price * Number(data,"horasCaso"));
                data["totalTabela"] = Format(Number(data,"tabela") * Number(data,"horasCaso"));
                break;
        }
    }

    private async Task AssociateClientAsync(Dictionary<string,string> data, CancellationToken ct, bool inheritOwner = false)
    {
        var process = await RefAsync("processos", data, "processo", ct);
        var source = Read(process);
        var client = source["cliente"];
        if (inheritOwner && source.TryGetValue("responsavel", out var owner)) data.TryAdd("responsavel",owner);
        Need(!data.ContainsKey("cliente") || data["cliente"] == client, "O cliente não corresponde ao processo.");
        data["cliente"] = client;
    }

    private static void ValidateHearing(Dictionary<string,string> data)
    {
        data.TryAdd("tipo", "Prazo processual");
        Need(data.ContainsKey("dias") == data.ContainsKey("contagem"), "Informe o número de dias e a forma de contagem juntos.");
        Need(!data.ContainsKey("disponibilizacao") || !data.ContainsKey("publicado") ||
            string.CompareOrdinal(data["disponibilizacao"], data["publicado"]) <= 0,
            "A disponibilização deve ocorrer até a data da publicação.");
        Need(!data.ContainsKey("publicado") || string.CompareOrdinal(data["publicado"], data["data"]) <= 0,
            "A publicação não pode ser posterior ao compromisso.");
        Need(data["tipo"] != "Audiência" || data.ContainsKey("hora") && data.ContainsKey("local"),
            "Informe a hora e o local ou endereço virtual da audiência.");
    }

    private static (string Due, decimal Value)[] FeePlan(Dictionary<string,string> data)
    {
        var count = Number(data, "parcelas");
        var cents = Number(data, "valor") * 100;
        Need(count is >= 1 and <= 120 && count % 1 == 0 && cents >= count && cents % 1 == 0,
            "Divida o valor em até 120 parcelas de pelo menos um centavo.");
        var interval = Value(data, "periodicidade") switch { "Trimestral" => 3, "Semestral" => 6, "Anual" => 12, _ => 1 };
        var first = DateOnly.ParseExact(data["data"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        Need((count - 1) * interval <= (9999 - first.Year) * 12 + 12 - first.Month, "O último vencimento excede a data permitida.");
        // Calcular cada mês a partir do dia original evita que fevereiro desloque os vencimentos seguintes.
        return Enumerable.Range(0, (int)count).Select(i => (
            first.AddMonths(i * interval).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            (decimal.Floor(cents / count) + (i < cents % count ? 1 : 0)) / 100)).ToArray();
    }

    private ExpansionRecord LawLinked(string kind, string name, string state, Dictionary<string,string> values, string action)
    {
        var row = Add(kind, name, state, values);
        directory.RecordLinkedEvent(row, action);
        return row;
    }

    private void UpdateLawLinked(ExpansionRecord row, Dictionary<string,string> data, string action)
    {
        directory.Write(row, data, true);
        directory.RecordLinkedEvent(row, action);
    }

    private async Task ActLawAsync(string kind, ExpansionRecord row, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields, CancellationToken ct)
    {
        if (LegalAutomation.Supports(kind))
        {
            await ActAutomationAsync(row,data,action,fields,ct);
            return;
        }
        if(action is "liquidar" or "receber-honorario" or "confirmar" or "estornar")
        {
            var day=action switch { "confirmar"=>data["data"], "estornar"=>fields["data"], _=>Value(fields,"liquidacao",Today()) };
            await CheckLawMonthAsync(day,ct);
            var source=action=="confirmar"?data:fields;
            if(source.ContainsKey("contaEscritorio"))
            {
                var account=await RefAsync("contas-escritorio",source,"contaEscritorio",ct);
                Need(account.State=="Ativo" && string.CompareOrdinal(day,Read(account)["inicio"])>=0,
                    "A conta precisa estar ativa e aberta na data informada.");
            }
        }
        switch (action)
        {
            case "prazo":
                fields["processo"] = data["processo"];
                fields["publicacao"] = row.Id.ToString();
                fields["publicado"] = data["data"];
                await AssociateClientAsync(fields, ct);
                ValidateHearing(fields);
                var deadline = LawLinked("agenda", fields["tipo"] + " · " + row.Name, "Pendente", fields, "Prazo da publicação");
                fields["nome"] = deadline.Name;
                directory.Write(deadline, fields);
                data["prazoVinculado"] = deadline.Id.ToString();
                row.State = "Prazo registrado";
                break;
            case "concluir-prazo":
            case "concluir-atendimento":
                row.State = kind == "agenda" ? "Concluído" : "Concluída";
                data["concluidoEm"] = Today();
                break;
            case "iniciar-atendimento":
                row.State = "Em execução";
                break;
            case "cancelar-prazo":
            case "cancelar-atendimento":
                data["motivo"] = fields["motivo"];
                row.State = kind == "agenda" ? "Cancelado" : "Cancelada";
                break;
            case "gerar-parcelas":
            case "receber-honorario":
                var immediate = action == "receber-honorario";
                var plan = FeePlan(data);
                for (var i = 0; i < plan.Length; i++)
                {
                    var sequence = $"{i+1}/{plan.Length}";
                    var entry = new Dictionary<string,string>
                    {
                        ["honorario"] = row.Id.ToString(), ["origemNome"] = row.Name, ["parcela"] = sequence,
                        ["data"] = plan[i].Due, ["valor"] = Format(plan[i].Value), ["liquidado"] = "0",
                        ["saldo"] = Format(plan[i].Value), ["nome"] = $"Parcela {sequence} · {row.Name}"
                    };
                    foreach (var key in new[] { "cliente", "processo", "meio", "responsavel" })
                        if (data.TryGetValue(key, out var value)) entry[key] = value;
                    var title = LawLinked("receber", entry["nome"], "Aberto", entry, "Parcela gerada");
                    if (immediate)
                    {
                        PostLawPayment(title, entry, plan[i].Value, fields);
                        UpdateLawLinked(title, entry, "Recebimento integral");
                    }
                }
                data["liquidado"] = immediate ? data["valor"] : "0";
                data["saldo"] = immediate ? "0" : data["valor"];
                if (immediate) data["recebidoEm"] = Value(fields, "liquidacao", Today());
                row.State = immediate ? "Recebido" : "Parcelado";
                break;
            case "cancelar-honorario":
                var linked = await directory.Scope("receber").Where(x => !x.Archived && x.Data.Contains(row.Id.ToString())).ToListAsync(ct);
                var titles = linked.Where(x => Value(Read(x), "honorario") == row.Id.ToString()).ToList();
                Need(Number(data, "liquidado") == 0 && Number(data, "repasses") == 0 && titles.All(x => x.State == "Aberto"),
                    "Estorne as baixas e desfaça os repasses antes de cancelar.");
                foreach (var item in titles)
                {
                    var values = Read(item);
                    CancelLawTitle(item, values, fields["motivo"]);
                    UpdateLawLinked(item, values, "Contrato cancelado");
                }
                CancelLawTitle(row, data, fields["motivo"]);
                break;
            case "gerar-repasse":
                var amount = Number(fields, "valor");
                AllocateLawPayout(data, amount);
                fields["nome"] = "Repasse · " + row.Name;
                fields["origemNome"] = row.Name;
                fields["honorario"] = row.Id.ToString();
                if (data.TryGetValue("responsavel", out var owner)) fields["responsavel"] = owner;
                fields["saldo"] = fields["valor"];
                fields["liquidado"] = "0";
                LawLinked("pagar", fields["nome"], "Aberto", fields, "Repasse programado");
                break;
            case "cancelar-titulo":
                if (data.ContainsKey("honorario"))
                {
                    Need(kind == "pagar", "Cancele as parcelas pelo contrato de origem.");
                    var fee = await RefAsync("honorarios", data, "honorario", ct);
                    var values = Read(fee);
                    AllocateLawPayout(values, -Number(data, "valor"));
                    UpdateLawLinked(fee, values, "Repasse cancelado");
                }
                CancelLawTitle(row, data, fields["motivo"]);
                break;
            case "liquidar":
                var payment = Number(fields,"baixa");
                Need(payment > 0 && payment <= Number(data,"saldo"), "A baixa deve ser positiva e não pode ultrapassar o saldo.");
                if (kind == "receber" && data.ContainsKey("honorario"))
                    await ChangeLawContractAsync(data, payment, fields["liquidacao"], ct);
                PostLawPayment(row, data, payment, fields);
                break;
            case "confirmar":
                data["lancadoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                row.State = "Confirmado";
                break;
            case "estornar":
                await ReverseLawPaymentAsync(row, data, fields, ct);
                break;
            default:
                await ActPracticeAsync(row,data,action,fields,ct);
                break;
        }
    }

    private static void AllocateLawPayout(Dictionary<string,string> contract, decimal amount)
    {
        var allocated = Number(contract, "repasses") + amount;
        Need(allocated >= 0 && allocated <= Number(contract, "liquidado"),
            "O total de repasses não pode exceder o valor recebido no contrato.");
        contract["repasses"] = Format(allocated);
    }

    private static void CancelLawTitle(ExpansionRecord row, Dictionary<string,string> data, string reason)
    {
        row.State = "Cancelado";
        data["motivo"] = reason;
        data["saldo"] = "0";
    }

    private void PostLawPayment(ExpansionRecord title, Dictionary<string,string> data, decimal amount, Dictionary<string,string> fields)
    {
        var movement = new Dictionary<string,string>
        {
            ["lancadoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["origemTipo"] = title.Kind, ["origem"] = title.Id.ToString(), ["origemNome"] = title.Name,
            ["data"] = Value(fields, "liquidacao", Today()), ["tipo"] = title.Kind == "pagar" ? "Saída" : "Entrada",
            ["valor"] = Format(amount), ["meio"] = Value(fields, "meio", Value(data, "meio")),
            ["obs"] = Value(fields, "obs"), ["nome"] = "Baixa · " + title.Name
        };
        if(fields.TryGetValue("contaEscritorio",out var account)) movement["contaEscritorio"]=account;
        foreach (var key in new[] { "cliente", "fornecedor", "honorario", "responsavel" })
            if (data.TryGetValue(key, out var value)) movement[key] = value;
        var cash = LawLinked("caixa", movement["nome"], "Confirmado", movement, "Baixa registrada");
        data["ultimaBaixa"] = cash.Id.ToString();
        ChangeLawBalance(title, data, amount);
    }

    private static void ChangeLawBalance(ExpansionRecord row, Dictionary<string,string> data, decimal delta)
    {
        var paid = Number(data,"liquidado") + delta;
        var outstanding = Number(data,"valor") - paid;
        Need(paid >= 0 && outstanding >= 0, "O valor ultrapassa o saldo da ficha.");
        Need(paid >= Number(data,"repasses"), "Cancele os repasses comprometidos antes de estornar o recebimento.");
        data["liquidado"] = Format(paid);
        data["saldo"] = Format(outstanding);
        row.State = paid == 0 ? row.Kind == "honorarios" ? "Parcelado" : "Aberto"
            : outstanding != 0 ? "Parcial" : row.Kind is "pagar" or "cobrancas" ? "Pago" : "Recebido";
    }

    private async Task ChangeLawContractAsync(Dictionary<string,string> title, decimal delta, string day, CancellationToken ct)
    {
        var fee = await RefAsync("honorarios", title, "honorario", ct);
        var contract = Read(fee);
        Need(fee.State is "Parcelado" or "Parcial" or "Recebido", "O contrato está encerrado.");
        ChangeLawBalance(fee, contract, delta);
        if (fee.State == "Recebido") contract["recebidoEm"] = day;
        else contract.Remove("recebidoEm");
        UpdateLawLinked(fee, contract, delta > 0 ? "Recebimento de parcela" : "Estorno de parcela");
    }

    private async Task ReverseLawPaymentAsync(ExpansionRecord cash, Dictionary<string,string> data,
        Dictionary<string,string> fields, CancellationToken ct)
    {
        Need(string.CompareOrdinal(fields["data"], data["data"]) >= 0, "O estorno não pode anteceder o movimento.");
        if (data.TryGetValue("origemTipo", out var kind))
        {
            Need(kind is "receber" or "pagar" or "cobrancas", "Confira a origem da baixa.");
            var title = await RefAsync(kind, data, "origem", ct);
            var values = Read(title);
            Need(title.State is "Parcial" or "Pago" or "Recebido", "A baixa já foi desfeita.");
            var delta = -Number(data,"valor");
            if (kind == "receber" && values.ContainsKey("honorario"))
                await ChangeLawContractAsync(values, delta, fields["data"], ct);
            ChangeLawBalance(title, values, delta);
            UpdateLawLinked(title, values, "Estorno da baixa");
        }
        var reversal = new Dictionary<string,string>(data)
        {
            ["lancadoEm"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            ["nome"] = "Estorno · " + cash.Name, ["data"] = fields["data"], ["motivo"] = fields["motivo"],
            ["tipo"] = data["tipo"] == "Entrada" ? "Saída" : "Entrada", ["estornoDe"] = cash.Id.ToString()
        };
        var reverse = LawLinked("caixa", reversal["nome"], "Contrapartida", reversal, "Contrapartida de estorno");
        data["estorno"] = reverse.Id.ToString();
        data["motivo"] = fields["motivo"];
        cash.State = "Estornado";
    }
}
