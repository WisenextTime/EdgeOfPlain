using System;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Net;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class EntityCommandTests
{
	private readonly GameContent _content = TestBlueprints.CreateAndSeal();

	[Fact]
	public void SpawnApplierCreatesEntityWithTheCommandTransform()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("testUnit", maxHealth: 40);
		def.InitHealth = (Fixed64)0.5;
		var transform = new TransformComponent
		{
			Position = new Vector2d((Fixed64)3, (Fixed64)4),
			Rotation = (Fixed64)1.25,
		};

		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, transform));

		Assert.Equal(1, world.World.Size);

		var entity = SingleEntity(world.World);

		Assert.Equal(new Vector2d((Fixed64)3, (Fixed64)4), entity.Get<TransformComponent>().Position);
		Assert.Equal((Fixed64)1.25, entity.Get<TransformComponent>().Rotation);
		Assert.Equal(40, entity.Get<HealthComponent>().MaxHealth);
		Assert.Equal(20, entity.Get<HealthComponent>().Health);
		Assert.Equal(0, entity.Get<OwnerComponent>().PlayerId);
	}

	[Fact]
	public void SpawnApplierAssignsOwnerFromCommandPlayer()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("ownedUnit");
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent())
		{
			PlayerId = 7,
		});

		var entity = SingleEntity(world.World);
		Assert.Equal(7, entity.Get<OwnerComponent>().PlayerId);
	}

	[Fact]
	public void SpawnApplierCreatesBuildingEntitiesFromBuildingDef()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Building("tower", maxHealth: 100);
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		Assert.Equal(1, world.World.Size);

		var entity = SingleEntity(world.World);

		Assert.Equal(100, entity.Get<HealthComponent>().MaxHealth);
	}

	[Fact]
	public void DeleteApplierDestroysTheEntity()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("testUnit");
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		var handle = new EntityHandle(SingleEntity(world.World));
		var id = world.IdOf(handle);
		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(id));

		Assert.Equal(0, world.World.Size);
	}

	[Fact]
	public void DeleteApplierIgnoresCommandFromAnotherPlayer()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("ownedUnit");
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent())
		{
			PlayerId = 1,
		});

		var handle = new EntityHandle(SingleEntity(world.World));
		var id = world.IdOf(handle);
		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(id) { PlayerId = 2 });

		Assert.Equal(1, world.World.Size);
	}

	[Fact]
	public void DeleteApplierIgnoresUnknownIdentifiers()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("testUnit");
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(new UnitId(999)));

		Assert.Equal(1, world.World.Size);
	}

	[Fact]
	public void DeleteApplierIgnoresStaleEntities()
	{
		using var world = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);

		var def = TestBlueprints.Unit("testUnit");
		new SpawnEntityApplier().Apply(world, new SpawnEntityCommand(def, new TransformComponent()));

		var entity = SingleEntity(world.World);
		var id = world.IdOf(new EntityHandle(entity));
		world.World.Destroy(entity);

		new DeleteEntityApplier().Apply(world, new DeleteEntityCommand(id));

		Assert.Equal(0, world.World.Size);
	}

	[Fact]
	public void SpawnAndDeleteCommandsRoundTripThroughNetworkFrames()
	{
		var content = TestBlueprints.CreateAndSeal();
		var def = TestBlueprints.Unit("networkUnit");
		def.SourceMod = TestMods.Base;
		content.Store.Add(def);
		content.Commands.RegisterApplier(new SpawnEntityApplier());
		content.Commands.RegisterApplier(new DeleteEntityApplier());
		content.Commands.Seal();
		Assert.Equal(2, content.Commands.NetworkSignatures.Count);

		using var first = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		using var second = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var input = new NetworkCommandInput(content);
		var position = new Vector2d((Fixed64)3, (Fixed64)4);
		input.Add(new SpawnEntityCommand(def,
			new TransformComponent { Position = position, Rotation = (Fixed64)1.25 }));
		var spawn = new TurnFrame(1, [new PlayerCommands(7, input.Flush())]);
		NetworkCommands.Enqueue(spawn, first.Commands, content);
		NetworkCommands.Enqueue(spawn, second.Commands, content);
		first.Step((Fixed64)0.1);
		second.Step((Fixed64)0.1);
		Assert.Equal(position, SingleEntity(first.World).Get<TransformComponent>().Position);
		Assert.Equal((Fixed64)1.25, SingleEntity(second.World).Get<TransformComponent>().Rotation);
		Assert.Equal(7, SingleEntity(first.World).Get<OwnerComponent>().PlayerId);

		input.Add(new DeleteEntityCommand(UnitIdFor(first, SingleEntity(first.World))));
		var delete = new TurnFrame(2, [new PlayerCommands(7, input.Flush())]);
		NetworkCommands.Enqueue(delete, first.Commands, content);
		NetworkCommands.Enqueue(delete, second.Commands, content);
		first.Step((Fixed64)0.1);
		second.Step((Fixed64)0.1);
		Assert.Equal(0, first.World.Size);
		Assert.Equal(0, second.World.Size);
	}

	[Fact]
	public void SpawnCommandWithExplicitOwnerAndTeamRoundTripsThroughNetworkFrames()
	{
		var content = TestBlueprints.CreateAndSeal();
		var def = TestBlueprints.Unit("teamUnit");
		def.SourceMod = TestMods.Base;
		content.Store.Add(def);
		content.Commands.RegisterApplier(new SpawnEntityApplier());
		content.Commands.Seal();

		using var world = new GameWorld(GameMap.Build(new Map(2, 2), content), content);
		var input = new NetworkCommandInput(content);
		input.Add(new SpawnEntityCommand(def, new TransformComponent())
		{
			OwnerPlayerId = 2,
			Team = 2,
		});

		var frame = new TurnFrame(1, [new PlayerCommands(0, input.Flush())]);
		NetworkCommands.Enqueue(frame, world.Commands, content);
		world.Step((Fixed64)0.1);

		var entity = SingleEntity(world.World);
		Assert.Equal(2, entity.Get<OwnerComponent>().PlayerId);
		Assert.Equal(2, world.Players.GetTeam(2));
	}

	[Fact]
	public void GameWorldAppliesCommandsThroughItsDispatcher()
	{
		using var game = new GameWorld(GameMap.Build(new Map(2, 2), _content), _content);
		game.Dispatcher.Register(new SpawnEntityApplier());

		var def = TestBlueprints.Unit("testUnit");

		game.Commands.Enqueue(new SpawnEntityCommand(
			def,
			new TransformComponent { Position = new Vector2d((Fixed64)1, (Fixed64)2) }));

		Assert.Equal(1, game.ApplyCommands());
	}

	private static UnitId UnitIdFor(GameWorld game, Entity entity) =>
		game.TryGetId(new EntityHandle(entity), out var id) ? id : game.IdOf(new EntityHandle(entity));

	private static Entity SingleEntity(World world)
	{
		var description = new QueryDescription().WithAll<TransformComponent>();

		Assert.Equal(1, world.CountEntities(in description));

		Span<Entity> entities = stackalloc Entity[1];
		world.GetEntities(in description, entities);

		return entities[0];
	}
}
