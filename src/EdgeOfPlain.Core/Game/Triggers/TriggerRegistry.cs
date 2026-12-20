using System;
using System.Collections.Generic;
using System.Threading;
using EdgeOfPlain.Core.Definitions;
using EdgeOfPlain.Core.Framework.Localization;
using EdgeOfPlain.Core.Framework.Serialization;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Game.Triggers;

public sealed class TriggerRegistry
{
	private readonly Lock _gate = new();
	private readonly SchemaRegistry _schema;
	private readonly Dictionary<Type, ITriggerEventCompilerEntry> _eventCompilers = [];
	private readonly Dictionary<Type, ITriggerConditionCompilerEntry> _conditionCompilers = [];
	private readonly Dictionary<Type, ITriggerActionCompilerEntry> _actionCompilers = [];
	private bool _sealed;

	public TriggerRegistry(SchemaRegistry schema)
	{
		_schema = schema ?? throw new ArgumentNullException(nameof(schema));
		RegisterBuiltInMapSchema();
	}

	public bool IsSealed
	{
		get
		{
			lock (_gate) return _sealed;
		}
	}

	public void Seal()
	{
		lock (_gate) _sealed = true;
	}

	public void RegisterBuiltInMapSchema()
	{
		lock (_gate) ThrowIfSealedLocked();
		_schema.RegisterType<PointRegionShapeDef>();
		_schema.RegisterType<RectRegionShapeDef>();
		_schema.RegisterType<CircleRegionShapeDef>();

		TryRegisterEvent(new MapStartEventCompiler());
		TryRegisterEvent(new NeverEventCompiler());
		TryRegisterEvent(new EveryTickEventCompiler());
		TryRegisterEvent(new EnterEventCompiler());
		TryRegisterEvent(new ExitEventCompiler());
	}

	public void RegisterEvent<TDef>(ITriggerEventCompiler<TDef> compiler) where TDef : TriggerEventDef
	{
		ArgumentNullException.ThrowIfNull(compiler);
		var definitionType = typeof(TDef);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (_eventCompilers.ContainsKey(definitionType))
				throw new InvalidOperationException(
					$"A compiler for trigger event '{definitionType.Name}' is already registered.");

			_schema.RegisterType(definitionType);
			_eventCompilers.Add(definitionType, new TriggerEventCompilerEntry<TDef>(compiler));
		}
	}

	public bool TryRegisterEvent<TDef>(ITriggerEventCompiler<TDef> compiler) where TDef : TriggerEventDef
	{
		ArgumentNullException.ThrowIfNull(compiler);
		var definitionType = typeof(TDef);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (_eventCompilers.ContainsKey(definitionType)) return false;

			_schema.RegisterType(definitionType);
			_eventCompilers.Add(definitionType, new TriggerEventCompilerEntry<TDef>(compiler));
			return true;
		}
	}

	public bool TryUnregisterEvent(Type definitionType)
	{
		ArgumentNullException.ThrowIfNull(definitionType);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (!_eventCompilers.Remove(definitionType)) return false;
			_schema.TryUnregisterType(definitionType);
			return true;
		}
	}

	public void RegisterCondition<TDef>(ITriggerConditionCompiler<TDef> compiler) where TDef : TriggerConditionDef
	{
		ArgumentNullException.ThrowIfNull(compiler);
		var definitionType = typeof(TDef);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (_conditionCompilers.ContainsKey(definitionType))
				throw new InvalidOperationException(
					$"A compiler for trigger condition '{definitionType.Name}' is already registered.");

			_schema.RegisterType(definitionType);
			_conditionCompilers.Add(definitionType, new TriggerConditionCompilerEntry<TDef>(compiler));
		}
	}

	public bool TryUnregisterCondition(Type definitionType)
	{
		ArgumentNullException.ThrowIfNull(definitionType);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (!_conditionCompilers.Remove(definitionType)) return false;
			_schema.TryUnregisterType(definitionType);
			return true;
		}
	}

	public void RegisterAction<TDef>(ITriggerActionCompiler<TDef> compiler) where TDef : TriggerActionDef
	{
		ArgumentNullException.ThrowIfNull(compiler);
		var definitionType = typeof(TDef);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (_actionCompilers.ContainsKey(definitionType))
				throw new InvalidOperationException(
					$"A compiler for trigger action '{definitionType.Name}' is already registered.");

			_schema.RegisterType(definitionType);
			_actionCompilers.Add(definitionType, new TriggerActionCompilerEntry<TDef>(compiler));
		}
	}

	public bool TryUnregisterAction(Type definitionType)
	{
		ArgumentNullException.ThrowIfNull(definitionType);
		lock (_gate)
		{
			ThrowIfSealedLocked();
			if (!_actionCompilers.Remove(definitionType)) return false;
			_schema.TryUnregisterType(definitionType);
			return true;
		}
	}

	internal bool TryCompileEvent(TriggerEventDef definition, TriggerCompileContext context, out ITriggerEvent? triggerEvent)
	{
		ITriggerEventCompilerEntry? compiler;
		lock (_gate) _eventCompilers.TryGetValue(definition.GetType(), out compiler);

		if (compiler is null)
		{
			triggerEvent = null;
			return false;
		}

		triggerEvent = compiler.Compile(definition, context);
		return true;
	}

	internal bool TryCompileCondition(TriggerConditionDef definition, TriggerCompileContext context, out ITriggerCondition? condition)
	{
		ITriggerConditionCompilerEntry? compiler;
		lock (_gate) _conditionCompilers.TryGetValue(definition.GetType(), out compiler);

		if (compiler is null)
		{
			condition = null;
			return false;
		}

		condition = compiler.Compile(definition, context);
		return true;
	}

	internal bool TryCompileAction(TriggerActionDef definition, TriggerCompileContext context, out ITriggerAction? action)
	{
		ITriggerActionCompilerEntry? compiler;
		lock (_gate) _actionCompilers.TryGetValue(definition.GetType(), out compiler);

		if (compiler is null)
		{
			action = null;
			return false;
		}

		action = compiler.Compile(definition, context);
		return true;
	}

	public TriggerCompileResult Compile(
		Map map,
		ContentStore contentStore,
		LocalizationStore? localization = null,
		TriggerCompileOptions? options = null)
		=> TriggerCompiler.Compile(map, this, contentStore, localization ?? LocalizationStore.DefaultFallback, options);

	public TriggerProgram CompileOrThrow(
		Map map,
		ContentStore contentStore,
		LocalizationStore? localization = null,
		TriggerCompileOptions? options = null)
	{
		var loc = localization ?? LocalizationStore.DefaultFallback;
		var result = Compile(map, contentStore, loc, options);
		if (!result.IsValid)
		{
			throw new MapException(
				loc.GetMessage("error-trigger-invalid-definition") +
				"\n - " + string.Join("\n - ", result.Errors.Count > 0 ? GetMessages(result.Errors) : []));
		}

		return result.Program!;
	}

	private void ThrowIfSealedLocked()
	{
		if (_sealed) throw new InvalidOperationException("Trigger registry is already sealed.");
	}

	private static IEnumerable<string> GetMessages(IReadOnlyList<TriggerDiagnostic> diagnostics)
	{
		for (var i = 0; i < diagnostics.Count; i++)
			yield return diagnostics[i].Message;
	}
}
