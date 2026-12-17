using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SecurityOrderCheckItem(string Question, bool Required);
public sealed record SecurityOrderService(Guid Id, string Code, string Name, string Description);
public sealed record SecurityOrderContentInput(Guid[]? Services = null, SecurityOrderCheckItem[]? CheckItems = null);

public sealed record SecurityOrderContent(SecurityOrderService[] Services, SecurityOrderCheckItem[] CheckItems)
{
    internal const string CheckPrefix = "avulso_";
    private static SecurityOrderContent Empty { get; } = new([], []);
    public static SecurityOrderContent Read(WorkOrder order) => order.SecurityContent is { } json
        ? JsonSerializer.Deserialize<SecurityOrderContent>(json) ?? Empty : Empty;

    public Stage Apply(Stage stage) => stage.Key == "checklists" && CheckItems.Length > 0
        ? stage with { Fields = [.. stage.Fields, .. CheckItems.Select((item, index) =>
            new Field(CheckPrefix + (index + 1), item.Question, "answer", item.Required, Group: "Checklist da ordem"))] }
        : stage;
}

public sealed partial class WorkService
{
    private async Task ApplySecurityContentAsync(WorkOrder order, SecurityOrderContentInput input, CancellationToken ct)
    {
        if (product.Slug != "seguranca") throw new InvalidData("Serviços e itens avulsos pertencem à Segurança Eletrônica.");
        var current = SecurityOrderContent.Read(order);
        var checks = input.CheckItems is null ? current.CheckItems : NormalizeOrderChecks(input.CheckItems);
        var services = input.Services is null ? current.Services : await SelectServicesAsync(order, current.Services, input.Services, ct);
        if (current.CheckItems.SequenceEqual(checks) && current.Services.SequenceEqual(services)) return;
        if (!current.CheckItems.SequenceEqual(checks) && await SecurityChecklistConfirmedAsync(order, ct))
            throw new InvalidData("As perguntas da ordem ficam registradas depois da confirmação do checklist.");
        order.SecurityContent = checks.Length == 0 && services.Length == 0
            ? null : JsonSerializer.Serialize(new SecurityOrderContent(services, checks));
        security.Log(order.Id, "seguranca.ordem_itens", detail: $"Serviços selecionados: {services.Length} · Itens avulsos: {checks.Length}");
    }

    private async Task<SecurityOrderService[]> SelectServicesAsync(WorkOrder order, SecurityOrderService[] previous, Guid[] selected, CancellationToken ct)
    {
        if (selected.Length > 20 || selected.Distinct().Count() != selected.Length || selected.Contains(Guid.Empty))
            throw new InvalidData("Selecione até 20 serviços diferentes para a ordem.");
        var retained = previous.ToDictionary(item => item.Id);
        var added = selected.Where(id => !retained.ContainsKey(id)).ToArray();
        if (added.Length > 0)
        {
            var rows = await SecurityServiceCatalog.InBranch(db, order.CompanyId, order.BranchId).AsNoTracking()
                .Where(row => row.Active && added.Contains(row.Id)).ToArrayAsync(ct);
            if (rows.Length != added.Length) throw new InvalidData("Selecione serviços ativos da filial da ordem.");
            foreach (var row in rows) retained.Add(row.Id, new(row.Id, row.Code, row.Name, row.Description));
        }
        return selected.Select(id => retained[id]).ToArray();
    }

    private static SecurityOrderCheckItem[] NormalizeOrderChecks(SecurityOrderCheckItem[] items)
    {
        if (items.Length > 20 || items.Any(item => item is null)) throw new InvalidData("Inclua até 20 itens avulsos por ordem.");
        var checks = items.Select(item => item with { Question = CompanyService.Text(item.Question, "Descrição do item avulso", 180) }).ToArray();
        if (checks.Any(item => item.Question.Contains('\r') || item.Question.Contains('\n'))
            || checks.Select(item => item.Question).Distinct(StringComparer.OrdinalIgnoreCase).Count() != checks.Length)
            throw new InvalidData("Informe itens avulsos diferentes, com uma descrição por linha.");
        return checks;
    }
}
