using System.Text.Json;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Tonni.Worker;

var archiveCommands = args.Where(arg => arg is "--segment-backup" or "--segment-rehearse" or "--segment-restore").ToArray();
if (archiveCommands.Length > 0)
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    if (args.Length != 1) throw new InvalidOperationException("Execute um comando de recuperação por vez.");
    try
    {
        await SegmentArchive.RunAsync(archiveCommands[0], CancellationToken.None);
    }
    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
        or JsonException or FormatException or MySqlException or AmazonS3Exception)
    {
        Console.Error.WriteLine(error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args.Contains("--objects-export") || args.Contains("--objects-import"))
{
    await ObjectArchive.RunAsync(args.Contains("--objects-import"), CancellationToken.None);
    return;
}

if (args.Contains("--local-provision") || args.Contains("--mysql-prepare"))
{
    await LocalBootstrap.RunAsync(args.Contains("--local-provision"), CancellationToken.None);
    return;
}

if (args is ["--plano-seguranca"])
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    try { await SecuritySubscriptionCommand.RunAsync(CancellationToken.None); }
    catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or InvalidData or MissingRecord
        or ConcurrentEdit or DbUpdateConcurrencyException)
    {
        Console.Error.WriteLine(error is MissingRecord ? "Empresa ou solicitação de plano indisponível." : error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--plano-solar"] or ["--plano-climatizacao"] or ["--plano-extintores"] or ["--plano-agua-e-gas"])
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    var slug = args[0] switch
    {
        "--plano-climatizacao" => "climatizacao",
        "--plano-extintores" => "extintores",
        "--plano-agua-e-gas" => "agua-e-gas",
        _ => "energia-solar"
    };
    try { await SolarPlanCommand.RunAsync(slug, CancellationToken.None); }
    catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or InvalidData or MissingRecord
        or ConcurrentEdit or DbUpdateConcurrencyException)
    {
        Console.Error.WriteLine(error is MissingRecord ? "Empresa, oferta, cupom ou fatura indisponível." : error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--loja-placas-climatizacao"])
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    try { await ClimateHardwareCommand.RunAsync(CancellationToken.None); }
    catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or InvalidData or MissingRecord
        or ConcurrentEdit or DbUpdateConcurrencyException)
    {
        Console.Error.WriteLine(error is MissingRecord ? "Pedido de placas indisponível." : error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--plano-locacao"])
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    try { await RentalPlanCommand.RunAsync(CancellationToken.None); }
    catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or InvalidData or MissingRecord
        or ConcurrentEdit or DbUpdateConcurrencyException)
    {
        Console.Error.WriteLine(error is MissingRecord ? "Empresa, plano, fatura ou pagamento indisponível." : error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args.Any(arg => arg is "--migrate" or "--empresa" or "--identidades-demo" or "--identidades-importar" or "--identidades-status" or "--fixtures" or "--autorizacao-clinica-inicial"))
{
    var connection = Environment.GetEnvironmentVariable("TONNI_MIGRATION_DATABASE")
        ?? throw new InvalidOperationException("Configure TONNI_MIGRATION_DATABASE.");
    var target = Products.Find(Environment.GetEnvironmentVariable("TONNI_PRODUCT"))
        ?? throw new InvalidOperationException("Configure TONNI_PRODUCT.");
    await LocalBootstrap.SchemaAsync(connection, target, CancellationToken.None);
    await using var db = LocalBootstrap.Connect(connection, target);
    if (args.Contains("--fixtures"))
    {
        var schema = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(connection).Database;
        if (!schema.StartsWith("tonni_qa_", StringComparison.Ordinal)) throw new InvalidOperationException("Use um esquema de teste tonni_qa_.");
        await LocalBootstrap.SeedAsync(db, target, null, "", CancellationToken.None);
    }
    if (args.Contains("--empresa")) await LocalBootstrap.ProvisionCompanyAsync(db, CancellationToken.None);
    if (args.Contains("--identidades-demo")) await IdentityProvision.DemoAsync(db, target, CancellationToken.None);
    if (args.Contains("--identidades-importar")) await IdentityProvision.ImportAsync(db, target, CancellationToken.None);
    if (args.Contains("--identidades-status")) await IdentityProvision.ReportAsync(db, target, CancellationToken.None);
    if (args.Contains("--autorizacao-clinica-inicial")) await SstClinicalBootstrap.RunAsync(db, CancellationToken.None);
    return;
}

var builder = Host.CreateApplicationBuilder(args);
var serviceConfig = builder.Configuration;
var product = Products.Find(serviceConfig["Tonni:Product"]) ?? throw new InvalidOperationException("Configure o segmento do worker.");
var database = serviceConfig["Tonni:WorkerDatabase"] ?? throw new InvalidOperationException("Configure a conexão do worker.");
builder.Services.AddSingleton(product);
builder.Services.AddDataProtection().UseTonniIdentityKeys(product, serviceConfig["Tonni:KeyDirectory"]
    ?? throw new InvalidOperationException("Configure o diretório de chaves do segmento."));
builder.Services.AddDbContext<TonniDb>(options => TonniDb.UseTonniMySql(options, database));
builder.Services.AddSingleton<IntegrationDiagnostics>();
if (SenderDomain.Supports(product.Slug))
{
    builder.Services.AddSender();
    builder.Services.AddScoped<Access>();
    builder.Services.AddSingleton(new FileVerification(serviceConfig["Tonni:ScannerHost"],
        serviceConfig.GetValue("Tonni:ScannerPort", 3310), !builder.Environment.IsDevelopment()));
    builder.Services.AddScoped<ExpansionDirectory>();
}
if (product.Slug == "videoconferencia")
{
    builder.Services.AddSingleton(new ExpansionMeetingMedia(serviceConfig["Tonni:Media:Endpoint"],
        serviceConfig["Tonni:Media:Key"], serviceConfig["Tonni:Media:Secret"], builder.Environment.IsDevelopment()));
    builder.Services.AddHttpClient("livekit-room", client => client.Timeout = TimeSpan.FromSeconds(10))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
}
builder.Services.AddSingleton(services => new SstEsocialExecution(profile =>
{
    var options = serviceConfig.GetSection(SstEsocialExecution.ConfigurationKey(profile));
    return new(options["Certificate"], options["Password"], options["Transmitter"]);
}, serviceConfig["Tonni:Esocial:BatchSchema"], new SstEsocialEventXml(serviceConfig["Tonni:Esocial:EventSchemas"]),
    services.GetRequiredService<IDataProtectionProvider>()));
if (product.Slug == "climatizacao")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<WorkService>();
    builder.Services.AddScoped<ClimatePlans>();
    builder.Services.AddScoped<ClimateRenewalSignatures>();
    builder.Services.AddScoped<ClimateAutomation>();
    builder.Services.AddScoped<ClimateMonitoring>();
    builder.Services.AddHostedService<ClimateCommunicationWorker>();
    builder.Services.AddScoped<ClimateBilling>();
    builder.Services.AddScoped<ClimateMonthlyBills>();
    builder.Services.AddSingleton(TimeProvider.System);
    var billing = serviceConfig.GetSection("Tonni:ClimateMonitoringBilling");
    var monitoring = billing.Get<ClimateMonitoringBillingSettings>() ?? new ClimateMonitoringBillingSettings(0, null, null, null, null);
    if (!string.IsNullOrWhiteSpace(monitoring.PixKey))
    {
        builder.Services.AddSingleton(monitoring);
        builder.Services.AddSingleton(new ClimateMonitoringBillingDatabase(database));
        var pix = billing.GetSection("PixReconciliation");
        if (pix.GetValue<bool>("Enabled"))
        {
            string Required(string key) => pix[key] is { Length: > 0 } value ? value
                : throw new InvalidOperationException($"Configure {pix.Path}:{key} no worker de Climatização.");
            var environment = Required("Environment");
            if (environment is not ("Homologacao" or "Producao") || environment == "Producao" && builder.Environment.IsDevelopment())
                throw new InvalidOperationException("Confira o ambiente bancário de Climatização. Use homologação em Desenvolvimento.");
            var id = Required("ClientId");
            var secret = Required("ClientSecret");
            var certificate = Required("Certificate");
            builder.Services.AddSingleton<ISolarPixStatement>(services => EfiSolarPixStatement.Connect(environment == "Homologacao",
                id, secret, certificate, pix["CertificatePassword"], services.GetRequiredService<TimeProvider>()));
        }
        builder.Services.AddHostedService<ClimateMonitoringBillingWorker>();
    }
}
if (product.Slug == "energia-solar")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<SolarHandoverSignatures>();
    builder.Services.AddScoped<SolarCompanyExports>();
    builder.Services.AddScoped<SolarCompanyPurge>();
    builder.Services.AddSingleton(TimeProvider.System);
    if (serviceConfig["Tonni:S3Endpoint"] is { Length: > 0 } endpoint && serviceConfig["Tonni:S3AccessKey"] is { Length: > 0 } accessKey
        && serviceConfig["Tonni:S3SecretKey"] is { Length: > 0 } secretKey)
        builder.Services.AddSingleton(_ => new S3ObjectStore(endpoint, "tonni-" + product.Slug, accessKey, secretKey));
    builder.Services.AddHostedService<SolarCompanyPurgeWorker>();
}
if (SolarPlanPortal.Supports(product.Slug))
{
    var section = SolarPlanPortal.ConfigurationPath(product.Slug);
    var pix = serviceConfig.GetSection(section + ":PixReconciliation");
    if (pix.GetValue<bool>("Enabled"))
    {
        string Required(string key) => pix[key] is { Length: > 0 } value ? value
            : throw new InvalidOperationException($"Configure {pix.Path}:{key} no worker de {product.Name}.");

        var environment = Required("Environment");
        if (environment is not ("Homologacao" or "Producao"))
            throw new InvalidOperationException("Informe Homologacao ou Producao no ambiente da conciliação Pix.");

        var connection = Required("Database");
        var billingConnection = new MySqlConnectionStringBuilder(connection);
        var workerConnection = new MySqlConnectionStringBuilder(database);
        if (billingConnection.UserID == workerConnection.UserID || billingConnection.Database != workerConnection.Database
            || billingConnection.UserID.Length == 0 || billingConnection.Database.Length == 0)
            throw new InvalidOperationException("Configure uma conta de faturamento separada no banco do worker.");
        if (environment == "Producao" && builder.Environment.IsDevelopment())
            throw new InvalidOperationException("Use o ambiente bancário de homologação no ambiente de desenvolvimento.");
        var clientId = Required("ClientId");
        var clientSecret = Required("ClientSecret");
        var certificate = Required("Certificate");
        builder.Services.AddSingleton(new SolarPixWorkerDatabase(connection));
        builder.Services.AddKeyedSingleton<ISolarPixStatement>("assinatura-tonni", (services, _) => EfiSolarPixStatement.Connect(environment == "Homologacao",
            clientId, clientSecret, certificate, pix["CertificatePassword"], services.GetRequiredService<TimeProvider>()));
        builder.Services.AddHostedService<SolarPlanPixWorker>();
    }
}
if (FiscalDocuments.Supports(product.Slug)) builder.Services.AddSingleton(NfseTransport.FromConfiguration(serviceConfig));
if (Nfe.Supports(product.Slug)) builder.Services.AddSingleton(NfeTransport.FromConfiguration(serviceConfig));
if (product.Slug == "climatizacao")
{
    builder.Services.AddScoped<ClimateFeedback>();
    builder.Services.AddSingleton(new ClimateReportDeliveryTestMode(builder.Environment.IsDevelopment()
        && serviceConfig.GetValue<bool>("Tonni:ClimateReportDeliveryTestMode")));
    builder.Services.AddScoped<ClimateReportDelivery>();
    builder.Services.AddScoped<DocumentTemplates>();
    builder.Services.AddScoped<StageDocuments>();
    builder.Services.AddSingleton(ClimateFeedbackChannels.FromConfiguration(serviceConfig, builder.Environment.IsDevelopment()));
    builder.Services.AddScoped<ClimateMonitoringOfferNotices>();
    builder.Services.AddSingleton(ClimateMonitoringOfferChannels.FromConfiguration(serviceConfig, builder.Environment.IsDevelopment()));
}
if (ReceivableReminders.Supports(product.Slug))
{
    builder.Services.AddScoped<ReceivableReminders>();
    builder.Services.AddSingleton(ReceivableReminderChannels.FromConfiguration(serviceConfig, builder.Environment.IsDevelopment()));
}
if (product.Slug == "extintores")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<WorkshopCertificateLinks>();
    builder.Services.AddScoped<ExtinguisherAgendaDocuments>();
    builder.Services.AddScoped<ExtinguisherRechargeDocuments>();
    builder.Services.AddScoped<WorkshopPayables>();
    builder.Services.AddScoped<WorkshopExpenses>();
    builder.Services.AddSingleton<WorkshopCertificateWhatsApp>();
}
if (product.Slug == "sst")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<SstExamNotices>();
    builder.Services.AddScoped<SstPpeSignatures>();
    builder.Services.AddScoped<SstArchiveMailDelivery>();
    builder.Services.AddScoped<SstSmtpJobs>();
    builder.Services.AddSingleton(SstSmtpPolicy.FromConfiguration(serviceConfig));
    builder.Services.AddSingleton<ISstSmtpTransport, SstSmtpTransport>();
}
if (product.Slug == "seguranca")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<SecurityReportDeliveries>();
}
if (product.Slug == "agua-e-gas")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<WaterInventory>();
    builder.Services.AddScoped<WaterSupplyBilling>();
    builder.Services.AddScoped<WaterDocumentDeliveries>();
    builder.Services.AddScoped<FiscalDocuments>();
    builder.Services.AddScoped<Nfe>();
    builder.Services.AddScoped<Nfse>();
    builder.Services.AddScoped<WaterFiscalAccountant>();
    builder.Services.AddSingleton<WaterDocumentChannels>();
}
if (product.Slug == "locacao")
{
    builder.Services.AddScoped<Access>();
    builder.Services.AddScoped<AccessService>();
    builder.Services.AddScoped<RentalReminders>();
    builder.Services.AddScoped<RentalAccountClosure>();
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.AddScoped<CompanyService>();
    builder.Services.AddScoped<WorkService>();
    builder.Services.AddScoped<WorkshopCash>();
    builder.Services.AddScoped<WorkshopReceivables>();
    builder.Services.AddScoped<RentalPricing>();
    builder.Services.AddScoped<RentalQuotes>();
    builder.Services.AddScoped<RentalBookings>();
    builder.Services.AddScoped<RentalManagementReports>();
    builder.Services.AddScoped<RentalReportSchedules>();
    builder.Services.AddSingleton<RentalCalendarDestinations>();
    builder.Services.AddScoped<RentalCalendar>();
    builder.Services.AddSingleton<IRentalCalendarToken, GoogleCalendarCredentials>();
    builder.Services.AddHttpClient<IRentalCalendarRemote, GoogleCalendarHttp>()
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    builder.Services.AddSingleton(RentalReminderChannels.FromConfiguration(serviceConfig, builder.Environment.IsDevelopment()));
}
if (product.Slug is "extintores" or "locacao" or "agua-e-gas")
{
    builder.Services.AddHttpClient("whatsapp", client => client.Timeout = TimeSpan.FromSeconds(12))
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
}
builder.Services.AddHostedService<OutboxWorker>();
await builder.Build().RunAsync();
