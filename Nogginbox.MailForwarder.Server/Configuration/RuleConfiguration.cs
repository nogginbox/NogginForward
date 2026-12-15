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
/// Optional rule type ("forward" or "block", case insensitive). If not set, the rule is a forward rule.
/// Block rules must be explicit, so a forward rule with a missing address is reported as an error
/// rather than silently becoming a block rule.
/// </param>
public record RuleConfiguration(string Alias = "", string? Address = null, string? Type = null)
{
    /// <summary>
    /// The rule type: <see cref="Type"/> if set, otherwise a forward rule.
    /// </summary>
    public string ResolvedType => string.IsNullOrWhiteSpace(Type)
        ? ForwardRule.RuleType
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
            ForwardRule.RuleType => throw new InvalidOperationException($"Forward rule for alias '{Alias}' is missing an address. To block this alias instead, set the rule's type to '{BlockRule.RuleType}'."),
            BlockRule.RuleType => new BlockRule(Alias),
            _ => throw new InvalidOperationException($"Rule for alias '{Alias}' has unknown type '{Type}'. Expected '{ForwardRule.RuleType}' or '{BlockRule.RuleType}'."),
        };
    }
}
