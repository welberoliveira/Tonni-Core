using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private async Task SaveOpticalAsync(ExpansionResource resource, ExpansionRecord row, Dictionary<string, string> data,
        bool editing, CancellationToken ct)
    {
        switch (resource.Key)
        {
            case OpticalSetup.Key:
                await OpticalSetup.ValidateAsync(directory,row.Id,data,ct);
                break;
            case "agenda":
                await SaveOpticalAppointmentAsync(row,data,ct);
                break;
            case "fila-balcao":
                StampArrival(data,row,editing);
                break;
            case "equipe":
                ProtectQueuePin(data,row,editing);
                row.State = data["status"];
                break;
            case "clientes":
            case "produtos":
                row.State = data["status"];
                break;
            case "cashback":
                row.State = data["status"];
                data["saldo"] = row.State == "Disponível" && data["tipo"] != "Uso" ? data["valor"] : "0";
                break;
            case "receitas":
                if (editing)
                    Need(!await directory.Scope("ordens-servico").AnyAsync(item => item.Data.Contains(row.Id.ToString()), ct),
                        "A receita vinculada a uma ordem conserva sua versão. Cadastre uma nova receita para corrigir.");
                row.State = data["status"];
                break;
            case "acompanhamento":
                await SaveTrackingAsync(row,data,editing,ct);
                break;
            case "ordens-servico":
                if(editing && Value(Read(row),"cliente")!=Value(data,"cliente"))
                    Need(await TrackingForOrderAsync(row.Id,ct) is null,"Exclua o acompanhamento antes de mudar o cliente da ordem.");
                if (Number(data, "diagonal") > 0 && Number(data, "aro") > 0)
                    Need(Number(data, "diagonal") >= Number(data, "aro"), "A diagonal precisa ser maior ou igual ao aro.");
                if (data.ContainsKey("receita"))
                {
                    var prescription = await RefAsync("receitas", data, "receita", ct);
                    Need(Value(Read(prescription), "cliente") == Value(data, "cliente"), "A receita pertence a outro cliente.");
                    data["receitaVersao"] = prescription.Version.ToString(CultureInfo.InvariantCulture);
                }
                break;
            case "orcamentos":
                Need(data.ContainsKey("cliente") || data.ContainsKey("avulso"), "Informe um cliente cadastrado ou avulso.");
                break;
            case "receber":
            case "pagar":
                directory.Access.Require(Permission.Finance);
                if (editing)
                {
                    var previous = Read(row);
                    Need(!previous.ContainsKey("grupoParcela") && Number(previous, "saldo") == Number(previous, "valor"),
                        "As parcelas vinculadas ou baixadas exigem uma operação financeira própria.");
                }
                var count = Number(data, "parcelas");
                var split = count > 1 && (Value(data, "parcelar") == "true" || Value(data,"tipo") is "Parcelada" or "Recorrente");
                Need(Number(data, "valor") > 0 && (!split || !editing), "Informe um valor positivo e gere parcelas na criação do título.");
                Need(Value(data, "jaQuitado") != "true", "Use Registrar baixa após a criação para informar caixa e meio de pagamento.");
                data["saldo"] = data["valor"];
                if (split) SplitTitle(row, data, count);
                break;
        }
    }

    private async Task ActOpticalAsync(string key, ExpansionRecord row, Dictionary<string, string> data, string action,
        Dictionary<string, string> fields, CancellationToken ct)
    {
        switch (key, action)
        {
            case ("acompanhamento","renovar-link"):
                await RenewTrackingAsync(row,data,fields,ct);
                break;
            case ("acompanhamento","desativar-link"):
                OpticalTracking.Disable(row,data);
                break;
            case ("agenda", "registrar-chegada"):
                OpticalArrival(row,data);
                break;
            case ("agenda", "estado"):
                row.State=data["status"]=fields["status"];
                break;
            case ("fila-balcao", _):
                await OpticalQueueAsync(row,data,action,fields,ct);
                break;
            case ("orcamentos", "converter"):
                Need(data.ContainsKey("cliente"), "Associe um cliente antes de gerar a ordem.");
                var order = Add("ordens-servico", "OS · " + row.Name, "Rascunho", new()
                {
                    ["nome"] = "OS · " + row.Name, ["cliente"] = data["cliente"], ["tipo"] = "Óculos de grau", ["origem"] = "Da loja",
                    ["quantidade"] = "1", ["prazo"] = data["validade"], ["orcamento"] = row.Id.ToString()
                });
                var orderData = Read(order);
                if (data.TryGetValue("produto", out var product)) orderData["produto"] = product;
                if (data.TryGetValue("itensOrcamento", out var orderItems)) orderData["itensOs"] = orderItems;
                directory.Write(order, orderData);
                data["ordem"] = order.Id.ToString();
                row.State = "Convertido";
                break;
            case ("ordens-servico", "reservar"):
                await ReserveOpticalAsync(row, data, ct);
                row.State = "Reservada";
                break;
            case ("ordens-servico", "laboratorio"):
                if (row.State == "Rascunho") await ReserveOpticalAsync(row, data, ct);
                data["laboratorio"] = Value(fields, "laboratorio");
                data["previsao"] = Value(fields, "previsao");
                row.State = "Em laboratório";
                break;
            case ("ordens-servico", "receber-lab"):
                row.State = "Em conferência";
                break;
            case ("ordens-servico", "conferir-par"):
                var result = Value(fields, "resultado");
                row.State = result.StartsWith("Aprov", StringComparison.OrdinalIgnoreCase) ? "Pronta" : "Refação";
                data["conferencia"] = result;
                break;
            case ("ordens-servico", "ocorrencia-os"):
                var occurrences = Grid(data, "ocorrencias");
                occurrences.Add(new() { ["observacao"] = Value(fields, "obs"), ["data"] = Today() });
                data["ocorrencias"] = JsonSerializer.Serialize(occurrences);
                break;
            case ("ordens-servico", "cancelar-os"):
                foreach (var line in Grid(data, "reservas"))
                    await AdjustOpticalAsync(row.Id, Key(line, "produto"), 0, -Number(line, "quantidade"), "Liberação de reserva", ct);
                data.Remove("reservas");
                data["cancelamento"] = Value(fields, "motivo");
                row.State = "Cancelada";
                break;
            case ("ordens-servico", "entregar-os"):
                // A confirmação da venda é a única operação que consome a reserva e grava as contrapartidas.
                Need(data.ContainsKey("venda"), "Confirme a venda vinculada antes de concluir a retirada.");
                row.State = "Entregue";
                break;
            case ("vendas", "confirmar-venda"):
                directory.Access.Require(Permission.Finance);
                await ConfirmOpticalSaleAsync(row, data, ct);
                row.State = "Confirmada";
                break;
            case ("compras", "lancar-estoque"):
            case ("compras", "reverter-estoque"):
            case ("compras", "lancar-financeiro"):
            case ("compras", "reverter-financeiro"):
                await PostOpticalPurchaseAsync(row, data, action, ct);
                break;
            case ("inventarios", "ajustar"):
                var item = Key(data, "produto");
                var position = await PositionAsync(item, ct);
                Need(data.ContainsKey("quantidade"), "Informe a quantidade contada.");
                await AdjustOpticalAsync(row.Id, item, Number(data, "quantidade") - Number(Read(position),"fisico"), 0, "Contagem", ct);
                row.State = "Concluído";
                break;
            case ("inventarios", "conferir-lote"):
                var inventory = Grid(data, "itensContagem");
                Need(inventory.Count > 0, "Adicione os produtos e suas quantidades ao inventário.");
                foreach (var line in inventory)
                {
                    Need(line.ContainsKey("quantidade"), "Preencha todas as quantidades contadas.");
                    var storage = await PositionAsync(Key(line, "produto"), ct);
                    line["versao"] = Format(storage.Version);
                }
                data["conferencia"] = JsonSerializer.Serialize(inventory);
                row.State = "Conferido";
                break;
            case ("inventarios", "aplicar-lote"):
                foreach (var line in Grid(data, "conferencia"))
                {
                    var itemId = Key(line, "produto");
                    var storage = await PositionAsync(itemId, ct);
                    Need(storage.Version == Number(line, "versao"), "Um saldo mudou após a conferência.");
                    await AdjustOpticalAsync(row.Id, itemId, Number(line, "quantidade") - Number(Read(storage), "fisico"), 0, "Inventário", ct);
                }
                row.State = "Concluído";
                break;
            case ("receber" or "pagar", "liquidar"):
                await LiquidateAsync(row, data, fields, ct);
                break;
            case ("receber" or "pagar", "cancelar-titulo"):
                Need(Number(data, "saldo") == Number(data, "valor") && !data.ContainsKey("origem"), "O título já possui baixa ou uma origem que impede o cancelamento direto.");
                row.State = "Cancelado";
                data["saldo"] = "0";
                break;
            case ("receber", "renegociar-titulo"):
                var balance = Number(data, "saldo");
                Need(balance > 0, "O título não possui saldo em aberto.");
                var installments = Number(fields, "parcelas");
                var refinanced = balance + Number(fields, "acrescimo");
                var refinancing = Add("renegociacoes", "Renegociação · " + row.Name, "Ativa", new()
                {
                    ["origem"] = row.Id.ToString(), ["saldoOriginal"] = Format(balance), ["statusOriginal"] = row.State, ["valor"] = Format(refinanced)
                });
                var renegotiatedTitle = Add("receber", row.Name, "Em aberto", new());
                var renegotiated = new Dictionary<string, string>
                {
                    ["cliente"] = Value(data,"cliente"), ["prazo"] = Value(fields,"prazo"), ["valor"] = Format(refinanced),
                    ["saldo"] = Format(refinanced), ["renegociacao"] = refinancing.Id.ToString(), ["meio"] = Value(data,"meio")
                };
                SplitTitle(renegotiatedTitle, renegotiated, installments);
                directory.Write(renegotiatedTitle, renegotiated);
                row.State = "Renegociado";
                data["saldo"] = "0";
                break;
            case ("renegociacoes", "cancelar-renegociacao"):
                var original = await RefAsync("receber", data, "origem", ct);
                var originalData = Read(original);
                var agreementId = row.Id.ToString();
                var parts = await directory.Scope("receber").Where(item => item.Data.Contains(agreementId)).ToListAsync(ct);
                Need(parts.Count > 0 && original.State == "Renegociado" && parts.All(item => item.State == "Em aberto"),
                    "As parcelas da renegociação já possuem movimentação.");
                foreach (var part in parts)
                {
                    var partData = Read(part);
                    partData["saldo"] = "0";
                    part.State = "Cancelado";
                    directory.Write(part, partData, true);
                }
                original.State = data["statusOriginal"];
                originalData["saldo"] = data["saldoOriginal"];
                directory.Write(original, originalData, true);
                row.State = "Cancelada";
                break;
            case ("pos-venda", "avancar-pos"):
                data["etapa"] = Value(fields, "etapa");
                if (fields.TryGetValue("prazo", out var deadline)) data["prazo"] = deadline;
                row.State = data["etapa"] == "Concluído" ? "Concluído" : "Pendente";
                break;
            case ("caixa", "confirmar"):
            case ("caixa", "estornar-transferencia-caixa"):
            case ("sessoes-caixa", "fechar-caixa"):
            case ("sessoes-caixa", "ajustar-abertura"):
            case ("sessoes-caixa", "transferir-caixa"):
                await ActOpticalCashAsync(row, data, action, fields, ct);
                break;
            default:
                throw new InvalidData("Transição óptica indisponível.");
        }
    }

    private async Task ReserveOpticalAsync(ExpansionRecord order, Dictionary<string, string> data, CancellationToken ct)
    {
        var items = ProductLines(data, "itensOs");
        var reservations=new List<Dictionary<string,string>>();
        foreach (var line in items)
        {
            var product=Read(await directory.GetAsync("produtos",Key(line,"produto"),ct));
            if (Value(product,"semEstoque")=="true") continue;
            await AdjustOpticalAsync(order.Id, Key(line, "produto"), 0, Number(line, "quantidade"), "Reserva da OS", ct);
            reservations.Add(new(){["produto"]=line["produto"],["quantidade"]=line["quantidade"]});
        }
        data["reservas"] = JsonSerializer.Serialize(reservations);
    }

    private async Task ConfirmOpticalSaleAsync(ExpansionRecord sale, Dictionary<string, string> data, CancellationToken ct)
    {
        var order = data.ContainsKey("os") ? await RefAsync("ordens-servico", data, "os", ct) : null;
        var orderData = order is null ? null : Read(order);
        Need(order is null || order.State == "Pronta" && Value(orderData!, "cliente") == Value(data, "cliente"),
            "Selecione uma ordem pronta do mesmo cliente.");
        var items = orderData is null ? ProductLines(data,"itensRascunho") : ProductLines(orderData, "itensOs");
        var reserved = orderData is null ? [] : Grid(orderData,"reservas");
        decimal subtotal = 0m;
        var confirmed = new List<Dictionary<string,string>>();
        foreach (var line in items)
        {
            var id = Key(line, "produto");
            var product = await directory.GetAsync("produtos", id, ct);
            var quantity = Number(line, "quantidade");
            var catalog = Read(product);
            Need(Value(catalog,"status",product.State) == "Ativo", "O produto selecionado está inativo.");
            Need(order is not null || Value(catalog,"somenteOs") != "true", "Este produto exige uma ordem de serviço.");
            var price = line.ContainsKey("preco") ? Number(line, "preco") : Number(catalog, "valor");
            // No formulário simples a linha é a própria venda. Os ajustes gerais entram apenas uma vez.
            var adjustment = ReferenceEquals(line,data) ? 0m : Number(line,"acrescimo") - Number(line,"desconto");
            var net = decimal.Round(quantity * price + adjustment, 2, MidpointRounding.AwayFromZero);
            Need(price >= 0 && net >= 0 && net <= 999_999_999_999m, "Confira o preço e o desconto de cada item.");
            subtotal += net;
            var tracked=orderData is null ? Value(catalog,"semEstoque")!="true" : reserved.Any(r=>Key(r,"produto")==id);
            confirmed.Add(new() { ["produto"]=id.ToString(), ["nome"]=product.Name, ["grupo"]=Value(catalog,"grupo"), ["estoque"]=tracked?"1":"0",
                ["quantidade"]=Format(quantity), ["preco"]=Format(price), ["total"]=Format(net) });
        }
        decimal Adjustment(string key) => Number(data,key) +
            decimal.Round(subtotal * Number(data,key+"Pct") / 100, 2, MidpointRounding.AwayFromZero);
        var discount = Adjustment("desconto");
        var addition = Adjustment("acrescimo");
        var total = subtotal + addition - discount;
        var credit = Number(data,"credito");
        var charge = total - credit;
        Need(discount <= subtotal && total is > 0 and <= 999_999_999_999m && charge >= 0,
            "Confira os preços, descontos, créditos e o total da venda.");
        var installments = Math.Max(1,Number(data,"parcelas"));
        if (charge > 0 && Value(data,"meio") == "Crediário")
            Need(installments <= 120 && installments <= charge*100 && decimal.Truncate(installments)==installments,
                "Confira a quantidade e o valor das parcelas.");
        var credits = await OpticalCreditsAsync(data["cliente"],credit,ct);
        var stock = confirmed.Where(line=>line["estoque"]=="1").GroupBy(line=>Key(line,"produto")).Select(group=>
            (Product:group.Key, Quantity:group.Sum(line=>Number(line,"quantidade")))).ToArray();
        foreach (var item in stock)
        {
            var id=item.Product.ToString();
            var saved=await directory.Scope("estoque").SingleOrDefaultAsync(r=>!r.Archived && r.Data.Contains(id),ct);
            if (saved is null) throw new InvalidData("Sem posição de estoque para a venda.");
            var position = Read(saved);
            Need((order is null ? Number(position,"fisico")-Number(position,"reservado") : Number(position,"reservado")) >= item.Quantity,
                "Estoque livre ou reserva insuficiente para a venda.");
        }
        foreach (var item in stock)
            await AdjustOpticalAsync(sale.Id, item.Product, -item.Quantity, order is null ? 0 : -item.Quantity, "Venda", ct);
        foreach (var (record,used) in credits)
        {
            var values=Read(record);
            var remaining=Number(values,values.ContainsKey("saldo") ? "saldo" : "valor")-used;
            values["saldo"]=Format(remaining);
            values["consumo"]=sale.Id.ToString();
            if (remaining == 0) record.State = values["status"] = "Usado";
            directory.Write(record,values,true);
            await UpdateExchangeBalanceAsync(values,sale.Id,ct);
        }
        if (credits.Count>0) data["creditosAplicados"]=JsonSerializer.Serialize(credits.ToDictionary(pair=>pair.Record.Id,pair=>pair.Used));
        if (Number(data,"novoCashback")>0)
            Add("cashback","Cashback · "+sale.Name,"Disponível",new() {
                ["cliente"]=data["cliente"],["tipo"]="Crédito",["venda"]=sale.Id.ToString(),["status"]="Disponível",
                ["valor"]=data["novoCashback"],["saldo"]=data["novoCashback"],
                ["validade"]=DateTime.Today.AddDays(30).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture) });
        data["data"] = Today();
        data["itensConfirmados"] = JsonSerializer.Serialize(confirmed);
        data["bruto"] = Format(subtotal);
        data["descontoAplicado"] = Format(discount);
        data["acrescimoAplicado"] = Format(addition);
        data["recebivel"] = Format(charge);
        data["valor"] = Format(total);
        if (charge > 0 && Value(data, "meio") == "Crediário")
        {
            var title = Add("receber", sale.Name, "Em aberto", []);
            var titleData = new Dictionary<string, string> { ["origem"] = sale.Id.ToString(), ["cliente"] = data["cliente"],
                ["valor"] = Format(charge), ["saldo"] = Format(charge), ["data"]=Today(),
                ["prazo"] = Value(data, "primeiroVencimento", Today()), ["meio"] = data["meio"] };
            SplitTitle(title, titleData, installments);
            directory.Write(title, titleData);
        }
        else if (charge>0) AddCash(sale, charge, data, "Entrada");
        if (order is not null)
        {
            orderData!["venda"] = sale.Id.ToString();
            orderData["entregueEm"] = Today();
            orderData.Remove("reservas");
            order.State = "Entregue";
            directory.Write(order, orderData, true);
            await SyncTrackingAsync(order,ct);
        }
        Add("pos-venda", "Acompanhamento · " + sale.Name, "Pendente", new()
        { ["venda"] = sale.Id.ToString(), ["cliente"] = data["cliente"], ["etapa"] = "Contato inicial", ["prazo"] = Today() });
    }

    private async Task<List<(ExpansionRecord Record, decimal Used)>> OpticalCreditsAsync(string client, decimal amount, CancellationToken ct)
    {
        var selected = new List<(ExpansionRecord,decimal)>();
        if (amount == 0) return selected;
        var rows = await directory.Scope("cashback").Where(r=>!r.Archived && r.State=="Disponível" && r.Data.Contains(client)).ToListAsync(ct);
        foreach (var item in rows.Select(r=>(Record:r,Data:Read(r))).Where(r=>Value(r.Data,"cliente")==client &&
            Value(r.Data,"tipo")!="Uso" && Value(r.Data,"status","Disponível")=="Disponível" &&
            DateOnly.TryParseExact(Value(r.Data,"validade"),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)
            && date>=DateOnly.FromDateTime(DateTime.Today)).OrderBy(r=>r.Data["validade"],StringComparer.Ordinal).ThenBy(r=>r.Record.Id))
        {
            var balance=Number(item.Data,item.Data.ContainsKey("saldo") ? "saldo" : "valor");
            if (balance <= 0) continue;
            var used=Math.Min(balance,amount);
            selected.Add((item.Record,used));
            amount-=used;
            if (amount==0) break;
        }
        Need(amount==0,"O cliente não possui esse saldo de crédito disponível na loja.");
        return selected;
    }

    private async Task PostOpticalPurchaseAsync(ExpansionRecord row, Dictionary<string, string> data, string action, CancellationToken ct)
    {
        var items = ProductLines(data, "itensCompra");
        var stock = Value(data,"estoqueLancado") == "true";
        var finance = Value(data,"financeiroLancado") == "true";
        if (action is "lancar-estoque" or "reverter-estoque")
        {
            Need(action == "lancar-estoque" ? !stock : stock, "A situação do estoque já mudou.");
            stock = !stock;
            foreach (var line in items)
                await AdjustOpticalAsync(row.Id, Key(line,"produto"), Number(line,"quantidade") * Math.Max(1, Number(line,"fator")) * (stock ? 1 : -1),
                    0, stock ? "Compra" : "Estorno de compra", ct);
        }
        else
        {
            directory.Access.Require(Permission.Finance);
            Need(action == "lancar-financeiro" ? !finance : finance, "A situação financeira já mudou.");
            finance = !finance;
            if (finance)
            {
                var total = items.Sum(line => Number(line,"custo") * Number(line,"quantidade") * Math.Max(1, Number(line,"fator")))
                    + Number(data,"frete") + Number(data,"despesas");
                Need(total > 0, "Informe os custos antes de lançar a conta a pagar.");
                var title = Add("pagar", row.Name, "Em aberto", []);
                var values = new Dictionary<string, string> { ["fornecedor"] = data["fornecedor"], ["origem"] = row.Id.ToString(),
                    ["valor"] = Format(total), ["saldo"] = Format(total), ["prazo"] = Value(data,"prazo",Today()) };
                SplitTitle(title, values, Math.Max(1, Number(data,"parcelas")));
                directory.Write(title, values);
            }
            else
            {
                var origin = row.Id.ToString();
                var titles = await directory.Scope("pagar").Where(item => item.State != "Cancelado" && item.Data.Contains(origin)).ToListAsync(ct);
                Need(titles.Count > 0 && titles.All(item => item.State == "Em aberto"), "Existem títulos baixados ou alterados.");
                foreach (var bill in titles)
                {
                    var values = Read(bill);
                    values["saldo"] = "0";
                    bill.State = "Cancelado";
                    directory.Write(bill, values, true);
                }
            }
        }
        data["estoqueLancado"] = stock ? "true" : "false";
        data["financeiroLancado"] = finance ? "true" : "false";
        row.State = (stock, finance) switch { (true, true) => "Concluída", (true, false) => "Estoque lançado",
            (false, true) => "Financeiro lançado", _ => "Rascunho" };
    }

    private async Task LiquidateAsync(ExpansionRecord row, Dictionary<string, string> data, Dictionary<string, string> fields, CancellationToken ct)
    {
        var amount = Number(fields, "valor");
        var balance = Number(data, "saldo");
        var reduction = amount + Number(fields,"desconto") - Number(fields,"juros") - Number(fields,"multa") - Number(fields,"acrescimo");
        Need(amount > 0 && reduction > 0 && reduction <= balance, "A baixa deve reduzir um valor positivo dentro do saldo.");
        var remaining = balance - reduction;
        var mode = Value(fields,"destino");
        if (remaining > 0 && mode.Length > 0 && mode != "Manter na parcela atual")
        {
            Need(row.Kind == "receber", "Redirecione saldo apenas em contas a receber.");
            var group = Value(data,"grupoParcela",row.Id.ToString());
            if (mode == "Gerar nova parcela")
            {
                Need(fields.ContainsKey("novoVencimento"), "Informe o novo vencimento.");
                Add("receber", "Saldo · " + row.Name, "Em aberto", new()
                { ["cliente"] = Value(data,"cliente"), ["grupoParcela"] = group, ["prazo"] = fields["novoVencimento"],
                    ["saldo"] = Format(remaining), ["valor"] = Format(remaining), ["meio"] = Value(data,"meio") });
            }
            else
            {
                var pending = (await directory.Scope("receber").Where(item => item.Id != row.Id && item.State == "Em aberto"
                    && item.Data.Contains(group)).ToListAsync(ct)).Where(item => Number(Read(item),"parcela") > Number(data,"parcela"))
                    .OrderBy(item => Number(Read(item),"parcela")).ToList();
                Need(pending.Count > 0, "Não há parcelas posteriores em aberto.");
                if (mode == "Somar à próxima parcela") pending = [pending[0]];
                var cents = decimal.ToInt64(remaining * 100);
                for (var index = 0; index < pending.Count; index++)
                {
                    var next = Read(pending[index]);
                    var added = (cents / pending.Count + (index < cents % pending.Count ? 1 : 0)) / 100m;
                    next["saldo"] = Format(Number(next,"saldo") + added);
                    next["valor"] = Format(Number(next,"valor") + added);
                    directory.Write(pending[index], next, true);
                }
            }
            data["saldoTransferido"] = Format(remaining);
            remaining = 0;
        }
        row.State = remaining > 0 ? "Parcial" : "Quitado";
        data["saldo"] = Format(remaining);
        data["liquidadoEm"] = Value(fields,"data",Today());
        foreach (var key in new[] {"conta","plano","cliente","fornecedor"})
            if (data.TryGetValue(key,out var value)) fields.TryAdd(key,value);
        AddCash(row, amount, fields, row.Kind == "receber" ? "Entrada" : "Saída");
    }

    private void SplitTitle(ExpansionRecord row, Dictionary<string, string> values, decimal count)
    {
        var cents = decimal.ToInt64(decimal.Round(Number(values,"valor") * 100, 0));
        Need(count is >= 1 and <= 120 && count == decimal.Truncate(count) && cents >= count, "Confira a quantidade e o valor das parcelas.");
        var parts = decimal.ToInt32(count);
        if (parts == 1) return;
        var first = DateOnly.ParseExact(values["prazo"],"yyyy-MM-dd",CultureInfo.InvariantCulture);
        var original = new Dictionary<string, string>(values);
        for (var index = 0; index < parts; index++)
        {
            var part = (cents / parts + (index < cents % parts ? 1 : 0)) / 100m;
            var fields = index == 0 ? values : new(original);
            fields["grupoParcela"] = row.Id.ToString();
            fields["parcela"] = Format(index + 1);
            fields["prazo"] = first.AddMonths(index).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            fields["saldo"] = fields["valor"] = Format(part);
            if (index > 0) Add(row.Kind, row.Name + " · " + (index + 1) + "/" + parts, "Em aberto", fields);
        }
        row.Name = row.Name[..Math.Min(row.Name.Length, 230)] + " · 1/" + parts;
    }

    private void AddCash(ExpansionRecord origin, decimal amount, Dictionary<string, string> data, string type)
        => Add("caixa", origin.Name, "Confirmado", new()
        {
            ["origem"] = origin.Id.ToString(), ["valor"] = Format(amount), ["tipo"] = type,
            ["meio"] = Value(data, "meio"), ["data"] = Value(data, "data", Today()),
            ["conta"]=Value(data,"conta"), ["plano"]=Value(data,"plano"),
            ["cliente"]=Value(data,"cliente"), ["fornecedor"]=Value(data,"fornecedor")
        });

    private async Task ActOpticalCashAsync(ExpansionRecord row, Dictionary<string,string> data, string action,
        Dictionary<string,string> fields, CancellationToken ct)
    {
        directory.Access.Require(Permission.Finance);
        switch (action)
        {
            case "confirmar":
                var selected = await CashSessionAsync(Key(data,"sessao"), ct);
                Need(selected.BranchId == row.BranchId && Number(data,"valor") > 0, "Selecione o caixa da filial e confira o valor.");
                if (Value(data,"tipo") is "Saída" or "Sangria" && Value(data,"meio") == "Dinheiro")
                    Need(await CashBalanceAsync(selected, ct) >= Number(data,"valor"), "Saldo em dinheiro insuficiente.");
                row.State = "Confirmado";
                break;
            case "fechar-caixa":
                var expected = await CashBalanceAsync(row, ct);
                data["esperado"] = Format(expected);
                data["conferido"] = Format(Number(fields,"conferido"));
                data["diferenca"] = Format(Number(fields,"conferido") - expected);
                row.State = "Fechada";
                break;
            case "ajustar-abertura":
                Need(await CashBalanceAsync(row, ct) == Number(data,"abertura"), "Já existem movimentos líquidos no caixa.");
                data["abertura"] = Format(Number(fields,"abertura"));
                data["motivoAjuste"] = Value(fields,"motivo");
                break;
            case "transferir-caixa":
                var destination = await CashSessionAsync(Key(fields,"destino"), ct);
                Need(destination.Id != row.Id, "Escolha outro caixa.");
                var amount = Number(fields,"valor");
                Need(amount > 0m && decimal.Round(amount, 2) == amount && await CashBalanceAsync(row, ct) >= amount,
                    "Informe uma quantia em centavos dentro do saldo de origem.");
                var debitValues = TransferValues(row.Id,"Saída");
                var creditValues = TransferValues(destination.Id,"Entrada");
                var debit = Add("caixa","Transferência · " + row.Name,"Confirmado",debitValues);
                var credit = Add("caixa","Transferência · " + destination.Name,"Confirmado",creditValues);
                credit.BranchId = destination.BranchId;
                debitValues["contrapartida"] = credit.Id.ToString();
                creditValues["contrapartida"] = debit.Id.ToString();
                directory.Write(debit,debitValues);
                directory.Write(credit,creditValues);
                break;

                Dictionary<string,string> TransferValues(Guid session, string direction) => new()
                {
                    ["sessao"] = session.ToString(), ["tipo"] = direction, ["valor"] = Format(amount), ["meio"] = "Dinheiro",
                    ["data"] = Today(), ["historico"] = Value(fields,"motivo")
                };
            case "estornar-transferencia-caixa":
                var counterpartId = Key(data,"contrapartida");
                var counterpart = await directory.Db.ExpansionRecords.IgnoreQueryFilters().SingleOrDefaultAsync(item =>
                    item.Id == counterpartId && item.CompanyId == row.CompanyId && item.Kind == "caixa"
                    && item.State == "Confirmado" && !item.Archived, ct) ?? throw new MissingRecord();
                var opposite = Read(counterpart);
                Need(Value(opposite,"contrapartida") == row.Id.ToString(), "A contrapartida da transferência diverge.");
                var active = await CashSessionAsync(Key(data,"sessao"),ct);
                var other = await CashSessionAsync(Key(opposite,"sessao"),ct);
                var received = Value(data,"tipo") == "Entrada" ? active : other;
                Need(await CashBalanceAsync(received, ct) >= Number(data,"valor"), "O valor transferido já foi utilizado no caixa de destino.");
                row.State = counterpart.State = "Cancelado";
                data["estorno"] = opposite["estorno"] = Value(fields,"motivo");
                directory.Write(counterpart,opposite,true);
                break;
        }
    }

    private async Task<ExpansionRecord> CashSessionAsync(Guid id, CancellationToken ct)
    {
        var unitIds = directory.Access.Units.Where(unit => unit.CompanyId == directory.Access.CompanyId && unit.Active
            && unit.Can(Permission.Finance)).Select(unit => unit.BranchId).ToArray();
        return await directory.Db.ExpansionRecords.IgnoreQueryFilters().SingleOrDefaultAsync(row => row.Id == id
            && row.CompanyId == directory.Access.CompanyId && unitIds.Contains(row.BranchId) && row.Kind == "sessoes-caixa"
            && row.State == "Aberta" && !row.Archived, ct) ?? throw new InvalidData("Selecione uma sessão aberta e autorizada.");
    }

    private async Task<decimal> CashBalanceAsync(ExpansionRecord session, CancellationToken ct)
    {
        var id = session.Id.ToString();
        var entries = await directory.Db.ExpansionRecords.IgnoreQueryFilters().Where(row => row.CompanyId == session.CompanyId
            && row.BranchId == session.BranchId && row.Kind == "caixa" && row.State == "Confirmado"
            && !row.Archived && row.Data.Contains(id)).ToListAsync(ct);
        return Number(Read(session),"abertura") + entries.Select(Read).Where(row => Value(row,"sessao") == id && Value(row,"meio") == "Dinheiro")
            .Sum(row => Number(row,"valor") * (Value(row,"tipo") is "Saída" or "Sangria" ? -1 : 1));
    }

    private async Task<ExpansionRecord> PositionAsync(Guid product, CancellationToken ct)
    {
        var key = product.ToString();
        var local = directory.Db.ExpansionRecords.Local.FirstOrDefault(row => row.Kind == "estoque" && row.BranchId == directory.Access.BranchId
            && Value(Read(row), "produto") == key);
        if (local is not null) return local;
        return await directory.Scope("estoque").SingleOrDefaultAsync(row => !row.Archived && row.Data.Contains(key), ct)
            ?? Add("estoque", (await directory.GetAsync("produtos",product,ct)).Name,"Disponível", new() { ["produto"] = key });
    }

    private async Task AdjustOpticalAsync(Guid origin, Guid product, decimal physical, decimal reserved, string reason, CancellationToken ct)
    {
        var position = await PositionAsync(product, ct);
        var data = Read(position);
        var balance = Number(data,"fisico") + physical;
        var reserve = Number(data,"reservado") + reserved;
        Need(reserve >= 0 && balance >= reserve, "Estoque livre insuficiente para " + position.Name + ".");
        data["fisico"] = Format(balance);
        data["reservado"] = Format(reserve);
        data["disponivel"] = Format(balance - reserve);
        directory.Write(position, data, true);
        LogStock("movimentos", position, origin, physical, reserved, reason, product: product);
    }

    private static List<Dictionary<string, string>> ProductLines(Dictionary<string, string> data, string grid)
    {
        var items = Grid(data,grid);
        if (items.Count == 0 && data.ContainsKey("produto")) items = [data];
        Need(items.Count > 0 && items.All(line => line.ContainsKey("produto") && Number(line,"quantidade") > 0),
            "Informe os produtos de estoque e suas quantidades.");
        return items;
    }

    private static List<Dictionary<string, string>> Grid(Dictionary<string, string> data, string key)
        => data.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json) ?? [] : [];
}
