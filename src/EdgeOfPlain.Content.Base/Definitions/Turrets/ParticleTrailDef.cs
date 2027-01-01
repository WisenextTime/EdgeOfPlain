using System;
using EdgeOfPlain.Core.Framework.Graphics;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Definitions.Turrets;

public class ParticleTrailDef
{
	public string Texture { get; set; } = "";

	public int FrameWidth
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public int FrameHeight
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	public int Columns
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			field = value;
		}
	} = 1;

	public int FrameCount
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			field = value;
		}
	} = 1;

	public Vector2d Offset { get; set; }

	public float EmitInterval
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	} = 0.03f;

	public float Lifetime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	} = 0.5f;

	public float LifetimeVariance
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 0.1f;

	public float StartScale
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	} = 0.6f;

	public float EndScale
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 1.5f;

	public ColorF StartColor { get; set; } = new(240, 232, 220, 215);

	public ColorF EndColor { get; set; } = new(148, 158, 170, 0);

	public float InitialSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 18f;

	public float SpreadSpeed
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 10f;

	public float Drag
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 3.5f;

	public float PositionJitter
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 1.5f;

	public float AngularVelocity
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	} = 1.6f;

	public bool RandomInitialRotation { get; set; } = true;
}
