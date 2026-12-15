using Microsoft.Extensions.Configuration;
using Nogginbox.MailForwarder.Server.Configuration;
using Nogginbox.MailForwarder.Server.MailRules;

namespace Nogginbox.MailForwarder.Tests;

public class RuleConfigurationTests
{
	private static ForwardConfiguration Bind(Dictionary<string, string?> values)
	{
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(values)
			.Build();
		var forwardConfiguration = new ForwardConfiguration();
		configuration.GetSection("MailForwarder").Bind(forwardConfiguration);
		return forwardConfiguration;
	}

	[Fact]
	public void RuleWithAddressBindsAsForwardRule()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
			["MailForwarder:Rules:0:address"] = "target@target-domain.com",
		});

		var rule = Assert.IsType<ForwardRule>(Assert.Single(config.Rules).CreateRule());
		Assert.Equal("*@alias-domain.com", rule.AliasPattern);
		Assert.Equal("target@target-domain.com", rule.ForwardAddress.Address);
	}

	[Fact]
	public void RuleWithoutAddressOrTypeIsAnErrorNotABlockRule()
	{
		// Block rules must be explicit, so a forgotten address must not silently block the alias.
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
		});

		var ex = Assert.Throws<InvalidOperationException>(() => Assert.Single(config.Rules).CreateRule());
		Assert.Contains("missing an address", ex.Message);
	}

	[Fact]
	public void BlockTypeWithoutAddressBindsAsBlockRule()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "blocked@alias-domain.com",
			["MailForwarder:Rules:0:type"] = "block",
		});

		var rule = Assert.IsType<BlockRule>(Assert.Single(config.Rules).CreateRule());
		Assert.Equal("blocked@alias-domain.com", rule.AliasPattern);
	}

	[Fact]
	public void ExplicitForwardTypeBindsAsForwardRule()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
			["MailForwarder:Rules:0:address"] = "target@target-domain.com",
			["MailForwarder:Rules:0:type"] = "Forward",
		});

		Assert.IsType<ForwardRule>(Assert.Single(config.Rules).CreateRule());
	}

	[Theory]
	[InlineData("block")]
	[InlineData("Block")]
	[InlineData(" BLOCK ")]
	public void ExplicitBlockTypeBindsAsBlockRuleWhateverTheCase(string type)
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "blocked@alias-domain.com",
			["MailForwarder:Rules:0:address"] = "ignored@target-domain.com",
			["MailForwarder:Rules:0:type"] = type,
		});

		Assert.IsType<BlockRule>(Assert.Single(config.Rules).CreateRule());
	}

	[Fact]
	public void MixedRulesBindInOrder()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
			["MailForwarder:Rules:0:address"] = "target@target-domain.com",
			["MailForwarder:Rules:1:alias"] = "blocked@alias-domain.com",
			["MailForwarder:Rules:1:type"] = "block",
		});

		var rules = config.Rules.Select(r => r.CreateRule()).ToList();
		Assert.Collection(rules,
			r => Assert.IsType<ForwardRule>(r),
			r => Assert.IsType<BlockRule>(r));
	}

	[Fact]
	public void ForwardTypeWithoutAddressThrowsHelpfulError()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
			["MailForwarder:Rules:0:type"] = "forward",
		});

		var ex = Assert.Throws<InvalidOperationException>(() => config.Rules[0].CreateRule());
		Assert.Contains("missing an address", ex.Message);
	}

	[Fact]
	public void UnknownTypeThrowsHelpfulError()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:alias"] = "*@alias-domain.com",
			["MailForwarder:Rules:0:type"] = "redirect",
		});

		var ex = Assert.Throws<InvalidOperationException>(() => config.Rules[0].CreateRule());
		Assert.Contains("unknown type 'redirect'", ex.Message);
	}

	[Fact]
	public void MissingAliasThrowsHelpfulError()
	{
		var config = Bind(new()
		{
			["MailForwarder:Rules:0:address"] = "target@target-domain.com",
		});

		// The rule must still bind (not be silently dropped) so the missing alias is reported.
		var ruleConfig = Assert.Single(config.Rules);
		var ex = Assert.Throws<InvalidOperationException>(() => ruleConfig.CreateRule());
		Assert.Contains("missing an alias", ex.Message);
	}
}
