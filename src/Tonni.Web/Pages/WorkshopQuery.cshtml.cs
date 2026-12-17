using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class WorkshopQueryModel(WorkshopQueries queries, Access access) : PageModel
{
    public const string Title = "Consulta assistida";
    [BindProperty] public WorkshopQueryInput Input { get; set; } = new(null);
    public WorkshopQueryResult? Answer { get; private set; }
    public string? Error { get; private set; }
    public string Branch => access.Unit.Branch;

    public IReadOnlyList<(string Key, string Question)> Examples
    {
        get
        {
            var items = new List<(string, string)>();
            if (WorkshopQueries.CanReview(access.Unit)) items.Add(("validade", "Quais extintores vencem este mês?"));
            if (WorkshopQueries.CanReadCharges(access.Unit)) items.Add(("cobranca", "Quais cobranças vieram da oficina?"));
            if (WorkshopQueries.CanReadQuotes(access.Unit)) items.Add(("orcamento", "Quais orçamentos foram registrados este mês?"));
            if (WorkshopQueries.CanReview(access.Unit) && WorkshopQueries.CanReadCharges(access.Unit))
                items.Add(("combinada", "Quais extintores vencem e quais cobranças estão em aberto este mês?"));
            return items;
        }
    }

    public string SourceLink(WorkshopQuerySection section) =>
        QueryHelpers.AddQueryString($"{Request.PathBase}{section.SourcePath}", section.SourceFilters);

    public void OnGet() => queries.Require();

    public async Task<IActionResult> OnPostAsync(string? exemplo, int? pagina, CancellationToken ct)
    {
        queries.Require();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os campos da consulta.");
            if (!string.IsNullOrEmpty(exemplo))
            {
                var sample = Examples.FirstOrDefault(row => row.Key == exemplo).Question
                    ?? throw new InvalidData("Escolha uma pergunta disponível.");
                Input = new(sample);
                ModelState.Clear();
            }
            Answer = await queries.RunAsync(Input with { Page = pagina ?? 1 }, ct);
            return Page();
        }
        catch (InvalidData error)
        {
            Error = error.Message;
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return Page();
        }
    }
}
