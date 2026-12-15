using Microsoft.Extensions.Logging;
using Nogginbox.MailForwarder.Server.MailRules;
using Nogginbox.MailForwarder.Server.Telemetry;
using SmtpServer;
using SmtpServer.Mail;
using SmtpServer.Storage;
using Logging = Microsoft.Extensions.Logging;

namespace Nogginbox.MailForwarder.Server.MailboxFilters;

/// <summary>
/// Checks to see if the intended recipient of this email is in the configured forward rules.
/// </summary>
public class IsExpectedRecipientMailboxFilter(IReadOnlyList<IMessageRule> rules, Logging.ILogger log, MailForwarderMetrics? metrics = null) : IMailboxFilter
{
	private readonly IReadOnlyList<IMessageRule> _rules = [.. rules.OrderByRuleType()];
	private readonly Logging.ILogger _log = log;
	private readonly MailForwarderMetrics _metrics = metrics ?? new();

    public Task<MailboxFilterResult> CanAcceptFromAsync(ISessionContext context, IMailbox @from, int size, CancellationToken cancellationToken)
	{
		return Task.FromResult(MailboxFilterResult.Yes);
	}

	public Task<MailboxFilterResult> CanDeliverToAsync(ISessionContext context, IMailbox to, IMailbox @from, CancellationToken token)
	{
		var matchingRule = _rules.FirstOrDefault(r => r.IsMatch(to.AsAddress()));

		if (matchingRule == null)
		{
			_log.LogWarning("Filter by recipient - NO, no rule matched for {recipient}", to.AsAddress());
			_metrics.EmailNotForwarded(NotForwardedReason.NoRule);
			return Task.FromResult(MailboxFilterResult.NoPermanently);
		}

		if (matchingRule.ForwardAddress == null)
		{
			_log.LogWarning("Filter by recipient - NO, {recipient} blocked by rule ({rule})", to.AsAddress(), matchingRule);
			_metrics.EmailNotForwarded(NotForwardedReason.Blocked, matchingRule);
			return Task.FromResult(MailboxFilterResult.NoPermanently);
		}

		_log.LogInformation("Filter by recipient - YES, can deliver to {recipient}", to.AsAddress());
		return Task.FromResult(MailboxFilterResult.Yes);
	}
}
