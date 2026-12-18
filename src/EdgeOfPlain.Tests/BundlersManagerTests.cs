using System;
using System.Collections.Generic;
using System.Globalization;
using EdgeOfPlain.Core;
using EdgeOfPlain.Core.Framework.Localization;
using Linguini.Shared.Types.Bundle;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class BundlersManagerTests : IDisposable
{
	public BundlersManagerTests() => BundlersManager.Reset();

	public void Dispose() => BundlersManager.Reset();

	[Fact]
	public void ResourcesAreNormalizedBeforeLookup()
	{
		BundlersManager.RegisterResource("EN_us", "hello = Hello");
		BundlersManager.LoadAll();

		Assert.True(BundlersManager.TryGetBundle("en-US", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void LoadAllIsIdempotent()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");

		BundlersManager.LoadAll();
		BundlersManager.LoadAll();

		Assert.True(BundlersManager.TryGetBundle("en", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void DuplicateMessageIdsDoNotFailTheWholeLoad()
	{
		BundlersManager.RegisterResource("en", "hello = First");
		BundlersManager.RegisterResource("en", "hello = Second\nbye = Bye");

		BundlersManager.LoadAll();

		Assert.True(BundlersManager.TryGetBundle("en", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
		Assert.True(bundle.HasMessage("bye"));
	}

	[Fact]
	public void RegistrationAfterLoadIsRejected()
	{
		BundlersManager.LoadAll();

		Assert.Throws<InvalidOperationException>(() => BundlersManager.RegisterResource("en", "hello = Hello"));
	}

	[Fact]
	public void MissingLanguageFallsBackToLanguageTrunkThenDefault()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.RegisterResource("zh-CN", "hello = 你好");

		BundlersManager.LoadAll();

		Assert.True(BundlersManager.TryGetBundle("zh-TW", out var bundle));
		Assert.True(bundle.HasMessage("hello"));
	}

	[Fact]
	public void MissingBundleThrowsOnlyWhenThereIsNoFallback()
	{
		BundlersManager.RegisterResource("zh-CN", "hello = 你好");
		BundlersManager.LoadAll();

		Assert.Throws<KeyNotFoundException>(() => BundlersManager.GetBundle("fr"));
	}

	[Fact]
	public void TermsAreResolvedInMessages()
	{
		BundlersManager.RegisterResource("en", "-game-title = Edge of Plain\n\ngame-title = { -game-title }");
		BundlersManager.LoadAll();

		Assert.Equal("Edge of Plain", BundlersManager.GetMessage("game-title"));
	}

	[Fact]
	public void MissingMessageFallsBackToItsId()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.LoadAll();

		Assert.Equal("missing-id", BundlersManager.GetMessage("missing-id"));
	}

	[Fact]
	public void GetMessageWithoutAnyLoadedBundleFallsBackToItsId()
	{
		Assert.Equal("hello", BundlersManager.GetMessage("hello"));
	}

	[Fact]
	public void MessageArgumentsAreFormatted()
	{
		BundlersManager.RegisterResource("en", "greeting = Hello, { $name }!");
		BundlersManager.LoadAll();

		Assert.Equal("Hello, World!", BundlersManager.GetMessage("greeting", ("name", "World")));
	}

	[Fact]
	public void NumericArgumentsUseInvariantFormatting()
	{
		BundlersManager.RegisterResource("en", "score = Score: { $score }");
		BundlersManager.LoadAll();

		Assert.Equal("Score: 42", BundlersManager.GetMessage("score", ("score", 42)));
	}

	[Fact]
	public void MultipleArgumentsAreFormattedTogether()
	{
		BundlersManager.RegisterResource("en", "both = { $a } and { $b }");
		BundlersManager.LoadAll();

		Assert.Equal("left and right", BundlersManager.GetMessage("both", ("a", "left"), ("b", "right")));
	}

	[Fact]
	public void DictionaryArgumentsAreUsed()
	{
		BundlersManager.RegisterResource("en", "greeting = Hello, { $name }!");
		BundlersManager.LoadAll();

		var arguments = new Dictionary<string, object?> { ["name"] = "World" };

		Assert.Equal("Hello, World!", BundlersManager.GetMessage("greeting", arguments));
	}

	[Fact]
	public void FluentTypeArgumentsPassThroughUnchanged()
	{
		BundlersManager.RegisterResource("en", "value = { $value }");
		BundlersManager.LoadAll();

		IFluentType value = (FluentNumber)42d;

		Assert.Equal("42", BundlersManager.GetMessage("value", ("value", value)));
	}

	[Fact]
	public void MissingRegionFallsBackToItsLanguage()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.LoadAll();

		Assert.True(BundlersManager.TryGetBundle("en-US", out _));
		Assert.True(BundlersManager.TryGetBundle(new CultureInfo("en-GB"), out _));
		Assert.Equal("en", BundlersManager.ResolveLanguage("en-US"));
	}

	[Fact]
	public void RegionSpecificBundleWinsOverItsLanguage()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.RegisterResource("en-GB", "hello = Hello from Britain");
		BundlersManager.LoadAll();

		Assert.Equal("en-gb", BundlersManager.ResolveLanguage(new CultureInfo("en-GB")));
		Assert.Equal("en", BundlersManager.ResolveLanguage(new CultureInfo("en-US")));
	}

	[Fact]
	public void ScriptRegionWalksUpTheCultureChain()
	{
		BundlersManager.RegisterResource("zh-Hans", "hello = 你好");
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.LoadAll();

		Assert.Equal("zh-hans", BundlersManager.ResolveLanguage(new CultureInfo("zh-Hans-CN")));
	}

	[Fact]
	public void ResolveLanguageFallsBackToTheDefaultLanguage()
	{
		BundlersManager.RegisterResource("en", "hello = Hello");
		BundlersManager.LoadAll();

		Assert.Equal("en", BundlersManager.ResolveLanguage("fr-FR"));
	}

	[Fact]
	public void SetLanguageFollowsRegionFallback()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.RegisterResource("en", "hello = Hello");
			BundlersManager.LoadAll();

			BundlersManager.SetLanguage(new CultureInfo("en-GB"));

			Assert.Equal("en-GB", Globals.Language.Name);
			Assert.Equal("Hello", BundlersManager.GetMessage("hello"));
		}
		finally
		{
			Globals.Language = previous;
		}
	}

	[Fact]
	public void SetLanguageParsesTheCultureName()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.SetLanguage("EN_us");

			Assert.Equal("en-US", Globals.Language.Name);
		}
		finally
		{
			Globals.Language = previous;
		}
	}

	[Fact]
	public void EmbeddedCoreMessagesAreAvailableBeforeBundlesAreLoaded()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.SetLanguage("en");
			Assert.False(BundlersManager.TryGetBundle("en", out _));
			Assert.Equal("Edge of Plain", BundlersManager.GetMessage("game-title"));
			Assert.Equal("Mod \"a\" depends on \"b\", which was not loaded.",
				BundlersManager.GetMessage("error-mod-dependency-not-loaded",
					("mod", "a"), ("dependency", "b")));

			BundlersManager.SetLanguage("zh-CN");
			Assert.Equal("平原边缘", BundlersManager.GetMessage("game-title"));
			Assert.Equal("模组 \"a\" 依赖 \"b\"，但该依赖尚未加载。",
				BundlersManager.GetMessage("error-mod-dependency-not-loaded",
					("mod", "a"), ("dependency", "b")));
		}
		finally
		{
			Globals.Language = previous;
		}
	}

	[Fact]
	public void LoadedBundleOverridesEmbeddedCoreMessages()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.SetLanguage("en");
			BundlersManager.RegisterResource("en",
				"error-mod-content-empty = Custom core message");
			BundlersManager.LoadAll();

			Assert.Equal("Custom core message",
				BundlersManager.GetMessage("error-mod-content-empty"));
		}
		finally
		{
			Globals.Language = previous;
		}
	}

	[Fact]
	public void MissingMessageInLoadedBundleFallsBackToEmbeddedCoreMessages()
	{
		var previous = Globals.Language;

		try
		{
			BundlersManager.SetLanguage("en");
			BundlersManager.RegisterResource("en", "hello = Hello");
			BundlersManager.LoadAll();

			Assert.Equal("The file does not describe any content.",
				BundlersManager.GetMessage("error-mod-content-empty"));

			BundlersManager.SetLanguage("zh-CN");
			Assert.Equal("该文件没有描述任何内容。",
				BundlersManager.GetMessage("error-mod-content-empty"));
		}
		finally
		{
			Globals.Language = previous;
		}
	}
}
