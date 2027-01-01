using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
using EdgeOfPlain.Core.Game.Components;
using EdgeOfPlain.Core.Game.Systems;
using EdgeOfPlain.Core.Game.Triggers;

namespace EdgeOfPlain.Core.Game;

public sealed class GameContent
{
	private readonly Lock _extensionGate = new();
	private readonly Dictionary<Type, object> _extensions = [];

	public GameContent(
		SchemaRegistry? schema = null,
		LocalizationStore? localization = null)
	{
		Localization = localization ?? new LocalizationStore();
		Schema = schema ?? new SchemaRegistry(Localization).RegisterDefaultConverters();
		Store = new ContentStore(Schema);
		Components = new ComponentCatalog();
		RegisterCoreComponents(Components);
		Blueprints = new BlueprintManager(Store, Components);
		Commands = new CommandRegistry();
		Systems = new SystemRegistry();
		Triggers = new TriggerRegistry(Schema);
		Icons = new IconCatalog();
	}

	public SchemaRegistry Schema { get; }

	public LocalizationStore Localization { get; }

	public ContentStore Store { get; }

	public ComponentCatalog Components { get; }

	public BlueprintManager Blueprints { get; }

	public CommandRegistry Commands { get; }

	public SystemRegistry Systems { get; }

	public TriggerRegistry Triggers { get; }

	public IconCatalog Icons { get; }

	public string? ModChecksum
	{
		get;
		set
		{
			if (IsSealed && field is not null)
				throw new InvalidOperationException("Mod checksum is already set on sealed content.");
			field = value;
		}
	}

	public bool IsSealed { get; private set; }

	public bool TryGetExtension<T>([NotNullWhen(true)] out T? extension) where T : class
	{
		lock (_extensionGate)
		{
			if (_extensions.TryGetValue(typeof(T), out var existing))
			{
				extension = (T)existing;
				return true;
			}
		}

		extension = null;
		return false;
	}

	public T GetOrAddExtension<T>(Func<T> factory) where T : class
	{
		ArgumentNullException.ThrowIfNull(factory);
		lock (_extensionGate)
		{
			if (_extensions.TryGetValue(typeof(T), out var existing))
				return (T)existing;

			if (IsSealed)
				throw new InvalidOperationException(
					$"Game content is already sealed; cannot register new extension '{typeof(T).Name}'.");

			var created = factory();
			ArgumentNullException.ThrowIfNull(created);
			_extensions.Add(typeof(T), created);
			return created;
		}
	}

	public void Seal()
	{
		if (IsSealed) return;
		ValidateFactions();
		Store.Seal();
		Blueprints.Seal();
		Commands.Seal();
		Systems.Seal();
		Icons.Seal();
		Triggers.Seal();
		Components.Seal();
		Schema.Seal();
		IsSealed = true;
	}

	private void ValidateFactions()
	{
		var factions = new List<FactionDef>(Store.All<FactionDef>());
		factions.Sort(static (left, right) => string.CompareOrdinal(left.SafeKey, right.SafeKey));
		foreach (var faction in factions)
			faction.ValidateUnits(Store);
	}

	private static void RegisterCoreComponents(ComponentCatalog components)
	{
		components.Register<HealthComponent>();
		components.Register<TransformComponent>();
		components.Register<OwnerComponent>();
		components.Register<SpatialLayerComponent>();
		components.Register<NavigationMaskComponent>();
		components.Register<CollisionComponent>();
		components.Register<SimulationIdComponent>();
	}

	public static GameContent CreateDefault()
	{
		var localization = new LocalizationStore();
		return new(new SchemaRegistry(localization).RegisterDefaultConverters(), localization);
	}
}
