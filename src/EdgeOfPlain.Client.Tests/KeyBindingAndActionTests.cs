using System;
using System.Collections.Generic;
using System.Numerics;
using EdgeOfPlain.Client.Api.Input;
using EdgeOfPlain.Client.Input;
using EdgeOfPlain.Client.Api.Mods;
using EdgeOfPlain.Client.Mods;
using EdgeOfPlain.Client.Net;
using EdgeOfPlain.Client.Resource;
using EdgeOfPlain.Content.Base;
using EdgeOfPlain.Core.Framework.Input;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.Mods;
using EdgeOfPlain.Core.Mods.Loading;
using SFML.System;
using Xunit;

namespace EdgeOfPlain.Client.Tests;

public sealed class KeyBindingAndActionTests : IDisposable
{
	private readonly UiFonts _fonts = new();
	private readonly FakeRenderTarget _target = new() { Size = new Vector2u(1280, 720) };
	private readonly FakeUiSurface _ui = new(new Vector2u(1280, 720));
	private readonly FakeGameWindow _window = new();
	private readonly ClientContext _client;

	public KeyBindingAndActionTests()
	{
		_client = new ClientContext(_window, _fonts, _target, _ui);
	}

	public void Dispose()
	{
		_client.Dispose();
		_fonts.Dispose();
	}

	private record struct TestActionCommand(int Value) : INetworkCommand
	{
		public void Serialize(CommandWriter writer) => writer.WriteInt32(Value);

		public void Deserialize(CommandReader reader) => this = new TestActionCommand(reader.ReadInt32());
	}

	private sealed class TestActionApplier : ICommandApplier<TestActionCommand>
	{
		public void Apply(GameWorld world, in TestActionCommand command) { }
	}

	private sealed class TestActionMod : Mod
	{
		public override ModInfo ModInfo { get; } = new("testmod", new Version(1, 0, 0));

		public override void InitMod(ModContext context)
		{
			context.AddApplier(new TestActionApplier());
		}
	}

	private sealed class TestActionClientMod : ClientMod
	{
		public override ModInfo ModInfo { get; } = new("testmod", new Version(1, 0, 0));

		public override void InitClient(ClientModContext context)
		{
			context.RegisterActionCommand("ping", static _ => new TestActionCommand(42));
			context.RegisterActionCommand<TestActionCommand>("conditional", static ctx =>
				ctx.HasSelection ? new TestActionCommand(ctx.SelectedUnits.Count) : null);
			context.RegisterActionHandler("custom", static ctx =>
			{
				ctx.SubmitCommand(new TestActionCommand(99));
				return true;
			});
		}
	}

	[Fact]
	public void InputChordParsesFormatsAndRespectsExactModifiers()
	{
		var keyChord = InputChord.FromKey(Key.M, KeyModifiers.Control | KeyModifiers.Shift);
		Assert.Equal("Ctrl+Shift+M", keyChord.ToString());
		Assert.Equal(keyChord, InputChord.Parse("control+shift+m"));

		var mouseChord = InputChord.FromMouse(MouseButton.Right, KeyModifiers.Alt);
		Assert.Equal("Alt+Mouse.Right", mouseChord.ToString());
		Assert.Equal(mouseChord, InputChord.Parse("alt+Mouse.Right"));
		Assert.Equal(mouseChord, InputChord.Parse("alt+MouseRight"));

		Assert.False(InputChord.TryParse("", out _));
		Assert.False(InputChord.TryParse("Unknown", out _));
		Assert.False(InputChord.TryParse("Ctrl+NotAKey", out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => InputChord.FromKey(Key.Unknown));

		var input = new InputState();
		input.BeginFrame();
		input.OnKeyDown(Key.A);
		Assert.True(InputChord.FromKey(Key.A).IsTriggered(input, InputTrigger.Pressed));
		Assert.False(InputChord.FromKey(Key.A, KeyModifiers.Control).IsTriggered(input, InputTrigger.Pressed));

		input.BeginFrame();
		input.OnKeyDown(Key.LControl);
		input.OnKeyDown(Key.M);
		Assert.False(InputChord.FromKey(Key.M).IsTriggered(input, InputTrigger.Pressed));
		Assert.True(InputChord.FromKey(Key.M, KeyModifiers.Control).IsTriggered(input, InputTrigger.Pressed));

		// Direct modifier key binding ignores its own modifier group.
		input.OnKeyUp(Key.LControl);
		input.OnKeyUp(Key.M);
		input.BeginFrame();
		input.OnKeyDown(Key.LShift);
		Assert.True(InputChord.FromKey(Key.LShift).IsTriggered(input, InputTrigger.Pressed));
		Assert.True(InputChord.FromKey(Key.LShift).IsTriggered(input, InputTrigger.Held));
	}

	[Fact]
	public void KeyBindingRegistrySupportsBindRebindUnbindDeduplicationAndTomlRoundTrip()
	{
		var registry = new KeyBindingRegistry();
		registry.Bind(Key.M, "test:action");
		registry.Bind(Key.M, "test:action"); // duplicate ignored
		registry.Bind(Key.M, "test:action", KeyModifiers.Shift);
		registry.Bind(Key.W, "camera:panUp", trigger: InputTrigger.Held);
		registry.Bind(Key.Space, "test:release", trigger: InputTrigger.Released);

		Assert.Equal(4, registry.Bindings.Count);
		Assert.Equal(2, registry.GetBindingsForAction("test:action").Count);
		Assert.Single(registry.GetActionsForChord(InputChord.FromKey(Key.M)));

		var input = new InputState();
		var triggered = new List<TriggeredAction>();

		input.BeginFrame();
		input.OnKeyDown(Key.M);
		input.OnKeyDown(Key.W);
		Assert.Equal(2, registry.Evaluate(input, triggered));
		Assert.Contains(triggered, t => t is { ActionId: "test:action", Trigger: InputTrigger.Pressed });
		Assert.Contains(triggered, t => t is { ActionId: "camera:panUp", Trigger: InputTrigger.Held });

		// Release trigger check
		input.OnKeyUp(Key.W);
		input.BeginFrame();
		input.OnKeyDown(Key.Space);
		input.BeginFrame();
		input.OnKeyUp(Key.Space);
		Assert.Equal(1, registry.Evaluate(input, triggered));
		Assert.Equal("test:release", triggered[0].ActionId);
		Assert.Equal(InputTrigger.Released, triggered[0].Trigger);

		// Rebind and unbind
		registry.Rebind("test:action", InputChord.FromKey(Key.N));
		Assert.Single(registry.GetBindingsForAction("test:action"));
		Assert.Equal(InputChord.FromKey(Key.N), registry.GetBindingsForAction("test:action")[0]);
		Assert.True(registry.Unbind(InputChord.FromKey(Key.N), "test:action"));
		Assert.Empty(registry.GetBindingsForAction("test:action"));

		// TOML round-trip
		registry.Bind(Key.M, "test:action");
		registry.Bind(Key.M, "test:action", KeyModifiers.Shift);
		var toml = registry.ToToml();
		var reloaded = new KeyBindingRegistry();
		reloaded.LoadFromToml(toml, clearExisting: true);
		Assert.Equal(registry.Bindings.Count, reloaded.Bindings.Count);
		Assert.Equal(2, reloaded.GetBindingsForAction("test:action").Count);
		Assert.Single(reloaded.GetBindingsForAction("camera:panUp", InputTrigger.Held));
		Assert.Single(reloaded.GetBindingsForAction("test:release", InputTrigger.Released));
	}

	[Fact]
	public void ActionCommandRegistryDispatchesOverloadsResolvesSuffixAndRollsBackClientMods()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod(), new TestActionMod()],
			LoadModPackages = false,
		});

		using var match = MatchSession.Host(session.Content, "Tester", port: 0, local: true);
		using var loop = new MatchLoop(match);
		var view = new MatchSessionHudView(match, loop);

		var clientMods = ClientModHost.Load(_client, session, [new TestActionClientMod()]);
		_client.AttachSession(session, clientMods);

		Assert.True(_client.Actions.HasBinding("testmod:ping"));
		Assert.True(_client.Actions.HasBinding("ping"));
		Assert.True(_client.Actions.HasBinding("conditional"));
		Assert.True(_client.Actions.HasBinding("custom"));

		var input = new InputState();
		var pingContext = new GameActionContext("ping", InputTrigger.Pressed, _client, view, input, [], Vector2.Zero, Vector2.Zero);
		Assert.True(_client.Actions.TryDispatch(pingContext));
		Assert.Equal(1, loop.Input.Count);

		// Nullable overload returns false when condition is not met.
		var conditionalEmpty = new GameActionContext("conditional", InputTrigger.Pressed, _client, view, input, [], Vector2.Zero, Vector2.Zero);
		Assert.False(_client.Actions.TryDispatch(conditionalEmpty));
		Assert.Equal(1, loop.Input.Count);

		// Nullable overload submits when selection is present.
		var conditionalWithUnit = new GameActionContext("conditional", InputTrigger.Pressed, _client, view, input, [new UnitId(1)], Vector2.Zero, Vector2.Zero);
		Assert.True(_client.Actions.TryDispatch(conditionalWithUnit));
		Assert.Equal(2, loop.Input.Count);

		// Handler overload dispatches directly.
		var customContext = new GameActionContext("custom", InputTrigger.Pressed, _client, view, input, [], Vector2.Zero, Vector2.Zero);
		Assert.True(_client.Actions.TryDispatch(customContext));
		Assert.Equal(3, loop.Input.Count);

		// Rollback removes all mod-registered action bindings.
		clientMods.Dispose();
		Assert.False(_client.Actions.HasBinding("testmod:ping"));
		Assert.False(_client.Actions.HasBinding("conditional"));
		Assert.False(_client.Actions.HasBinding("custom"));
	}

	private sealed class DefaultBoundClientMod : ClientMod
	{
		public override ModInfo ModInfo { get; } = new("testmod", new Version(1, 0, 0));

		public override void InitClient(ClientModContext context)
		{
			context.RegisterActionCommand("ability", static _ => new TestActionCommand(11), Key.Q);
			context.RegisterActionCommand("secondary", static _ => new TestActionCommand(22), Key.R, KeyModifiers.Control);
			context.RegisterActionCommand("unbound", static _ => new TestActionCommand(33), Key.U);
		}
	}

	[Fact]
	public void ActionDefaultBindingsSyncWithKeyBindingsRespectOverridesUnbindResetAndRollback()
	{
		using var session = EngineHost.Load(new EngineHostOptions
		{
			BaseAssets = BaseAssets.Content,
			BuiltInMods = [new BaseMod(), new TestActionMod()],
			LoadModPackages = false,
		});

		// Pre-existing user override before mod loads must be preserved.
		_client.KeyBindings.Rebind("testmod:secondary", InputChord.FromKey(Key.T));

		var clientMods = ClientModHost.Load(_client, session, [new DefaultBoundClientMod()]);
		_client.AttachSession(session, clientMods);

		// Default binding Q -> testmod:ability activates without manual KeyBindings.Bind.
		Assert.Equal([InputChord.FromKey(Key.Q)], _client.KeyBindings.GetBindingsForAction("testmod:ability"));
		Assert.False(_client.KeyBindings.HasCustomBinding("testmod:ability"));

		var input = new InputState();
		var triggered = new List<TriggeredAction>();
		input.BeginFrame();
		input.OnKeyDown(Key.Q);
		Assert.Equal(1, _client.KeyBindings.Evaluate(input, triggered));
		Assert.Equal("testmod:ability", triggered[0].ActionId);

		// Pre-existing override T -> testmod:secondary stayed active instead of Ctrl+R.
		Assert.True(_client.KeyBindings.HasCustomBinding("testmod:secondary"));
		Assert.Equal([InputChord.FromKey(Key.T)], _client.KeyBindings.GetBindingsForAction("testmod:secondary"));

		// User Rebind Q -> E suppresses Q and activates E.
		_client.KeyBindings.Rebind("testmod:ability", InputChord.FromKey(Key.E));
		Assert.True(_client.KeyBindings.HasCustomBinding("testmod:ability"));
		Assert.Equal([InputChord.FromKey(Key.E)], _client.KeyBindings.GetBindingsForAction("testmod:ability"));

		input.OnKeyUp(Key.Q);
		input.BeginFrame();
		input.OnKeyDown(Key.Q);
		Assert.Equal(0, _client.KeyBindings.Evaluate(input, triggered));

		input.OnKeyUp(Key.Q);
		input.BeginFrame();
		input.OnKeyDown(Key.E);
		Assert.Equal(1, _client.KeyBindings.Evaluate(input, triggered));
		Assert.Equal("testmod:ability", triggered[0].ActionId);

		// ResetToDefault restores Q.
		Assert.True(_client.KeyBindings.ResetToDefault("testmod:ability"));
		Assert.False(_client.KeyBindings.HasCustomBinding("testmod:ability"));
		Assert.Equal([InputChord.FromKey(Key.Q)], _client.KeyBindings.GetBindingsForAction("testmod:ability"));

		// UnbindAction suppresses default until ResetToDefault.
		Assert.True(_client.KeyBindings.UnbindAction("testmod:unbound"));
		Assert.Empty(_client.KeyBindings.GetBindingsForAction("testmod:unbound"));
		Assert.True(_client.KeyBindings.HasCustomBinding("testmod:unbound"));

		// Overrides-only TOML preserves explicit unbind [] and keeps non-overridden default intact.
		var overridesToml = _client.KeyBindings.ToToml(overridesOnly: true);
		_client.KeyBindings.ResetAllToDefaults();
		Assert.Equal([InputChord.FromKey(Key.U)], _client.KeyBindings.GetBindingsForAction("testmod:unbound"));
		_client.KeyBindings.LoadFromToml(overridesToml, clearExisting: true);
		Assert.Equal([InputChord.FromKey(Key.Q)], _client.KeyBindings.GetBindingsForAction("testmod:ability"));
		Assert.Equal([InputChord.FromKey(Key.T)], _client.KeyBindings.GetBindingsForAction("testmod:secondary"));
		Assert.Empty(_client.KeyBindings.GetBindingsForAction("testmod:unbound"));

		// Resetting unbound restores default U.
		Assert.True(_client.KeyBindings.ResetToDefault("testmod:unbound"));
		Assert.Equal([InputChord.FromKey(Key.U)], _client.KeyBindings.GetBindingsForAction("testmod:unbound"));

		// Disposing mod rolls back both action handlers and default bindings.
		clientMods.Dispose();
		Assert.False(_client.Actions.HasBinding("testmod:ability"));
		Assert.Empty(_client.KeyBindings.DefaultBindings);
		Assert.Empty(_client.KeyBindings.GetBindingsForAction("testmod:ability"));
	}
}
