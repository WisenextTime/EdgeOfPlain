using System;
using System.Collections.Generic;
using System.IO;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Client.Resource.Textures;
using EdgeOfPlain.Core.Framework.Resources;
using EdgeOfPlain.Core.Mods.Loading;
using Xunit;
using Zio;
using Zio.FileSystems;

namespace EdgeOfPlain.Client.Tests;

public sealed class ClientAssetsManagerTests : IDisposable
{
	private readonly TempDirectory _root = new();
	private readonly EngineSession _session;
	private readonly ClientAssetCatalog _catalog;
	private int _loadCount;

	private sealed record ProbeAsset(string Text);

	private sealed class DisposableAsset : IDisposable
	{
		public bool IsDisposed { get; private set; }

		public void Dispose() => IsDisposed = true;
	}

	public sealed record NullAsset;

	public ClientAssetsManagerTests()
	{
		_session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = Mount(_root.Path),
			DataDirectory = Path.Combine(_root.Path, "data"),
			ModDirectory = Path.Combine(_root.Path, "mods"),
			BaseNamespace = "probe",
			PrimaryModId = null,
			LoadModPackages = false,
			SealAssets = false,
		});
		_catalog = new ClientAssetCatalog(_session.Assets);
	}

	public void Dispose()
	{
		_catalog.Dispose();
		_session.Dispose();
		_root.Dispose();
	}

	[Fact]
	public void GetLoadsOnceAndCachesTheResult()
	{
		_root.Write("probe.txt", "hello");
		_session.Assets.Register(new ResourceOperator<ProbeAsset>(stream =>
		{
			_loadCount++;
			using var reader = new StreamReader(stream);
			return new ProbeAsset(reader.ReadToEnd());
		}));

		var first = _catalog.Get<ProbeAsset>("/assets/probe/probe.txt");
		var second = _catalog.Get<ProbeAsset>("/assets/probe/probe.txt");

		Assert.Same(first, second);
		Assert.Equal("hello", first.Text);
		Assert.Equal(1, _loadCount);
	}

	[Fact]
	public void TryGetReportsWhetherAnAssetIsLoaded()
	{
		_root.Write("probe.txt", "hello");
		_session.Assets.Register(
			new ResourceOperator<ProbeAsset>(stream => new ProbeAsset(new StreamReader(stream).ReadToEnd())));

		Assert.False(_catalog.TryGet<ProbeAsset>("/assets/probe/probe.txt", out _));

		_catalog.Get<ProbeAsset>("/assets/probe/probe.txt");

		Assert.True(_catalog.TryGet<ProbeAsset>("/assets/probe/probe.txt", out var asset));
		Assert.Equal("hello", asset.Text);
	}

	[Fact]
	public void GetAllReturnsOnlyTheRequestedType()
	{
		_session.Assets.Register(new ResourceOperator<ProbeAsset>(_ => new ProbeAsset("default")));
		_root.Write("a.txt", "a");
		_root.Write("b.txt", "b");

		_catalog.Get<ProbeAsset>("/assets/probe/a.txt");
		_catalog.Get<ProbeAsset>("/assets/probe/b.txt");

		Assert.Equal(2, _catalog.GetAll<ProbeAsset>().Count);
	}

	[Fact]
	public void GetThrowsWhenNoOperatorIsRegistered()
	{
		Assert.Throws<KeyNotFoundException>(() => _catalog.Get<TextureData>("/assets/probe/missing#main"));
	}

	[Fact]
	public void GetRejectsBlankKeys()
	{
		Assert.Throws<ArgumentException>(() => _catalog.Get<ProbeAsset>(""));
		Assert.Throws<ArgumentException>(() => _catalog.TryGet<ProbeAsset>("", out _));
	}

	[Fact]
	public void GetRejectsNullLoadedAssets()
	{
		_root.Write("null.txt", "x");
		_session.Assets.Register(new ResourceOperator<NullAsset>(_ => null!));

		Assert.Throws<InvalidOperationException>(() => _catalog.Get<NullAsset>("/assets/probe/null.txt"));
	}

	[Fact]
	public void DisposeDisposesStoredResourcesAndClearsTheStore()
	{
		_root.Write("disposable.txt", "x");
		_session.Assets.Register(new ResourceOperator<DisposableAsset>(_ => new DisposableAsset()));

		var asset = _catalog.Get<DisposableAsset>("/assets/probe/disposable.txt");

		_catalog.Dispose();

		Assert.True(asset.IsDisposed);
		Assert.Empty(_catalog.GetAll<DisposableAsset>());
	}

	private static IFileSystem Mount(string directory)
	{
		var physical = new PhysicalFileSystem();
		return physical.GetOrCreateSubFileSystem(physical.ConvertPathFromInternal(Path.GetFullPath(directory)));
	}
}