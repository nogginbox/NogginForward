using MimeKit;
using Nogginbox.MailForwarder.Server.MailboxFilters;
using Nogginbox.MailForwarder.Server.MailRules;
using Nogginbox.MailForwarder.Server.Telemetry;
using NSubstitute;
using SmtpServer;
using SmtpServer.Mail;
using SmtpServer.Storage;
using Logging = Microsoft.Extensions.Logging;

namespace Nogginbox.MailForwarder.Tests;

public class IsExpectedRecipientMailBoxTests
{
    const string Tld = "nogginbox.co.uk";
    const string Forwarded = "nogginforward.emails.forwarded";
    const string NotForwarded = "nogginforward.emails.not_forwarded";

    [Fact]
    public async Task BlockedRecipientRecordsNotForwardedMetricWithRule()
    {
        // Arrange
        using var metrics = new MailForwarderMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null.{Tld}", new MailboxAddress("Tester 1", $"tester1@null.{Tld}")),
            new BlockRule($"richard.*@null.{Tld}")
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, Substitute.For<Logging.ILogger>(), metrics);

        // Act
        await filter.CanDeliverToAsync(Substitute.For<ISessionContext>(), new Mailbox($"richard.spam@null.{Tld}"), new Mailbox($"sender@null.{Tld}"), CancellationToken.None);

        // Assert
        Assert.Equal(1, recorder.Total(NotForwarded, ("reason", NotForwardedReason.Blocked), ("rule", $"richard.*@null.{Tld}")));
        Assert.Equal(0, recorder.Total(Forwarded));
    }

    [Fact]
    public async Task UnmatchedRecipientRecordsNotForwardedMetricWithoutRule()
    {
        // Arrange
        using var metrics = new MailForwarderMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null.{Tld}", new MailboxAddress("Tester 1", $"tester1@null.{Tld}"))
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, Substitute.For<Logging.ILogger>(), metrics);

        // Act
        await filter.CanDeliverToAsync(Substitute.For<ISessionContext>(), new Mailbox($"someone@other.{Tld}"), new Mailbox($"sender@null.{Tld}"), CancellationToken.None);

        // Assert
        Assert.Equal(1, recorder.Total(NotForwarded, ("reason", NotForwardedReason.NoRule)));
        var tags = Assert.Single(recorder.TagsFor(NotForwarded));
        Assert.False(tags.ContainsKey("rule"));
    }

    [Fact]
    public async Task AcceptedRecipientRecordsNoMetricInFilter()
    {
        // Arrange
        using var metrics = new MailForwarderMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null.{Tld}", new MailboxAddress("Tester 1", $"tester1@null.{Tld}"))
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, Substitute.For<Logging.ILogger>(), metrics);

        // Act
        await filter.CanDeliverToAsync(Substitute.For<ISessionContext>(), new Mailbox($"someone@null.{Tld}"), new Mailbox($"sender@null.{Tld}"), CancellationToken.None);

        // Assert: forwarding is counted by the message store once it has actually forwarded the email.
        Assert.Equal(0, recorder.Total(Forwarded));
        Assert.Equal(0, recorder.Total(NotForwarded));
    }

    [Fact]
    public async Task NoRulesWillNotDeliverTest()
    {
        // Arrange
        var sessionContext = Substitute.For<ISessionContext>();
        var log = Substitute.For<Logging.ILogger>();
        
        var rules = new List<IMessageRule>();
        var filter = new IsExpectedRecipientMailboxFilter(rules, log);

        var to = new Mailbox($"code@null.{Tld}");
        var from = new Mailbox($"do-not-reply@null.{Tld}");

        // Act
        var result = await filter.CanDeliverToAsync(sessionContext, to, from, CancellationToken.None);

        // Assert
        Assert.Equal(MailboxFilterResult.NoPermanently, result);
    }

    [Theory]
    [InlineData($"code@null1.{Tld}")]
    [InlineData($"richard.g@null2.{Tld}")]
    public async Task AddressesMatchingForwardRulesWillDeliverTest(string email)
    {
        // Arrange
        var sessionContext = Substitute.For<ISessionContext>();
        var log = Substitute.For<Logging.ILogger>();

        var forwardRecipient = new MailboxAddress("Tester 1", $"tester1@null.{Tld}");
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null1.{Tld}", forwardRecipient),
            new ForwardRule($"richard.*@null2.{Tld}", forwardRecipient)
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, log);

        var to = new Mailbox(email);
        var from = new Mailbox($"do-not-reply@null.{Tld}");

        // Act
        var result = await filter.CanDeliverToAsync(sessionContext, to, from, CancellationToken.None);

        // Assert
        Assert.Equal(MailboxFilterResult.Yes, result);
    }

    [Theory]
    [InlineData($"richard.spam@null.{Tld}")]
    [InlineData($"richard.leaked@null.{Tld}")]
    public async Task AddressesMatchingBlockRulesWillNotDeliverTest(string email)
    {
        // Arrange
        var sessionContext = Substitute.For<ISessionContext>();
        var log = Substitute.For<Logging.ILogger>();

        var forwardRecipient = new MailboxAddress("Tester 1", $"tester1@null.{Tld}");
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null.{Tld}", forwardRecipient),
            new BlockRule($"richard.*@null.{Tld}")
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, log);

        var to = new Mailbox(email);
        var from = new Mailbox($"do-not-reply@null.{Tld}");

        // Act
        var result = await filter.CanDeliverToAsync(sessionContext, to, from, CancellationToken.None);

        // Assert
        Assert.Equal(MailboxFilterResult.NoPermanently, result);
    }

    [Theory]
    [InlineData($"rich.spam@null.{Tld}")]
    [InlineData($"rich.leaked@null.{Tld}")]
    public async Task AddressesWithMatchingForwardRulesNotMatchingBlockWillDeliverTest(string email)
    {
        // Arrange
        var sessionContext = Substitute.For<ISessionContext>();
        var log = Substitute.For<Logging.ILogger>();

        var forwardRecipient = new MailboxAddress("Tester 1", $"tester1@null.{Tld}");
        var rules = new List<IMessageRule>
        {
            new ForwardRule($"*@null.{Tld}", forwardRecipient),
            new BlockRule($"richard.*@null.{Tld}")
        };
        var filter = new IsExpectedRecipientMailboxFilter(rules, log);

        var to = new Mailbox(email);
        var from = new Mailbox($"do-not-reply@null.{Tld}");

        // Act
        var result = await filter.CanDeliverToAsync(sessionContext, to, from, CancellationToken.None);

        // Assert
        Assert.Equal(MailboxFilterResult.Yes, result);
    }
}
