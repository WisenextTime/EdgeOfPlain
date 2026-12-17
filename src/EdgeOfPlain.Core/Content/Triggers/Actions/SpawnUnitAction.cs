using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Mods;
using EdgeOfPlain.Core.Game.Worlds.Maps;
using EdgeOfPlain.Core.Localizations;
using Tomlyn.Serialization;
using EdgeOfPlain.Core.Content.Behaviors;
using EdgeOfPlain.Core.Content.Components;
using EdgeOfPlain.Core.Game.Worlds.Triggers;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Content.Triggers.Actions;

[ContentTypeName("spawnUnit")]
public sealed class SpawnUnitActionDef : TriggerActionDef
{
	[TomlRequired]
	[MapReference(MapReferenceKind.Entity)]
	public string Entity { get; set; } = string.Empty;

	[TomlRequired]
	[MapReference(MapReferenceKind.PointRegion)]
	public string At { get; set; } = string.Empty;

	[TomlRequired]
	public int Owner { get; set; }

	public Fixed64 Rotation { get; set; }
}

internal sealed class SpawnUnitActionCompiler : ITriggerActionCompiler<SpawnUnitActionDef>
{
	public ITriggerAction? Compile(SpawnUnitActionDef definition, TriggerCompileContext context)
	{
		if (string.IsNullOrWhiteSpace(definition.Entity))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-missing-entity",
				("trigger", context.TriggerLabel)));
			return null;
		}

		var entity = ContentStore.Get<EntityDef>(definition.Entity);
		if (entity is null)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-entity-not-registered",
				("trigger", context.TriggerLabel), ("entity", definition.Entity)));
			return null;
		}

		if (string.IsNullOrWhiteSpace(definition.At))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-missing-at",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetRegion(definition.At, out var region))
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-undefined-region",
				("trigger", context.TriggerLabel), ("at", definition.At)));
			return null;
		}

		if (region.Shape is not PointRegionShapeDef point)
		{
			context.AddError(BundlersManager.GetMessage(
				"error-trigger-spawn-unit-region-not-point",
				("trigger", context.TriggerLabel), ("at", definition.At)));
			return null;
		}

		return new SpawnUnitAction(entity, point.Position, definition.Owner, definition.Rotation);
	}
}

internal sealed class SpawnUnitAction(
	EntityDef definition,
	Vector2d position,
	int owner,
	Fixed64 rotation) : ITriggerAction
{
	public void Execute(in TriggerContext context)
	{
		var transform = new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		};

		context.World.Commands.Enqueue(new SpawnEntityCommand(definition, transform)
		{
			WorldKey = context.World.Key,
			PlayerId = owner,
		});
	}
}
