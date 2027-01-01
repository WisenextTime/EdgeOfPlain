using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Animations.Components;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Animations;

public sealed class AnimationSystem : IFrameSystem
{
	public static readonly Fixed64 MoveVelocityThreshold = (Fixed64)0.5;
	public static readonly Fixed64 TurnAngleThreshold = (Fixed64)0.001;

	private static readonly QueryDescription _animationQuery =
		new QueryDescription().WithAll<AnimationComponent>();

	public void Operation(GameWorld gameWorld, Fixed64 delta)
	{
		ArgumentNullException.ThrowIfNull(gameWorld);
		if (delta <= Fixed64.Zero) return;

		var world = gameWorld.World;
		if (world.CountEntities(in _animationQuery) == 0) return;

		var forEach = new UpdateAnimationForEach(delta);
		world.InlineEntityQuery<UpdateAnimationForEach, AnimationComponent>(in _animationQuery, ref forEach);
	}

	private struct UpdateAnimationForEach(Fixed64 delta) : IForEachWithEntity<AnimationComponent>
	{
		public void Update(Entity entity, ref AnimationComponent anim)
		{
			if (anim.AttackRemaining > Fixed64.Zero)
			{
				anim.AttackRemaining -= delta;
				if (anim.AttackRemaining > Fixed64.Zero)
				{
					anim.State = AnimationState.Attack;
					anim.StateTime += delta;
					return;
				}

				anim.AttackRemaining = Fixed64.Zero;
			}

			var isMoving = false;
			if (entity.TryGet<VelocityComponent>(out var velocity))
			{
				isMoving = velocity.Velocity > MoveVelocityThreshold;
				if (!isMoving && entity.TryGet<TransformComponent>(out var transform))
				{
					isMoving = FixedMath.Abs(AngleExtension.ShortestDelta(transform.PreviousRotation, transform.Rotation)) >
					           TurnAngleThreshold;
				}
			}
			else if (entity.TryGet<TransformComponent>(out var transform))
			{
				isMoving = transform.Position != transform.PreviousPosition ||
				           FixedMath.Abs(AngleExtension.ShortestDelta(transform.PreviousRotation, transform.Rotation)) >
				           TurnAngleThreshold;
			}

			var targetState = isMoving ? AnimationState.Move : AnimationState.Idle;
			if (anim.State != targetState)
			{
				anim.State = targetState;
				anim.StateTime = Fixed64.Zero;
			}
			else
			{
				anim.StateTime += delta;
			}
		}
	}
}
