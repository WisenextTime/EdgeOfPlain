using System.Numerics;
using EdgeOfPlain.Core.Framework.Graphics;
using Zio;

namespace EdgeOfPlain.Client.Rendering.Particles;

public struct Particle
{
	public Vector2 Position;
	public Vector2 Velocity;
	public Vector2 Acceleration;
	public float Drag;
	public float Age;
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
