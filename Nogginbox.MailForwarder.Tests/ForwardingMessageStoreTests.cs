using MailKit.Net.Smtp;
using MailKit;
using MimeKit;
using Nogginbox.MailForwarder.Server.Dns;
using Nogginbox.MailForwarder.Server.MailRules;
using Nogginbox.MailForwarder.Server.MessageStores;
using Nogginbox.MailForwarder.Server.Telemetry;
using NSubstitute;
using SmtpServer;
using SmtpServer.Mail;
using System.Buffers;
using Logging = Microsoft.Extensions.Logging;
using SmtpServerResponse = SmtpServer.Protocol.SmtpResponse;

namespace Nogginbox.MailForwarder.Tests;

public class ForwardingMessageStoreTests
{
	[Theory]
	[InlineData("someone.awesome@alias-domain.com")]
	[InlineData("someone.terrible@alias-domain.com")]
	[InlineData("someone.田上@alias-domain.com")]
	public async Task ForwardsEmailIfRuleMatches(string incomingRecipientAddress)
	{
		// Arrange
		const string targetEmail = "target@target-domain.com";
		var rules = new List<IMessageRule>
		{
			new ForwardRule("someone.*@alias-domain.com", targetEmail)
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
        ISmtpClient smtpClientFactory() => smtpClient;
        var log = Substitute.For<Logging.ILogger>();
		var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(incomingRecipientAddress);
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);

		await smtpClient.Received()
			.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>());
		
		var storedMailKitResponse = Assert.Single(storedMailKitResponses);
		Assert.NotNull(storedMailKitResponse.Recipients);
		var recipientAddresses = storedMailKitResponse.Recipients.Select(r => r.Address);
		Assert.Contains(targetEmail, recipientAddresses);
		
		await smtpClient.Received().DisconnectAsync(true, Arg.Any<CancellationToken>());
	}

	//[Theory]
	//[InlineData("someone.to@alias-domain.com")]
	//[InlineData("someone.cc@alias-domain.com")]
	//[InlineData("someone.bcc@alias-domain.com")]
	//public async Task ForwardsEmailIfRuleMatchesAnyRecipientField(string incomingRecipientAddress)

	[Fact]
	public async Task IncomingAddressMatchingTwoRulesWillForwardToTopRule()
	{
		// Arrange
		const string incomingRecipientAddress = "someone.testing@alias-domain.com";
		const string targetEmail1 = "target1@target-domain.com";
		const string targetEmail2 = "target2@target-domain.com";
		var rules = new List<IMessageRule>
		{
			new ForwardRule("someone.*@alias-domain.com", targetEmail1),
			new ForwardRule("*@alias-domain.com", targetEmail2)
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
        ISmtpClient smtpClientFactory() => smtpClient;
        var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(incomingRecipientAddress);
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);

		await smtpClient.Received()
			.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>());

		var storedMailKitResponse = Assert.Single(storedMailKitResponses);
		Assert.NotNull(storedMailKitResponse.Recipients);
		var recipientAddresses = storedMailKitResponse.Recipients.Select(r => r.Address);
		var outgoingRecipient = Assert.Single(recipientAddresses);
		Assert.Equal(targetEmail1, outgoingRecipient);

		await smtpClient.Received().DisconnectAsync(true, Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task MultipleOutgoingEmailToSameAddressWillOnlySendOnce()
	{
		// Arrange
		const string targetEmail = "target@target-domain.com";
		var rules = new List<IMessageRule>
		{
			new ForwardRule("*@alias-domain.com", targetEmail)
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
        ISmtpClient smtpClientFactory() => smtpClient;
        var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(
			"alias1@alias-domain.com",
			"alias2@alias-domain.com",
			"alias3@alias-domain.com");
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);

		await smtpClient.Received()
			.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>());

		var storedMailKitResponse = Assert.Single(storedMailKitResponses);
		Assert.NotNull(storedMailKitResponse.Recipients);
		var recipientAddresses = storedMailKitResponse.Recipients.Select(r => r.Address);
		var outgoingRecipient = Assert.Single(recipientAddresses);
		Assert.Equal(targetEmail, outgoingRecipient);

		await smtpClient.Received().DisconnectAsync(true, Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("noone@nowhere.com")]
	[InlineData("someone.nice@somewhere.com")]
	[InlineData("noone@alias-domain.com")]
	[InlineData("issomeone.almost@alias-domain.com")]
	public async Task IgnoresEmailIfNoRuleMatches(string incomingRecipientAddress)
	{
		// Arrange
		var rules = new List<IMessageRule>
		{
			new ForwardRule("someone.*@alias-domain.com", "target@target-domain.com")
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
        ISmtpClient smtpClientFactory() => smtpClient;
        var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(incomingRecipientAddress);
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.MailboxNameNotAllowed, response);
		Assert.Empty(storedMailKitResponses);
	}

	[Fact]
	public async Task ForwardsOnlyRecipientsThatAreNotBlocked()
	{
		// Arrange
		const string targetEmail = "target@target-domain.com";
		var rules = new List<IMessageRule>
		{
			new ForwardRule("*@alias-domain.com", targetEmail),
			new BlockRule("blocked.*@alias-domain.com")
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
		ISmtpClient smtpClientFactory() => smtpClient;
		var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(
			"blocked.spam@alias-domain.com",
			"allowed@alias-domain.com");
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);
		var sent = Assert.Single(storedMailKitResponses);
		var recipient = Assert.Single(sent.Recipients!);
		Assert.Equal(targetEmail, recipient.Address);
	}

	[Fact]
	public async Task IgnoresEmailIfAllRecipientsAreBlocked()
	{
		// Arrange
		var rules = new List<IMessageRule>
		{
			new ForwardRule("*@alias-domain.com", "target@target-domain.com"),
			new BlockRule("blocked.*@alias-domain.com")
		};
		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
		ISmtpClient smtpClientFactory() => smtpClient;
		var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(
			"blocked.spam@alias-domain.com",
			"blocked.leaked@alias-domain.com");
		var buffer = CreateMessageInBuffer();

		// Act
		var response = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.MailboxNameNotAllowed, response);
		Assert.Empty(storedMailKitResponses);
	}

	[Theory]
	[InlineData(1, "test1@target1.com", "test2@target1.com")]
	[InlineData(2, "test1@target1.com", "test2@target2.com", "test3@target1.com")]
	public async Task GroupsEmailsByTargetHost(int domainCount, params string[] forwardRuleRecipients)
	{
		// Arrange
		var rules = forwardRuleRecipients.Select((x) => {
			var parts = x.Split('@');
			return new ForwardRule($"{parts[0]}@alias-domain.com", x);
		}).ToList();
		var incomingRecipientAddress = rules.Select(r => r.EmailPattern).ToList();

		rules.Add(new ForwardRule("never-match@alias-domain.com", "noone@bad-domain.com"));
		

		var dnsFinder = CreateMockFinder();
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var log = Substitute.For<Logging.ILogger>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
        ISmtpClient smtpClientFactory() => smtpClient;
        var store = new ForwardingMessageStore(rules, dnsFinder, smtpClientFactory, log);
		var context = CreateMockSessionContext();
		var transaction = CreateMockEmailTransaction(incomingRecipientAddress);
		var buffer = CreateMessageInBuffer();

		// Act
		var storeResponse = await store.SaveAsync(context, transaction, buffer, CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, storeResponse);

		await smtpClient.Received()
			.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>());

		Assert.Equal(domainCount, storedMailKitResponses.Count); // One response per domain

		// Assert - Each response sending to only one domain
		Assert.All(storedMailKitResponses, response => {
			var domains = response.Recipients?.Select(r => r.Domain).Distinct();
			var domain = Assert.Single(domains!);
			// Todo: Check response is being sent to correct MX
		});

		var allMailkitRecipients = storedMailKitResponses
			.SelectMany(r => r.Recipients!)
			.Select(r => r.Address)
			.ToList();

		Assert.NotEmpty(allMailkitRecipients);
		Assert.All(forwardRuleRecipients, item =>
		{
			Assert.Contains(item, allMailkitRecipients);
		});

		await smtpClient
			.Received(domainCount).DisconnectAsync(true, Arg.Any<CancellationToken>());
	}

	private const string ForwardedMetric = "nogginforward.emails.forwarded";
	private const string NotForwardedMetric = "nogginforward.emails.not_forwarded";

	[Fact]
	public async Task SuccessfulForwardRecordsForwardedMetricWithRule()
	{
		// Arrange
		using var metrics = new MailForwarderMetrics();
		using var recorder = new MetricRecorder(metrics.Meter);
		var rules = new List<IMessageRule>
		{
			new ForwardRule("someone.*@alias-domain.com", "target@target-domain.com")
		};
		var smtpClient = CreateMockSmtpClient([]);
		var store = new ForwardingMessageStore(rules, CreateMockFinder(), () => smtpClient, Substitute.For<Logging.ILogger>(), metrics);

		// Act
		var response = await store.SaveAsync(CreateMockSessionContext(), CreateMockEmailTransaction("someone.testing@alias-domain.com"), CreateMessageInBuffer(), CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);
		Assert.Equal(1, recorder.Total(ForwardedMetric, ("rule", "someone.*@alias-domain.com")));
		Assert.Equal(0, recorder.Total(NotForwardedMetric));
	}

	[Fact]
	public async Task FailedForwardRecordsForwardFailedMetric()
	{
		// Arrange
		using var metrics = new MailForwarderMetrics();
		using var recorder = new MetricRecorder(metrics.Meter);
		var rules = new List<IMessageRule>
		{
			new ForwardRule("*@alias-domain.com", "target@missing-domain.com")
		};
		var dnsFinder = Substitute.For<IDnsMxFinder>();
		dnsFinder.LookupMxServers(Arg.Any<string>()).Returns(Task.FromException<IList<string>>(new Exception("Non-Existent Domain")));
		var smtpClient = CreateMockSmtpClient([]);
		var store = new ForwardingMessageStore(rules, dnsFinder, () => smtpClient, Substitute.For<Logging.ILogger>(), metrics);

		// Act
		var response = await store.SaveAsync(CreateMockSessionContext(), CreateMockEmailTransaction("someone@alias-domain.com"), CreateMessageInBuffer(), CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.TransactionFailed, response);
		Assert.Equal(1, recorder.Total(NotForwardedMetric, ("reason", NotForwardedReason.ForwardFailed), ("rule", "*@alias-domain.com")));
		Assert.Equal(0, recorder.Total(ForwardedMetric));
	}

	[Fact]
	public async Task OneFailedDomainDoesNotStopOtherDomainsBeingForwarded()
	{
		// Arrange
		using var metrics = new MailForwarderMetrics();
		using var recorder = new MetricRecorder(metrics.Meter);
		var rules = new List<IMessageRule>
		{
			new ForwardRule("good@alias-domain.com", "target@good-domain.com"),
			new ForwardRule("bad@alias-domain.com", "target@missing-domain.com")
		};
		var dnsFinder = Substitute.For<IDnsMxFinder>();
		dnsFinder.LookupMxServers("good-domain.com").Returns(Task.FromResult<IList<string>>(["mail.local"]));
		dnsFinder.LookupMxServers("missing-domain.com").Returns(Task.FromException<IList<string>>(new Exception("Non-Existent Domain")));
		var storedMailKitResponses = new List<MailKitClientResponse>();
		var smtpClient = CreateMockSmtpClient(storedMailKitResponses);
		var store = new ForwardingMessageStore(rules, dnsFinder, () => smtpClient, Substitute.For<Logging.ILogger>(), metrics);

		// Act
		var response = await store.SaveAsync(CreateMockSessionContext(), CreateMockEmailTransaction("good@alias-domain.com", "bad@alias-domain.com"), CreateMessageInBuffer(), CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);
		var sent = Assert.Single(storedMailKitResponses);
		Assert.Equal("target@good-domain.com", Assert.Single(sent.Recipients!).Address);
		Assert.Equal(1, recorder.Total(ForwardedMetric, ("rule", "good@alias-domain.com")));
		Assert.Equal(1, recorder.Total(NotForwardedMetric, ("reason", NotForwardedReason.ForwardFailed), ("rule", "bad@alias-domain.com")));
	}

	[Fact]
	public async Task RecipientRejectedByDestinationRecordsRejectedMetric()
	{
		// Arrange
		using var metrics = new MailForwarderMetrics();
		using var recorder = new MetricRecorder(metrics.Meter);
		var rules = new List<IMessageRule>
		{
			new ForwardRule("one@alias-domain.com", "accepted@target-domain.com"),
			new ForwardRule("two@alias-domain.com", "rejected@target-domain.com")
		};
		var smtpClient = Substitute.For<ISmtpClient>();
		smtpClient.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>())
			.Returns(x =>
			{
				var recipients = ((ISendRequest)x[0]).Recipients!.ToList();
				var rejected = recipients.Where(r => r.Address == "rejected@target-domain.com").ToList();
				return Task.FromResult(new SendResult("OK", recipients.Except(rejected).ToList(), rejected));
			});
		var store = new ForwardingMessageStore(rules, CreateMockFinder(), () => smtpClient, Substitute.For<Logging.ILogger>(), metrics);

		// Act
		var response = await store.SaveAsync(CreateMockSessionContext(), CreateMockEmailTransaction("one@alias-domain.com", "two@alias-domain.com"), CreateMessageInBuffer(), CancellationToken.None);

		// Assert
		Assert.Equal(SmtpServerResponse.Ok, response);
		Assert.Equal(1, recorder.Total(ForwardedMetric, ("rule", "one@alias-domain.com")));
		Assert.Equal(1, recorder.Total(NotForwardedMetric, ("reason", NotForwardedReason.RejectedByDestination), ("rule", "two@alias-domain.com")));
	}

	private static ReadOnlySequence<byte> CreateMessageInBuffer()
	{
		var message = new MimeMessage();

		using var memoryStream = new MemoryStream();
		message.WriteTo(memoryStream);
		var bytes = memoryStream.ToArray();
		return new ReadOnlySequence<byte>(bytes);
	}

	private static IDnsMxFinder CreateMockFinder(string? domain = null)
	{
		const string targetMxServer = "mail.local";
		var	sub = Substitute.For<IDnsMxFinder>();
		if(domain == null)
		{
			sub.LookupMxServers(Arg.Any<string>()).Returns(new[] { targetMxServer });
		}
		else
		{
			sub.LookupMxServers(domain).Returns(new[] { targetMxServer });
		}
		return sub;
	}

	private static ISessionContext CreateMockSessionContext()
	{
		var sub = Substitute.For<ISessionContext>();
		return sub;
	}

	private static ISmtpClient CreateMockSmtpClient(IList<MailKitClientResponse> storedResponses)
	{
		var sub = Substitute.For<ISmtpClient>();
		sub.SendAsync(Arg.Any<ISendRequest>(), Arg.Any<CancellationToken>())
			.Returns(x => {
				var request = (ISendRequest)x[0];
				var recipients = request.Recipients?.ToList() ?? [];
				storedResponses.Add(new MailKitClientResponse
				{
					Recipients = recipients
				});
				return Task.FromResult(new SendResult("OK", recipients, []));
			});
		return sub;
	}

	private static IMessageTransaction CreateMockEmailTransaction(params string[] recipientAddresses)
		=> CreateMockEmailTransaction(recipientAddresses as IEnumerable<string>);

	private static IMessageTransaction CreateMockEmailTransaction(IEnumerable<string> recipientAddresses)
	{
		var emailTransaction = Substitute.For<IMessageTransaction>();
		var recipients = recipientAddresses.Select(r => new Mailbox(r) as IMailbox).ToList();
		var sender = new Mailbox("test.sender", "localhost");
		emailTransaction.To.Returns(recipients);
		emailTransaction.From.Returns(sender);

		return emailTransaction;
	}


	private class MailKitClientResponse
	{
		public IEnumerable<MailboxAddress>? Recipients { get; set; }
	}
}