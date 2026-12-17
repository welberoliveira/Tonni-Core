using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting("votacao-cipa")]
public sealed class SstCipaVotingModel(SstCipaBallotBox ballotBox, Product product) : RecordForm
{
    public Guid Cycle { get; private set; }
    public CipaVotingAccess? Ballot { get; private set; }
    public bool Voted { get; private set; }
    public string BallotAddress => $"{Request.PathBase}/votacao-cipa/{Cycle:D}";

    public IActionResult OnGet([FromRoute] Guid id)
    {
        if (product.Slug != "sst" || id == Guid.Empty) return NotFound();
        Cycle = id;
        Voted = TempData["CipaConfirmacao"] as string == id.ToString("D");
        return Page();
    }

    public async Task<IActionResult> OnPostIdentificarAsync([FromRoute] Guid id, string? codigo, CancellationToken ct)
    {
        if (product.Slug != "sst" || id == Guid.Empty) return NotFound();
        Cycle = id;
        try
        {
            Ballot = await ballotBox.IdentifyAsync(id, codigo, ct);
            return Page();
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
    }

    public async Task<IActionResult> OnPostVotarAsync([FromRoute] Guid id, string? ticket, string? escolha, bool confirmado, CancellationToken ct)
    {
        if (product.Slug != "sst" || id == Guid.Empty) return NotFound();
        Cycle = id;
        try
        {
            if (!confirmado || !ModelState.IsValid) throw new Tonni.Application.InvalidData("Confirme a cédula para registrar o voto. Use seu código para abrir a urna novamente.");
            await ballotBox.CastAsync(id, ticket, escolha, ct);
            TempData["CipaConfirmacao"] = id.ToString("D");
            return LocalRedirect(BallotAddress);
        }
        catch (Tonni.Application.InvalidData error) { return FormError(error.Message); }
        catch (Exception error) when (error is DbUpdateConcurrencyException or MySqlException { Number: 1205 or 1213 }
            || error is DbUpdateException { InnerException: MySqlException { Number: 1205 or 1213 } })
        { return FormError("A urna está ocupada. Use seu código para tentar novamente.", StatusCodes.Status409Conflict); }
    }
}
