using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Framework.Serialization;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class Vector2DConverterTests
{
	private sealed class Holder
	{
		[JsonConverter(typeof(Vector2DConverter))]
		public Vector2d Position { get; set; }
	}

	private sealed class PointsHolder
	{
		public Vector2d[] Points { get; set; } = [];
	}

	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
	};

	private static readonly JsonSerializerOptions _converterOptions = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		Converters = { new Vector2DConverter() },
	};

	[Fact]
	public void ReadsIntegerAndDecimalComponents()
	{
		var holder = JsonSerializer.Deserialize<Holder>("""{ "position": [1.5, -2] }""", _options)!;

		Assert.Equal(new Vector2d((Fixed64)1.5, (Fixed64)(-2)), holder.Position);
	}

	[Fact]
	public void RoundTripsThroughJson()
	{
		var original = new Holder
		{
			Position = new Vector2d((Fixed64)3, (Fixed64)4.25),
		};

		var json = JsonSerializer.Serialize(original, _options);
		var restored = JsonSerializer.Deserialize<Holder>(json, _options)!;

		Assert.Contains("\"position\":[", json);
		Assert.Equal(original.Position, restored.Position);
	}

	[Theory]
	[InlineData("""{ "position": 5 }""")]
	[InlineData("""{ "position": [1] }""")]
	[InlineData("""{ "position": [1, 2, 3] }""")]
	[InlineData("""{ "position": ["a", "b"] }""")]
	public void RejectsInvalidVectorValues(string json)
	{
		Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<Holder>(json, _options));
	}

	[Fact]
	public void ReadsArrayUsingRegisteredConverter()
	{
		var holder = JsonSerializer.Deserialize<PointsHolder>(
			"""{ "points": [[1, 2], [3.5, -4]] }""", _converterOptions)!;

		Assert.Equal(
			[
				new Vector2d((Fixed64)1, (Fixed64)2),
				new Vector2d((Fixed64)3.5, (Fixed64)(-4)),
			],
			holder.Points);
	}

	[Fact]
	public void RoundTripsArrayUsingRegisteredConverter()
	{
		var original = new PointsHolder
		{
			Points =
			[
				new Vector2d((Fixed64)1, (Fixed64)2),
				new Vector2d((Fixed64)3.5, (Fixed64)(-4)),
			],
		};

		var json = JsonSerializer.Serialize(original, _converterOptions);
		var restored = JsonSerializer.Deserialize<PointsHolder>(json, _converterOptions)!;

		Assert.Equal(original.Points, restored.Points);
	}
}
