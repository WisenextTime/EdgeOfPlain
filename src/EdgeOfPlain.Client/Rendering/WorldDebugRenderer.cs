using System;
using System.Numerics;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;
using Zio;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

public sealed class WorldDebugRenderer(IRenderTarget target)
{
	private const uint UnitLayer = 10;
	private const float UnitVisualSize = 40f;

	private static readonly Vector2 _unitOrigin = new(UnitVisualSize / 2f, UnitVisualSize / 2f);
	private static readonly Vector2[] _radiusCircle = CreateRadiusCircle();
	private static readonly SfColor _collisionColor = new(80, 230, 120, 220);
	private static readonly SfColor _disabledCollisionColor = new(150, 150, 150, 170);
	private static readonly SfColor _pathColor = new(80, 205, 255, 220);
	private static readonly SfColor _goalColor = new(255, 210, 70, 255);

	private readonly IRenderTarget _target = target ?? throw new ArgumentNullException(nameof(target));
	private Vertex[] _debugVertices = new Vertex[1024];
	private int _debugVertexCount;

	public void DrawUnits(
		SpriteBatch sprites,
		GameWorld world,
		UPath? unitTexture,
		Camera2D camera,
		Fixed64 alpha,
		Fixed64? stepDuration = null)
	{
		ArgumentNullException.ThrowIfNull(sprites);
		ArgumentNullException.ThrowIfNull(world);

		var description = new QueryDescription().WithAll<TransformComponent, HealthComponent>();
		world.Content.TryGetExtension<AnimationCatalog>(out var animations);
		var animOffset = alpha * (stepDuration ?? GameLoop.DefaultFixedStep);

		sprites.Begin(camera);

		if (unitTexture is not null)
		{
			world.World.Query(description, (Entity entity, ref TransformComponent transform) =>
			{
				var position = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
				var rotation = AngleExtension.LerpAngle(transform.PreviousRotation, transform.Rotation, alpha);

				if (animations is not null &&
				    entity.TryGet<AnimationComponent>(out var anim) &&
				    animations.TryGet(anim.AnimationSetId, out var animBp) &&
				    animBp.TryResolveSprite(in anim, animOffset, out var spriteAnimation, out var animationTime))
				{
					sprites.Draw(
						new RenderMetadata
						{
							Texture = unitTexture,
							Layer = UnitLayer,
							Animation = spriteAnimation,
							AnimationTime = animationTime,
							Size = new Vector2(animBp.FrameWidth, animBp.FrameHeight),
							Origin = new Vector2(animBp.FrameWidth / 2f, animBp.FrameHeight / 2f),
							Rotation = (float)rotation,
						},
						(float)position.X,
						(float)position.Y);
					return;
				}

				sprites.Draw(
					new RenderMetadata
					{
						Texture = unitTexture,
						Layer = UnitLayer,
						Size = new Vector2(UnitVisualSize),
						Origin = _unitOrigin,
						Rotation = (float)rotation,
					},
					(float)position.X,
					(float)position.Y);
			});
		}

		sprites.End();
		DrawOverlays(world, camera, alpha);
	}

	public void DrawOverlays(GameWorld world, Camera2D camera, Fixed64 alpha)
	{
		ArgumentNullException.ThrowIfNull(world);

		_debugVertexCount = 0;
		var size = _target.Size;
		var bounds = camera.CullingBounds(new Vector2(size.X, size.Y));
		var description = new QueryDescription().WithAll<TransformComponent, CollisionComponent>();

		world.World.Query(description, (ref TransformComponent transform, ref CollisionComponent collision) =>
		{
			if (collision.Radius <= 0) return;
			var interpolated = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
			var center = new Vector2((float)interpolated.X, (float)interpolated.Y);
			var radius = (float)collision.Radius;
			if (center.X + radius < bounds.Left || center.X - radius > bounds.Right ||
			    center.Y + radius < bounds.Top || center.Y - radius > bounds.Bottom) return;
			var color = collision.EnableCollision ? _collisionColor : _disabledCollisionColor;
			for (var i = 0; i < _radiusCircle.Length; i++)
				AppendDebugLine(center + _radiusCircle[i] * radius,
					center + _radiusCircle[(i + 1) % _radiusCircle.Length] * radius, color);
		});

		foreach (var (handle, path) in world.Pathfinding.Paths)
		{
			var entity = handle.Value;
			if (!entity.IsAlive() || !entity.TryGet<TransformComponent>(out var transform) ||
			    path.Index < 0 || path.Index >= path.Waypoints.Count) continue;
			var interpolated = Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha);
			var previous = new Vector2((float)interpolated.X, (float)interpolated.Y);
			for (var i = path.Index; i < path.Waypoints.Count; i++)
			{
				var waypoint = path.Waypoints[i];
				var next = new Vector2((float)waypoint.X, (float)waypoint.Y);
				AppendDebugLine(previous, next, _pathColor);
				var last = i == path.Waypoints.Count - 1;
				AppendDebugMarker(next, (last ? 5f : 3f) / camera.Zoom, last ? _goalColor : _pathColor);
				previous = next;
			}
		}

		if (_debugVertexCount > 0)
			_target.Draw(_debugVertices, 0, (uint)_debugVertexCount, PrimitiveType.Lines, RenderStates.Default);
	}

	public void Reset()
	{
		_debugVertices = [];
		_debugVertexCount = 0;
	}

	private void AppendDebugLine(Vector2 from, Vector2 to, SfColor color)
	{
		if (_debugVertexCount + 2 > _debugVertices.Length)
			Array.Resize(ref _debugVertices, Math.Max(256, _debugVertices.Length * 2));

		_debugVertices[_debugVertexCount++] = new Vertex(new Vector2f(from.X, from.Y), color);
		_debugVertices[_debugVertexCount++] = new Vertex(new Vector2f(to.X, to.Y), color);
	}

	private void AppendDebugMarker(Vector2 position, float size, SfColor color)
	{
		AppendDebugLine(position - new Vector2(size, 0), position + new Vector2(size, 0), color);
		AppendDebugLine(position - new Vector2(0, size), position + new Vector2(0, size), color);
	}

	private static Vector2[] CreateRadiusCircle()
	{
		var points = new Vector2[64];
		for (var i = 0; i < points.Length; i++)
		{
			var angle = MathF.Tau * i / points.Length;
			points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
		}

		return points;
	}
}
