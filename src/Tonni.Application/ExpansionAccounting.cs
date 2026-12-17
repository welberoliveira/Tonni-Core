using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Tonni.Modules;

namespace Tonni.Application;

internal sealed partial class ExpansionWorkflow
{
    private const string SyntheticAccount = "Sintética";

    private async Task SaveCostCenterAsync(ExpansionRecord row, Dictionary<string,string> data, bool editing, CancellationToken ct)
    {
        var company = data["empresa"];
        var original = Read(row);
        var centers = (await directory.Scope("centros").AsNoTracking().Where(c => !c.Archived).ToListAsync(ct))
            .ToDictionary(c => c.Id.ToString(),Read);
        Need(!centers.Any(pair => pair.Key != row.Id.ToString() && Value(pair.Value,"empresa") == company
            && string.Equals(Value(pair.Value,"codigo"),data["codigo"],StringComparison.OrdinalIgnoreCase)),
            "Este código de centro de custo já está em uso na empresa.");
        var seen = new HashSet<string> { row.Id.ToString() };
        var parent = Value(data,"centroPai");
        while (parent.Length > 0)
        {
            Need(seen.Add(parent) && seen.Count <= 5,"Escolha uma hierarquia sem ciclos e com até cinco níveis.");
            if (!centers.TryGetValue(parent,out var next) || Value(next,"empresa") != company)
                throw new InvalidData("O centro pai deve pertencer à mesma empresa.");
            parent = Value(next,"centroPai");
        }
        Need(!data.ContainsKey("nivel") || Number(data,"nivel") == seen.Count,"Confira o nível do centro em relação ao pai selecionado.");
        if (editing && (company != Value(original,"empresa") || Value(data,"centroPai") != Value(original,"centroPai")))
        {
            Need(!centers.Values.Any(c => Value(c,"centroPai") == row.Id.ToString()),"Realoque os centros subordinados antes de mudar a hierarquia.");
            Need(!await InUseAsync("lancamentos","centroCusto",row.Id,ct),"Um centro movimentado deve conservar a empresa e o centro pai.");
        }
        data["nivel"] = Format(seen.Count);
    }

    private async Task PreparePostingsAsync(Dictionary<string,string> data,CancellationToken ct)
    {
        var debit = Number(data,"valorDebito");
        var credit = Number(data,"valorCredito");
        var used = new HashSet<Guid> {Key(data,"debito"),Key(data,"credito")};
        Need(used.Count == 2,"Informe contas diferentes para o débito e o crédito.");
        if (data.ContainsKey("centroCusto"))
            data["centro"] = (await RefAsync("centros",data,"centroCusto",ct)).Name;
        if (data.ContainsKey("partidas"))
        {
            var extra = JsonSerializer.Deserialize<List<Dictionary<string,string>>>(data["partidas"])!;
            foreach (var item in extra)
            {
                var account = await RefAsync("contas",item,"conta",ct);
                Need(used.Add(account.Id),"Agrupe o valor de cada conta em uma única partida.");
                item["superiores"] = await AccountAncestorsAsync(account,ct);
                if (item["tipo"] == "Débito") debit += Number(item,"valor");
                else credit += Number(item,"valor");
            }
            data["partidas"] = JsonSerializer.Serialize(extra);
        }
        Need(debit > 0 && debit == credit,"A soma dos débitos deve coincidir com a soma dos créditos.");
        data["totalPartidas"] = Format(debit);
    }

    private static void ReversePostings(Dictionary<string,string> data)
    {
        (data["valorDebito"],data["valorCredito"]) = (data["valorCredito"],data["valorDebito"]);
        if (!data.TryGetValue("partidas",out var existing)) return;
        var extra = JsonSerializer.Deserialize<List<Dictionary<string,string>>>(existing)!;
        foreach (var line in extra) line["tipo"] = line["tipo"] == "Débito" ? "Crédito" : "Débito";
        data["partidas"] = JsonSerializer.Serialize(extra);
    }

    private async Task SaveAccountAsync(ExpansionRecord row, Dictionary<string, string> data, bool editing, CancellationToken ct)
    {
        var synthetic = data["tipoConta"] == SyntheticAccount;
        var nature = data["natureza"];
        await AccountAncestorsAsync(row.Id, data, ct);
        if (editing && (synthetic != (row.State == SyntheticAccount) || nature != Value(Read(row), "natureza")))
        {
            var id = row.Id.ToString();
            var children = await directory.Scope("contas").AsNoTracking()
                .Where(item => !item.Archived && item.Id != row.Id && item.Data.Contains(id)).ToListAsync(ct);
            Need(!children.Any(item => Value(Read(item), "contaSuperior") == id),
                "Realoque as contas subordinadas antes de alterar o tipo ou a classificação.");

            var movements = await directory.Scope("lancamentos").AsNoTracking()
                .Where(item => !item.Archived && item.Data.Contains(id)).Select(item => item.Data).ToListAsync(ct);
            Need(movements.Count == 0, "O tipo e a classificação de uma conta movimentada precisam ser preservados.");
        }
        row.State = synthetic ? SyntheticAccount : "Ativo";
    }

    private Task<string> AccountAncestorsAsync(ExpansionRecord row, CancellationToken ct)
        => AccountAncestorsAsync(row.Id, Read(row), ct);

    private async Task<string> AccountAncestorsAsync(Guid account, Dictionary<string, string> data, CancellationToken ct)
    {
        var nature = data["natureza"];
        var visited = new HashSet<Guid> { account };
        var ancestors = new List<Guid>();
        while (Guid.TryParse(Value(data, "contaSuperior"), out var parentId))
        {
            Need(visited.Add(parentId), "Selecione uma conta superior fora da própria hierarquia.");
            var parent = await directory.GetAsync("contas", parentId, ct);
            data = Read(parent);
            Need(parent.State == SyntheticAccount && nature == Value(data, "natureza"),
                "Selecione uma conta sintética superior com a mesma classificação.");
            ancestors.Add(parentId);
        }
        return string.Join(',', ancestors);
    }
}
