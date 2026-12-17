using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SecurityRecordForm : RecordForm
{
    public ClientRow? ClientOrigin { get; private set; }
    private SecurityClientFilter OriginFilter => SecurityClientRoutes.Read(Request, Search, Archived);
    public string? ClientOriginBack => ClientOrigin is { } client
        ? SecurityClientRoutes.Directory(Request, OriginFilter, PageNumber, client.LocalId) : null;

    public static string ClientRegistration(HttpRequest request, string resource, Guid client, SecurityClientFilter filter, int? page,
        Guid? site = null, Guid? system = null)
    {
        var query = SecurityClientRoutes.Query(filter, page);
        query["clienteOrigem"] = client.ToString("D");
        query["unidade"] = site?.ToString("D");
        query["sistema"] = system?.ToString("D");
        return QueryHelpers.AddQueryString(request.PathBase + $"/{resource}/novo", query);
    }

    public string ContinueClient(string resource, Guid? site = null, Guid? system = null) =>
        ClientRegistration(Request, resource, ClientOrigin!.LocalId, OriginFilter, PageNumber, site, system);

    protected async Task LoadClientOriginAsync(Guid? id, CompanyService company, CancellationToken ct)
    {
        if (!Request.Query.TryGetValue("clienteOrigem", out var value)) return;
        if (id.HasValue || value.Count != 1 || !Guid.TryParse(value[0], out var client)) throw new MissingRecord();
        var row = await company.ClientAsync(client, ct);
        if (!row.Active) throw new MissingRecord();
        ClientOrigin = row;
    }

    protected async Task<IActionResult> PersistAsync(Func<Task<Guid>> save, string target, string message, Func<Guid, IActionResult>? onSaved = null)
    {
        if (!ModelState.IsValid) return FormError("Confira os campos do formulário.");
        try
        {
            var saved = await save();
            if (onSaved is null) return Saved(target, saved, message);
            TempData["RegistroSalvo"] = message;
            return onSaved(saved);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (ConcurrentEdit error) { return FormError(error.Message, StatusCodes.Status409Conflict); }
        catch (DbUpdateException error) when (error.InnerException is MySqlException { Number: 1062 })
        { return FormError("Já existe um registro com essa identificação na filial.", StatusCodes.Status409Conflict); }
    }
}
