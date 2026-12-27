using System;
using Zio;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("faction")]
public class FactionDef(string id) : ContentDef(id)
{
	public string? Flag { get; set; }

	public FactionUiDef? Ui { get; set; }

	public string? BaseUnit { get; set; }

	public string? BuilderUnit { get; set; }

	public string? LowTierUnit { get; set; }

	public string? HighTierUnit { get; set; }

	public UPath? ResolveFlagPath()
		=> string.IsNullOrWhiteSpace(Flag) ? (UPath?)null : ResolveResourcePath(Flag);

	public string? ResolveThemeKey() => QualifyClientKey(Ui?.Theme);

	public string? ResolveHudKey() => QualifyClientKey(Ui?.Hud);

	public UPath? ResolveHudXmlPath()
		=> string.IsNullOrWhiteSpace(Ui?.HudXml) ? (UPath?)null : ResolveResourcePath(Ui.HudXml);

	public EntityDef? ResolveBaseUnit(ContentStore store)
		=> ResolveOptionalUnit(store, BaseUnit, nameof(BaseUnit));

	public EntityDef? ResolveBuilderUnit(ContentStore store)
		=> ResolveOptionalUnit(store, BuilderUnit, nameof(BuilderUnit));

	public EntityDef? ResolveLowTierUnit(ContentStore store)
		=> ResolveOptionalUnit(store, LowTierUnit, nameof(LowTierUnit));

	public EntityDef? ResolveHighTierUnit(ContentStore store)
		=> ResolveOptionalUnit(store, HighTierUnit, nameof(HighTierUnit));

	public void ValidateUnits(ContentStore store)
	{
		ArgumentNullException.ThrowIfNull(store);
		_ = ResolveBaseUnit(store);
		_ = ResolveBuilderUnit(store);
		_ = ResolveLowTierUnit(store);
		_ = ResolveHighTierUnit(store);
	}

	private EntityDef? ResolveOptionalUnit(ContentStore store, string? reference, string slotName)
	{
		ArgumentNullException.ThrowIfNull(store);
		if (string.IsNullOrWhiteSpace(reference)) return null;

		var trimmed = reference.Trim();
		try
		{
			return store.Resolve<EntityDef>(trimmed, this);
		}
		catch (ContentResolutionException ex)
		{
			throw new ContentResolutionException(
				$"Faction '{SafeKey}' field '{slotName}' references invalid entity '{trimmed}': {ex.Message}");
		}
	}

	private string? QualifyClientKey(string? key)
	{
		if (string.IsNullOrWhiteSpace(key)) return null;

		var trimmed = key.Trim();
		if (trimmed.Contains(':') || trimmed.Equals("default", StringComparison.OrdinalIgnoreCase))
			return trimmed;

		return $"{SourceMod.Id}:{trimmed}";
	}
}

public sealed class FactionUiDef
{
	public string? Theme { get; set; }

	public string? Hud { get; set; }

	public string? HudXml { get; set; }
}
