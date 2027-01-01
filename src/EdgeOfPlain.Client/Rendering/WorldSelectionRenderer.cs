using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using Arch.Core.Extensions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;
using SFML.Graphics;
using SFML.System;

using SfColor = SFML.Graphics.Color;

namespace EdgeOfPlain.Client.Rendering;

public sealed class WorldSelectionRenderer(IRenderTarget target) : IDisposable
{
	private const float DefaultSelectionRadius = 20f;
	private const int RingSegments = 32;

	private static readonly Vector2[] _ringCircle = CreateRingCircle();
	private static readonly SfColor _selectionRingColor = new(90, 240, 140, 230);
	private static readonly SfColor _selectionBoxFillColor = new(70, 210, 120, 48);
	private static readonly SfColor _selectionBoxBorderColor = new(100, 245, 150, 230);

	private readonly IRenderTarget _target = target ?? throw new ArgumentNullException(nameof(target));
	private View? _view;
	private readonly Vertex[] _boxFillVertices = new Vertex[6];
	private Vertex[] _lineVertices = new Vertex[256];
	private int _lineVertexCount;

	public void Draw(
		Camera2D camera,
		GameWorld? world,
		IReadOnlyList<UnitId> selectedUnits,
		RectangleF? selectionBoxWorld,
		Fixed64 alpha = default)
	{
		ArgumentNullException.ThrowIfNull(selectedUnits);

		ApplyCamera(camera);
		_lineVertexCount = 0;

		if (world is not null && selectedUnits.Count > 0)
		{
			for (var i = 0; i < selectedUnits.Count; i++)
			{
				if (!world.Units.TryResolve(world.World, selectedUnits[i], out var entity)) continue;
				if (!entity.TryGet<TransformComponent>(out var transform)) continue;

				var position = alpha > Fixed64.Zero
					? Vector2d.Lerp(transform.PreviousPosition, transform.Position, alpha)
					: transform.Position;
				var center = new Vector2((float)position.X, (float)position.Y);
				var radius = entity.TryGet<CollisionComponent>(out var collision) && collision.Radius > 0
					? collision.Radius + 2f
					: DefaultSelectionRadius;

				for (var segment = 0; segment < _ringCircle.Length; segment++)
				{
					AppendLine(
						center + _ringCircle[segment] * radius,
						center + _ringCircle[(segment + 1) % _ringCircle.Length] * radius,
						_selectionRingColor);
				}
			}
		}

		if (selectionBoxWorld is { Width: > 0f, Height: > 0f } box)
		{
			var topLeft = new Vector2f(box.Left, box.Top);
			var topRight = new Vector2f(box.Right, box.Top);
			var bottomRight = new Vector2f(box.Right, box.Bottom);
			var bottomLeft = new Vector2f(box.Left, box.Bottom);

			_boxFillVertices[0] = new Vertex(topLeft, _selectionBoxFillColor);
			_boxFillVertices[1] = new Vertex(topRight, _selectionBoxFillColor);
			_boxFillVertices[2] = new Vertex(bottomRight, _selectionBoxFillColor);
			_boxFillVertices[3] = new Vertex(topLeft, _selectionBoxFillColor);
			_boxFillVertices[4] = new Vertex(bottomRight, _selectionBoxFillColor);
			_boxFillVertices[5] = new Vertex(bottomLeft, _selectionBoxFillColor);
			_target.Draw(_boxFillVertices, 0, 6, PrimitiveType.Triangles, RenderStates.Default);

			AppendLine(new Vector2(box.Left, box.Top), new Vector2(box.Right, box.Top), _selectionBoxBorderColor);
			AppendLine(new Vector2(box.Right, box.Top), new Vector2(box.Right, box.Bottom), _selectionBoxBorderColor);
			AppendLine(new Vector2(box.Right, box.Bottom), new Vector2(box.Left, box.Bottom), _selectionBoxBorderColor);
			AppendLine(new Vector2(box.Left, box.Bottom), new Vector2(box.Left, box.Top), _selectionBoxBorderColor);
		}

		if (_lineVertexCount > 0)
			_target.Draw(_lineVertices, 0, (uint)_lineVertexCount, PrimitiveType.Lines, RenderStates.Default);
	}

	public void Reset()
	{
		_lineVertices = [];
		_lineVertexCount = 0;
		_view?.Dispose();
		_view = null;
	}

	public void Dispose()
	{
		_view?.Dispose();
		_view = null;
	}

	private void ApplyCamera(Camera2D camera)
	{
		var pixels = new Vector2(_target.Size.X, _target.Size.Y);
		if (pixels.X <= 0f || pixels.Y <= 0f) return;

		var worldSize = camera.WorldSize(pixels);
		var current = _target.GetView();
		var viewport = current.Viewport;
		var scissor = current.Scissor;
		_view ??= new View();

		_view.Center = new Vector2f(camera.Position.X, camera.Position.Y);
		_view.Size = new Vector2f(worldSize.X, worldSize.Y);
		_view.Rotation = Angle.FromRadians(camera.Rotation);
		_view.Viewport = viewport;
		_view.Scissor = scissor;
		_target.SetView(_view);
	}

	private void AppendLine(Vector2 from, Vector2 to, SfColor color)
	{
		if (_lineVertexCount + 2 > _lineVertices.Length)
			Array.Resize(ref _lineVertices, Math.Max(256, _lineVertices.Length * 2));

		_lineVertices[_lineVertexCount++] = new Vertex(new Vector2f(from.X, from.Y), color);
		_lineVertices[_lineVertexCount++] = new Vertex(new Vector2f(to.X, to.Y), color);
	}

	private static Vector2[] CreateRingCircle()
	{
		var points = new Vector2[RingSegments];
		for (var i = 0; i < points.Length; i++)
		{
			var angle = MathF.Tau * i / points.Length;
			points[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
		}

		return points;
	}
}
