using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

public interface ITriggerConditionCompiler<in TDef> where TDef : TriggerConditionDef
{
	ITriggerCondition? Compile(TDef definition, TriggerCompileContext context);
}

internal interface ITriggerConditionCompilerEntry
{
	ITriggerCondition? Compile(TriggerConditionDef definition, TriggerCompileContext context);
}

internal sealed class TriggerConditionCompilerEntry<TDef>(ITriggerConditionCompiler<TDef> compiler)
	: ITriggerConditionCompilerEntry
	where TDef : TriggerConditionDef
{
	public ITriggerCondition? Compile(TriggerConditionDef definition, TriggerCompileContext context)
		=> compiler.Compile((TDef)definition, context);
}

public static class TriggerConditionRegistry
{
	private static readonly Lock _gate = new();
	private static readonly Dictionary<Type, ITriggerConditionCompilerEntry> _compilers = [];

	public static void Register<TDef>(ITriggerConditionCompiler<TDef> compiler)
		where TDef : TriggerConditionDef
	{
		ArgumentNullException.ThrowIfNull(compiler);

		var definitionType = typeof(TDef);
		lock (_gate)
		{
			if (_compilers.ContainsKey(definitionType))
				throw new InvalidOperationException(
					$"A compiler for trigger condition '{definitionType.Name}' is already registered.");

			MapSchemaRegistry.RegisterType(definitionType);
			_compilers.Add(definitionType, new TriggerConditionCompilerEntry<TDef>(compiler));
		}
	}

	internal static bool TryCompile(
		TriggerConditionDef definition,
		TriggerCompileContext context,
		out ITriggerCondition? condition)
	{
		ITriggerConditionCompilerEntry? compiler;
		lock (_gate) _compilers.TryGetValue(definition.GetType(), out compiler);

		if (compiler is null)
		{
			condition = null;
			return false;
		}

		condition = compiler.Compile(definition, context);
		return true;
	}

	internal static bool TryUnregister(Type definitionType)
	{
		lock (_gate)
		{
			if (!_compilers.Remove(definitionType)) return false;

			MapSchemaRegistry.TryUnregister(definitionType);
			return true;
		}
	}

	internal static void Reset()
	{
		lock (_gate)
		{
			foreach (var definitionType in _compilers.Keys)
				MapSchemaRegistry.TryUnregister(definitionType);

			_compilers.Clear();
		}
	}
}
