using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Localizations;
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
}
