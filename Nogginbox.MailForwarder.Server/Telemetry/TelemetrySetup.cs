using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Nogginbox.MailForwarder.Server.Telemetry;

/// <summary>
/// Optional OpenTelemetry export of logs and metrics over OTLP.
/// </summary>
/// <remarks>
/// Export is off unless OTEL_EXPORTER_OTLP_ENDPOINT is set. Everything else uses the standard
/// OpenTelemetry environment variables, such as OTEL_EXPORTER_OTLP_PROTOCOL,
/// OTEL_EXPORTER_OTLP_HEADERS, OTEL_SERVICE_NAME and OTEL_METRIC_EXPORT_INTERVAL,
/// so no environment-specific settings live in this app.
/// </remarks>
public static class TelemetrySetup
{
	public const string DefaultServiceName = "nogginforward";

	/// <summary>
	/// Is an OTLP endpoint configured.
	/// </summary>
	public static bool IsEnabled(IConfiguration configuration)
		=> !string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

	/// <summary>
	/// Sends logs to the OTLP endpoint as well as the console.
	/// </summary>
	public static ILoggingBuilder AddOtlpLogging(this ILoggingBuilder loggingBuilder, IConfiguration configuration, string serviceVersion)
	{
		return loggingBuilder.AddOpenTelemetry(options =>
		{
			options.SetResourceBuilder(CreateResource(configuration, serviceVersion));
			options.IncludeFormattedMessage = true;
			options.IncludeScopes = true;
			options.AddOtlpExporter();
		});
	}

	/// <summary>
	/// Creates a meter provider that sends the app's metrics to the OTLP endpoint.
	/// Dispose it when the app stops to send any metrics not yet exported.
	/// </summary>
	public static MeterProvider CreateMeterProvider(IConfiguration configuration, string serviceVersion)
	{
		return Sdk.CreateMeterProviderBuilder()
			.SetResourceBuilder(CreateResource(configuration, serviceVersion))
			.AddMeter(MailForwarderMetrics.MeterName)
			.AddOtlpExporter()
			.Build();
	}

	private static ResourceBuilder CreateResource(IConfiguration configuration, string serviceVersion)
	{
		var serviceName = configuration["OTEL_SERVICE_NAME"];
		return ResourceBuilder.CreateDefault()
			.AddService(
				serviceName: string.IsNullOrWhiteSpace(serviceName) ? DefaultServiceName : serviceName,
				serviceVersion: serviceVersion);
	}
}
