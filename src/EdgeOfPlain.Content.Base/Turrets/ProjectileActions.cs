using System;
using EdgeOfPlain.Content.Base.Definitions.Turrets;
using EdgeOfPlain.Content.Base.Turrets.Components;
using EdgeOfPlain.Core.Game.Worlds;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Content.Base.Turrets;

public readonly struct ProjectileActionContext
{
	public required GameWorld World { get; init; }
	public required ProjectileCatalog Catalog { get; init; }
	public required ProjectileBlueprint Blueprint { get; init; }
	public required ProjectileEventTrigger Trigger { get; init; }
	public required Vector2d Position { get; init; }
	public required Fixed64 Rotation { get; init; }
	public required int OwnerPlayerId { get; init; }
	public required UnitId SourceUnitId { get; init; }
	public required ProjectileTarget Target { get; init; }
	public UnitId DirectHitUnitId { get; init; }
	public Fixed64 FallbackRange { get; init; }
}

public interface ICompiledProjectileAction
{
	ProjectileEventTrigger Triggers { get; }

	void Execute(in ProjectileActionContext context);
}

public interface IProjectileTraitCompiler
{
	Type TraitType { get; }

	ICompiledProjectileAction Compile(
		string parentKey,
		int traitIndex,
		ProjectileTraitDef trait,
		ProjectileCatalog catalog,
		int depth);
}

public abstract class ProjectileTraitCompiler<TTrait> : IProjectileTraitCompiler
	where TTrait : ProjectileTraitDef
{
	public Type TraitType => typeof(TTrait);

	public ICompiledProjectileAction Compile(
		string parentKey,
		int traitIndex,
		ProjectileTraitDef trait,
		ProjectileCatalog catalog,
		int depth)
		=> Compile(parentKey, traitIndex, (TTrait)trait, catalog, depth);

	protected abstract ICompiledProjectileAction Compile(
		string parentKey,
		int traitIndex,
		TTrait trait,
		ProjectileCatalog catalog,
		int depth);
}

internal sealed class SplitProjectileTraitCompiler : ProjectileTraitCompiler<SplitProjectileTrait>
{
	protected override ICompiledProjectileAction Compile(
		string parentKey,
		int traitIndex,
		SplitProjectileTrait trait,
		ProjectileCatalog catalog,
		int depth)
	{
		if (trait.Projectile is null)
			throw new InvalidOperationException(
				$"Projectile '{parentKey}' split trait at index {traitIndex} has no child projectile defined.");

		var subId = catalog.RegisterInternal($"{parentKey}#split{traitIndex}", trait.Projectile, depth + 1);
		return new SplitProjectileAction(
			trait.Trigger,
			trait.Count,
			trait.SpreadAngle,
			trait.InheritTarget,
			subId);
	}
}

internal sealed class SplitProjectileAction(
	ProjectileEventTrigger triggers,
	int count,
	Fixed64 spreadAngle,
	bool inheritTarget,
	int subProjectileId) : ICompiledProjectileAction
{
	public ProjectileEventTrigger Triggers { get; } = triggers;

	public void Execute(in ProjectileActionContext context)
	{
		if (count <= 0) return;

		var subBlueprint = context.Catalog.Get(subProjectileId);
		var childTarget = inheritTarget && context.Target.IsValid
			? context.Target
			: ProjectileTarget.None;

		var isFullCircle = spreadAngle >= Fixed64.TwoPi;
		var halfSpread = spreadAngle / (Fixed64)2;

		for (var i = 0; i < count; i++)
		{
			Fixed64 angle;
			if (count == 1)
			{
				angle = context.Rotation;
			}
			else if (isFullCircle)
			{
				angle = AngleExtension.Normalize(
					context.Rotation + Fixed64.TwoPi * (Fixed64)i / (Fixed64)count);
			}
			else
			{
				angle = AngleExtension.Normalize(
					context.Rotation - halfSpread + spreadAngle * (Fixed64)i / (Fixed64)(count - 1));
			}

			if (subBlueprint.IsFlight)
			{
				subBlueprint.CreateFlightEntity(
					context.World.World,
					context.Position,
					angle,
					context.OwnerPlayerId,
					context.SourceUnitId,
					childTarget,
					context.World.AllocateSimulationId());
			}
			else if (subBlueprint.IsVerticalMissile)
			{
				subBlueprint.CreateVerticalMissileEntity(
					context.World.World,
					context.Position,
					angle,
					context.OwnerPlayerId,
					context.SourceUnitId,
					childTarget,
					context.World.AllocateSimulationId());
			}
			else if (subBlueprint.IsInstant)
			{
				ProjectileExecutor.FireInstant(
					context.World,
					context.Catalog,
					subBlueprint,
					context.Position,
					angle,
					context.FallbackRange,
					context.OwnerPlayerId,
					context.SourceUnitId,
					childTarget);
			}
			else if (subBlueprint.IsArc)
			{
				ProjectileExecutor.FireArc(
					context.World,
					context.Catalog,
					subBlueprint,
					context.Position,
					angle,
					context.FallbackRange,
					context.OwnerPlayerId,
					context.SourceUnitId,
					childTarget);
			}
		}
	}
}
