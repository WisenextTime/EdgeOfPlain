using System;
using System.Collections.Generic;
using System.Numerics;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Api.UI.Hud;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Game;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Maps;
using EdgeOfPlain.Core.Game.Pathfinding;
using EdgeOfPlain.Core.Game.Worlds;
using FixedMathSharp;

namespace EdgeOfPlain.Client.Api.Input;

public sealed class GameActionContext
{
	public GameActionContext(
		string actionId,
		InputTrigger trigger,
		IClientHost client,
		IMatchSessionView match,
		IInputState input,
		IReadOnlyList<UnitId> selectedUnits,
		Vector2 pointerScreenPosition,
		Vector2 pointerWorldPosition)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(actionId);
		ActionId = actionId;
		Trigger = trigger;
		Client = client ?? throw new ArgumentNullException(nameof(client));
		Match = match ?? throw new ArgumentNullException(nameof(match));
		Input = input ?? throw new ArgumentNullException(nameof(input));
		SelectedUnits = selectedUnits ?? throw new ArgumentNullException(nameof(selectedUnits));
		PointerScreenPosition = pointerScreenPosition;
		PointerWorldPosition = pointerWorldPosition;
		PointerWorldFixed = new Vector2d((Fixed64)pointerWorldPosition.X, (Fixed64)pointerWorldPosition.Y);
	}

	public string ActionId { get; }

	public InputTrigger Trigger { get; }

	public IClientHost Client { get; }

	public IMatchSessionView Match { get; }

	public IInputState Input { get; }

	public IReadOnlyList<UnitId> SelectedUnits { get; }

	public Vector2 PointerScreenPosition { get; }

	public Vector2 PointerWorldPosition { get; }

	public Vector2d PointerWorldFixed { get; }

	public GameContent Content => Match.Content;

	public GameCore? Core => Match.Core;

	public GameWorld? World => Match.World;

	public GameMap? GameMap => Match.GameMap;

	public int? LocalPlayerId => Match.LocalPlayerId;

	public int? LocalTeam => Match.LocalTeam;

	public bool HasSelection => SelectedUnits.Count > 0;

	public void SubmitCommand<TCommand>(in TCommand command) where TCommand : struct, INetworkCommand
		=> Match.SubmitCommand(in command);

	public UnitGroup CreateSelectedUnitGroup()
		=> SelectedUnits.Count == 0 ? UnitGroup.Empty : new UnitGroup([.. SelectedUnits]);
}
