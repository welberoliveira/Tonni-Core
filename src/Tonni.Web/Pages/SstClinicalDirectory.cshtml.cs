using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Tonni.Application;

namespace Tonni.Web.Pages;

public abstract class SstClinicalPage(SstClinicalAuthorizations service) : RecordForm
{
    protected SstClinicalAuthorizations Service { get; } = service;
    [BindProperty(SupportsGet = true, Name = "situacao")] public string? State { get; set; }
    public string BasePath => $"{Request.PathBase}/permissoes-clinicas";
    public int Index => Math.Clamp(PageNumber ?? 1, 1, 10000);
    public string Link(string suffix = "", int? page = null, string? handler = null, Guid? professional = null) => QueryHelpers.AddQueryString(
        BasePath + suffix, new Dictionary<string, string?> { ["q"] = Search, ["situacao"] = State, ["handler"] = handler,
            ["p"] = (page ?? Index) > 1 ? (page ?? Index).ToString(CultureInfo.InvariantCulture) : null,
            ["profissional"] = professional?.ToString("D") });
}

public sealed class SstClinicalDirectoryModel(SstClinicalAuthorizations service, Access access) : SstClinicalPage(service)
{
    public SstClinicalGrantDetail? Detail { get; private set; }
    public IReadOnlyList<SstClinicalGrantRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public bool MayManage => Detail is { } record && record.Record.Grant.AccountId != access.User.Id;
    public string? Reason { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid? id, CancellationToken ct)
    {
        Service.Require();
        if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira os filtros das autorizações.");
        if (id.HasValue) Detail = await Service.ReadAsync(id.Value, ct);
        else
        {
            var found = await Service.ListAsync(Search, State, Index, ct);
            Rows = found.Take(SstClinicalAuthorizations.PageSize).ToArray();
            HasNext = found.Count > SstClinicalAuthorizations.PageSize;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostRevogarAsync([FromRoute] Guid id, SstClinicalRevocation input, CancellationToken ct)
    {
        Reason = input.Reason;
        try
        {
            if (!ModelState.IsValid) throw new Tonni.Application.InvalidData("Confira a versão e o motivo.");
            await Service.RevokeAsync(id, input, ct);
            TempData["RegistroSalvo"] = "Autorização clínica revogada.";
            return LocalRedirect(Link($"/{id:D}"));
        }
        catch (Tonni.Application.InvalidData error) { Detail = await Service.ReadAsync(id, ct); return FormError(error.Message); }
        catch (ConcurrentEdit error) { Detail = await Service.ReadAsync(id, ct); return FormError(error.Message, 409); }
    }
}
