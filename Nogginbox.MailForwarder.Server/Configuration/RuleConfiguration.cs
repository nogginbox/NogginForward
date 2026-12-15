using Nogginbox.MailForwarder.Server.MailRules;

namespace Nogginbox.MailForwarder.Server.Configuration;

/// <summary>
/// A rule as it appears in configuration.
/// </summary>
/// <remarks>
/// This must stay a class (not a struct) so the configuration binder creates it through this constructor.
/// The binder creates structs with their default constructor and skips this one.
/// Every parameter has a default because the binder silently drops an array item it cannot construct.
/// With defaults, a rule with missing values still binds and <see cref="CreateRule"/> reports the problem.
/// </remarks>
/// <param name="Alias">The email alias pattern to match. Can contain * as a wildcard.</param>
/// <param name="Address">The address to forward to. Required for forward rules, ignored for block rules.</param>
/// <param name="Type">
/// Optional rule type ("forward" or "block", case insensitive). If not set, a rule with an
/// address is a forward rule and a rule without one is a block rule.
/// </param>
public record RuleConfiguration(string Alias = "", string? Address = null, string? Type = null)
{
    /// <summary>
    /// The rule type, worked out from <see cref="Type"/> and <see cref="Address"/>.
    /// </summary>
    public string ResolvedType => string.IsNullOrWhiteSpace(Type)
        ? (string.IsNullOrWhiteSpace(Address) ? BlockRule.RuleType : ForwardRule.RuleType)
        : Type.Trim().ToLowerInvariant();

    /// <summary>
    /// Creates the message rule described by this configuration.
    /// </summary>
    /// <exception cref="InvalidOperationException">The configuration does not describe a valid rule.</exception>
    public IMessageRule CreateRule()
    {
        if (string.IsNullOrWhiteSpace(Alias))
        {
            throw new InvalidOperationException("Rule configuration is missing an alias.");
        }

        return ResolvedType switch
        {
            ForwardRule.RuleType when !string.IsNullOrWhiteSpace(Address) => new ForwardRule(Alias, Address),
            ForwardRule.RuleType => throw new InvalidOperationException($"Forward rule for alias '{Alias}' is missing an address."),
            BlockRule.RuleType => new BlockRule(Alias),
            _ => throw new InvalidOperationException($"Rule for alias '{Alias}' has unknown type '{Type}'. Expected '{ForwardRule.RuleType}' or '{BlockRule.RuleType}'."),
        };
    }
}
