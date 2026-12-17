using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

internal sealed record ExtinguisherOrderQuery(
    [FromQuery(Name = "q")] string? Search, [FromQuery(Name = "situacao")] string? Status,
    [FromQuery(Name = "tecnico")] Guid? Technician, [FromQuery(Name = "ordenar")] string? Sort,
    [FromQuery(Name = "criada-de")] DateOnly? CreatedFrom, [FromQuery(Name = "criada-ate")] DateOnly? CreatedTo,
    [FromQuery(Name = "agendada-de")] DateOnly? BookedFrom, [FromQuery(Name = "agendada-ate")] DateOnly? BookedTo,
    [FromQuery(Name = "concluida-de")] DateOnly? CompletedFrom, [FromQuery(Name = "concluida-ate")] DateOnly? CompletedTo,
    [FromQuery(Name = "p")] int? Page, [FromQuery(Name = "arquivados")] bool? Archived)
{
    public ExtinguisherOrderFilter Filter() => new(Search, Status ?? (Archived == true ? ExtinguisherOrderDirectory.Archived : null),
        Technician, Sort, new(CreatedFrom, CreatedTo), new(BookedFrom, BookedTo), new(CompletedFrom, CompletedTo), Page ?? 1);
}

internal static class ExtinguisherOrderLinks
{
    private static readonly string[] Keys = ["q", "situacao", "tecnico", "ordenar", "criada-de", "criada-ate", "agendada-de",
        "agendada-ate", "concluida-de", "concluida-ate", "p", "arquivados"];

    public static ExtinguisherOrderFilter Filter(HttpRequest request, bool archived, int page)
    {
        var responsible = Read(request, "tecnico");
        var technician = responsible is null ? (Guid?)null : Guid.TryParse(responsible, out var id)
            ? id : throw new InvalidData("Confira o técnico selecionado.");
        return new ExtinguisherOrderQuery(Read(request, "q"), Read(request, "situacao"), technician, Read(request, "ordenar"),
            Date(request, "criada-de"), Date(request, "criada-ate"), Date(request, "agendada-de"), Date(request, "agendada-ate"),
            Date(request, "concluida-de"), Date(request, "concluida-ate"), page, archived).Filter();
    }

    public static string Address(HttpRequest request, string suffix = "", int? page = null, string? status = null, string? handler = null)
    {
        var query = Keys.ToDictionary(key => key, key => Read(request, key));
        if (status is not null)
        {
            query["situacao"] = status.Length > 0 ? status : null;
            query["arquivados"] = null;
        }
        if (page.HasValue) query["p"] = page > 1 ? page.Value.ToString(CultureInfo.InvariantCulture) : null;
        if (handler is not null) query["handler"] = handler;
        return QueryHelpers.AddQueryString(request.PathBase + "/ordens" + suffix, query);
    }

    private static string? Read(HttpRequest request, string key) => request.Query[key].FirstOrDefault()?.Trim() is { Length: > 0 } value ? value : null;

    private static DateOnly? Date(HttpRequest request, string key) => Read(request, key) is { } value
        ? DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var result)
            ? result : throw new InvalidData("Confira as datas da lista de ordens.")
        : null;
}
