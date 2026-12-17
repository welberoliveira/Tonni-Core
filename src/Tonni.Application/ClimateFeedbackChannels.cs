using Microsoft.Extensions.Configuration;

namespace Tonni.Application;

public sealed record ClimateFeedbackChannels(bool Email, Func<Guid, WhatsAppWebhook?> WhatsApp)
{
    public static ClimateFeedbackChannels FromConfiguration(IConfiguration config, bool development)
    {
        var email = !string.IsNullOrWhiteSpace(config["Tonni:Smtp:Host"])
            || development && !string.IsNullOrWhiteSpace(config["Tonni:Smtp:PickupDirectory"]);
        return new(email, branch =>
        {
            var settings = config.GetSection($"Tonni:ClimateFeedback:Branches:{branch:N}");
            return WhatsAppWebhook.FromSettings(settings["WhatsAppEndpoint"], settings["WhatsAppToken"], development);
        });
    }
}
