using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Web;

public sealed record TrialConfiguration(bool Enabled, bool Simulation, SubscriptionRates Rates)
{
    public static TrialConfiguration From(IConfiguration config, Product product)
    {
        var localRun=config["Tonni:ExpansionMode"]=="homologacao";
        var enabled=ExpansionTrials.Supports(product.Slug) && config.GetValue("Tonni:Avaliacao:Habilitada",false);
        var tiers=config.GetSection("Tonni:Planos:"+product.Slug).Get<SubscriptionTier[]>() ?? [];
        var rates=new SubscriptionRates { Tiers=tiers };
        _=rates.Calculate("Essencial",1);
        return new(enabled,localRun,rates);
    }
}

public sealed partial class LocalAuthentication
{
    internal Task<bool> AllowTrialAsync(string email,string origin,CancellationToken ct) =>
        AllowAsync("avaliacao",email,origin,ct);
}
