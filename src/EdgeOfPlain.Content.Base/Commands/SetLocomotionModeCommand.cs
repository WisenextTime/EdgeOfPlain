using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Components;
using EdgeOfPlain.Content.Base.Locomotion;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Worlds;

namespace EdgeOfPlain.Content.Base.Commands;

public record struct SetLocomotionModeCommand(UnitGroup Units, byte TargetMode)
	: INetworkCommand, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public void Serialize(CommandWriter writer)
	{
		writer.WriteWorldKey(WorldKey);
		writer.WriteUInt16((ushort)Units.Count);
		foreach (var unit in Units.Units) writer.WriteUnitId(unit);
		writer.WriteByte(TargetMode);
	}

	public void Deserialize(CommandReader reader)
	{
		WorldKey = reader.ReadWorldKey();

		var count = reader.ReadUInt16();
		var units = new UnitId[count];
		for (var i = 0; i < count; i++) units[i] = reader.ReadUnitId();

		Units = new UnitGroup(units);
		TargetMode = reader.ReadByte();
	}
}

public sealed class SetLocomotionModeCommandApplier : ICommandApplier<SetLocomotionModeCommand>
{
	public void Apply(GameWorld gameWorld, in SetLocomotionModeCommand command)
	{
		if (!gameWorld.Content.TryGetExtension<LocomotionCatalog>(out var catalog))
			return;

		var world = gameWorld.World;
		var units = gameWorld.Units;

		foreach (var id in command.Units.Units)
		{
			if (!units.TryResolve(world, id, out var entity) || !entity.IsAlive())
				continue;
			if (entity.TryGet<HealthComponent>(out var health) && health.Health <= 0)
				continue;
			if (command.PlayerId >= 0 &&
			    (!entity.TryGet<OwnerComponent>(out var owner) || owner.PlayerId != command.PlayerId))
				continue;
			if (!entity.TryGet<LocomotionStateComponent>(out var state))
				continue;
			if (!catalog.TryGet(state.ProfileId, out var profile))
				continue;
			if (command.TargetMode >= profile.Modes.Length)
				continue;

			state.TargetMode = command.TargetMode;
			entity.Set(state);
		}
	}
}
