using System.Text.Json.Serialization;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Triggers.Actions;

[ContentTypeName("playerSpawnPoint")]
public sealed class PlayerSpawnPointActionDef : TriggerActionDef
{
	[JsonRequired]
	[MapReference(MapReferenceKind.PointRegion)]
	public string At { get; set; } = string.Empty;

	[JsonRequired]
	public int Owner { get; set; }

	public Vector2d Rotation { get; set; } = new(Fixed64.One, Fixed64.Zero);
}

internal sealed class PlayerSpawnPointActionCompiler : ITriggerActionCompiler<PlayerSpawnPointActionDef>
{
	public ITriggerAction? Compile(PlayerSpawnPointActionDef definition, TriggerCompileContext context)
	{
		if (definition.Owner < 0)
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-player-spawn-owner-invalid",
				("trigger", context.TriggerLabel),
				("owner", definition.Owner)));
			return null;
		}

		if (string.IsNullOrWhiteSpace(definition.At))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-player-spawn-missing-at",
				("trigger", context.TriggerLabel)));
			return null;
		}

		if (!context.TryGetRegion(definition.At, out var region))
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-player-spawn-undefined-region",
				("trigger", context.TriggerLabel),
				("at", definition.At)));
			return null;
		}

		if (region.Shape is not PointRegionShapeDef point)
		{
			context.AddError(context.Localization.GetMessage(
				"error-trigger-player-spawn-region-not-point",
				("trigger", context.TriggerLabel),
				("at", definition.At)));
			return null;
		}

		var rotation = definition.Rotation == Vector2d.Zero
			? Fixed64.Zero
			: definition.Rotation.Angle();
		return new PlayerSpawnPointAction(point.Position, definition.Owner, rotation);
	}
}

internal sealed class PlayerSpawnPointAction(
	Vector2d position,
	int owner,
	Fixed64 rotation) : ITriggerAction
{
	public void Execute(in TriggerContext context)
	{
		if (!context.World.Players.TryGet(owner, out var player))
			return;
		if (string.IsNullOrWhiteSpace(player.FactionId))
			return;

		var faction = context.World.Content.Store.Get<FactionDef>(player.FactionId);
		if (faction is null)
			return;

		var baseUnit = faction.ResolveBaseUnit(context.World.Content.Store);
		if (baseUnit is null)
			return;

		var transform = new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		};

		context.World.Commands.Enqueue(new SpawnEntityCommand(baseUnit, transform)
		{
			WorldKey = context.World.Key,
			PlayerId = owner,
		});
	}
}
