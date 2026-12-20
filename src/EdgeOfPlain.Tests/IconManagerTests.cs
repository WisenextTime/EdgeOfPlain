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

	private static void MountAtlas(GameIoScope io, string atlasText)
		=> io.Assets.AddText(IconAtlasPath, atlasText);

	[Fact]
	public void IconsAreOnlyAvailableAfterSeal()
	{
		using var io = new GameIoScope();
		io.Reader.Register(TextureAtlasOperatorBuilder.Build);
		MountAtlas(io, TestIcons.AtlasText);
		var icons = new IconCatalog();

		icons.Register(new UPath(IconPath), io.Reader);

		Assert.False(icons.TryGetIcon("heart", out _));

		icons.Seal();

		Assert.True(icons.TryGetIcon("heart", out var heart));
		Assert.True(icons.TryGetIcon("smile", out _));
		Assert.Equal(new UPath(IconPath + "#heart"), heart);
	}

	[Fact]
	public void RegisterAfterSealThrows()
	{
		using var io = new GameIoScope();
		io.Reader.Register(TextureAtlasOperatorBuilder.Build);
		MountAtlas(io, TestIcons.AtlasText);
		var icons = new IconCatalog();

		icons.Seal();

		Assert.Throws<InvalidOperationException>(() => icons.Register(new UPath(IconPath), io.Reader));
	}

	[Fact]
	public void SeparateCatalogsAreIsolated()
	{
		using var io = new GameIoScope();
		io.Reader.Register(TextureAtlasOperatorBuilder.Build);
		MountAtlas(io, TestIcons.AtlasText);

		var first = new IconCatalog();
		first.Seal();

		var second = new IconCatalog();
		second.Register(new UPath(IconPath), io.Reader);
		second.Seal();

		Assert.False(first.TryGetIcon("heart", out _));
		Assert.True(second.TryGetIcon("heart", out _));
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
		io.Reader.Register(TextureAtlasOperatorBuilder.Build);
		MountAtlas(io, atlas);
		var icons = new IconCatalog();

		icons.Register(new UPath(IconPath), io.Reader);
		icons.Seal();

		Assert.True(icons.TryGetIcon("tiny", out _));
		Assert.False(icons.TryGetIcon("big", out _));
	}

	[Fact]
	public void UnknownIconsAreNotResolved()
	{
		var icons = new IconCatalog();
		icons.Seal();

		Assert.False(icons.TryGetIcon("missing", out _));
		Assert.Throws<KeyNotFoundException>(() => icons.GetIcon("missing"));
	}
}
