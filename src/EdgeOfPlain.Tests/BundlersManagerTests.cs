using System;
using System.Collections.Generic;
using System.Globalization;
using EdgeOfPlain.Core.Framework.Localization;
using Linguini.Shared.Types.Bundle;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class BundlersManagerTests
{
	private readonly LocalizationStore _loc = new();

	[Fact]
	public void ResourcesAreNormalizedBeforeLookup()
	{
		_loc.RegisterResource("EN_us", "hello = Hello");
		_loc.LoadAll();

		Assert.True(_loc.TryGetBundle("en-US", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void LoadAllIsIdempotent()
	{
		_loc.RegisterResource("en", "hello = Hello");

		_loc.LoadAll();
		_loc.LoadAll();

		Assert.True(_loc.TryGetBundle("en", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void DuplicateMessageIdsDoNotFailTheWholeLoad()
	{
		_loc.RegisterResource("en", "hello = First");
		_loc.RegisterResource("en", "hello = Second\nbye = Bye");

		_loc.LoadAll();

		Assert.True(_loc.TryGetBundle("en", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
		Assert.True(bundle.HasMessage("bye"));
	}

	[Fact]
	public void RegistrationAfterLoadIsRejected()
	{
		_loc.LoadAll();

		Assert.Throws<InvalidOperationException>(() => _loc.RegisterResource("en", "hello = Hello"));
	}

	[Fact]
	public void MissingLanguageFallsBackToLanguageTrunkThenDefault()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.RegisterResource("zh-CN", "hello = 你好");

		_loc.LoadAll();

		Assert.True(_loc.TryGetBundle("zh-TW", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void MissingBundleThrowsOnlyWhenThereIsNoFallback()
	{
		_loc.RegisterResource("zh-CN", "hello = 你好");
		_loc.LoadAll();

		Assert.Throws<KeyNotFoundException>(() => _loc.GetBundle("fr"));
	}

	[Fact]
	public void TermsAreResolvedInMessages()
	{
		_loc.RegisterResource("en", "-game-title = Edge of Plain\n\ngame-title = { -game-title }");
		_loc.LoadAll();

		Assert.Equal("Edge of Plain", _loc.GetMessage("game-title"));
	}

	[Fact]
	public void MissingMessageFallsBackToItsId()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		Assert.Equal("missing-id", _loc.GetMessage("missing-id"));
	}

	[Fact]
	public void GetMessageWithoutAnyLoadedBundleFallsBackToItsId()
	{
		Assert.Equal("hello", _loc.GetMessage("hello"));
	}

	[Fact]
	public void MessageArgumentsAreFormatted()
	{
		_loc.RegisterResource("en", "greeting = Hello, { $name }!");
		_loc.LoadAll();

		Assert.Equal("Hello, World!", _loc.GetMessage("greeting", ("name", "World")));
	}

	[Fact]
	public void NumericArgumentsUseInvariantFormatting()
	{
		_loc.RegisterResource("en", "score = Score: { $score }");
		_loc.LoadAll();

		Assert.Equal("Score: 42", _loc.GetMessage("score", ("score", 42)));
	}

	[Fact]
	public void MultipleArgumentsAreFormattedTogether()
	{
		_loc.RegisterResource("en", "both = { $a } and { $b }");
		_loc.LoadAll();

		Assert.Equal("left and right", _loc.GetMessage("both", ("a", "left"), ("b", "right")));
	}

	[Fact]
	public void DictionaryArgumentsAreUsed()
	{
		_loc.RegisterResource("en", "greeting = Hello, { $name }!");
		_loc.LoadAll();

		var arguments = new Dictionary<string, object?> { ["name"] = "World" };

		Assert.Equal("Hello, World!", _loc.GetMessage("greeting", arguments));
	}

	[Fact]
	public void FluentTypeArgumentsPassThroughUnchanged()
	{
		_loc.RegisterResource("en", "value = { $value }");
		_loc.LoadAll();

		IFluentType value = (FluentNumber)42d;

		Assert.Equal("42", _loc.GetMessage("value", ("value", value)));
	}

	[Fact]
	public void MissingRegionFallsBackToItsLanguage()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		Assert.True(_loc.TryGetBundle("en-US", out _));
		Assert.True(_loc.TryGetBundle(new CultureInfo("en-GB"), out _));
		Assert.Equal("en", _loc.ResolveLanguage("en-US"));
	}

	[Fact]
	public void RegionSpecificBundleWinsOverItsLanguage()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.RegisterResource("en-GB", "hello = Hello from Britain");
		_loc.LoadAll();

		Assert.Equal("en-gb", _loc.ResolveLanguage(new CultureInfo("en-GB")));
		Assert.Equal("en", _loc.ResolveLanguage(new CultureInfo("en-US")));
	}

	[Fact]
	public void ScriptRegionWalksUpTheCultureChain()
	{
		_loc.RegisterResource("zh-Hans", "hello = 你好");
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		Assert.Equal("zh-hans", _loc.ResolveLanguage(new CultureInfo("zh-Hans-CN")));
	}

	[Fact]
	public void ResolveLanguageFallsBackToTheDefaultLanguage()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		Assert.Equal("en", _loc.ResolveLanguage("fr-FR"));
	}

	[Fact]
	public void SetLanguageFollowsRegionFallback()
	{
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		_loc.SetLanguage(new CultureInfo("en-GB"));

		Assert.Equal("en-GB", _loc.Language.Name);
		Assert.Equal("Hello", _loc.GetMessage("hello"));
	}

	[Fact]
	public void SetLanguageParsesTheCultureName()
	{
		_loc.SetLanguage("EN_us");

		Assert.Equal("en-US", _loc.Language.Name);
	}

	[Fact]
	public void EmbeddedCoreMessagesAreAvailableBeforeBundlesAreLoaded()
	{
		_loc.SetLanguage("en");
		Assert.False(_loc.TryGetBundle("en", out _));
		Assert.Equal("Trigger definitions are invalid:", _loc.GetMessage("error-trigger-invalid-definition"));
		Assert.Equal("game-title", _loc.GetMessage("game-title"));
		Assert.Equal("Mod \"a\" depends on \"b\", which was not loaded.",
			_loc.GetMessage("error-mod-dependency-not-loaded",
				("mod", "a"), ("dependency", "b")));

		_loc.SetLanguage("zh-CN");
		Assert.Equal("Trigger 定义无效:", _loc.GetMessage("error-trigger-invalid-definition"));
		Assert.Equal("game-title", _loc.GetMessage("game-title"));
		Assert.Equal("模组 \"a\" 依赖 \"b\"，但该依赖尚未加载。",
			_loc.GetMessage("error-mod-dependency-not-loaded",
				("mod", "a"), ("dependency", "b")));
	}

	[Fact]
	public void LoadedBundleOverridesEmbeddedCoreMessages()
	{
		_loc.SetLanguage("en");
		_loc.RegisterResource("en",
			"error-mod-content-empty = Custom core message");
		_loc.LoadAll();

		Assert.Equal("Custom core message",
			_loc.GetMessage("error-mod-content-empty"));
	}

	[Fact]
	public void MissingMessageInLoadedBundleFallsBackToEmbeddedCoreMessages()
	{
		_loc.SetLanguage("en");
		_loc.RegisterResource("en", "hello = Hello");
		_loc.LoadAll();

		Assert.Equal("The file does not describe any content.",
			_loc.GetMessage("error-mod-content-empty"));

		_loc.SetLanguage("zh-CN");
		Assert.Equal("该文件没有描述任何内容。",
			_loc.GetMessage("error-mod-content-empty"));
	}
}
