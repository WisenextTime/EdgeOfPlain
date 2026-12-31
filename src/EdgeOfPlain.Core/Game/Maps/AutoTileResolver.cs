using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using EdgeOfPlain.Core.Definitions;

namespace EdgeOfPlain.Core.Game.Maps;

public readonly record struct CompiledTransitionRule(
	TileTransitionDef Definition,
	FrozenSet<string> SourceGroups,
	FrozenSet<string> TargetGroups,
	int Order);

public readonly record struct ResolvedTileOverlay(int LocalId, string Renderer, int Priority);

public static class AutoTileResolver
{
	public static int SelectRandomVariant(
		int tileX,
		int tileY,
		int fallbackLocalId,
		int[]? variants,
		int tileCount)
	{
		if (variants is not { Length: > 0 })
			return fallbackLocalId;

		var hash = unchecked((uint)(tileX * 73856093) ^ (uint)(tileY * 19349663));
		hash ^= hash >> 13;
		hash *= 1274126177;
		hash ^= hash >> 16;

		var variant = variants[hash % (uint)variants.Length];

		if ((uint)variant >= (uint)tileCount)
			throw new InvalidOperationException(
				$"Random tile variant {variant} is outside the tileset (tile count {tileCount}).");

		return variant;
	}

	public static int ResolveLocalId(
		int x,
		int y,
		MapTileset tileset,
		int baseLocalId,
		Func<int, int, string?> getGroupAt,
		Func<int, int, bool> isInside)
	{
		var tileData = tileset.GetTileData(baseLocalId);
		if (tileData.AutoTile is { Mode: not AutoTileMode.None } autoTile)
		{
			var connectTo = tileset.GetAutoTileConnectSet(baseLocalId);
			var clamp = autoTile.ClampToEdge;

			if (autoTile.Mode == AutoTileMode.Cardinal16)
			{
				var mask4 = 0;
				if (ConnectsAt(x, y - 1, connectTo, clamp, getGroupAt, isInside)) mask4 |= AutoTileBitmask.CardinalNorth;
				if (ConnectsAt(x + 1, y, connectTo, clamp, getGroupAt, isInside)) mask4 |= AutoTileBitmask.CardinalEast;
				if (ConnectsAt(x, y + 1, connectTo, clamp, getGroupAt, isInside)) mask4 |= AutoTileBitmask.CardinalSouth;
				if (ConnectsAt(x - 1, y, connectTo, clamp, getGroupAt, isInside)) mask4 |= AutoTileBitmask.CardinalWest;

				var offset = AutoTileBitmask.ResolveCardinal16(mask4);
				if (offset == AutoTileBitmask.CardinalInteriorOffset && autoTile.InteriorRandom is { Length: > 0 } interior)
					return SelectRandomVariant(x, y, autoTile.BaseTile + offset, interior, tileset.TileCount);

				return autoTile.BaseTile + offset;
			}
			else
			{
				var n = ConnectsAt(x, y - 1, connectTo, clamp, getGroupAt, isInside);
				var e = ConnectsAt(x + 1, y, connectTo, clamp, getGroupAt, isInside);
				var s = ConnectsAt(x, y + 1, connectTo, clamp, getGroupAt, isInside);
				var w = ConnectsAt(x - 1, y, connectTo, clamp, getGroupAt, isInside);

				var mask8 = 0;
				if (n) mask8 |= AutoTileBitmask.BlobN;
				if (e) mask8 |= AutoTileBitmask.BlobE;
				if (s) mask8 |= AutoTileBitmask.BlobS;
				if (w) mask8 |= AutoTileBitmask.BlobW;
				if (n && e && ConnectsAt(x + 1, y - 1, connectTo, clamp, getGroupAt, isInside)) mask8 |= AutoTileBitmask.BlobNE;
				if (s && e && ConnectsAt(x + 1, y + 1, connectTo, clamp, getGroupAt, isInside)) mask8 |= AutoTileBitmask.BlobSE;
				if (s && w && ConnectsAt(x - 1, y + 1, connectTo, clamp, getGroupAt, isInside)) mask8 |= AutoTileBitmask.BlobSW;
				if (n && w && ConnectsAt(x - 1, y - 1, connectTo, clamp, getGroupAt, isInside)) mask8 |= AutoTileBitmask.BlobNW;

				var offset = AutoTileBitmask.ResolveBlob47(mask8);
				if (offset == AutoTileBitmask.BlobInteriorOffset && autoTile.InteriorRandom is { Length: > 0 } interior)
					return SelectRandomVariant(x, y, autoTile.BaseTile + offset, interior, tileset.TileCount);

				return autoTile.BaseTile + offset;
			}
		}

		return SelectRandomVariant(x, y, baseLocalId, tileData.Random, tileset.TileCount);
	}

	public static void CollectOverlays(
		int x,
		int y,
		MapTileset tileset,
		int baseLocalId,
		Func<int, int, string?> getGroupAt,
		Func<int, int, bool> isInside,
		List<ResolvedTileOverlay> destination)
	{
		destination.Clear();

		var tileData = tileset.GetTileData(baseLocalId);
		if (tileData.AutoTile is { Mode: not AutoTileMode.None, TaperBaseTile: >= 0 } autoTile)
		{
			var taperSet = tileset.GetAutoTileTaperSet(baseLocalId);
			if (taperSet.Count > 0)
			{
				var connectTo = tileset.GetAutoTileConnectSet(baseLocalId);
				var clamp = autoTile.ClampToEdge;
				var taperBase = autoTile.TaperBaseTile;
				var taperRenderer = autoTile.TaperRenderer ?? "";

				var nExposed = !ConnectsAt(x, y - 1, connectTo, clamp, getGroupAt, isInside);
				var eExposed = !ConnectsAt(x + 1, y, connectTo, clamp, getGroupAt, isInside);
				var sExposed = !ConnectsAt(x, y + 1, connectTo, clamp, getGroupAt, isInside);
				var wExposed = !ConnectsAt(x - 1, y, connectTo, clamp, getGroupAt, isInside);

				var gn = isInside(x, y - 1) ? getGroupAt(x, y - 1) : null;
				var ge = isInside(x + 1, y) ? getGroupAt(x + 1, y) : null;
				var gs = isInside(x, y + 1) ? getGroupAt(x, y + 1) : null;
				var gw = isInside(x - 1, y) ? getGroupAt(x - 1, y) : null;

				var nTaper = !string.IsNullOrEmpty(gn) && taperSet.Contains(gn);
				var eTaper = !string.IsNullOrEmpty(ge) && taperSet.Contains(ge);
				var sTaper = !string.IsNullOrEmpty(gs) && taperSet.Contains(gs);
				var wTaper = !string.IsNullOrEmpty(gw) && taperSet.Contains(gw);

				const int taperPriority = -10;
				if (nExposed && wTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperNorthWest, taperRenderer, taperPriority));
				if (nExposed && eTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperNorthEast, taperRenderer, taperPriority));
				if (sExposed && wTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperSouthWest, taperRenderer, taperPriority));
				if (sExposed && eTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperSouthEast, taperRenderer, taperPriority));
				if (wExposed && nTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperWestNorth, taperRenderer, taperPriority));
				if (wExposed && sTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperWestSouth, taperRenderer, taperPriority));
				if (eExposed && nTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperEastNorth, taperRenderer, taperPriority));
				if (eExposed && sTaper) destination.Add(new ResolvedTileOverlay(taperBase + AutoTileBitmask.TaperEastSouth, taperRenderer, taperPriority));
			}
		}

		AppendTransitions(x, y, tileset, tileData.Group, getGroupAt, destination);
	}

	public static void CollectTransitions(
		int x,
		int y,
		MapTileset tileset,
		string selfGroup,
		Func<int, int, string?> getGroupAt,
		List<ResolvedTileOverlay> destination)
	{
		destination.Clear();
		AppendTransitions(x, y, tileset, selfGroup, getGroupAt, destination);
	}

	private static void AppendTransitions(
		int x,
		int y,
		MapTileset tileset,
		string selfGroup,
		Func<int, int, string?> getGroupAt,
		List<ResolvedTileOverlay> destination)
	{
		var rules = tileset.CompiledTransitions;
		if (rules.Length == 0 || string.IsNullOrEmpty(selfGroup))
			return;

		string? gn = null;
		string? ge = null;
		string? gs = null;
		string? gw = null;
		string? gne = null;
		string? gse = null;
		string? gsw = null;
		string? gnw = null;
		var neighborsLoaded = false;

		for (var i = 0; i < rules.Length; i++)
		{
			ref readonly var rule = ref rules[i];
			if (!rule.TargetGroups.Contains(selfGroup))
				continue;

			if (!neighborsLoaded)
			{
				gn = getGroupAt(x, y - 1);
				ge = getGroupAt(x + 1, y);
				gs = getGroupAt(x, y + 1);
				gw = getGroupAt(x - 1, y);
				gne = getGroupAt(x + 1, y - 1);
				gse = getGroupAt(x + 1, y + 1);
				gsw = getGroupAt(x - 1, y + 1);
				gnw = getGroupAt(x - 1, y - 1);
				neighborsLoaded = true;
			}

			var sources = rule.SourceGroups;
			var n = gn is not null && sources.Contains(gn);
			var e = ge is not null && sources.Contains(ge);
			var s = gs is not null && sources.Contains(gs);
			var w = gw is not null && sources.Contains(gw);

			var cardinal = 0;
			if (n) cardinal |= AutoTileBitmask.CardinalNorth;
			if (e) cardinal |= AutoTileBitmask.CardinalEast;
			if (s) cardinal |= AutoTileBitmask.CardinalSouth;
			if (w) cardinal |= AutoTileBitmask.CardinalWest;

			var def = rule.Definition;
			var baseTile = def.BaseTile;
			var renderer = def.Renderer ?? "";
			var priority = def.Priority;

			if (cardinal != 0)
				destination.Add(new ResolvedTileOverlay(baseTile + (cardinal - 1), renderer, priority));

			if (!n && !e && gne is not null && sources.Contains(gne))
				destination.Add(new ResolvedTileOverlay(baseTile + AutoTileBitmask.TransitionCornerNE, renderer, priority));
			if (!s && !e && gse is not null && sources.Contains(gse))
				destination.Add(new ResolvedTileOverlay(baseTile + AutoTileBitmask.TransitionCornerSE, renderer, priority));
			if (!s && !w && gsw is not null && sources.Contains(gsw))
				destination.Add(new ResolvedTileOverlay(baseTile + AutoTileBitmask.TransitionCornerSW, renderer, priority));
			if (!n && !w && gnw is not null && sources.Contains(gnw))
				destination.Add(new ResolvedTileOverlay(baseTile + AutoTileBitmask.TransitionCornerNW, renderer, priority));
		}
	}

	private static bool ConnectsAt(
		int nx,
		int ny,
		FrozenSet<string> connectTo,
		bool clampToEdge,
		Func<int, int, string?> getGroupAt,
		Func<int, int, bool> isInside)
	{
		if (!isInside(nx, ny))
			return clampToEdge;

		var group = getGroupAt(nx, ny);
		return !string.IsNullOrEmpty(group) && connectTo.Contains(group);
	}
}
