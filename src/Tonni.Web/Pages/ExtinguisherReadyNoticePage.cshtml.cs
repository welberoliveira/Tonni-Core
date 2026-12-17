using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Tonni.Application;

namespace Tonni.Web.Pages;

public sealed class ExtinguisherReadyNoticePageModel(ExtinguisherReadyNotices notices) : RecordForm
{
    [BindProperty] public string? Selected { get; set; }
    public ExtinguisherReadyNotice Notice { get; private set; } = null!;

    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        Notice = await notices.PreviewAsync(id, ct);
        var preferred = Notice.Contacts.SingleOrDefault(contact => contact.Id == Notice.PreferredContactId);
        if (preferred is not null) Selected = FormattableString.Invariant($"{preferred.Id:D}:{preferred.Version}");
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        try
        {
            var contact = Selected?.Split(':', 2);
            if (contact is not { Length: 2 } || !Guid.TryParseExact(contact[0], "D", out var key)
                || !int.TryParse(contact[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                throw new InvalidData("Selecione um contato da lista.");
            var link = await notices.PrepareLinkAsync(id, new(key, version), ct);
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers.Location = link.Url;
            return StatusCode(StatusCodes.Status303SeeOther);
        }
        catch (InvalidData error)
        {
            Notice = await notices.PreviewAsync(id, ct);
            return FormError(error.Message);
        }
        catch (ConcurrentEdit error)
        {
            Notice = await notices.PreviewAsync(id, ct);
            Selected = null;
            ModelState.Remove(nameof(Selected));
            return FormError(error.Message, StatusCodes.Status409Conflict);
        }
    }
}
