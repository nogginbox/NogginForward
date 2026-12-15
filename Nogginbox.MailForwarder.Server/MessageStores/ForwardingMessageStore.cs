using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;
using Nogginbox.MailForwarder.Server.Dns;
using Nogginbox.MailForwarder.Server.MailRules;
using SmtpServer;
using SmtpServer.Mail;
using SmtpServer.Storage;
using System.Buffers;
using Logging = Microsoft.Extensions.Logging;
using SmtpServerResponse = SmtpServer.Protocol.SmtpResponse;

namespace Nogginbox.MailForwarder.Server.MessageStores;

/// <summary>
/// Forwards the email if the recipient matched an alias in one of the configured forward rules.
/// </summary>
public class ForwardingMessageStore(
	IReadOnlyList<IMessageRule> rules,
	IDnsMxFinder dnsFinder,
	Func<ISmtpClient> smtpClientFactory,
	Logging.ILogger log) : MessageStore
{
	private readonly IDnsMxFinder _dnsFinder = dnsFinder;
	private readonly Logging.ILogger _log = log;
	private readonly IReadOnlyList<IMessageRule> _rules = [.. rules.OrderByRuleType()];
	private readonly Func<ISmtpClient> _smtpClientFactory = smtpClientFactory;

	/// <summary>
	/// The SMTP port used for server to server communication.
	/// </summary>
	private const int SmtpPort = 25;

    public override async Task<SmtpServerResponse> SaveAsync(ISessionContext context, IMessageTransaction transaction, ReadOnlySequence<byte> buffer, CancellationToken cancellationToken)
	{
		_log.LogInformation("Begin send attempt");
		var matchedRules = transaction.To
			.Where(t => t != null)
			.Select(t => (email: t, forwardAddress: _rules.FirstOrDefault(r => r.IsMatch(t.AsAddress()))?.ForwardAddress))
			// Block rules match but have no forward address, so this also drops blocked recipients.
			.Where(t => t.forwardAddress != null)
			.Select(t => (t.email, forwardAddress: t.forwardAddress!))
			.DistinctBy(t => t.email.AsAddress(), StringComparer.OrdinalIgnoreCase)
			.DistinctBy(t => t.forwardAddress.Address, StringComparer.OrdinalIgnoreCase)
			.ToList();

		if (matchedRules?.Any() != true)
		{
			_log.LogWarning("No rules in ruleset({ruleset-count}) matched {recipients},",
				_rules.Count,
				string.Join(", ", transaction.To.Select(t => t.AsAddress())));
			return SmtpServerResponse.MailboxNameNotAllowed;
		}

		try
		{
			var message = await GetMessageAsync(buffer, cancellationToken);
			var sender = new MailboxAddress(transaction.From.User, transaction.From.AsAddress());
			var hostGroups = matchedRules.GroupBy(m => m.forwardAddress.Domain);

			var sendTasks = hostGroups.Select(async group =>
			{
				var domain = group.Key;
				var forwardAddresses = group.Select(g => g.forwardAddress).ToList();

				return await ForwardEmailAsync(domain, sender, forwardAddresses, context, transaction, message, cancellationToken);
			});
			var sendResponses = await Task.WhenAll(sendTasks);

			if(sendResponses.Any(r => r == SmtpServerResponse.Ok))
			{
				// Todo: Better logging if not all emails are sent ok
				_log.LogInformation("Email forwarded");
				return SmtpServerResponse.Ok;
			}
		}
		catch(Exception ex)
		{
			_log.LogError(ex, "Error forwarding email - {message}", ex.Message);	
		}
		
		return SmtpServerResponse.TransactionFailed;
	}

	private async Task<SmtpServerResponse> ForwardEmailAsync(string mailserverDomain, MailboxAddress sender, List<MailboxAddress> forwardRecipients, ISessionContext context, IMessageTransaction transaction, MimeMessage message, CancellationToken cancellationToken)
	{
		var mailServer = (await _dnsFinder.LookupMxServers(mailserverDomain)).FirstOrDefault()
			?? throw new Exception($"No mailserver found for domain '{mailserverDomain}'");

		_log.LogInformation("Completed DNS MX lookup of '{mailserver-domain}' and found address:'{mailserver-address}'", mailserverDomain, mailServer);

		using var smtpClient = _smtpClientFactory();

		try
		{
			await smtpClient.ConnectAsync(mailServer, SmtpPort, SecureSocketOptions.Auto, cancellationToken);
			_log.LogInformation("Connected to {mailServer}:{SmtpPost}", mailServer, SmtpPort);
		}
		catch (Exception ex)
		{
			throw new Exception($"Failed to connect to mailserver:{mailServer} on port {SmtpPort}", ex);
		}

		// Note: only needed if the SMTP server requires authentication
		//client.Authenticate("joey", "password");

		try
		{
			var request = new SendRequest(message, sender, forwardRecipients);
			var result = await smtpClient.SendAsync(request, cancellationToken);
			_log.LogInformation("Forward server responded with {response}", result.ResponseText);
			if (result.RejectedRecipients.Count > 0)
			{
				_log.LogWarning("Forward server rejected recipients: {recipients}", string.Join(", ", result.RejectedRecipients));
			}
		}
		catch (SmtpCommandException ex)
		{
			_log.LogError(ex, "Failed to send ({code}): {response}", ex.StatusCode, ex.Message);
			return ex.StatusCode switch
			{
				_ => SmtpServerResponse.MailboxUnavailable
			}; ;
		}
		catch (Exception ex)
		{
			throw new Exception($"Failed to send", ex);
		}
		finally
		{
			_log.LogInformation("Closing connection to mailserver:{mailServer}", mailServer);
			await smtpClient.DisconnectAsync(true, cancellationToken);
		}

		return SmtpServerResponse.Ok;
	}

	private async static Task<MimeMessage> GetMessageAsync(ReadOnlySequence<byte> buffer, CancellationToken cancellationToken)
	{
		using var stream = new MemoryStream();

		var position = buffer.GetPosition(0);
		while (buffer.TryGet(ref position, out var memory))
		{
			await stream.WriteAsync(memory, cancellationToken);
		}
		stream.Position = 0;

		var message = await MimeMessage.LoadAsync(stream, cancellationToken);

		return message;
	}
}