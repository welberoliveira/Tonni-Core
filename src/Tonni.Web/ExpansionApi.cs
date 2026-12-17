using Microsoft.AspNetCore.Mvc;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public static class ExpansionApi
{
    public static void MapExpansionApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/gestao").RequireAuthorization();
        api.MapGet("/{resource}/escritorio",(string resource,HttpRequest request,ExpansionDirectory directory,CancellationToken ct)
            => PracticeDesk.ReadAsync(directory,resource,LawSheet.Filters(request.Query),ct));
        api.MapGet("/{resource}/equipe",(string resource,HttpRequest request,ExpansionDirectory directory,CancellationToken ct)
            => ExpansionTeamReports.ReadAsync(directory,resource,TeamExport.Filters(request.Query),ct));
        api.MapGet("/{resource}/transporte",(string resource,string? mes,string? q,string? situacao,ExpansionDirectory directory,CancellationToken ct)
            => ExpansionTransportReports.ReadAsync(directory,resource,mes,q,situacao,ct));
        api.MapPost("/{resource}/previa-transporte",(string resource,ExpansionInput input,ExpansionDirectory directory,CancellationToken ct)
            => directory.PreviewTransportAsync(resource,input,ct));
        api.MapGet("/{resource}/indicadores", (string resource, HttpRequest request, ExpansionDirectory directory, CancellationToken ct)
            => ExpansionOpticalViews.ReadAsync(directory,resource,OpticalCsv.Filters(request.Query),ct));
        api.MapGet("/{resource}", (string resource, string? q, int? p, HttpRequest request, ExpansionDirectory directory, CancellationToken ct)
            => directory.ListAsync(resource, q, p ?? 1, ct, ExpansionForms.ExchangeFilters(request.Query),ExpansionForms.NetworkFilters(request.Query),ExpansionForms.OfficeFilters(request.Query),request.Query["situacao"]));
        api.MapGet("/{resource}/{id:guid}", (string resource, Guid id, ExpansionDirectory directory, CancellationToken ct)
            => directory.ReadAsync(resource, id, ct));
        api.MapPost("/{resource}", async (string resource, ExpansionInput input, HttpContext http, ExpansionDirectory directory, CancellationToken ct) =>
        {
            var id = await directory.SaveAsync(resource, null, input, [], ct);
            return Results.Created(http.Request.PathBase + "/api/v1/gestao/" + resource + "/" + id, new { id });
        });
        api.MapPut("/{resource}/{id:guid}", async (string resource, Guid id, ExpansionInput input, ExpansionDirectory directory, CancellationToken ct) =>
        {
            await directory.SaveAsync(resource, id, input, [], ct);
            return Results.NoContent();
        });
        api.MapPost("/{resource}/{id:guid}/acoes/{action}", async (string resource, Guid id, string action, ExpansionInput input,
            ExpansionDirectory directory, CancellationToken ct) =>
        {
            await directory.ActAsync(resource, id, action, input, [], ct);
            return Results.NoContent();
        });
        api.MapGet("/{resource}/{id:guid}/anexos/{fileId:guid}", async (string resource, Guid id, Guid fileId,
            ExpansionDirectory directory, CancellationToken ct) =>
        {
            var file = await directory.DownloadAsync(resource, id, fileId, ct);
            return Results.File(file.Data, file.ContentType, fileDownloadName: file.Name);
        });
    }
}

internal static class ExpansionForms
{
    public static OfficeSearch OfficeFilters(IQueryCollection query)=>new(query["empresa"],query["situacao"],query["perfil"]);
    public static ChargingOfficeFilter NetworkFilters(IQueryCollection query)=>
        new(query["tipo"],query["situacao"],query["idioma"],query["inicio"],query["fim"]);

    public static QueryString KeepNetwork(QueryString result,string? resource,HttpRequest request)
    {
        if(request.PathBase.Value=="/advocacia" && LegalAutomation.Supports(resource??"") &&
            !string.IsNullOrWhiteSpace(request.Query["situacao"]))
            return result.Add("situacao",request.Query["situacao"].ToString());
        if(request.PathBase.Value=="/contabilidade" && OfficeSearch.Supported(resource??""))
        {
            foreach(var key in new[]{"empresa","situacao","perfil"})
                if(!string.IsNullOrWhiteSpace(request.Query[key]))result=result.Add(key,request.Query[key].ToString());
            return result;
        }
        if(request.PathBase.Value!="/recarga" || !ChargingOffice.Filtered(resource??""))return result;
        foreach(var key in new[]{"tipo","situacao","idioma","inicio","fim"})
            if(!string.IsNullOrWhiteSpace(request.Query[key]))result=result.Add(key,request.Query[key].ToString());
        return result;
    }

    public static OpticalExchangeFilter ExchangeFilters(IQueryCollection query) =>
        new(query["situacao"],query["tipoPeriodo"],query["inicio"],query["fim"]);

    public static QueryString ListQuery(string? search, int? page)
    {
        var query = QueryString.Empty;
        if (!string.IsNullOrWhiteSpace(search)) query = query.Add("q", search);
        if (page is > 0) query = query.Add("p", page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return query;
    }

    public static async Task<(ExpansionInput Data, ExpansionUpload[] Files)> ReadAsync(HttpRequest request,
        Access access, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        if (!Guid.TryParse(form["company"], out var company) || !Guid.TryParse(form["branch"], out var branch)
            || company != access.CompanyId || branch != access.BranchId) throw new ConcurrentEdit("A filial do formulário mudou. Abra a ficha no contexto correto.");
        if (!Guid.TryParse(form["operation"], out var operation) || !int.TryParse(form["version"], out var version))
            throw new InvalidData("Abra o formulário novamente.");
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        var grids = new Dictionary<string, SortedDictionary<int, Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var (key,value) in form)
        {
            if (key.StartsWith("f.", StringComparison.Ordinal)) data[key[2..]] = value.ToString();
            if (!key.StartsWith("g.", StringComparison.Ordinal)) continue;
            var parts = key.Split('.', 4);
            if (parts.Length != 4 || !int.TryParse(parts[2], out var index) || index is < 0 or > 99)
                throw new InvalidData("O formulário contém uma linha inválida.");
            if (!grids.TryGetValue(parts[1], out var rows)) grids[parts[1]] = rows = [];
            if (!rows.TryGetValue(index, out var row)) rows[index] = row = [];
            row[parts[3]] = value.ToString();
        }

        if (form.Files.Count > 4 || form.Files.Sum(file => file.Length) > ExpansionDirectory.UploadLimit)
            throw new InvalidData("Os anexos de um envio podem somar até 3 MB.");
        var uploads = new List<ExpansionUpload>();
        foreach (var file in form.Files.Where(file => file.Length > 0))
        {
            if (!file.Name.StartsWith("f.", StringComparison.Ordinal)) throw new InvalidData("Campo de anexo inválido.");
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            uploads.Add(new(file.Name[2..], file.FileName, stream.ToArray()));
        }
        return (new(operation, version, data, grids.ToDictionary(grid => grid.Key, grid => grid.Value.Values.ToList())), uploads.ToArray());
    }
}
