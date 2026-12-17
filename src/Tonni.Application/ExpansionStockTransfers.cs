using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private const string InTransit = "Em trânsito";
    private const string AwaitingReceipt = "Aguardando recebimento";

    private async Task SaveStockTransferAsync(Dictionary<string, string> data, CancellationToken ct)
    {
        var destination = directory.StockTransferDestination(Value(data, "destino"));
        SetTransferBranches(data, destination);
        var item = Slug == "oticas" ? await RefAsync("produtos", data, "produto", ct) : await RefAsync("lotes", data, "lote", ct);
        data["itemTransferido"] = Slug == "oticas" ? item.Name : item.Name + " · Lote " + Value(Read(item), "lote");
    }

    private void SetTransferBranches(Dictionary<string, string> data, AllowedUnit destination)
    {
        data["filialOrigem"] = directory.Access.BranchId.ToString();
        data["unidadeOrigem"] = directory.Access.Unit.Branch;
        data["unidadeDestino"] = destination.Branch;
    }

    private async Task ActStockTransferAsync(ExpansionRecord row, Dictionary<string, string> data, string action,
        Dictionary<string, string> fields, CancellationToken ct)
    {
        if (action == "despachar")
        {
            await DispatchStockTransferAsync(row, data, ct);
            return;
        }

        var receiving = action == "receber-transf";
        var origin = Key(data, "filialOrigem");
        var destination = Key(data, "destino");
        Need(row.BranchId == (receiving ? destination : origin) && origin != destination, "A operação precisa ocorrer na filial correspondente.");
        var otherId = Key(data, "contrapartida");
        var otherBranch = receiving ? origin : destination;
        var other = await directory.Db.ExpansionRecords.IgnoreQueryFilters().SingleOrDefaultAsync(item =>
            item.Id == otherId && item.CompanyId == row.CompanyId && item.BranchId == otherBranch
            && item.Kind == row.Kind && !item.Archived, ct) ?? throw new MissingRecord();
        var counterpart = Read(other);
        var sent = Number(data, "quantidade");
        Need(other.State == (receiving ? InTransit : AwaitingReceipt)
            && Value(counterpart, "contrapartida") == row.Id.ToString()
            && Value(counterpart, "filialOrigem") == origin.ToString() && Value(counterpart, "destino") == destination.ToString()
            && sent > 0 && Number(counterpart, "quantidade") == sent, "A transferência já mudou ou as duas fichas divergem.");

        var reason = Value(fields, "motivo");
        if (receiving)
        {
            var received = Number(fields, "recebido");
            Need(received <= sent, "A quantidade recebida não pode exceder o despacho.");
            Need(received == sent || reason.Length > 0, "Informe o motivo da divergência.");
            if (received > 0) await PostStockTransferReceiptAsync(row, data, fields, received, ct);
            data["recebido"] = counterpart["recebido"] = Format(received);
            data["divergencia"] = counterpart["divergencia"] = Format(sent - received);
            row.State = received == sent ? "Recebida" : "Recebida com divergência";
        }
        else
        {
            await ChangeTransferSourceStockAsync(row, data, sent, "Retorno de transferência", ct);
            row.State = "Retornada à origem";
        }
        data["motivo"] = counterpart["motivo"] = reason;
        data["confirmadoEm"] = counterpart["confirmadoEm"] = Today();
        if (data.TryGetValue("localDestino", out var location)) counterpart["localDestino"] = location;
        other.State = row.State;
        directory.Write(other, counterpart, true);
        directory.RecordLinkedEvent(other, receiving ? "Recebimento confirmado no destino" : "Retorno registrado na origem");
    }

    private async Task DispatchStockTransferAsync(ExpansionRecord row, Dictionary<string, string> data, CancellationToken ct)
    {
        var destination = directory.StockTransferDestination(Value(data, "destino"));
        Need(await DbScope.LockActiveBranchAsync(directory.Db, row.CompanyId, destination.BranchId, ct), "A filial de destino está inativa.");
        SetTransferBranches(data, destination);
        var sent = Number(data, "quantidade");
        Need(sent > 0, "Informe a quantidade a despachar.");

        if (Slug == "oticas")
        {
            var product = await RefAsync("produtos", data, "produto", ct);
            var productData = Read(product);
            RequireTransferableProduct(productData);
            var sku = Value(productData, "sku");
            var barcode = Value(productData, "barra");
            Need(sku.Length > 0 || barcode.Length > 0, "Preencha o SKU ou código de barras no cadastro do produto antes de despachar.");
            data["itemTransferido"] = product.Name;
            data["skuTransferido"] = sku;
            data["barraTransferida"] = barcode;
            data["tipoTransferido"] = Value(productData, "tipo");
        }
        else
        {
            var lot = await RefAsync("lotes", data, "lote", ct);
            var lotData = Read(lot);
            Need(lot.State == "Alocado", "Aloque o lote antes de despachar.");
            var depositor = await RefAsync("depositantes", lotData, "depositante", ct);
            var taxId = CustodyDocument(Value(Read(depositor), "documento"));
            Need(taxId.Length > 0, "Cadastre o CPF ou CNPJ do depositante antes de despachar o lote.");
            data["depositanteOrigem"] = depositor.Name;
            data["documentoDepositanteTransferido"] = taxId;
            data["itemTransferido"] = lot.Name + " · Lote " + Value(lotData, "lote");
            data["nomeProduto"] = lot.Name;
            data["numeroLote"] = Value(lotData, "lote");
            foreach (var key in new[] { "custo", "fabricacao", "validade" })
                if (lotData.TryGetValue(key, out var value)) data[key] = value;
        }
        await ChangeTransferSourceStockAsync(row, data, -sent, "Saída por transferência", ct);

        data["despachadoEm"] = Today();
        var incoming = new Dictionary<string, string>(data) { ["contrapartida"] = row.Id.ToString() };
        incoming.Remove(Slug == "oticas" ? "produto" : "lote");
        var receipt = Add(row.Kind, row.Name, AwaitingReceipt, incoming);
        receipt.BranchId = destination.BranchId;
        directory.RecordLinkedEvent(receipt, "Transferência expedida pela origem");
        data["contrapartida"] = receipt.Id.ToString();
        row.State = InTransit;
    }

    private async Task ChangeTransferSourceStockAsync(ExpansionRecord row, Dictionary<string, string> data, decimal amount,
        string reason, CancellationToken ct)
    {
        if (Slug == "oticas") await AdjustOpticalAsync(row.Id, Key(data, "produto"), amount, 0, reason, ct);
        else await AdjustLogisticsAsync(await RefAsync("lotes", data, "lote", ct), amount, 0, reason, row.Id);
    }

    private async Task PostStockTransferReceiptAsync(ExpansionRecord row, Dictionary<string, string> data,
        Dictionary<string, string> fields, decimal received, CancellationToken ct)
    {
        if (Slug == "oticas")
        {
            Need(fields.ContainsKey("produtoDestino"), "Selecione o produto cadastrado na loja de destino.");
            var product = await RefAsync("produtos", fields, "produtoDestino", ct);
            var local = Read(product);
            RequireTransferableProduct(local);
            var sku = Value(data, "skuTransferido");
            var barcode = Value(data, "barraTransferida");
            var localSku = Value(local, "sku");
            var localBarcode = Value(local, "barra");
            var sameSku = sku.Length != 0 && string.Equals(sku, localSku, StringComparison.OrdinalIgnoreCase);
            var sameBarcode = barcode.Length != 0 && string.Equals(barcode, localBarcode, StringComparison.Ordinal);
            Need((sameSku || sameBarcode) && (sku.Length == 0 || localSku.Length == 0 || sameSku)
                && (barcode.Length == 0 || localBarcode.Length == 0 || sameBarcode)
                && Value(data, "tipoTransferido") == Value(local, "tipo"), "O produto cadastrado não corresponde ao SKU ou código de barras despachado.");
            await AdjustOpticalAsync(row.Id, product.Id, received, 0, "Entrada por transferência", ct);
            data["produto"] = product.Id.ToString();
            return;
        }

        Need(fields.ContainsKey("depositante") && Value(fields, "local").Length > 0,
            "Selecione o depositante cadastrado e informe a localização na filial de destino.");
        var depositor = await RefAsync("depositantes", fields, "depositante", ct);
        Need(CustodyDocument(Value(Read(depositor), "documento")) == Value(data, "documentoDepositanteTransferido"),
            "O CPF ou CNPJ do depositante precisa corresponder ao cadastro de origem.");
        var values = new Dictionary<string, string>
        {
            ["nome"] = data["nomeProduto"], ["lote"] = data["numeroLote"], ["depositante"] = depositor.Id.ToString(),
            ["quantidade"] = Format(received), ["fisico"] = Format(received), ["reservado"] = "0", ["saldo"] = Format(received),
            ["data"] = Today(), ["local"] = fields["local"], ["transferencia"] = row.Id.ToString()
        };
        foreach (var key in new[] { "custo", "fabricacao", "validade" })
            if (data.TryGetValue(key, out var value)) values[key] = value;
        var lot = Add("lotes", values["nome"], "Alocado", values);
        LogStock("movimentacoes", lot, row.Id, received, 0, "Entrada por transferência");
        data["lote"] = lot.Id.ToString();
        data["localDestino"] = values["local"];
    }

    private static void RequireTransferableProduct(Dictionary<string, string> product) =>
        Need(Value(product, "status", "Ativo") == "Ativo" && Value(product, "semEstoque") != "true"
            && Value(product, "tipo") != "Serviço", "Selecione um produto ativo com controle de estoque.");

    private static string CustodyDocument(string value) => new(value.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
