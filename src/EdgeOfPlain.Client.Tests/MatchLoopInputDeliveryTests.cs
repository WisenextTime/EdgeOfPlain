using System;
using System.Diagnostics;
using System.Threading;
using Arch.Core;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Content.Base.Commands;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Time;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods.Loading;
using FixedMathSharp;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class MatchLoopInputDeliveryTests
{
	[Fact]
	public void SpawnCommandsSubmittedAcrossMultipleTurnsAtRenderCadenceAreNeverDropped()
	{
		using var engine = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod()],
			LoadModPackages = false,
		});

		var unitDef = engine.Content.Store.Resolve<EntityDef>("base:entity/nns-baseInfantry");
		var map = new Map(8, 8);

		using var session = MatchSession.Host(engine.Content, "Host", port: 0, local: true);
		using var loop = new MatchLoop(session);

		// Wait for host connection and start match.
		var deadline = Stopwatch.StartNew();
		while (!session.IsAdministrator && deadline.Elapsed < TimeSpan.FromSeconds(5))
		{
			loop.Poll();
			Thread.Sleep(5);
		}
		Assert.True(session.IsAdministrator);

		session.StartMatch(map);

		while (!loop.IsRunning && deadline.Elapsed < TimeSpan.FromSeconds(5))
		{
			loop.Poll();
			Thread.Sleep(5);
		}
		Assert.True(loop.IsRunning);

		const int expectedSpawns = 5;
		var spawned = 0;
		var nextSpawnAt = TimeSpan.FromMilliseconds(35);
		var start = Stopwatch.StartNew();
		var unitQuery = new QueryDescription().WithAll<TransformComponent, HealthComponent>();

		while (start.Elapsed < TimeSpan.FromSeconds(3))
		{
			loop.Poll();
			loop.Step(GameLoop.DefaultFixedStep);

			if (spawned < expectedSpawns && start.Elapsed >= nextSpawnAt)
			{
				var pos = new Vector2d((Fixed64)(40 + spawned * 32), (Fixed64)40);
				loop.Input.Add(new SpawnEntityCommand(unitDef, new TransformComponent
				{
					Position = pos,
					PreviousPosition = pos,
				})
				{
					WorldKey = loop.World!.Key,
					OwnerPlayerId = session.Client.PlayerId ?? 0,
					Team = spawned % 2 == 0 ? 0 : 2,
				});
				spawned++;
				nextSpawnAt += TimeSpan.FromMilliseconds(130);
			}

			if (loop.World is not null && loop.World.World.CountEntities(in unitQuery) == expectedSpawns)
				break;

			Thread.Sleep(16);
		}

		Assert.Equal(expectedSpawns, spawned);
		Assert.Equal(expectedSpawns, loop.World!.World.CountEntities(in unitQuery));
	}
}
