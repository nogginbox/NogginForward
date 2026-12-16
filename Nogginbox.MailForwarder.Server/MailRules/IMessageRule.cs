using MimeKit;

namespace Nogginbox.MailForwarder.Server.MailRules;

public interface IMessageRule
{
    /// <summary>
    /// Does address match this rule.
    /// </summary>
    /// <param name="address">The address to try to match.</param>
    /// <returns></returns>
    bool IsMatch(string address);

    /// <summary>
    /// The alias pattern this rule matches. Can contain * as a wildcard.
    /// </summary>
    string AliasPattern { get; }

    MailboxAddress? ForwardAddress { get; }
}
