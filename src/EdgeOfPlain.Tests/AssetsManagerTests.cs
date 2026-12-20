using System;
using System.IO;
using System.Threading.Tasks;
using EdgeOfPlain.Core.Framework.Resources;
using Xunit;

namespace EdgeOfPlain.Tests;

internal sealed record TextProbe(string Text);

internal sealed record OtherTextProbe(string Text);

public sealed class AssetsManagerTests
{
	[Fact]
	public void RegisterResourceOperator_ReportsRegistrationAndRejectsDuplicates()
	{
		using var scope = new GameIoScope();
		var assets = scope.Reader;
		var resourceOperator = new ResourceOperator<TextProbe>(_ => new TextProbe("x"));

		assets.Register(resourceOperator);

		Assert.True(assets.IsRegistered<TextProbe>());
		Assert.False(assets.IsRegistered<OtherTextProbe>());
		Assert.Contains(typeof(TextProbe), assets.RegisteredTypes);
		Assert.Throws<ArgumentException>(() => assets.Register(resourceOperator));
		Assert.Throws<ArgumentNullException>(() => assets.Register<TextProbe>(null!));
	}

	[Fact]
	public void UnregisterResourceOperator_RemovesRegistration()
	{
		using var scope = new GameIoScope();
		var assets = scope.Reader;
		assets.Register(new ResourceOperator<TextProbe>(_ => new TextProbe("x")));

		Assert.True(assets.Unregister<TextProbe>());
		Assert.False(assets.Unregister<TextProbe>());
		Assert.False(assets.IsRegistered<TextProbe>());
		Assert.Empty(assets.RegisteredTypes);
	}

	[Fact]
	public void Clear_RemovesEveryRegisteredOperator()
	{
		using var scope = new GameIoScope();
		var assets = scope.Reader;
		assets.Register(new ResourceOperator<TextProbe>(_ => new TextProbe("x")));
		assets.Register(new ResourceOperator<OtherTextProbe>(_ => new OtherTextProbe("y")));
		Assert.Equal(2, assets.RegisteredTypes.Count);

		assets.Clear();

		Assert.Empty(assets.RegisteredTypes);
		Assert.False(assets.IsRegistered<TextProbe>());
		Assert.False(assets.IsRegistered<OtherTextProbe>());
	}

	[Fact]
	public void LoadResource_UsesRegisteredLoader()
	{
		using var scope = new GameIoScope();
		scope.Assets.AddText("/probe.txt", "payload");
		scope.Reader.Register(new ResourceOperator<TextProbe>(stream => new TextProbe(Read(stream))));

		Assert.Equal("payload", scope.Reader.Load<TextProbe>(scope["probe.txt"]).Text);
	}

	[Fact]
	public void LoadResource_WithoutOperator_Throws()
	{
		using var scope = new GameIoScope();

		var exception = Assert.Throws<InvalidOperationException>(() => scope.Reader.Load<TextProbe>("/assets/a.txt"));

		Assert.Contains("no resource operator", exception.Message);
	}

	[Fact]
	public void LoadResource_MissingFile_ThrowsFileNotFound()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(stream => new TextProbe(Read(stream))));

		Assert.ThrowsAny<IOException>(() => scope.Reader.Load<TextProbe>(scope["missing.txt"]));
	}

	[Fact]
	public async Task LoadResourceAsync_PrefersAsyncLoader()
	{
		using var scope = new GameIoScope();
		scope.Assets.AddText("/probe.txt", "payload");
		scope.Reader.Register(new ResourceOperator<TextProbe>(
			stream => new TextProbe("sync"),
			asyncLoader: (stream, cancellationToken) => new ValueTask<TextProbe>(new TextProbe("async"))));

		Assert.Equal("async", (await scope.Reader.LoadAsync<TextProbe>(
			scope["probe.txt"], TestContext.Current.CancellationToken)).Text);
	}

	[Fact]
	public async Task LoadResourceAsync_FallsBackToSynchronousLoader()
	{
		using var scope = new GameIoScope();
		scope.Assets.AddText("/probe.txt", "payload");
		scope.Reader.Register(new ResourceOperator<TextProbe>(stream => new TextProbe("sync")));

		Assert.Equal("sync", (await scope.Reader.LoadAsync<TextProbe>(
			scope["probe.txt"], TestContext.Current.CancellationToken)).Text);
	}

	[Fact]
	public void SaveResource_UsesRegisteredSaver()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(
			stream => new TextProbe(Read(stream)),
			(stream, probe) => Write(stream, probe.Text)));

		scope.Reader.Save(new TextProbe("saved"), scope["out.txt"]);

		Assert.Equal("saved", TestPath.ReadAllText(scope.Root, scope["out.txt"]));
	}

	[Fact]
	public void SaveResource_WithoutSaver_ThrowsNotSupported()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(stream => new TextProbe("x")));

		var exception =
			Assert.Throws<NotSupportedException>(() => scope.Reader.Save(new TextProbe("x"), scope["out.txt"]));

		Assert.Contains("does not support saving", exception.Message);
		Assert.False(scope.Root.FileExists(scope["out.txt"]));
	}

	[Fact]
	public async Task SaveResourceAsync_UsesAsyncSaver()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(
			stream => new TextProbe(Read(stream)),
			asyncSaver: (stream, probe, cancellationToken) =>
			{
				Write(stream, probe.Text + "!");
				return ValueTask.CompletedTask;
			}));

		await scope.Reader.SaveAsync(
			new TextProbe("async"), scope["out.txt"], TestContext.Current.CancellationToken);

		Assert.Equal("async!", TestPath.ReadAllText(scope.Root, scope["out.txt"]));
	}

	[Fact]
	public async Task SaveResourceAsync_FallsBackToSynchronousSaver()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(
			stream => new TextProbe(Read(stream)),
			(stream, probe) => Write(stream, probe.Text)));

		await scope.Reader.SaveAsync(
			new TextProbe("sync-save"), scope["out.txt"], TestContext.Current.CancellationToken);

		Assert.Equal("sync-save", TestPath.ReadAllText(scope.Root, scope["out.txt"]));
	}

	[Fact]
	public async Task SaveResourceAsync_WithoutAnySaver_ThrowsNotSupported()
	{
		using var scope = new GameIoScope();
		scope.Reader.Register(new ResourceOperator<TextProbe>(stream => new TextProbe("x")));

		await Assert.ThrowsAsync<NotSupportedException>(async () => await scope.Reader.SaveAsync(
			new TextProbe("x"), scope["out.txt"], TestContext.Current.CancellationToken));
		Assert.False(scope.Root.FileExists(scope["out.txt"]));
	}

	private static string Read(Stream stream)
	{
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}

	private static void Write(Stream stream, string text)
	{
		using var writer = new StreamWriter(stream);
		writer.Write(text);
	}
}