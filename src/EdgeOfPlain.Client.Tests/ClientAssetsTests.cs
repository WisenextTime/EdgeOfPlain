using System.Collections.Generic;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;

namespace EdgeOfPlain.Client.Tests;

public sealed class ClientAssetsTests
{
	[Fact]
	public void BootstrapContainsPreloadFonts()
	{
		Assert.True(ClientAssets.Bootstrap.DirectoryExists(new UPath("/Preload/Fonts")));
		Assert.True(ClientAssets.Bootstrap.FileExists(new UPath("/Preload/Fonts/zpix.ttf")));
		Assert.False(ClientAssets.Bootstrap.FileExists(new UPath("/Preload/Fonts/zpix.ttf.import")));
		Assert.False(ClientAssets.Bootstrap.FileExists(new UPath("/UI/mainMenu.ui.xml")));
		Assert.False(ClientAssets.Bootstrap.FileExists(new UPath("/Bundlers/en.ftl")));
	}

	[Fact]
	public void ResourcesContainThemesMarkupUiTexturesAndLocalization()
	{
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/Themes/default.toml")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/UI/mainMenu.ui.xml")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/UI/singleMenu.ui.xml")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/Textures/Ui/normal.png")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/Textures/Ui/mapPreviewDefault.png")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/Bundlers/en.ftl")));
		Assert.True(ClientAssets.Resources.FileExists(new UPath("/Bundlers/zh-CN.ftl")));
		Assert.False(ClientAssets.Resources.DirectoryExists(new UPath("/Preload")));
		Assert.False(ClientAssets.Resources.DirectoryExists(new UPath("/Contents")));
	}

	[Fact]
	public void ClientNamespaceMountsIndependentlyWithoutAffectingModChecksum()
	{
		using var clientSession = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			AdditionalNamespaces = new Dictionary<string, IFileSystem>
			{
				[ClientAssets.Namespace] = ClientAssets.Resources,
			},
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			Language = "en",
		});

		using var headlessSession = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
			Language = "en",
		});

		Assert.True(clientSession.Files.Root.FileExists(new UPath("/assets/client/UI/mainMenu.ui.xml")));
		Assert.False(clientSession.Files.Root.FileExists(new UPath("/assets/base/UI/mainMenu.ui.xml")));
		Assert.Equal("Edge of Plain", clientSession.Content.Localization.GetMessage("game-title"));
		Assert.Equal("Single Player", clientSession.Content.Localization.GetMessage("single"));
		Assert.Equal(headlessSession.ModChecksum, clientSession.ModChecksum);
	}
}
