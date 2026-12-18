using System;
using System.Drawing;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Serialization;
using Tomlyn;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class NineSliceSerializerTests
{
	static NineSliceSerializerTests()
	{
		TomlynUtils.RegisterConverter(new NineSliceSerializer());
	}

	private static TomlSerializerOptions Options => TomlynUtils.Options;

	public sealed class Wrapper
	{
		public NineSlice Slice { get; set; }

		public int After { get; set; }
	}

	[Fact]
	public void ReadsIntegerArrayAsEightValueNineSlice()
	{
		var wrapper = TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16, 16]",
			Options)!;

		Assert.Equal(new Rectangle(0, 0, 64, 64), wrapper.Slice.Source);
		Assert.Equal(16, wrapper.Slice.Left);
		Assert.Equal(16, wrapper.Slice.Top);
		Assert.Equal(16, wrapper.Slice.Right);
		Assert.Equal(16, wrapper.Slice.Bottom);
		Assert.Equal(NineSliceMode.Stretch, wrapper.Slice.Mode);
	}

	[Fact]
	public void ReadsFloatArrayAsEightValueNineSlice()
	{
		var wrapper = TomlSerializer.Deserialize<Wrapper>(
			"slice = [0.0, 0.0, 64.0, 64.0, 16.0, 16.0, 16.0, 16.0]",
			Options)!;

		Assert.Equal(new Rectangle(0, 0, 64, 64), wrapper.Slice.Source);
		Assert.Equal(16, wrapper.Slice.Left);
		Assert.Equal(NineSliceMode.Stretch, wrapper.Slice.Mode);
	}

	[Fact]
	public void ReadsOptionalModeItem()
	{
		var wrapper = TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16, 16, 1]",
			Options)!;

		Assert.Equal(NineSliceMode.Tile, wrapper.Slice.Mode);
	}

	[Fact]
	public void ContinuesReadingAfterArray()
	{
		var wrapper = TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16, 16]\nafter = 7",
			Options)!;

		Assert.Equal(NineSliceMode.Stretch, wrapper.Slice.Mode);
		Assert.Equal(7, wrapper.After);
	}

	[Fact]
	public void RoundTripsTileMode()
	{
		var original = new Wrapper
		{
			Slice = new NineSlice(new Rectangle(8, 4, 64, 32), 12, 8, 12, 8, NineSliceMode.Tile),
		};

		var toml = TomlSerializer.Serialize(original, Options);
		var restored = TomlSerializer.Deserialize<Wrapper>(toml, Options)!;

		Assert.Equal(original.Slice, restored.Slice);
	}

	[Fact]
	public void RejectsWrongItemCount()
	{
		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16]",
			Options));

		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16, 16, 1, 2]",
			Options));
	}

	[Fact]
	public void RejectsFractionalSource()
	{
		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0.5, 0, 64, 64, 16, 16, 16, 16]",
			Options));
	}

	[Fact]
	public void RejectsNonPositiveSourceSize()
	{
		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 0, 64, 16, 16, 16, 16]",
			Options));

		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, -1, 16, 16, 16, 16]",
			Options));
	}

	[Fact]
	public void RejectsInvalidMode()
	{
		Assert.ThrowsAny<Exception>(() => TomlSerializer.Deserialize<Wrapper>(
			"slice = [0, 0, 64, 64, 16, 16, 16, 16, 2]",
			Options));
	}
}