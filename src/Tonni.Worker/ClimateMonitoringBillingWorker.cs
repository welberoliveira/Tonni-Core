using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tonni.Application;
using Tonni.Modules;

namespace Tonni.Worker;

internal sealed record ClimateMonitoringBillingDatabase(string Connection);

internal sealed class ClimateMonitoringBillingWorker(ClimateMonitoringBillingDatabase database, Product product,
    IDataProtectionProvider protection, TimeProvider clock, ClimateMonitoringBillingSettings settings,
    IServiceProvider services, ILogger<ClimateMonitoringBillingWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var statement = services.GetService<ISolarPixStatement>();
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        do
        {
            try
            {
                await using var db = LocalBootstrap.Connect(database.Connection, product);
                var billing = new ClimateMonitoringInvoices(db, protection, clock, settings);
                var issued = await billing.GenerateDueAsync(stoppingToken);
                var paid = statement is null ? 0 : await billing.ReconcileAsync(statement, stoppingToken);
                if (issued + paid > 0)
                    log.LogInformation("Monitoramento de Climatização emitiu {Emitidas} e conciliou {Pagas} fatura(s).", issued, paid);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("O faturamento de monitoramento será tentado novamente ({Tipo}).", error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
