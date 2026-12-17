using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class RentalQuotesModel(RentalQuotes quotes) : RecordForm
{
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public RentalQuoteView? Detail { get; private set; }
    public IReadOnlyList<string>? Conflicts { get; private set; }
    public RentalQuotePage Quotes { get; private set; } = new([], 1, false);
    public bool Manage => quotes.Manage;
    public string Base => $"{Request.PathBase}/orcamentos";
    public string Back { get; private set; } = "";
    public string List(int page = 1) => ListLink(State, page);
    public string ListLink(string? state, int page = 1) => QueryHelpers.AddQueryString(Base, new Dictionary<string, string?>
    { ["q"] = Search, ["situacao"] = state, ["p"] = page > 1 ? page.ToString() : null });
    public string Open(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}", "voltar", Detail is null ? List(Quotes.Page) : Back);
    public string NewLink => QueryHelpers.AddQueryString($"{Base}/novo", "voltar", List(Quotes.Page));
    public string Edit(Guid id) => QueryHelpers.AddQueryString($"{Base}/{id:D}/editar", "voltar", Open(id));

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, string? voltar, bool conversao, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira os filtros do orçamento.");
            if (id.HasValue)
            {
                await LoadAsync(id.Value, voltar, ct);
                if (conversao) Conflicts = await quotes.PreviewConversionAsync(id.Value, ct);
            }
            else Quotes = await quotes.ListAsync(Search, State, PageNumber ?? 1, ct);
            return Page();
        }
        catch (InvalidData error) { return FormError(error.Message); }
    }

    private async Task LoadAsync(Guid id, string? voltar, CancellationToken ct)
    {
        Detail = await quotes.ReadAsync(id, ct);
        Back = LocalReturn(voltar, "/orcamentos", "/operacao/orcamentos", "/disponibilidade", "/tabela-precos", "/cadastros", RentalPublicCatalog.Path,
            RentalOperationsDirectory.Path)
            ?? Base;
    }

    public async Task<IActionResult> OnGetPdfAsync([FromRoute] Guid id, CancellationToken ct) =>
        File(await quotes.PdfAsync(id, ct), "application/pdf", "orcamento-de-locacao.pdf");

    public async Task<IActionResult> OnPostSituacaoAsync([FromRoute] Guid id, string? voltar, int version, string? acao,
        string? respondente, string? resposta, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid || string.IsNullOrEmpty(acao)) throw new InvalidData("Confira a resposta e a versão do orçamento.");
            await quotes.ChangeAsync(id, new(version, acao, respondente, resposta), ct);
            TempData["RegistroSalvo"] = "Situação do orçamento atualizada.";
            await LoadAsync(id, voltar, ct);
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { await LoadAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }

    public async Task<IActionResult> OnPostConverterAsync([FromRoute] Guid id, string? voltar, int version, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira a versão do orçamento.");
            var result = await quotes.ConvertAsync(id, version, ct);
            TempData["RegistroSalvo"] = result.Reserved ? $"Reserva registrada na operação {result.Code}."
                : result.Pending ? $"A operação {result.Code} aguarda aprovação da etapa."
                : $"Confira a próxima etapa da operação {result.Code}.";
            await LoadAsync(id, voltar, ct);
            return LocalRedirect(Open(id));
        }
        catch (InvalidData error) { await LoadAsync(id, voltar, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { await LoadAsync(id, voltar, ct); return FormError(error.Message, 409); }
    }
}
