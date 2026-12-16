using System.Diagnostics.Metrics;
using Nogginbox.MailForwarder.Server.MailRules;

namespace Nogginbox.MailForwarder.Server.Telemetry;

/// <summary>
/// Metrics for emails that are and aren't forwarded.
/// </summary>
/// <remarks>
/// Every count is per recipient. Recipient addresses are never used as tags, because spam
/// would create an unlimited number of distinct values. The rule's alias pattern is used instead.
/// </remarks>
public sealed class MailForwarderMetrics : IDisposable
{
	public const string MeterName = "Nogginbox.MailForwarder";

	private readonly Counter<long> _forwarded;
	private readonly Counter<long> _notForwarded;

	public MailForwarderMetrics()
	{
		Meter = new Meter(MeterName);
		_forwarded = Meter.CreateCounter<long>(
			"nogginforward.emails.forwarded",
			unit: "{email}",
			description: "Emails forwarded to a target address.");
		_notForwarded = Meter.CreateCounter<long>(
			"nogginforward.emails.not_forwarded",
			unit: "{email}",
			description: "Emails that were not forwarded, tagged with the reason.");
	}

	/// <summary>
	/// The meter the instruments belong to.
	/// </summary>
	public Meter Meter { get; }

	/// <summary>
	/// Records an email forwarded to a target address.
	/// </summary>
	public void EmailForwarded(IMessageRule rule)
	{
		_forwarded.Add(1, new KeyValuePair<string, object?>("rule", rule.AliasPattern));
	}

	/// <summary>
	/// Records an email that was not forwarded.
	/// </summary>
	/// <param name="reason">One of the <see cref="NotForwardedReason"/> values.</param>
	/// <param name="rule">The rule that matched the recipient, if any.</param>
	public void EmailNotForwarded(string reason, IMessageRule? rule = null)
	{
		if (rule == null)
		{
			_notForwarded.Add(1, new KeyValuePair<string, object?>("reason", reason));
		}
		else
		{
			_notForwarded.Add(1,
				new KeyValuePair<string, object?>("reason", reason),
				new KeyValuePair<string, object?>("rule", rule.AliasPattern));
		}
	}

	public void Dispose() => Meter.Dispose();
}

/// <summary>
/// Values for the reason tag on the not forwarded metric.
/// </summary>
public static class NotForwardedReason
{
	/// <summary>The recipient matched a block rule.</summary>
	public const string Blocked = "blocked";

	/// <summary>The recipient didn't match any rule.</summary>
	public const string NoRule = "no_rule";

	/// <summary>Forwarding failed, for example the DNS lookup, connection or send failed.</summary>
	public const string ForwardFailed = "forward_failed";

	/// <summary>The target mail server rejected the forward recipient.</summary>
	public const string RejectedByDestination = "rejected_by_destination";
}
