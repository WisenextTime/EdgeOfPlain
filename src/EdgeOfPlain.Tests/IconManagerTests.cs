using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Resources;
using Xunit;
using Zio;

namespace EdgeOfPlain.Tests;

public sealed class IconManagerTests
{
	private const string IconPath = "/assets/base/Textures/Icons/emoji";
	private const string IconAtlasPath = "/base/Textures/Icons/emoji.atlas";

	private static void EnsureAtlasOperator()
	{
		if (!AssetsManager.IsRegistered<TextureAtlas>())
			AssetsManager.RegisterResourceOperator(TextureAtlasOperatorBuilder.Build);
	}

	private static void MountAtlas(GameIoScope io, string atlasText)
		=> io.Assets.AddText(IconAtlasPath, atlasText);

	[Fact]
	public void IconsAreOnlyAvailableAfterSeal()
	{
		using var io = new GameIoScope();
		EnsureAtlasOperator();
		MountAtlas(io, TestIcons.AtlasText);
		IconManager.Reset();

		try
		{
			IconManager.Register(new UPath(IconPath));

			Assert.False(IconManager.TryGetIcon("heart", out _));

			IconManager.Seal();

			Assert.True(IconManager.TryGetIcon("heart", out var heart));
			Assert.True(IconManager.TryGetIcon("smile", out _));
			Assert.Equal(new UPath(IconPath + "#heart"), heart);
		}
		finally
		{
			IconManager.Reset();
		}
	}

	[Fact]
	public void RegisterAfterSealThrows()
	{
		using var io = new GameIoScope();
		EnsureAtlasOperator();
		MountAtlas(io, TestIcons.AtlasText);
		IconManager.Reset();

		try
		{
			IconManager.Seal();

			Assert.Throws<InvalidOperationException>(() => IconManager.Register(new UPath(IconPath)));
		}
		finally
		{
			IconManager.Reset();
		}
	}

	[Fact]
	public void ResetReopensRegistration()
	{
		using var io = new GameIoScope();
		EnsureAtlasOperator();
		MountAtlas(io, TestIcons.AtlasText);
		IconManager.Reset();

		try
		{
			IconManager.Seal();
			IconManager.Reset();

			IconManager.Register(new UPath(IconPath));
			IconManager.Seal();

			Assert.True(IconManager.TryGetIcon("heart", out _));
		}
		finally
		{
			IconManager.Reset();
		}
	}

	[Fact]
	public void SpritesThatAreNotTwelveByTwelveAreIgnored()
	{
		const string atlas = """
			[[sprite]]
			id = "tiny"
			x = 0
			y = 0
			width = 12
			height = 12

			[[sprite]]
			id = "big"
			x = 12
			y = 0
			width = 16
			height = 16
			""";

		using var io = new GameIoScope();
		EnsureAtlasOperator();
		MountAtlas(io, atlas);
		IconManager.Reset();

		try
		{
			IconManager.Register(new UPath(IconPath));
			IconManager.Seal();

			Assert.True(IconManager.TryGetIcon("tiny", out _));
			Assert.False(IconManager.TryGetIcon("big", out _));
		}
		finally
		{
			IconManager.Reset();
		}
	}

	[Fact]
	public void UnknownIconsAreNotResolved()
	{
		IconManager.Reset();

		try
		{
			IconManager.Seal();

			Assert.False(IconManager.TryGetIcon("missing", out _));
			Assert.Throws<KeyNotFoundException>(() => IconManager.GetIcon("missing"));
		}
		finally
		{
			IconManager.Reset();
		}
	}
}
