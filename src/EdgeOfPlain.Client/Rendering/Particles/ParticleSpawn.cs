using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Rendering.Particles;

public struct ParticleSpawn
{
	public Vector2 Position;
	public Vector2 Velocity;
	public Vector2 Acceleration;
	public float Drag;
	public float Lifetime;
	public float Rotation;
	public float AngularVelocity;
	public float StartScale;
	public float EndScale;
	public ColorF StartColor;
	public ColorF EndColor;
	public UPath? Texture;
	public SpriteAnimation? Animation;
	public Vector2 BaseSize;
	public uint Layer;
	public bool SyncAnimationToLifetime;
	public bool IgnoreFogOfWar;
}

public struct ParticleBurstOptions
{
	public UPath? Texture;
	public SpriteAnimation? Animation;
	public Vector2 BaseSize;
	public uint Layer;
	public float Lifetime;
	public float LifetimeVariance;
	public float StartScale;
	public float EndScale;
	public float ScaleVariance;
	public ColorF StartColor;
	public ColorF EndColor;
	public float SpeedMin;
	public float SpeedMax;
	public float SpreadAngle;
	public Vector2 Acceleration;
	public float Drag;
	public float PositionJitter;
	public float AngularVelocityRange;
	public bool RandomInitialRotation;
	public bool SyncAnimationToLifetime;
	public bool IgnoreFogOfWar;
}
