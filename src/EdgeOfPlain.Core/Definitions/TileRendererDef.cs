using System.Collections.Generic;
using System.Text.Json.Serialization;
using Zio;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("tileRenderer")]
public class TileRendererDef(string id) : ContentDef(id)
{
	[JsonRequired]
	public string ShaderPath { get; set; } = "";

	[JsonIgnore]
	public UPath ShaderKey => ResolveResourcePath(ShaderPath);

	public bool UseZoom { get; set; }
	public bool UseTime { get; set; }

	public Dictionary<string, ShaderUniform> Uniforms = [];
}

public struct ShaderUniform
{
	public enum UniformType
	{
		Float, Int, Bool,
		Vec2, Vec3, Vec4,
		Mat3, Mat4,
		Sampler2D,
	}

	[JsonRequired] public UniformType Type;
	public float[]? Value;
	public string? Texture;
}