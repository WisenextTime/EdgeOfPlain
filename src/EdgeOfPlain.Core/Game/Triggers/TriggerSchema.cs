using System;
using System.Collections.Generic;
using EdgeOfPlain.Core.Game.Maps;

namespace EdgeOfPlain.Core.Game.Triggers;

public enum TriggerDiagnosticSeverity
{
	Warning,
	Error,
}

public sealed record TriggerDiagnostic(
	TriggerDiagnosticSeverity Severity,
	string Code,
	string Message,
	string? TriggerId = null);

public sealed class TriggerCompileOptions
{
	public Func<TriggerDef, bool>? HasPreservedExternalEvents { get; init; }
}

public sealed class TriggerCompileResult
{
	public TriggerCompileResult(
		TriggerProgram? program,
		IReadOnlyList<TriggerDiagnostic> diagnostics)
	{
		Program = program;
		Diagnostics = diagnostics;
		var errors = new List<TriggerDiagnostic>();
		var warnings = new List<TriggerDiagnostic>();
		foreach (var d in diagnostics)
		{
			if (d.Severity == TriggerDiagnosticSeverity.Error) errors.Add(d);
			else warnings.Add(d);
		}
		Errors = errors;
		Warnings = warnings;
	}

	public TriggerProgram? Program { get; }
	public IReadOnlyList<TriggerDiagnostic> Diagnostics { get; }
	public IReadOnlyList<TriggerDiagnostic> Errors { get; }
	public IReadOnlyList<TriggerDiagnostic> Warnings { get; }
	public bool IsValid => Errors.Count == 0 && Program is not null;
}

public interface ITriggerEventCompiler<in TDef> where TDef : TriggerEventDef
{
	ITriggerEvent? Compile(TDef definition, TriggerCompileContext context);
}

internal interface ITriggerEventCompilerEntry
{
	ITriggerEvent? Compile(TriggerEventDef definition, TriggerCompileContext context);
}

internal sealed class TriggerEventCompilerEntry<TDef>(ITriggerEventCompiler<TDef> compiler)
	: ITriggerEventCompilerEntry
	where TDef : TriggerEventDef
{
	public ITriggerEvent? Compile(TriggerEventDef definition, TriggerCompileContext context)
		=> compiler.Compile((TDef)definition, context);
}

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
