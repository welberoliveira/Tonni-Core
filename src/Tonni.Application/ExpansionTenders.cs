using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Tonni.Application;

public enum TenderKind { Notice, PriceRecord, Contract }

public sealed record TenderNoticeFilters(string? Object = null, string? Process = null, string? Organization = null,
    string? Municipality = null, string? Status = null, string? Deadline = null, string? Order = null);

public sealed record TenderQuery(DateOnly From, DateOnly To, int Modality, string? State, string? Sphere, string? Text, int Page,
    TenderKind Kind = TenderKind.Notice, string? OrganizationTaxId = null, TenderNoticeFilters? Notices = null);
public sealed record TenderItem(string Id, string Object, string Organization, string Municipality, string State, string Sphere,
    string Published, string Closing, string Sources, string? Link, string TaxId, string Year, string Sequence,
    TenderPublication? Publication = null, string Process = "", string Status = "");
public sealed record TenderPublication(string Number, string ValidFrom, string ValidThrough, string? Status, decimal? Total,
    TenderPurchase? Purchase);
public sealed record TenderPurchase(string TaxId, int Year, int Sequence);
public sealed record TenderResults(IReadOnlyList<TenderItem> Rows, int Pages, DateTimeOffset? Updated, bool Partial, bool Stale);
public sealed record TenderDocument(string Title, string? Link);
public sealed record TenderLine(string Number, string Description, string Quantity, string Unit);
public sealed record TenderDetail(string Title, string Number, string Organization, string Status, string Published, string Link,
    IReadOnlyList<TenderLine> Items, IReadOnlyList<TenderDocument> Documents, bool Partial);

public sealed class ExpansionTenders(HttpClient client, IMemoryCache cache, TimeProvider? clock = null)
{
    private const string Pncp = "https://pncp.gov.br/api/consulta/v1/";
    private static readonly Uri Compras = new("https://dadosabertos.compras.gov.br/modulo-contratacoes/1_consultarContratacoes_PNCP_14133");

    public async Task<TenderResults> SearchAsync(TenderQuery query, CancellationToken ct)
    {
        var taxId = query.OrganizationTaxId?.Trim().ToUpperInvariant();
        if (query.Notices is { } advanced && (query.Kind != TenderKind.Notice
            || advanced.Object?.Length > 250 || advanced.Process?.Length > 50 || advanced.Organization?.Length > 100
            || advanced.Municipality?.Length > 100 || advanced.Status?.Length > 100
            || advanced.Deadline is not (null or "" or "vigente" or "encerrado")
            || advanced.Order is not (null or "" or "recente" or "antiga" or "prazo" or "orgao")))
            throw new InvalidData("Confira os filtros avançados dos editais.");
        if (!Enum.IsDefined(query.Kind) || query.To < query.From || query.To.DayNumber - query.From.DayNumber > 30
            || query.Kind == TenderKind.Notice && query.Modality is (< 1 or > 13)
            || query.Page is < 1 or > 100 || query.Text?.Length > 100
            || query.State is { Length: > 0 } state && (state.Length != 2 || !state.All(char.IsAsciiLetter))
            || query.Sphere is not (null or "" or "F" or "E" or "M" or "D")
            || taxId is { Length: > 0 } && !IsTaxId(taxId))
            throw new InvalidData("Confira o período de até 31 dias e os filtros informados.");

        if (query.Kind != TenderKind.Notice)
        {
            var path = query.Kind == TenderKind.PriceRecord ? "atas" : "contratos";
            var filter = FormattableString.Invariant($"dataInicial={query.From:yyyyMMdd}&dataFinal={query.To:yyyyMMdd}");
            if (!string.IsNullOrEmpty(taxId)) filter += (query.Kind == TenderKind.PriceRecord ? "&cnpj=" : "&cnpjOrgao=") + taxId;
            var url = new Uri(Pncp + path + "?" + filter + $"&pagina={query.Page}&tamanhoPagina=10");
            var source = await LoadPageAsync(url, "data", item => ParsePublication(item, query.Kind), ct);
            if (source is null) return new([], 0, null, true, false);
            var published = source.Rows.Where(item => string.IsNullOrEmpty(taxId) || item.TaxId == taxId);
            return new(Filter(published, query), source.Pages, source.Updated, false, source.Stale);
        }

        var pncpTask = LoadNoticesAsync(new Uri(Pncp + "contratacoes/publicacao"), query, false, ct);
        var comprasTask = LoadNoticesAsync(Compras, query, true, ct);
        await Task.WhenAll(pncpTask, comprasTask);
        var pncp = await pncpTask;
        var compras = await comprasTask;
        var available = new[] { pncp, compras }.OfType<SourceResults>().ToArray();
        var rows = Filter(available.SelectMany(source => source.Rows).GroupBy(item => item.Id, StringComparer.Ordinal)
            .Select(MergeSources), query);
        return new(rows, available.Select(item => item.Pages).DefaultIfEmpty(0).Max(),
            available.Length == 0 ? null : available.Min(item => item.Updated),
            available.Length < 2, available.Any(item => item.Stale));
    }

    private static DateTimeOffset? Instant(string value)
    {
        // O horário de Brasília é usado quando o serviço omite o fuso no carimbo ISO.
        if (value.Length < 10 || value[4] != '-' || value[7] != '-') return null;
        if (value.Length == 10) value += "T00:00:00";
        if (!value.EndsWith('Z') && !value.AsSpan(10).ContainsAny('+','-')) value += "-03:00";
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    }

    private TenderItem[] Filter(IEnumerable<TenderItem> rows, TenderQuery query)
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        bool Matches(string value, string? term) => string.IsNullOrWhiteSpace(term) ||
            culture.CompareInfo.IndexOf(value, term.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var found = rows.Where(item => string.IsNullOrEmpty(query.Sphere) || item.Sphere == query.Sphere)
            .Where(item => query.Kind == TenderKind.Notice || string.IsNullOrEmpty(query.State)
                || string.Equals(query.State, item.State, StringComparison.OrdinalIgnoreCase))
            .Where(item => Matches($"{item.Object} {item.Organization} {item.Id} {item.Publication?.Number}", query.Text));
        if (query.Notices is not { } filters) return found.ToArray();
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        found = found.Where(item => Matches(item.Object, filters.Object) && Matches(item.Process, filters.Process)
            && Matches(item.Organization, filters.Organization) && Matches(item.Municipality, filters.Municipality)
            && Matches(item.Status, filters.Status)
            && (string.IsNullOrEmpty(filters.Deadline) || Instant(item.Closing) is { } closing &&
                (filters.Deadline == "encerrado" ? closing <= now : closing > now)));
        return (filters.Order switch
        {
            "recente" => found.OrderByDescending(item => Instant(item.Published)).ThenBy(item => item.Id, StringComparer.Ordinal),
            "antiga" => found.OrderBy(item => Instant(item.Published) ?? DateTimeOffset.MaxValue).ThenBy(item => item.Id, StringComparer.Ordinal),
            "prazo" => found.OrderBy(item => Instant(item.Closing) ?? DateTimeOffset.MaxValue).ThenBy(item => item.Id, StringComparer.Ordinal),
            "orgao" => found.OrderBy(item => item.Organization, StringComparer.Create(culture, true)).ThenBy(item => item.Id, StringComparer.Ordinal),
            _ => found
        }).ToArray();
    }

    public async Task<TenderDetail> DetailAsync(string taxId, int year, int sequence, CancellationToken ct)
    {
        if (!IsTaxId(taxId) || year is < 2021 or > 2100 || sequence < 1)
            throw new MissingRecord();
        taxId = taxId.ToUpperInvariant();
        var contractPath = $"/v1/orgaos/{taxId}/compras/{year}/{sequence}";
        var contract = await DetailSectionAsync("https://pncp.gov.br/api/consulta" + contractPath, ct)
            ?? throw new ExternalUnavailable("O PNCP está indisponível para esta contratação.");
        var heading = String(contract,"objetoCompra");
        if (heading.Length == 0) throw new MissingRecord();
        contract.TryGetProperty("orgaoEntidade",out var organization);
        var sections = "https://pncp.gov.br/api/pncp" + contractPath;
        var items = DetailSectionAsync(sections + "/itens?pagina=1&tamanhoPagina=50",ct);
        var documents = DetailSectionAsync(sections + "/arquivos?pagina=1&tamanhoPagina=50",ct);
        await Task.WhenAll(items,documents);
        var firstPage = Entries(await items).Select(item =>
            new TenderLine(String(item,"numeroItem"),String(item,"descricao"),String(item,"quantidade"),String(item,"unidadeMedida"))).ToArray();
        var attachments = Entries(await documents).Where(item => item.ValueKind == JsonValueKind.Object
            && (!item.TryGetProperty("statusAtivo",out var active) || active.ValueKind != JsonValueKind.False)).Select(item =>
        {
            var link = String(item,"uri");
            if (link.Length == 0) link = String(item,"url");
            var title = String(item,"titulo");
            if (title.Length == 0) title = String(item,"tipoDocumentoNome");
            return new TenderDocument(title, Uri.TryCreate(link,UriKind.Absolute,out var address) && address.Scheme == "https"
                && address.Host == "pncp.gov.br" && string.IsNullOrEmpty(address.UserInfo) ? address.AbsoluteUri : null);
        }).ToArray();
        return new(heading,String(contract,"numeroControlePNCP"),String(organization,"razaoSocial"),String(contract,"situacaoCompraNome"),
            String(contract,"dataPublicacaoPncp"),$"https://pncp.gov.br/app/editais/{taxId}/{year}/{sequence}",
            firstPage,attachments,await items is null || await documents is null);
    }

    private async Task<JsonElement?> DetailSectionAsync(string url, CancellationToken ct)
    {
        if (cache.TryGetValue(url,out JsonElement cached)) return cached;
        try
        {
            using var response = await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return JsonSerializer.SerializeToElement(new object());
            if (response.StatusCode == HttpStatusCode.NoContent) return JsonSerializer.SerializeToElement(Array.Empty<object>());
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 3_000_000) return null;
            await response.Content.LoadIntoBufferAsync(3_000_000,ct);
            await using var content = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(content,cancellationToken:ct);
            var result = document.RootElement.Clone();
            cache.Set(url,result,TimeSpan.FromMinutes(2));
            return result;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException || error is OperationCanceledException && !ct.IsCancellationRequested)
        { return null; }
    }

    private static IEnumerable<JsonElement> Entries(JsonElement? result)
    {
        if (result is not { } data) return [];
        if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("data",out var array)) data = array;
        return data.ValueKind == JsonValueKind.Array ? data.EnumerateArray().Take(50) : [];
    }

    private Task<SourceResults?> LoadNoticesAsync(Uri endpoint, TenderQuery query, bool compras, CancellationToken ct)
    {
        var from = query.From.ToString(compras ? "yyyy-MM-dd" : "yyyyMMdd", CultureInfo.InvariantCulture);
        var to = query.To.ToString(compras ? "yyyy-MM-dd" : "yyyyMMdd", CultureInfo.InvariantCulture);
        var filter = compras
            ? $"dataPublicacaoPncpInicial={from}&dataPublicacaoPncpFinal={to}&codigoModalidade={query.Modality}&contratacaoExcluida=false"
            : $"dataInicial={from}&dataFinal={to}&codigoModalidadeContratacao={query.Modality}";
        if (query.State is { Length: 2 } state)
            filter += (compras ? "&unidadeOrgaoUfSigla=" : "&uf=") + state.ToUpperInvariant();
        var url = new Uri(endpoint + "?" + filter + $"&pagina={query.Page}&tamanhoPagina=30");
        return LoadPageAsync(url, compras ? "resultado" : "data", item => Parse(item, compras), ct);
    }

    private async Task<SourceResults?> LoadPageAsync(Uri url, string collection, Func<JsonElement, TenderItem?> parse, CancellationToken ct)
    {
        if (cache.TryGetValue(url, out SourceResults? cached) && cached is not null && DateTimeOffset.UtcNow - cached.Updated < TimeSpan.FromMinutes(2))
            return cached;
        try
        {
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.StatusCode == HttpStatusCode.NoContent) return new([], 0, DateTimeOffset.UtcNow, false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 3_000_000) return cached is null ? null : cached with { Stale = true };
            await response.Content.LoadIntoBufferAsync(3_000_000, ct);
            await using var content = await response.Content.ReadAsStreamAsync(ct);
            using var payload = await JsonDocument.ParseAsync(content, cancellationToken: ct);
            var root = payload.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(collection, out var items) || items.ValueKind != JsonValueKind.Array)
                return cached is null ? null : cached with { Stale = true };
            var rows = items.EnumerateArray().Select(parse).OfType<TenderItem>().ToArray();
            var pages = root.TryGetProperty("totalPaginas", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out var total) ? total : 0;
            var value = new SourceResults(rows, Math.Min(Math.Max(0, pages), 100), DateTimeOffset.UtcNow, false);
            cache.Set(url, value, TimeSpan.FromHours(3));
            return value;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException || error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return cached is null ? null : cached with { Stale = true };
        }
    }

    private static TenderItem? ParsePublication(JsonElement item, TenderKind kind)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var ata = kind == TenderKind.PriceRecord;
        var id = String(item, ata ? "numeroControlePNCPAta" : "numeroControlePNCP");
        var description = String(item, ata ? "objetoContratacao" : "objetoContrato");
        if (id.Length == 0 || description.Length == 0) return null;

        var purchase = ParsePurchase(String(item, ata ? "numeroControlePNCPCompra" : "numeroControlePncpCompra"));
        item.TryGetProperty("orgaoEntidade", out var organization);
        item.TryGetProperty("unidadeOrgao", out var unit);
        var taxId = (ata ? String(item, "cnpjOrgao") : String(organization, "cnpj")).ToUpperInvariant();
        var year = String(item, ata ? "anoAta" : "anoContrato");
        var sequence = String(item, "sequencialContrato");
        string? link = null;
        if (ata && purchase is not null && id.StartsWith(String(item, "numeroControlePNCPCompra") + "-", StringComparison.Ordinal)
            && int.TryParse(id[(id.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var ataSequence)
            && ataSequence > 0)
            link = $"https://pncp.gov.br/api/pncp/v1/orgaos/{purchase.TaxId}/compras/{purchase.Year}/{purchase.Sequence}/atas/{ataSequence}";
        if (!ata && IsTaxId(taxId) && year.Length == 4 && year.All(char.IsAsciiDigit)
            && int.TryParse(sequence, NumberStyles.None, CultureInfo.InvariantCulture, out var contractSequence) && contractSequence > 0)
            link = $"https://pncp.gov.br/app/contratos/{taxId}/{year}/{contractSequence}";

        decimal? total = !ata && item.TryGetProperty("valorGlobal", out var amount) && amount.ValueKind == JsonValueKind.Number
            && amount.TryGetDecimal(out var value) ? value : null;
        string? status = ata && item.TryGetProperty("cancelado", out var cancelled) ? cancelled.ValueKind switch
        {
            JsonValueKind.True => "Cancelada",
            JsonValueKind.False => "Não cancelada",
            _ => null,
        } : null;
        var publication = new TenderPublication(String(item, ata ? "numeroAtaRegistroPreco" : "numeroContratoEmpenho"),
            String(item, ata ? "vigenciaInicio" : "dataVigenciaInicio"), String(item, ata ? "vigenciaFim" : "dataVigenciaFim"),
            status, total, purchase);
        return new(id, description, ata ? String(item, "nomeOrgao") : String(organization, "razaoSocial"),
            String(unit, "municipioNome"), String(unit, "ufSigla"), String(organization, "esferaId"),
            String(item, "dataPublicacaoPncp"), "", "PNCP", link, taxId, year, sequence, publication);
    }

    private static TenderPurchase? ParsePurchase(string id)
    {
        var parts = id.Split(['-', '/']);
        return parts.Length == 4 && IsTaxId(parts[0]) && parts[1] == "1"
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence) && sequence > 0
            && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 2021 and <= 2100
            ? new(parts[0].ToUpperInvariant(), year, sequence) : null;
    }

    private static TenderItem? Parse(JsonElement item, bool compras)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var id = String(item,"numeroControlePNCP");
        var description = String(item, "objetoCompra");
        if (id.Length == 0 || description.Length == 0) return null;
        item.TryGetProperty("orgaoEntidade",out var organization);
        item.TryGetProperty("unidadeOrgao",out var unit);
        var taxId = (compras ? String(item,"orgaoEntidadeCnpj") : String(organization,"cnpj")).ToUpperInvariant();
        var year = String(item,compras ? "anoCompraPncp" : "anoCompra");
        var sequence = String(item,compras ? "sequencialCompraPncp" : "sequencialCompra");
        var link = IsTaxId(taxId) && year.Length == 4 && sequence.Length is > 0 and < 11
            && year.All(char.IsAsciiDigit) && sequence.All(char.IsAsciiDigit)
            ? $"https://pncp.gov.br/app/editais/{taxId}/{year}/{sequence}" : null;
        return new(id, description, compras ? String(item,"orgaoEntidadeRazaoSocial") : String(organization,"razaoSocial"),
            compras ? String(item,"unidadeOrgaoMunicipioNome") : String(unit,"municipioNome"),
            compras ? String(item,"unidadeOrgaoUfSigla") : String(unit,"ufSigla"),
            compras ? String(item,"orgaoEntidadeEsferaId") : String(organization,"esferaId"),
            String(item, "dataPublicacaoPncp"),
            String(item,compras ? "dataEncerramentoPropostaPncp" : "dataEncerramentoProposta"),
            compras ? "Compras.gov.br" : "PNCP", link, taxId, year, sequence,
            Process: String(item, "processo"), Status: String(item, "situacaoCompraNome"));
    }

    private static TenderItem MergeSources(IGrouping<string,TenderItem> group)
    {
        var sources = group.ToArray();
        var primary = sources[0];
        var reference = sources.FirstOrDefault(source => source.Link is not null) ?? primary;
        string FirstValue(Func<TenderItem,string> field)
            => sources.Select(field).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";

        return primary with
        {
            Organization = FirstValue(item => item.Organization), Municipality = FirstValue(item => item.Municipality),
            State = FirstValue(item => item.State), Sphere = FirstValue(item => item.Sphere),
            Published = FirstValue(item => item.Published), Closing = FirstValue(item => item.Closing),
            Process = FirstValue(item => item.Process), Status = FirstValue(item => item.Status),
            Link = reference.Link, TaxId = reference.TaxId, Year = reference.Year, Sequence = reference.Sequence,
            Sources = string.Join(" · ", sources.Select(item => item.Sources).Distinct())
        };
    }

    private static string String(JsonElement item, string key)
        => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key,out var field)
            && field.ValueKind is JsonValueKind.String or JsonValueKind.Number ? field.ToString() : "";

    private static bool IsTaxId(string taxId)
        => taxId.Length == 14 && taxId.Take(12).All(char.IsAsciiLetterOrDigit)
            && char.IsAsciiDigit(taxId[12]) && char.IsAsciiDigit(taxId[13]);

    private sealed record SourceResults(TenderItem[] Rows, int Pages, DateTimeOffset Updated, bool Stale);
}
