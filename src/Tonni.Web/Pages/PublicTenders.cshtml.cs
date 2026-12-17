using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("publico-expansao")]
public sealed class PublicTendersModel(IServiceProvider services) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly Inicio { get; set; } = DateOnly.FromDateTime(DateTime.Today).AddDays(-6);
    [BindProperty(SupportsGet = true)] public DateOnly Fim { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [BindProperty(SupportsGet = true)] public int Modalidade { get; set; } = 6;
    [BindProperty(SupportsGet = true)] public string? Uf { get; set; }
    [BindProperty(SupportsGet = true)] public string? Esfera { get; set; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Objeto { get; set; }
    [BindProperty(SupportsGet = true)] public string? Processo { get; set; }
    [BindProperty(SupportsGet = true)] public string? Orgao { get; set; }
    [BindProperty(SupportsGet = true)] public string? Municipio { get; set; }
    [BindProperty(SupportsGet = true)] public string? Situacao { get; set; }
    [BindProperty(SupportsGet = true)] public string? Prazo { get; set; }
    [BindProperty(SupportsGet = true)] public string? Ordem { get; set; }
    public Dictionary<string,string> NoticeOptions => new Dictionary<string,string?>
    {
        ["objeto"]=Objeto, ["processo"]=Processo, ["orgao"]=Orgao, ["municipio"]=Municipio,
        ["situacao"]=Situacao, ["prazo"]=Prazo, ["ordem"]=Ordem
    }.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)).ToDictionary(pair=>pair.Key, pair=>pair.Value!);
    [BindProperty(SupportsGet = true)] public string? Tipo { get; set; }
    [BindProperty(SupportsGet = true)] public string? Cnpj { get; set; }
    [BindProperty(SupportsGet = true)] public int P { get; set; } = 1;
    public TenderResults? Result { get; private set; }
    public string? Error { get; private set; }
    public TenderKind Kind => Tipo switch { "atas" => TenderKind.PriceRecord, "contratos" => TenderKind.Contract, _ => TenderKind.Notice };
    public string Title => Kind switch
    {
        TenderKind.PriceRecord => "Atas de registro de preços",
        TenderKind.Contract => "Contratos e empenhos",
        _ => "Busca de editais",
    };

    public async Task<IActionResult> OnGetAsync(bool buscar, bool csv, CancellationToken ct)
    {
        if (services.GetService<Product>()?.Slug != "editais" || services.GetService<ExpansionTenders>() is not { } tenders)
            return NotFound();
        if (Tipo is not (null or "" or "editais" or "atas" or "contratos")) return NotFound();
        if (!buscar && !csv) return Page();
        try
        {
            if (!ModelState.IsValid) throw new InvalidData("Confira as datas e os filtros.");
            var advanced = Kind == TenderKind.Notice
                ? new TenderNoticeFilters(Objeto,Processo,Orgao,Municipio,Situacao,Prazo,Ordem) : null;
            Result = await tenders.SearchAsync(new(Inicio, Fim, Modalidade, Uf, Esfera, Q, P, Kind, Cnpj, advanced), ct);
            if (Result.Updated is null) { Response.StatusCode = 503; Error = "As fontes estão indisponíveis. Tente novamente."; }
            if (csv && Result.Updated is not null)
            {
                var text = new StringBuilder(Kind == TenderKind.Notice ? "Identificador;Objeto;Órgão;Município;UF;Esfera;Fonte;Processo;Situação;Publicação;Encerramento\r\n"
                    : "Identificador;Número;Objeto;Órgão;Publicação;Início da vigência;Fim da vigência;Situação;Valor global (R$);Fonte\r\n");
                foreach (var row in Result.Rows)
                {
                    var publication = row.Publication;
                    var fields = publication is null ? new[] { row.Id, row.Object, row.Organization, row.Municipality, row.State, row.Sphere,
                            row.Sources, row.Process, row.Status, row.Published, row.Closing }
                        : [row.Id, publication.Number, row.Object, row.Organization, row.Published, publication.ValidFrom, publication.ValidThrough,
                            publication.Status ?? "", publication.Total?.ToString(CultureInfo.InvariantCulture) ?? "", row.Sources];
                    text.AppendLine(string.Join(';', fields.Select(Csv)));
                }
                var name = Kind == TenderKind.Notice ? "editais" : Tipo;
                return File(Encoding.UTF8.GetBytes(text.ToString()), "text/csv; charset=utf-8", $"{name}-tonni.csv");
            }
        }
        catch (InvalidData error) { Response.StatusCode = 400; Error = error.Message; }
        return Page();
    }

    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string SearchLink(int page, bool csv = false)
    {
        var query = new QueryBuilder { { "inicio", Date(Inicio) }, { "fim", Date(Fim) }, { "p", page.ToString(CultureInfo.InvariantCulture) } };
        if (csv) query.Add("csv", "true");
        else query.Add("buscar", "true");
        if (Kind == TenderKind.Notice)
        {
            query.Add("modalidade", Modalidade.ToString(CultureInfo.InvariantCulture));
            foreach (var pair in NoticeOptions) query.Add(pair.Key, pair.Value);
        }
        foreach (var (key, value) in new[] { ("tipo", Tipo), ("uf", Uf), ("esfera", Esfera), ("cnpj", Cnpj), ("q", Q) })
            if (!string.IsNullOrWhiteSpace(value)) query.Add(key, value);
        return Request.PathBase + "/consulta" + query.ToQueryString();
    }

    internal static string Csv(string value)
    {
        var normalized = value.TrimStart();
        if (normalized.StartsWith('=') || normalized.StartsWith('+') || normalized.StartsWith('-') || normalized.StartsWith('@')) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
