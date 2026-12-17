using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tonni.Infrastructure;

namespace Tonni.Worker;

public sealed class SolarCompanyPurgeWorker(IServiceScopeFactory factory, ILogger<SolarCompanyPurgeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var check = factory.CreateAsyncScope();
        if (check.ServiceProvider.GetService<S3ObjectStore>() is null)
        {
            log.LogWarning("A exclusão definitiva em Energia Solar aguarda configuração do armazenamento de anexos.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try { await SweepAsync(stoppingToken); }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("A verificação de empresas encerradas em Energia Solar falhou ({Tipo}).", error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scan = factory.CreateAsyncScope();
        var companies = await scan.ServiceProvider.GetRequiredService<SolarCompanyPurge>().FindExpiredAsync(ct);
        foreach (var company in companies)
        {
            ct.ThrowIfCancellationRequested();
            await using var scope = factory.CreateAsyncScope();
            var purge = scope.ServiceProvider.GetRequiredService<SolarCompanyPurge>();
            var storage = scope.ServiceProvider.GetRequiredService<S3ObjectStore>();
            try
            {
                if (await purge.PurgeAsync(company, storage.PurgeCompanyPrefixAsync, ct))
                    log.LogInformation("Exclusão definitiva da empresa {Empresa} concluída em Energia Solar.", company);
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("A exclusão definitiva da empresa {Empresa} será tentada novamente ({Tipo}).", company, error.GetType().Name);
            }
        }
    }
}
