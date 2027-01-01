using System;
using System.Text.Json.Serialization;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

public class TurretDef
{
	public Vector2d Offset { get; set; }

	public Vector2d MuzzleOffset { get; set; }

	public Fixed64 InitialRotation { get; set; }

	public string Texture { get; set; } = "";

	public ProjectileDef? Projectile { get; set; }

	public SpatialLayer? TargetLayers { get; set; }

	public SpatialLayer AllowedHostLayers { get; set; } = SpatialLayer.All;

	public bool LockToHost { get; set; }

	public bool CanFireWhileMoving { get; set; }

	public Fixed64 TurnSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}

	[JsonRequired]
	public Fixed64 Range
	{
		get;
		set
		{
            ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
            field = value;
		}
	}

	public Fixed64 WarmupTime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	} = (Fixed64)0;

	[JsonRequired]
	public Fixed64 Delay
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, Fixed64.Zero);
			field = value;
		}
	}
}
