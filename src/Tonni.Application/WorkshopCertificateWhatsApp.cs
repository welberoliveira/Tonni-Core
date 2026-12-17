using Microsoft.Extensions.Configuration;

namespace Tonni.Application;

public sealed class WorkshopCertificateWhatsApp(IConfiguration configuration)
{
    private IConfigurationSection Branch(Guid branch) => configuration.GetSection($"Tonni:WorkshopCertificates:Branches:{branch:N}");

    public bool Enabled(Guid branch) => Branch(branch).GetValue<bool>("WhatsAppEnabled");

    public WhatsAppWebhook? Webhook(Guid branch, bool development)
    {
        var settings = Branch(branch);
        return settings.GetValue<bool>("WhatsAppEnabled")
            ? WhatsAppWebhook.FromSettings(settings["WhatsAppEndpoint"], settings["WhatsAppToken"], allowLocalHttp: development)
            : null;
    }
}
