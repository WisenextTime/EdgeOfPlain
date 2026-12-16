using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using Tomlyn;

namespace EdgeOfPlain.Core.Game.Worlds.Maps;

public static class MapSchemaRegistry
{
	private static readonly Lock _gate = new();
	private static readonly List<Type> _types = [];
	private static readonly Dictionary<string, Type> _byName = new(StringComparer.Ordinal);
	private static readonly Dictionary<Type, string> _byType = [];
	private static readonly Type[] _bases =
	[
		typeof(RegionShapeDef),
		typeof(TriggerEventDef),
		typeof(TriggerConditionDef),
		typeof(TriggerActionDef),
	];
	private static int _version;

	static MapSchemaRegistry()
	{
		RegisterType(typeof(PointRegionShapeDef));
		RegisterType(typeof(RectRegionShapeDef));
		RegisterType(typeof(CircleRegionShapeDef));
		RegisterType(typeof(MapStartEventDef));
		RegisterType(typeof(NeverEventDef));
		RegisterType(typeof(VariableCompareConditionDef));
		RegisterType(typeof(SpawnUnitActionDef));
		RegisterType(typeof(SetVariableActionDef));
		RegisterType(typeof(CallTriggerActionDef));
	}

	public static int Version => Volatile.Read(ref _version);

	public static void RegisterType(Type t)
	{
		ArgumentNullException.ThrowIfNull(t);

		var supported = false;
		foreach (var baseType in _bases)
			if (baseType.IsAssignableFrom(t))
			{
				supported = true;
				break;
			}

		if (!supported)
			throw new ArgumentException($"'{t}' is not a map schema definition type.", nameof(t));
		if (t.IsAbstract || t.IsGenericTypeDefinition)
			throw new ArgumentException($"'{t}' must be a concrete type.", nameof(t));

		var typeName = ContentTypeName(t);

		lock (_gate)
		{
			if (_byName.TryGetValue(typeName, out var owner))
				throw new InvalidOperationException($"Type name '{typeName}' is already registered to '{owner.Name}'.");
			if (_byType.TryGetValue(t, out var existingName))
				throw new InvalidOperationException($"Type '{t.Name}' is already registered as '{existingName}'.");

			_byType.Add(t, typeName);
			_byName.Add(typeName, t);
			_types.Add(t);
			Interlocked.Increment(ref _version);
		}
	}

	public static IReadOnlyList<TomlDerivedType> BuildDerivedTypes<TBase>()
	{
		lock (_gate)
		{
			var result = new List<TomlDerivedType>();
			foreach (var type in _types)
				if (typeof(TBase).IsAssignableFrom(type))
					result.Add(new TomlDerivedType(type, _byType[type]));
			return result;
		}
	}

	internal static string ContentTypeName(Type t)
		=> t.GetCustomAttributes(typeof(ContentTypeNameAttribute), true) is [ContentTypeNameAttribute name, ..]
			? name.Name
			: t.Name;
}
