using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Worker;

internal sealed record SolarPixWorkerDatabase(string Connection);

internal sealed class SolarPlanPixWorker(SolarPixWorkerDatabase database, Product product, IDataProtectionProvider protection,
    [FromKeyedServices("assinatura-tonni")] ISolarPixStatement statement, TimeProvider clock, ILogger<SolarPlanPixWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var db = LocalBootstrap.Connect(database.Connection, product);
                var counts = await new SolarPlanPix(db, protection, clock).ReconcileAsync(statement, stoppingToken);
                if (counts.Confirmed != 0 || counts.Reviews != 0)
                    log.LogInformation("Conciliação Pix de {Segmento} confirmou {Confirmadas} fatura(s) e encaminhou {Conferencia} para conferência.",
                        product.Name, counts.Confirmed, counts.Reviews);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("A conciliação Pix de {Segmento} será tentada novamente ({Tipo}).", product.Name, error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
