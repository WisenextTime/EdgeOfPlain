using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Game.Worlds.Maps;

namespace EdgeOfPlain.Core.Game.Worlds.Triggers;

public interface ITriggerActionCompiler<in TDef> where TDef : TriggerActionDef
{
	ITriggerAction? Compile(TDef definition, TriggerCompileContext context);
}

internal interface ITriggerActionCompilerEntry
{
	ITriggerAction? Compile(TriggerActionDef definition, TriggerCompileContext context);
}

internal sealed class TriggerActionCompilerEntry<TDef>(ITriggerActionCompiler<TDef> compiler)
	: ITriggerActionCompilerEntry
	where TDef : TriggerActionDef
{
	public ITriggerAction? Compile(TriggerActionDef definition, TriggerCompileContext context)
		=> compiler.Compile((TDef)definition, context);
}

public static class TriggerActionRegistry
{
	private static readonly Lock _gate = new();
	private static readonly Dictionary<Type, ITriggerActionCompilerEntry> _compilers = [];

	public static void Register<TDef>(ITriggerActionCompiler<TDef> compiler)
		where TDef : TriggerActionDef
	{
		ArgumentNullException.ThrowIfNull(compiler);

		var definitionType = typeof(TDef);
		lock (_gate)
		{
			if (_compilers.ContainsKey(definitionType))
				throw new InvalidOperationException(
					$"A compiler for trigger action '{definitionType.Name}' is already registered.");

			MapSchemaRegistry.RegisterType(definitionType);
			_compilers.Add(definitionType, new TriggerActionCompilerEntry<TDef>(compiler));
		}
	}

	internal static bool TryCompile(
		TriggerActionDef definition,
		TriggerCompileContext context,
		out ITriggerAction? action)
	{
		ITriggerActionCompilerEntry? compiler;
		lock (_gate) _compilers.TryGetValue(definition.GetType(), out compiler);

		if (compiler is null)
		{
			action = null;
			return false;
		}

		action = compiler.Compile(definition, context);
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
