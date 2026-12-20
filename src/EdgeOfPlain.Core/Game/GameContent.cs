using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Graphics;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Blueprints;
using EdgeOfPlain.Core.Game.Commands;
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
		Schema = schema ?? new SchemaRegistry().RegisterDefaultConverters();
		Localization = localization ?? new LocalizationStore();
		Store = new ContentStore(Schema);
		Blueprints = new BlueprintManager(Store);
		Commands = new CommandRegistry();
		Systems = new SystemRegistry();
		Triggers = new TriggerRegistry(Schema);
		Icons = new IconCatalog();
	}

	public SchemaRegistry Schema { get; }

	public LocalizationStore Localization { get; }

	public ContentStore Store { get; }

	public BlueprintManager Blueprints { get; }

	public CommandRegistry Commands { get; }

	public SystemRegistry Systems { get; }

	public TriggerRegistry Triggers { get; }

	public IconCatalog Icons { get; }

	public string? ModChecksum { get; set; }

	public bool IsSealed { get; private set; }

	public T GetOrAddExtension<T>(Func<T> factory) where T : class
	{
		ArgumentNullException.ThrowIfNull(factory);
		lock (_extensionGate)
		{
			if (_extensions.TryGetValue(typeof(T), out var existing))
				return (T)existing;

			var created = factory();
			ArgumentNullException.ThrowIfNull(created);
			_extensions.Add(typeof(T), created);
			return created;
		}
	}

	public void Seal()
	{
		if (IsSealed) return;
		Schema.Refresh();
		Store.Seal();
		Blueprints.Seal();
		Commands.Seal();
		Systems.Seal();
		Icons.Seal();
		IsSealed = true;
	}

	public static GameContent CreateDefault()
		=> new(new SchemaRegistry().RegisterDefaultConverters(), new LocalizationStore());
}
