using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Definitions.Traits;
using EdgeOfPlain.Content.Base.Locomotion;
using EdgeOfPlain.Content.Base.Systems;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Components;

namespace EdgeOfPlain.Content.Base.TraitBinders;

public sealed class MovementTraitBinder(LocomotionCatalog? locomotion = null) : ITraitBinder<MovementTrait>
{
	private readonly LocomotionCatalog _locomotion = locomotion ?? new LocomotionCatalog();

	public void Contribute(EntityDef entityDef, MovementTrait traitDef, EntityBlueprintBuilder components)
	{
		var profileId = _locomotion.Register(entityDef.SafeKey, entityDef, traitDef);
		var profile = _locomotion.Get(profileId);
		var initialIndex = profile.InitialModeIndex;
		var initialMode = profile.Modes[initialIndex];

		components.Replace(new SpatialLayerComponent
		{
			CurrentLayer = initialMode.Layer,
			CollisionLayer = initialMode.Layer,
			Altitude = initialMode.TargetAltitude,
			PreviousAltitude = initialMode.TargetAltitude,
		});
		components.Add(new NavigationMaskComponent(initialMode.Passage, initialMode.CanMove));
		components.Add(new VelocityComponent
		{
			MaxVelocity = initialMode.MaxVelocity,
			Acceleration = initialMode.Acceleration,
			RotationalVelocity = initialMode.RotationalVelocity,
			AlignBeforeTurn = initialMode.AlignBeforeTurn,
		});
		components.Add(new LocomotionStateComponent
		{
			ProfileId = profileId,
			CurrentMode = initialIndex,
			TargetMode = initialIndex,
			AutoTrackSurfaceLayer = initialMode.AutoTrackSurfaceLayer,
		});

		components.OnSpawn(context =>
		{
			if (!context.Entity.TryGet<TransformComponent>(out var transform)) return;
			LocomotionSystem.SyncSurfaceLayerIfNeeded(context.World, context.Entity, transform.Position);
		});
	}
}
