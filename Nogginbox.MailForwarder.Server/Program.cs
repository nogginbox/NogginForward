using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nogginbox.MailForwarder.Server;
using Nogginbox.MailForwarder.Server.Configuration;
using Nogginbox.MailForwarder.Server.Telemetry;
using System.Globalization;

const decimal Version = 1.01m;

Console.WriteLine($"NogginForward Server {Version}");

var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
var configuration = new ConfigurationBuilder()
	.SetBasePath(Directory.GetCurrentDirectory())
	.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
	.AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: true)
	.AddEnvironmentVariables()
	.Build();

var serviceVersion = Version.ToString(CultureInfo.InvariantCulture);
var telemetryEnabled = TelemetrySetup.IsEnabled(configuration);

var services = new ServiceCollection()
	.AddOptions()
	.AddLogging(loggingBuilder =>
	{
		loggingBuilder.AddSimpleConsole(options =>
		{
			options.IncludeScopes = true;
			options.SingleLine = true;
			options.TimestampFormat = "HH:mm:ss ";
		});
		if (telemetryEnabled)
		{
			loggingBuilder.AddOtlpLogging(configuration, serviceVersion);
		}
	})
	.AddSingleton<MailForwarderMetrics>()
	.Configure<ForwardConfiguration>(configuration.GetRequiredSection("MailForwarder"))
	.BuildServiceProvider();

var meterProvider = telemetryEnabled ? TelemetrySetup.CreateMeterProvider(configuration, serviceVersion) : null;

// Docker stops the container with SIGTERM, which raises ProcessExit.
// Disposing the providers sends any logs and metrics not yet exported.
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
	meterProvider?.Dispose();
	services.Dispose();
};

var log = services.GetRequiredService<ILogger<Program>>();
log.LogInformation("Starting NogginForward {Version}", Version);
if (telemetryEnabled)
{
	log.LogInformation("OpenTelemetry export is on, sending logs and metrics to {endpoint}", configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
}
else
{
	log.LogInformation("OpenTelemetry export is off. Set OTEL_EXPORTER_OTLP_ENDPOINT to turn it on.");
}

var server = new MailForwardServer(services);

try
{
	await server.StartAsync(CancellationToken.None);
	Console.WriteLine("SMTP server started successfully.");
}
catch (Exception ex)
{
	log.LogCritical(ex, "An error occurred while starting the SMTP server: {message}", ex.Message);
}


Console.WriteLine("SMTP server started. Press any key to stop...");
Console.ReadKey();
