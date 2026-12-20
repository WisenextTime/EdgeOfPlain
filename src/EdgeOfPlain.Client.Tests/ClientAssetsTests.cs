using EdgeOfPlain.Client.Resource;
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
	}

	[Fact]
	public void UiOverlayContainsThemesMarkupAndUiTextures()
	{
		Assert.True(ClientAssets.UiOverlay.FileExists(new UPath("/Themes/default.toml")));
		Assert.True(ClientAssets.UiOverlay.FileExists(new UPath("/UI/mainMenu.ui.xml")));
		Assert.True(ClientAssets.UiOverlay.FileExists(new UPath("/Textures/Ui/normal.png")));
		Assert.False(ClientAssets.UiOverlay.DirectoryExists(new UPath("/Preload")));
	}

	[Fact]
	public void CombinedBaseAssetsExposeBothGameplayAndUiAssets()
	{
		using var combined = ClientAssets.CreateBaseAssets();
		Assert.True(combined.FileExists(new UPath("/Contents/Tilesets/testTile.toml")));
		Assert.True(combined.FileExists(new UPath("/UI/mainMenu.ui.xml")));
		Assert.True(combined.FileExists(new UPath("/Themes/default.toml")));
	}
}
