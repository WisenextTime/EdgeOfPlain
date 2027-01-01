using System;
using System.Linq;
using System.Threading.Tasks;
using Arch.Core;
using Arch.Core.Extensions;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Content.Base.Triggers.Actions;
using EdgeOfPlain.Content.Base.Triggers.Conditions;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.Game.Triggers;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using System.Text.Json;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Tests;

[Collection("ComponentManager")]
public sealed class TriggerTests
{
	private readonly GameContent _content;

	public TriggerTests()
	{
		_content = TestBlueprints.CreateAndSeal();
		BaseAssets.LoadLocalizationInto(_content.Localization);
		_content.Localization.LoadAll();
		_content.Localization.SetLanguage("zh-CN");
		using var context = new ModContext(new BaseMod(), _content);
		BaseMod.RegisterTriggerSchema(context);
	}

	private void AddUnit(string id = "triggerUnit")
	{
		var definition = TestBlueprints.Unit(id);
		definition.SourceMod = TestMods.Base;
		_content.Store.Add(definition);
	}

	private void AddBuilding(string id, int maxHealth = 100)
	{
		var definition = TestBlueprints.Building(id, maxHealth);
		definition.SourceMod = TestMods.Base;
		_content.Store.Add(definition);
	}

	private void AddFaction(string id, string? baseUnit = null)
	{
		var definition = new FactionDef(id)
		{
			BaseUnit = baseUnit,
			SourceMod = TestMods.Base,
		};
		_content.Store.Add(definition);
	}

	private static Vector2d P(int x, int y) => new((Fixed64)x, (Fixed64)y);

	private static RegionDef PointRegion(string id, int x, int y) => new()
	{
		Id = id,
		Shape = new PointRegionShapeDef { Position = P(x, y) },
	};

	private static SpawnUnitActionDef Spawn(
		string at = "spawn",
		string entity = "triggerUnit",
		int owner = 0,
		int rotation = 0) => new()
	{
		At = at,
		Entity = entity,
		Owner = owner,
		Rotation = (Fixed64)rotation,
	};

	private static PlayerSpawnPointActionDef PlayerSpawn(
		string at = "spawn",
		int owner = 0,
		Vector2d? rotation = null) => new()
	{
		At = at,
		Owner = owner,
		Rotation = rotation ?? new Vector2d(Fixed64.One, Fixed64.Zero),
	};

	private static SetVariableActionDef Set(string variable, TriggerValue value) => new()
	{
		Variable = variable,
		Value = value,
	};

	private static CallTriggerActionDef Call(string target) => new() { Trigger = target };

	private static VariableCompareConditionDef Compare(
		string variable,
		TriggerComparison comparison,
		TriggerValue value) => new()
	{
		Variable = variable,
		Operator = comparison,
		Value = value,
	};

	private static TriggerDef Trigger(
		string id,
		TriggerEventDef[] events,
		TriggerActionDef[] actions,
		TriggerMode mode = TriggerMode.Repeatable,
		bool enabled = true,
		TriggerConditionDef[]? conditions = null) => new()
	{
		Id = id,
		Mode = mode,
		Enabled = enabled,
		Events = [.. events],
		Conditions = conditions is null ? [] : [.. conditions],
		Actions = [.. actions],
	};

	private static TriggerDef MapStart(
		string id,
		TriggerActionDef[] actions,
		TriggerMode mode = TriggerMode.Repeatable,
		bool enabled = true,
		TriggerConditionDef[]? conditions = null)
		=> Trigger(id, [new MapStartEventDef()], actions, mode, enabled, conditions);

	private static TriggerDef Never(
		string id,
		TriggerActionDef[] actions,
		TriggerMode mode = TriggerMode.Repeatable,
		bool enabled = true,
		TriggerConditionDef[]? conditions = null)
		=> Trigger(id, [new NeverEventDef()], actions, mode, enabled, conditions);

	private static int TriggerIndex(GameWorld world, string id)
		=> world.Map.Program.Triggers.First(trigger => trigger.Id == id).Index;

	private static int VariableIndex(GameWorld world, string id)
		=> world.Map.Program.Variables.First(variable => variable.Id == id).Index;

	private static Entity SingleEntity(GameWorld world)
	{
		var entities = new Entity[1];
		var query = new QueryDescription();
		world.World.GetEntities(in query, entities);
		return entities[0];
	}

	[Fact]
	public void JsonRoundTripPreservesTriggerSchemaAndBuildsProgram()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 64, 96));
		map.Regions.Add(new RegionDef
		{
			Id = "area",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(32, 32) },
		});
		map.Regions.Add(new RegionDef
		{
			Id = "range",
			Shape = new CircleRegionShapeDef { Position = P(16, 16), Radius = (Fixed64)8 },
		});
		map.Variables.Add(new VariableDef { Id = "enabled", InitialValue = TriggerValue.FromBool(false) });
		map.Variables.Add(new VariableDef { Id = "count", InitialValue = TriggerValue.FromInt(5) });
		map.Triggers.Add(Trigger("caller", [new MapStartEventDef()],
		[
			new SetVariableActionDef { Variable = "enabled", Value = TriggerValue.FromBool(true) },
			new CallTriggerActionDef { Trigger = "sub" },
		],
		TriggerMode.Once,
		conditions: [Compare("count", TriggerComparison.GreaterOrEqual, TriggerValue.FromInt(5))]));
		map.Triggers.Add(Never("sub", [Spawn(owner: 7, rotation: 1)]));

		var json = JsonSerializer.Serialize(map, _content.Schema.Options);
		Assert.Contains("\"mode\":\"once\"", json);
		Assert.Contains("\"type\":\"mapStart\"", json);
		Assert.Contains("\"type\":\"never\"", json);
		Assert.Contains("\"operator\":\">=\"", json);
		Assert.Contains("\"type\":\"spawnUnit\"", json);
		Assert.Contains("\"type\":\"setVariable\"", json);
		Assert.Contains("\"type\":\"callTrigger\"", json);
		Assert.Contains("\"rotation\":1", json);

		var restored = JsonSerializer.Deserialize<Map>(json, _content.Schema.Options);
		Assert.Equal(3, restored.Regions.Count);
		Assert.Equal(2, restored.Variables.Count);
		Assert.Equal(2, restored.Triggers.Count);
		Assert.IsType<RectRegionShapeDef>(restored.Regions[1].Shape);
		Assert.IsType<CircleRegionShapeDef>(restored.Regions[2].Shape);
		Assert.Equal(TriggerValue.FromBool(false), restored.Variables[0].InitialValue);
		Assert.Equal(TriggerValue.FromInt(5), restored.Variables[1].InitialValue);
		Assert.Equal(TriggerMode.Once, restored.Triggers[0].Mode);
		var compare = Assert.IsType<VariableCompareConditionDef>(Assert.Single(restored.Triggers[0].Conditions));
		Assert.Equal(TriggerComparison.GreaterOrEqual, compare.Operator);

		var gameMap = GameMap.Build(restored, _content);
		Assert.Equal(2, gameMap.Program.Triggers.Count);
		Assert.Equal(2, gameMap.Program.Variables.Count);
		Assert.Equal(3, gameMap.Program.Regions.Count);
		Assert.Empty(gameMap.Program.Warnings);

		var exported = gameMap.Export();
		Assert.Equal(3, exported.Regions.Count);
		Assert.Equal(2, exported.Triggers.Count);
		Assert.Equal(2, exported.Variables.Count);

		var roundTrip = JsonSerializer.Serialize(exported, _content.Schema.Options);
		var again = JsonSerializer.Deserialize<Map>(roundTrip, _content.Schema.Options);
		Assert.Equal(2, again.Triggers.Count);
		Assert.Equal(TriggerMode.Once, again.Triggers[0].Mode);
	}

	[Fact]
	public void MapStartSpawnsUnitAtPointAndDoesNotFireAgain()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 64, 96));
		map.Triggers.Add(MapStart("spawn", [Spawn(owner: 3, rotation: 1)]));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		world.Dispatcher.Register(new SpawnEntityApplier());

		core.Step();

		Assert.Equal(1, world.Tick);
		Assert.Equal(1, world.World.Size);
		var entity = SingleEntity(world);
		var transform = world.World.Get<TransformComponent>(entity);
		Assert.Equal(new Vector2d((Fixed64)64, (Fixed64)96), transform.Position);
		Assert.Equal((Fixed64)1, transform.Rotation);
		Assert.Equal(3, world.World.Get<OwnerComponent>(entity).PlayerId);
		var index = TriggerIndex(world, "spawn");
		Assert.Equal(1, world.Triggers.GetState(index).FiredCount);
		Assert.True(world.Triggers.IsEnabled(index));

		core.Step();

		Assert.Equal(2, world.Tick);
		Assert.Equal(1, world.World.Size);
		Assert.Equal(1, world.Triggers.GetState(index).FiredCount);
	}

	[Fact]
	public void JsonRejectsMissingRequiredTriggerFields()
	{
		const string missingOwner = """
			{
				"width": 2,
				"height": 2,
				"regions": [
					{ "id": "spawn", "shape": { "type": "point", "position": [0, 0] } }
				],
				"triggers": [
					{
						"id": "t",
						"events": [ { "type": "mapStart" } ],
						"actions": [ { "type": "spawnUnit", "entity": "unit", "at": "spawn" } ]
					}
				]
			}
			""";
		Assert.ThrowsAny<Exception>(() =>
			JsonSerializer.Deserialize<Map>(missingOwner, _content.Schema.Options));

		const string missingInitialValue = """
			{
				"width": 2,
				"height": 2,
				"variables": [ { "id": "x" } ]
			}
			""";
		Assert.ThrowsAny<Exception>(() =>
			JsonSerializer.Deserialize<Map>(missingInitialValue, _content.Schema.Options));
	}

	[Fact]
	public void JsonTriggerParseErrorsUseCurrentLanguage()
	{
		const string invalidVariableValue = """
			{
				"width": 2,
				"height": 2,
				"variables": [ { "id": "flag", "initialValue": "yes" } ]
			}
			""";

		const string invalidModeType = """
			{
				"width": 2,
				"height": 2,
				"triggers": [ { "id": "t", "mode": 3 } ]
			}
			""";

		const string unknownMode = """
			{
				"width": 2,
				"height": 2,
				"triggers": [ { "id": "t", "mode": "sometimes" } ]
			}
			""";

		const string invalidComparisonType = """
			{
				"width": 2,
				"height": 2,
				"variables": [ { "id": "flag", "initialValue": true } ],
				"triggers": [
					{
						"id": "t",
						"events": [ { "type": "mapStart" } ],
						"conditions": [ { "type": "variableCompare", "variable": "flag", "operator": 1, "value": true } ]
					}
				]
			}
			""";

		const string unknownComparison = """
			{
				"width": 2,
				"height": 2,
				"variables": [ { "id": "flag", "initialValue": true } ],
				"triggers": [
					{
						"id": "t",
						"events": [ { "type": "mapStart" } ],
						"conditions": [ { "type": "variableCompare", "variable": "flag", "operator": "~", "value": true } ]
					}
				]
			}
			""";

		AssertTriggerParseError(invalidVariableValue, "trigger 变量值必须是 JSON 布尔值或整数。");
		AssertTriggerParseError(invalidModeType, "trigger 的 mode 必须是字符串");
		AssertTriggerParseError(unknownMode, "未知的 trigger mode");
		AssertTriggerParseError(invalidComparisonType, "trigger 的比较运算符必须是字符串");
		AssertTriggerParseError(unknownComparison, "未知的 trigger 比较运算符");
	}

	private void AssertTriggerParseError(string json, string expectedMessage)
	{
		var exception = Assert.ThrowsAny<Exception>(() =>
			JsonSerializer.Deserialize<Map>(json, _content.Schema.Options));
		Assert.Contains(expectedMessage, exception.Message);
	}

	[Fact]
	public void CallTriggerSkipsTargetConditionsAndCanBeReused()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Variables.Add(new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(Never("sub", [Spawn()], conditions:
		[
			Compare("flag", TriggerComparison.Equal, TriggerValue.FromBool(true)),
		]));
		map.Triggers.Add(MapStart("caller", [Call("sub"), Call("sub")], TriggerMode.Once));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		world.Dispatcher.Register(new SpawnEntityApplier());

		core.Step();

		var sub = TriggerIndex(world, "sub");
		var caller = TriggerIndex(world, "caller");
		Assert.Equal(2, world.World.Size);
		Assert.Equal(2, world.Triggers.GetState(sub).FiredCount);
		Assert.True(world.Triggers.IsEnabled(sub));
		Assert.False(world.Triggers.GetVariable(VariableIndex(world, "flag")).AsBool);
		Assert.Equal(1, world.Triggers.GetState(caller).FiredCount);
		Assert.False(world.Triggers.IsEnabled(caller));
	}

	[Fact]
	public void CallTriggerRunsInlineAndHonorsOnceAndEnabled()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Variables.Add(new VariableDef { Id = "order", InitialValue = TriggerValue.FromInt(0) });
		map.Triggers.Add(Never("sub", [Set("order", TriggerValue.FromInt(1))], TriggerMode.Once));
		map.Triggers.Add(Never("disabled", [Set("order", TriggerValue.FromInt(9))], enabled: false));
		map.Triggers.Add(MapStart("caller",
		[
			Call("sub"),
			Set("order", TriggerValue.FromInt(2)),
			Call("disabled"),
		], TriggerMode.Once));
		map.Triggers.Add(MapStart("caller2", [Call("sub")], TriggerMode.Once));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));

		core.Step();

		Assert.Equal(2, world.Triggers.GetVariable(VariableIndex(world, "order")).AsInt);
		var sub = TriggerIndex(world, "sub");
		Assert.Equal(1, world.Triggers.GetState(sub).FiredCount);
		Assert.False(world.Triggers.IsEnabled(sub));
		var disabled = TriggerIndex(world, "disabled");
		Assert.Equal(0, world.Triggers.GetState(disabled).FiredCount);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, "caller")).FiredCount);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, "caller2")).FiredCount);
	}

	[Fact]
	public void ConditionsAreCombinedAndEvaluatedInDeclarationOrder()
	{
		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "enabled", InitialValue = TriggerValue.FromBool(false) });
		map.Variables.Add(new VariableDef { Id = "before", InitialValue = TriggerValue.FromInt(0) });
		map.Variables.Add(new VariableDef { Id = "after", InitialValue = TriggerValue.FromInt(0) });
		map.Variables.Add(new VariableDef { Id = "n", InitialValue = TriggerValue.FromInt(5) });
		foreach (var name in new[] { "eq", "neq", "gt", "ge", "lt", "le", "wrong" })
			map.Variables.Add(new VariableDef { Id = name, InitialValue = TriggerValue.FromInt(0) });

		map.Triggers.Add(MapStart("gateBefore", [Set("before", TriggerValue.FromInt(1))], conditions:
		[
			Compare("enabled", TriggerComparison.Equal, TriggerValue.FromBool(true)),
		]));
		map.Triggers.Add(MapStart("setEnabled", [Set("enabled", TriggerValue.FromBool(true))]));
		map.Triggers.Add(MapStart("gateAfter", [Set("after", TriggerValue.FromInt(1))], conditions:
		[
			Compare("enabled", TriggerComparison.Equal, TriggerValue.FromBool(true)),
			Compare("n", TriggerComparison.Equal, TriggerValue.FromInt(5)),
		]));
		map.Triggers.Add(MapStart("eq", [Set("eq", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.Equal, TriggerValue.FromInt(5)),
		]));
		map.Triggers.Add(MapStart("neq", [Set("neq", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.NotEqual, TriggerValue.FromInt(5)),
		]));
		map.Triggers.Add(MapStart("gt", [Set("gt", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.Greater, TriggerValue.FromInt(4)),
		]));
		map.Triggers.Add(MapStart("ge", [Set("ge", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.GreaterOrEqual, TriggerValue.FromInt(5)),
		]));
		map.Triggers.Add(MapStart("lt", [Set("lt", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.Less, TriggerValue.FromInt(6)),
		]));
		map.Triggers.Add(MapStart("le", [Set("le", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.LessOrEqual, TriggerValue.FromInt(5)),
		]));
		map.Triggers.Add(MapStart("wrong", [Set("wrong", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.Greater, TriggerValue.FromInt(5)),
		]));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		core.Step();

		long Value(string id) => world.Triggers.GetVariable(VariableIndex(world, id)).AsInt;
		Assert.True(world.Triggers.GetVariable(VariableIndex(world, "enabled")).AsBool);
		Assert.Equal(0, Value("before"));
		Assert.Equal(1, Value("after"));
		Assert.Equal(1, Value("eq"));
		Assert.Equal(0, Value("neq"));
		Assert.Equal(1, Value("gt"));
		Assert.Equal(1, Value("ge"));
		Assert.Equal(1, Value("lt"));
		Assert.Equal(1, Value("le"));
		Assert.Equal(0, Value("wrong"));
		Assert.Equal(0, world.Triggers.GetState(TriggerIndex(world, "gateBefore")).FiredCount);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, "gateAfter")).FiredCount);
	}

	[Fact]
	public void RepeatedEventsFireInOrderAndOnceStopsAtFirstSuccess()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(Trigger("multi", [new MapStartEventDef(), new MapStartEventDef()], [Spawn()]));
		map.Triggers.Add(Trigger("single", [new MapStartEventDef(), new MapStartEventDef()], [Spawn()],
			TriggerMode.Once));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		world.Dispatcher.Register(new SpawnEntityApplier());

		core.Step();

		Assert.Equal(3, world.World.Size);
		var multi = TriggerIndex(world, "multi");
		var single = TriggerIndex(world, "single");
		Assert.Equal(2, world.Triggers.GetState(multi).FiredCount);
		Assert.True(world.Triggers.IsEnabled(multi));
		Assert.Equal(1, world.Triggers.GetState(single).FiredCount);
		Assert.False(world.Triggers.IsEnabled(single));
	}

	[Fact]
	public void JsonRoundTripSupportsEveryTickAndRegionCrossingEvents()
	{
		var map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "area",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(100, 100) },
		});
		map.Triggers.Add(Trigger("timer", [new EveryTickEventDef { Tick = 5 }], []));
		map.Triggers.Add(Trigger("enter", [new EnterEventDef { Region = "area" }], []));
		map.Triggers.Add(Trigger("exit", [new ExitEventDef { Region = "area" }], []));

		var json = JsonSerializer.Serialize(map, _content.Schema.Options);
		Assert.Contains("\"type\":\"everyTick\"", json);
		Assert.Contains("\"tick\":5", json);
		Assert.Contains("\"type\":\"enter\"", json);
		Assert.Contains("\"type\":\"exit\"", json);
		Assert.Contains("\"region\":\"area\"", json);

		var restored = JsonSerializer.Deserialize<Map>(json, _content.Schema.Options);
		Assert.Equal(3, restored.Triggers.Count);
		Assert.Equal(5, Assert.IsType<EveryTickEventDef>(Assert.Single(restored.Triggers[0].Events)).Tick);
		Assert.Equal("area", Assert.IsType<EnterEventDef>(Assert.Single(restored.Triggers[1].Events)).Region);
		Assert.Equal("area", Assert.IsType<ExitEventDef>(Assert.Single(restored.Triggers[2].Events)).Region);
		Assert.Equal(3, GameMap.Build(restored, _content).Program.Triggers.Count);
	}

	[Fact]
	public void EveryTickFiresOnFirstTickAndThenAtInterval()
	{
		var map = new Map(2, 2);
		map.Triggers.Add(Trigger("everyTick", [new EveryTickEventDef { Tick = 1 }], []));
		map.Triggers.Add(Trigger("everyThreeTicks", [new EveryTickEventDef { Tick = 3 }], []));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));

		long Fired(string id) => world.Triggers.GetState(TriggerIndex(world, id)).FiredCount;

		for (var tick = 1; tick <= 7; tick++)
		{
			core.Step();
			Assert.Equal(tick, Fired("everyTick"));
			Assert.Equal((tick - 1) / 3 + 1, Fired("everyThreeTicks"));
		}
	}

	[Fact]
	public void EnterAndExitFireOnlyOnTheCrossingTick()
	{
		var map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "area",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(50, 50) },
		});
		map.Variables.Add(new VariableDef { Id = "gate", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(Trigger("enter", [new EnterEventDef { Region = "area" }], []));
		map.Triggers.Add(Trigger("exit", [new ExitEventDef { Region = "area" }], []));
		map.Triggers.Add(Trigger("gated", [new EnterEventDef { Region = "area" }], [], conditions:
		[
			Compare("gate", TriggerComparison.Equal, TriggerValue.FromBool(true)),
		]));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		var entity = world.World.Create(new TransformComponent
		{
			Position = P(-10, 10),
			PreviousPosition = P(-10, 10),
		});
		world.Units.Register(entity);

		void Move(int fromX, int fromY, int toX, int toY)
		{
			entity.Set(new TransformComponent
			{
				Position = P(toX, toY),
				PreviousPosition = P(fromX, fromY),
			});
		}

		long Fired(string id) => world.Triggers.GetState(TriggerIndex(world, id)).FiredCount;

		world.Triggers.Step(world);
		Assert.Equal(0, Fired("enter"));
		Assert.Equal(0, Fired("exit"));

		Move(-10, 10, 10, 10);
		world.Triggers.Step(world);
		Assert.Equal(1, Fired("enter"));
		Assert.Equal(0, Fired("exit"));
		Assert.Equal(0, Fired("gated"));

		Move(10, 10, 20, 20);
		world.Triggers.Step(world);
		Assert.Equal(1, Fired("enter"));
		Assert.Equal(0, Fired("exit"));

		world.Triggers.SetVariable(VariableIndex(world, "gate"), TriggerValue.FromBool(true));
		world.Triggers.Step(world);
		Assert.Equal(0, Fired("gated"));

		Move(20, 20, 60, 60);
		world.Triggers.Step(world);
		Assert.Equal(1, Fired("enter"));
		Assert.Equal(1, Fired("exit"));
		Assert.Equal(0, Fired("gated"));

		Move(60, 60, 30, 30);
		world.Triggers.Step(world);
		Assert.Equal(2, Fired("enter"));
		Assert.Equal(1, Fired("gated"));
	}

	[Fact]
	public void BuildRejectsInvalidEventDefinitions()
	{
		var map = new Map(2, 2);
		map.Triggers.Add(Trigger("timer", [new EveryTickEventDef { Tick = 0 }], []));
		AssertBuildError(map, "必须为正整数");

		map = new Map(2, 2);
		map.Triggers.Add(Trigger("enter", [new EnterEventDef()], []));
		AssertBuildError(map, "缺少 region");

		map = new Map(2, 2);
		map.Triggers.Add(Trigger("exit", [new ExitEventDef()], []));
		AssertBuildError(map, "缺少 region");

		map = new Map(2, 2);
		map.Triggers.Add(Trigger("enter", [new EnterEventDef { Region = "missing" }], []));
		AssertBuildError(map, "未定义区域");

		map = new Map(2, 2);
		map.Triggers.Add(Trigger("exit", [new ExitEventDef { Region = "missing" }], []));
		AssertBuildError(map, "未定义区域");
	}

	[Fact]
	public void CallDepthGuardStopsRunawayChains()
	{
		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "reached", InitialValue = TriggerValue.FromInt(0) });
		for (var i = 0; i <= TriggerRuntime.MaxCallDepth; i++)
		{
			map.Triggers.Add(Trigger(
				$"t{i}",
				[i == 0 ? new MapStartEventDef() : new NeverEventDef()],
				[Call($"t{i + 1}")]));
		}

		map.Triggers.Add(Never($"t{TriggerRuntime.MaxCallDepth + 1}",
			[Set("reached", TriggerValue.FromInt(1))]));

		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		core.Step();

		Assert.Equal(0, world.Triggers.GetVariable(VariableIndex(world, "reached")).AsInt);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, "t0")).FiredCount);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, $"t{TriggerRuntime.MaxCallDepth}")).FiredCount);
		Assert.Equal(0, world.Triggers.GetState(
			TriggerIndex(world, $"t{TriggerRuntime.MaxCallDepth + 1}")).FiredCount);
	}

	[Fact]
	public void BuildRejectsUnknownReferencesAndNonPointSpawnRegions()
	{
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("badEntity", [Spawn(entity: "missing")]));
		AssertBuildError(map, "未注册实体");

		AddUnit();
		map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("missingRegion", [Spawn(at: "missing")]));
		AssertBuildError(map, "未定义区域");

		map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "area",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(32, 32) },
		});
		map.Triggers.Add(MapStart("wrongShape", [Spawn(at: "area")]));
		AssertBuildError(map, "必须是 point");

		map = new Map(2, 2);
		map.Triggers.Add(MapStart("badCall", [Call("missing")]));
		AssertBuildError(map, "未定义触发器");
	}

	[Fact]
	public void BuildRejectsCyclesDuplicateIdsAndEmptyEvents()
	{
		var map = new Map(2, 2);
		map.Triggers.Add(Never("a", [Call("b")]));
		map.Triggers.Add(Never("b", [Call("a")]));
		AssertBuildError(map, "a -> b -> a");

		map = new Map(2, 2);
		map.Triggers.Add(Never("self", [Call("self")]));
		AssertBuildError(map, "self -> self");

		map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "x", InitialValue = TriggerValue.FromInt(0) });
		map.Variables.Add(new VariableDef { Id = "x", InitialValue = TriggerValue.FromInt(1) });
		map.Regions.Add(PointRegion("spawn", 1, 1));
		map.Regions.Add(PointRegion("spawn", 2, 2));
		map.Triggers.Add(Never("same", [Set("x", TriggerValue.FromInt(2))]));
		map.Triggers.Add(Never("same", [Set("x", TriggerValue.FromInt(3))]));
		map.Triggers.Add(Trigger("empty", [], []));
		AssertBuildError(map, "重复的变量");
		AssertBuildError(map, "重复的区域");
		AssertBuildError(map, "重复的触发器");
		AssertBuildError(map, "至少需要一个事件");
	}

	[Fact]
	public void BuildRejectsTypeMismatchesBoolOrderingAndInvalidShapes()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(MapStart("boolOrder", [Set("flag", TriggerValue.FromBool(true))], conditions:
		[
			Compare("flag", TriggerComparison.Greater, TriggerValue.FromBool(false)),
		]));
		AssertBuildError(map, "只能使用 == 或 !=");

		map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "n", InitialValue = TriggerValue.FromInt(0) });
		map.Triggers.Add(MapStart("setWrong", [Set("n", TriggerValue.FromBool(true))]));
		AssertBuildError(map, "类型不一致");

		map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "n", InitialValue = TriggerValue.FromInt(0) });
		map.Triggers.Add(MapStart("cmpWrong", [Set("n", TriggerValue.FromInt(1))], conditions:
		[
			Compare("n", TriggerComparison.Equal, TriggerValue.FromBool(true)),
		]));
		AssertBuildError(map, "类型不一致");

		map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "bad",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(-1, 4) },
		});
		AssertBuildError(map, "形状无效");

		map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "bad",
			Shape = new CircleRegionShapeDef { Position = P(0, 0), Radius = (Fixed64)(-1) },
		});
		AssertBuildError(map, "形状无效");
	}

	[Fact]
	public void NeverOnlyUnreferencedTriggerProducesWarning()
	{
		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "x", InitialValue = TriggerValue.FromInt(0) });
		map.Triggers.Add(Never("orphan", [Set("x", TriggerValue.FromInt(1))]));

		var warnings = GameMap.Build(map, _content).Program.Warnings;
		Assert.Contains(warnings, warning => warning.Contains("never") && warning.Contains("orphan"));

		map.Triggers.Add(MapStart("caller", [Call("orphan")], TriggerMode.Once));
		Assert.Empty(GameMap.Build(map, _content).Program.Warnings);
	}

	[Fact]
	public void CustomConditionAndActionCanBeRegisteredAtRuntime()
	{
		using var context = new ModContext(new BaseMod(), _content);
		context.AddTriggerCondition(new ConstantConditionCompiler());
		context.AddTriggerAction(new SetBoolActionCompiler());

		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "done", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(Trigger("custom", [new MapStartEventDef()],
			[new SetBoolActionDef { Variable = "done", Value = true }],
			conditions: [new ConstantConditionDef { Expected = true }]));
		map.Triggers.Add(Trigger("blocked", [new MapStartEventDef()],
			[new SetBoolActionDef { Variable = "done", Value = false }],
			conditions: [new ConstantConditionDef { Expected = false }]));

		var json = JsonSerializer.Serialize(map, _content.Schema.Options);
		Assert.Contains("\"type\":\"constantCondition\"", json);
		Assert.Contains("\"type\":\"setBool\"", json);

		var restored = JsonSerializer.Deserialize<Map>(json, _content.Schema.Options);
		using var core = new GameCore(_content);
		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(restored, _content));
		core.Step();

		Assert.True(world.Triggers.GetVariable(VariableIndex(world, "done")).AsBool);
		Assert.Equal(1, world.Triggers.GetState(TriggerIndex(world, "custom")).FiredCount);
		Assert.Equal(0, world.Triggers.GetState(TriggerIndex(world, "blocked")).FiredCount);
	}

	[Fact]
	public void ModContextReturnsCustomTriggerRegistrations()
	{
		using var context = new ModContext(new BaseMod(), _content);
		context.AddTriggerCondition(new ConstantConditionCompiler());
		context.AddTriggerAction(new SetBoolActionCompiler());
		context.Return();

		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "done", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(Trigger("custom", [new MapStartEventDef()],
			[new SetBoolActionDef { Variable = "done", Value = true }],
			conditions: [new ConstantConditionDef()]));

		AssertBuildError(map, "不支持的 condition");
		AssertBuildError(map, "不支持的 action");
	}

	[Fact]
	public void FreshContentHasNoBaseTriggerCompilers()
	{
		var emptyContent = GameContent.CreateDefault();
		emptyContent.Localization.SetLanguage("zh-CN");

		var map = new Map(2, 2);
		map.Variables.Add(new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) });
		map.Triggers.Add(MapStart("check", [], conditions:
		[
			Compare("flag", TriggerComparison.Equal, TriggerValue.FromBool(true)),
		]));

		AssertBuildError(emptyContent, map, "不支持的 condition");
	}

	private void AssertBuildError(Map map, string expectedMessage)
		=> AssertBuildError(_content, map, expectedMessage);

	private static void AssertBuildError(GameContent content, Map map, string expectedMessage)
	{
		var exception = Assert.Throws<MapException>(() => GameMap.Build(map, content));
		Assert.Contains(expectedMessage, exception.Message);
	}

	[Fact]
	public async Task SnapshotPreservesTickTriggerStateAndVariables()
	{
		AddUnit();
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 64, 64));
		map.Variables.Add(new VariableDef { Id = "flag", InitialValue = TriggerValue.FromBool(false) });
		map.Variables.Add(new VariableDef { Id = "counter", InitialValue = TriggerValue.FromInt(0) });
		map.Triggers.Add(MapStart("parent",
		[
			Call("worker"),
			Set("flag", TriggerValue.FromBool(true)),
			Spawn(owner: 2),
		], TriggerMode.Once));
		map.Triggers.Add(Never("worker", [Set("counter", TriggerValue.FromInt(42))]));

		using var source = new GameCore(_content);
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		sourceWorld.Dispatcher.Register(new SpawnEntityApplier());
		source.Step();

		Assert.Equal(1, sourceWorld.Tick);
		Assert.Equal(1, sourceWorld.World.Size);
		Assert.True(sourceWorld.Triggers.GetVariable(VariableIndex(sourceWorld, "flag")).AsBool);
		Assert.Equal(42, sourceWorld.Triggers.GetVariable(VariableIndex(sourceWorld, "counter")).AsInt);
		Assert.Equal(1, sourceWorld.Triggers.GetState(TriggerIndex(sourceWorld, "parent")).FiredCount);
		Assert.False(sourceWorld.Triggers.IsEnabled(TriggerIndex(sourceWorld, "parent")));
		Assert.Equal(1, sourceWorld.Triggers.GetState(TriggerIndex(sourceWorld, "worker")).FiredCount);

		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, _content, TestContext.Current.CancellationToken);

		using var target = new GameCore(_content);
		var retained = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), _content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Same(retained, target.GetWorld(WorldKey.Primary));
		Assert.Equal(1, retained.Tick);
		Assert.Equal(1, retained.World.Size);
		var restoredFlag = retained.Triggers.GetVariable(VariableIndex(retained, "flag")).AsBool;
		Assert.True(restoredFlag);
		Assert.Equal(42, retained.Triggers.GetVariable(VariableIndex(retained, "counter")).AsInt);
		Assert.Equal(1, retained.Triggers.GetState(TriggerIndex(retained, "parent")).FiredCount);
		Assert.False(retained.Triggers.IsEnabled(TriggerIndex(retained, "parent")));
		Assert.Equal(1, retained.Triggers.GetState(TriggerIndex(retained, "worker")).FiredCount);
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));

		retained.Dispatcher.Register(new SpawnEntityApplier());
		source.Resume();
		target.Resume();
		source.Step();
		target.Step();

		Assert.Equal(2, sourceWorld.Tick);
		Assert.Equal(2, retained.Tick);
		Assert.Equal(1, retained.World.Size);
		Assert.Equal(1, retained.Triggers.GetState(TriggerIndex(retained, "parent")).FiredCount);
		Assert.Equal(1, retained.Triggers.GetState(TriggerIndex(retained, "worker")).FiredCount);
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));
	}

	[Fact]
	public async Task PlayerSpawnPointRoundTripsJsonSpawnsFactionBaseAndPreservesSnapshot()
	{
		AddBuilding("alphaBase", maxHealth: 500);
		AddBuilding("betaBase", maxHealth: 800);
		AddFaction("alpha", baseUnit: "alphaBase");
		AddFaction("beta", baseUnit: "betaBase");

		var up = new Vector2d(Fixed64.Zero, -Fixed64.One);
		var right = new Vector2d(Fixed64.One, Fixed64.Zero);

		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("p0", 64, 96));
		map.Regions.Add(PointRegion("p1", 192, 160));
		map.Triggers.Add(MapStart("spawnPlayers",
		[
			PlayerSpawn("p0", owner: 0, rotation: up),
			PlayerSpawn("p1", owner: 1),
		], TriggerMode.Once));

		var json = JsonSerializer.Serialize(map, _content.Schema.Options);
		Assert.Contains("\"type\":\"playerSpawnPoint\"", json);
		Assert.Contains("\"at\":\"p0\"", json);
		Assert.Contains("\"owner\":0", json);
		Assert.Contains("\"rotation\":[0,-1]", json);
		Assert.Contains("\"at\":\"p1\"", json);
		Assert.Contains("\"owner\":1", json);

		var restored = JsonSerializer.Deserialize<Map>(json, _content.Schema.Options);
		var actions = Assert.Single(restored.Triggers).Actions;
		Assert.Equal(2, actions.Count);
		var a0 = Assert.IsType<PlayerSpawnPointActionDef>(actions[0]);
		Assert.Equal("p0", a0.At);
		Assert.Equal(0, a0.Owner);
		Assert.Equal(up, a0.Rotation);
		var a1 = Assert.IsType<PlayerSpawnPointActionDef>(actions[1]);
		Assert.Equal("p1", a1.At);
		Assert.Equal(1, a1.Owner);
		Assert.Equal(right, a1.Rotation);

		const string missingOwner = """
			{
				"width": 2,
				"height": 2,
				"regions": [
					{ "id": "p0", "shape": { "type": "point", "position": [0, 0] } }
				],
				"triggers": [
					{
						"id": "t",
						"events": [ { "type": "mapStart" } ],
						"actions": [ { "type": "playerSpawnPoint", "at": "p0" } ]
					}
				]
			}
			""";
		Assert.ThrowsAny<Exception>(() =>
			JsonSerializer.Deserialize<Map>(missingOwner, _content.Schema.Options));

		const string missingAt = """
			{
				"width": 2,
				"height": 2,
				"triggers": [
					{
						"id": "t",
						"events": [ { "type": "mapStart" } ],
						"actions": [ { "type": "playerSpawnPoint", "owner": 0 } ]
					}
				]
			}
			""";
		Assert.ThrowsAny<Exception>(() =>
			JsonSerializer.Deserialize<Map>(missingAt, _content.Schema.Options));

		using var source = new GameCore(_content);
		source.SetPlayerTeam(0, 0);
		source.SetPlayerFaction(0, "base:faction/alpha");
		source.SetPlayerTeam(1, 1);
		source.SetPlayerFaction(1, "base:faction/beta");
		var sourceWorld = source.CreateWorld(WorldKey.Primary, GameMap.Build(restored, _content));
		sourceWorld.Dispatcher.Register(new SpawnEntityApplier());

		source.Step();

		Assert.Equal(2, sourceWorld.World.Size);
		var entities = new Entity[2];
		var query = new QueryDescription();
		sourceWorld.World.GetEntities(in query, entities);

		var p0Entity = entities.Single(e => sourceWorld.World.Get<OwnerComponent>(e).PlayerId == 0);
		var p1Entity = entities.Single(e => sourceWorld.World.Get<OwnerComponent>(e).PlayerId == 1);

		var p0Transform = sourceWorld.World.Get<TransformComponent>(p0Entity);
		Assert.Equal(new Vector2d((Fixed64)64, (Fixed64)96), p0Transform.Position);
		Assert.Equal(FixedMath.Atan2(-Fixed64.One, Fixed64.Zero), p0Transform.Rotation);
		Assert.Equal(500, sourceWorld.World.Get<HealthComponent>(p0Entity).MaxHealth);
		Assert.Equal(0, source.GetPlayerTeam(0));

		var p1Transform = sourceWorld.World.Get<TransformComponent>(p1Entity);
		Assert.Equal(new Vector2d((Fixed64)192, (Fixed64)160), p1Transform.Position);
		Assert.Equal(Fixed64.Zero, p1Transform.Rotation);
		Assert.Equal(800, sourceWorld.World.Get<HealthComponent>(p1Entity).MaxHealth);
		Assert.Equal(1, source.GetPlayerTeam(1));

		source.Pause();
		var bytes = await GameSnapshot.CaptureAsync(source, TestContext.Current.CancellationToken);
		var snapshot = await GameSnapshot.DecodeAsync(bytes, _content, TestContext.Current.CancellationToken);

		using var target = new GameCore(_content);
		var targetWorld = target.CreateWorld(WorldKey.Primary, GameMap.Build(new Map(1, 1), _content));
		target.Pause();
		snapshot.Apply(target);

		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));

		targetWorld.Dispatcher.Register(new SpawnEntityApplier());
		source.Resume();
		target.Resume();
		source.Step();
		target.Step();

		Assert.Equal(2, targetWorld.World.Size);
		Assert.Equal(GameSnapshot.ComputeStateHash(source), GameSnapshot.ComputeStateHash(target));
	}

	[Fact]
	public void PlayerSpawnPointSilentlySkipsMissingPlayerFactionOrBaseUnit()
	{
		AddBuilding("hq", maxHealth: 500);
		AddFaction("noBase", baseUnit: null);
		AddFaction("withBase", baseUnit: "hq");

		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("spawnPlayers",
		[
			PlayerSpawn(),
			PlayerSpawn(owner: 1),
			PlayerSpawn(owner: 2),
			PlayerSpawn(owner: 3),
			PlayerSpawn(owner: 4, rotation: Vector2d.Zero),
		]));

		using var core = new GameCore(_content);
		// Player 0 is absent from core.Players.
		core.GetOrCreatePlayer(1); // FactionId = null.
		core.SetPlayerFaction(2, "base:faction/missing");
		core.SetPlayerFaction(3, "base:faction/noBase");
		core.SetPlayerFaction(4, "base:faction/withBase");

		var world = core.CreateWorld(WorldKey.Primary, GameMap.Build(map, _content));
		world.Dispatcher.Register(new SpawnEntityApplier());

		core.Step();

		Assert.Equal(1, world.World.Size);
		var entity = SingleEntity(world);
		Assert.Equal(4, world.World.Get<OwnerComponent>(entity).PlayerId);
		Assert.Equal(500, world.World.Get<HealthComponent>(entity).MaxHealth);
		Assert.Equal(Fixed64.Zero, world.World.Get<TransformComponent>(entity).Rotation);
	}

	[Fact]
	public void PlayerSpawnPointRejectsInvalidOwnerAndRegion()
	{
		var map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("negOne", [PlayerSpawn(owner: -1)]));
		AssertBuildError(map, "玩家 ID 必须为非负整数");

		map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("negTwo", [PlayerSpawn(owner: -2)]));
		AssertBuildError(map, "玩家 ID 必须为非负整数");

		map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("missingAt", [PlayerSpawn(at: "")]));
		AssertBuildError(map, "缺少 at");

		map = new Map(2, 2);
		map.Regions.Add(PointRegion("spawn", 32, 32));
		map.Triggers.Add(MapStart("undefinedAt", [PlayerSpawn(at: "missing")]));
		AssertBuildError(map, "未定义区域");

		map = new Map(2, 2);
		map.Regions.Add(new RegionDef
		{
			Id = "area",
			Shape = new RectRegionShapeDef { Position = P(0, 0), Size = P(32, 32) },
		});
		map.Triggers.Add(MapStart("rectAt", [PlayerSpawn(at: "area")]));
		AssertBuildError(map, "必须是 point");
	}

	[ContentTypeName("constantCondition")]
	public sealed class ConstantConditionDef : TriggerConditionDef
	{
		public bool Expected { get; set; } = true;
	}

	[ContentTypeName("setBool")]
	public sealed class SetBoolActionDef : TriggerActionDef
	{
		public string Variable { get; set; } = string.Empty;

		public bool Value { get; set; }
	}

	private sealed class ConstantConditionCompiler : ITriggerConditionCompiler<ConstantConditionDef>
	{
		public ITriggerCondition Compile(ConstantConditionDef definition, TriggerCompileContext context)
			=> new ConstantCondition(definition.Expected);
	}

	private sealed class ConstantCondition(bool expected) : ITriggerCondition
	{
		public bool Evaluate(in TriggerContext context) => expected;
	}

	private sealed class SetBoolActionCompiler : ITriggerActionCompiler<SetBoolActionDef>
	{
		public ITriggerAction? Compile(SetBoolActionDef definition, TriggerCompileContext context)
		{
			if (!context.TryGetVariable(definition.Variable, out var variable))
			{
				context.AddError($"{context.TriggerLabel} 的 setBool 引用了未定义变量 \"{definition.Variable}\"。");
				return null;
			}

			if (variable.Type != TriggerVariableType.Bool)
			{
				context.AddError($"{context.TriggerLabel} 的 setBool 只能写入 bool 变量 \"{definition.Variable}\"。");
				return null;
			}

			return new SetBoolAction(variable.Index, definition.Value);
		}
	}

	private sealed class SetBoolAction(int variableIndex, bool value) : ITriggerAction
	{
		public void Execute(in TriggerContext context)
			=> context.Runtime.SetVariable(variableIndex, TriggerValue.FromBool(value));
	}
}
