using System;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Waypoints;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Net;
using FixedMathSharp;
using LiteNetLib.Utils;

namespace EdgeOfPlain.Core.Content.Commands;

public record struct SpawnEntityCommand(EntityDef Definition, TransformComponent Transform)
	: INetSerializable, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public void Serialize(NetDataWriter writer)
	{
		writer.Put(WorldKey);
		writer.Put(Definition.FullId);
		NetSerializeUtils.PutFixed(writer, Transform.Position.X);
		NetSerializeUtils.PutFixed(writer, Transform.Position.Y);
		NetSerializeUtils.PutFixed(writer, Transform.Rotation);
	}

	public void Deserialize(NetDataReader reader)
	{
		var world = new WorldKey(reader.GetInt());
		var definition = ContentStore.Resolve<EntityDef>(reader.GetString());
		var x = NetSerializeUtils.ReadFixed(reader);
		var y = NetSerializeUtils.ReadFixed(reader);
		var rotation = NetSerializeUtils.ReadFixed(reader);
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
		};
	}
}

public record struct DeleteEntityCommand(UnitId Target)
	: INetSerializable, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	public void Serialize(NetDataWriter writer)
	{
		writer.Put(WorldKey);
		Target.Serialize(writer);
	}

	public void Deserialize(NetDataReader reader)
	{
		var world = new WorldKey(reader.GetInt());
		UnitId target = default;
		target.Deserialize(reader);
		WorldKey = world;
		Target = target;
	}
}

public record struct WaypointCommand(
	UnitGroup Units,
	WaypointType Type,
	WaypointAddType AddType,
	IWaypointTarget Target)
	: INetSerializable, IWorldScopedCommand, IPlayerCommand
{
	public WorldKey WorldKey { get; set; }

	public int PlayerId { get; set; }

	private const byte TargetGround = 0;
	private const byte TargetUnit = 1;

	public void Serialize(NetDataWriter writer)
	{
		writer.Put(WorldKey);
		writer.Put((ushort)Units.Count);
		foreach (var unit in Units.Units) unit.Serialize(writer);
		writer.PutEnum(Type);
		writer.PutEnum(AddType);

		switch (Target)
		{
			case GroundTarget ground:
				writer.Put(TargetGround);
				NetSerializeUtils.PutFixed(writer, ground.Position.X);
				NetSerializeUtils.PutFixed(writer, ground.Position.Y);
				break;
			case UnitTarget unit:
				writer.Put(TargetUnit);
				unit.Unit.Serialize(writer);
				break;
			default:
				throw new InvalidOperationException(
					$"Waypoint target '{Target?.GetType().FullName ?? "null"}' cannot be serialized.");
		}
	}

	public void Deserialize(NetDataReader reader)
	{
		WorldKey = new WorldKey(reader.GetInt());

		var count = reader.GetUShort();
		var units = new UnitId[count];
		for (var i = 0; i < count; i++)
		{
			units[i] = default;
			units[i].Deserialize(reader);
		}

		Units = new UnitGroup(units);
		Type = reader.GetEnum<WaypointType>();
		AddType = reader.GetEnum<WaypointAddType>();

		Target = reader.GetByte() switch
		{
			TargetGround => new GroundTarget(new Vector2d(
				NetSerializeUtils.ReadFixed(reader),
				NetSerializeUtils.ReadFixed(reader))),
			TargetUnit => ReadUnitTarget(reader),
			var unknown => throw new InvalidOperationException($"Unknown waypoint target tag {unknown}."),
		};
	}

	private static UnitTarget ReadUnitTarget(NetDataReader reader)
	{
		UnitId id = default;
		id.Deserialize(reader);
		return new UnitTarget(id);
	}
}