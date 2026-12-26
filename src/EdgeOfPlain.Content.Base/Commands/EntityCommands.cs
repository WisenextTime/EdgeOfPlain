using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Commands;

public record struct SpawnEntityCommand(EntityDef Definition, TransformComponent Transform)
	: INetworkCommand, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public int? OwnerPlayerId { get; set; }

	public int? Team { get; set; }

	public void Serialize(CommandWriter writer)
	{
		writer.WriteWorldKey(WorldKey);
		writer.WriteString(Definition.FullId);
		writer.WriteFixed(Transform.Position.X);
		writer.WriteFixed(Transform.Position.Y);
		writer.WriteFixed(Transform.Rotation);
		writer.WriteBoolean(OwnerPlayerId.HasValue);
		if (OwnerPlayerId is { } ownerPlayerId) writer.WriteInt32(ownerPlayerId);
		writer.WriteBoolean(Team.HasValue);
		if (Team is { } team) writer.WriteInt32(team);
	}

	public void Deserialize(CommandReader reader)
	{
		var world = reader.ReadWorldKey();
		var definition = reader.Content.Resolve<EntityDef>(reader.ReadString());
		var x = reader.ReadFixed();
		var y = reader.ReadFixed();
		var rotation = reader.ReadFixed();
		var ownerPlayerId = reader.ReadBoolean() ? reader.ReadInt32() : (int?)null;
		var team = reader.ReadBoolean() ? reader.ReadInt32() : (int?)null;
		var position = new Vector2d(x, y);
		this = new SpawnEntityCommand(definition, new TransformComponent
		{
			Position = position,
			PreviousPosition = position,
			Rotation = rotation,
			PreviousRotation = rotation,
		})
		{
			WorldKey = world,
			OwnerPlayerId = ownerPlayerId,
			Team = team,
		};
	}
}

public record struct DeleteEntityCommand(UnitId Target)
	: INetworkCommand, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public void Serialize(CommandWriter writer)
	{
		writer.WriteWorldKey(WorldKey);
		writer.WriteUnitId(Target);
	}

	public void Deserialize(CommandReader reader)
	{
		WorldKey = reader.ReadWorldKey();
		Target = reader.ReadUnitId();
	}
}

public record struct WaypointCommand(
	UnitGroup Units,
	WaypointType Type,
	WaypointAddType AddType,
	IWaypointTarget Target)
	: INetworkCommand, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	private const byte TargetGround = 0;
	private const byte TargetUnit = 1;

	public void Serialize(CommandWriter writer)
	{
		writer.WriteWorldKey(WorldKey);
		writer.WriteUInt16((ushort)Units.Count);
		foreach (var unit in Units.Units) writer.WriteUnitId(unit);
		writer.WriteEnum(Type);
		writer.WriteEnum(AddType);

		switch (Target)
		{
			case GroundTarget ground:
				writer.WriteByte(TargetGround);
				writer.WriteFixed(ground.Position.X);
				writer.WriteFixed(ground.Position.Y);
				break;
			case UnitTarget unit:
				writer.WriteByte(TargetUnit);
				writer.WriteUnitId(unit.Unit);
				break;
			default:
				throw new InvalidOperationException(
					$"Waypoint target '{Target?.GetType().FullName ?? "null"}' cannot be serialized.");
		}
	}

	public void Deserialize(CommandReader reader)
	{
		WorldKey = reader.ReadWorldKey();

		var count = reader.ReadUInt16();
		var units = new UnitId[count];
		for (var i = 0; i < count; i++) units[i] = reader.ReadUnitId();

		Units = new UnitGroup(units);
		Type = reader.ReadEnum<WaypointType>();
		AddType = reader.ReadEnum<WaypointAddType>();

		Target = reader.ReadByte() switch
		{
			TargetGround => new GroundTarget(new Vector2d(
				reader.ReadFixed(),
				reader.ReadFixed())),
			TargetUnit => new UnitTarget(reader.ReadUnitId()),
			var unknown => throw new InvalidOperationException($"Unknown waypoint target tag {unknown}."),
		};
	}
}
