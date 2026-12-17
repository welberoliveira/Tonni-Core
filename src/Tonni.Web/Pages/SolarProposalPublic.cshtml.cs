using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Tonni.Application;

namespace Tonni.Web.Pages;

[AllowAnonymous]
[EnableRateLimiting(SolarEngineering.PublicProposalPolicy)]
public sealed class SolarProposalPublicModel(SolarEngineering engineering) : PageModel
{
    [BindProperty] public string? Code { get; set; }
    public bool IsHandover => Request.Path.StartsWithSegments(SolarEngineering.PublicHandoverPath);
    public string Address => Request.PathBase + (IsHandover ? SolarEngineering.PublicHandoverPath : SolarEngineering.PublicProposalPath);
    public string Title => IsHandover ? "Consultar termo de entrega" : "Consultar proposta";
    public string Heading => IsHandover ? "Termo de entrega técnica" : "Proposta fotovoltaica";
    public string? DocumentLabel { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public bool Unavailable { get; private set; }
    public string? MeasurementProviders { get; private set; }
    public bool MeasurementChosen { get; private set; }
    public bool FallbackEnabled { get; private set; }
    public string? MeasurementTicket { get; private set; }
    public string MeasurementAddress => Request.PathBase + SolarEngineering.MeasurementPath;
    public string? FallbackAddress => MeasurementTicket is { } ticket && FallbackEnabled
        ? Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(MeasurementAddress, "fallback", ticket) : null;

    public void OnGet() => SetHeaders();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            if (IsHandover)
            {
                var term = await engineering.OpenPublicHandoverAsync(Code?.Trim(), ct);
                (DocumentLabel, ExpiresOn) = (term.Code, term.ExpiresOn);
            }
            else
            {
                var proposal = await engineering.OpenPublicProposalAsync(Code?.Trim(), ct);
                LoadProposal(proposal);
            }
            return Page();
        }
        catch (MissingRecord) { return NotAvailable(); }
    }

    public async Task<IActionResult> OnPostMedicaoAsync(bool permitir, string? anterior, CancellationToken ct)
    {
        SetHeaders();
        if (IsHandover) return NotAvailable();
        try
        {
            var choice = await engineering.ChooseProposalMeasurementAsync(Code?.Trim(), permitir, anterior, ct);
            LoadProposal(choice.Proposal);
            MeasurementChosen = true;
            MeasurementTicket = choice.Ticket;
            FallbackEnabled = choice.FallbackEnabled;
            return Page();
        }
        catch (MissingRecord) { return NotAvailable(); }
    }

    private void LoadProposal(SolarPublicProposal proposal)
    {
        (DocumentLabel, ExpiresOn) = ($"{proposal.Code} · revisão {proposal.Revision}", proposal.ExpiresOn);
        MeasurementProviders = proposal.MeasurementProviders;
    }

    public async Task<IActionResult> OnPostBaixarAsync(CancellationToken ct)
    {
        SetHeaders();
        try
        {
            var pdf = IsHandover ? await engineering.DownloadPublicHandoverAsync(Code?.Trim(), ct)
                : await engineering.DownloadPublicProposalAsync(Code?.Trim(), ct);
            return File(pdf.Content, pdf.Media, pdf.Name);
        }
        catch (MissingRecord) { return NotAvailable(); }
    }

    private IActionResult NotAvailable()
    {
        Unavailable = true;
        ModelState.Clear();
        Code = null;
        Response.StatusCode = StatusCodes.Status404NotFound;
        return Page();
    }

    private void SetHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.XContentTypeOptions = "nosniff";
    }
}
