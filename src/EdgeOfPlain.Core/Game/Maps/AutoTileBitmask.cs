using System;
using System.Collections.Generic;

namespace EdgeOfPlain.Core.Game.Maps;

public static class AutoTileBitmask
{
	public const int CardinalNorth = 1;
	public const int CardinalEast = 2;
	public const int CardinalSouth = 4;
	public const int CardinalWest = 8;

	public const int BlobN = 1;
	public const int BlobNe = 2;
	public const int BlobE = 4;
	public const int BlobSe = 8;
	public const int BlobS = 16;
	public const int BlobSw = 32;
	public const int BlobW = 64;
	public const int BlobNw = 128;

	public const int CardinalTileCount = 16;
	public const int BlobTileCount = 47;
	public const int CardinalInteriorOffset = 15;
	public const int BlobInteriorOffset = 46;

	public const int TransitionCornerNe = 15;
	public const int TransitionCornerSe = 16;
	public const int TransitionCornerSw = 17;
	public const int TransitionCornerNw = 18;
	public const int TransitionTileCount = 19;

	public const int TaperNorthWest = 0;
	public const int TaperNorthEast = 1;
	public const int TaperSouthWest = 2;
	public const int TaperSouthEast = 3;
	public const int TaperWestNorth = 4;
	public const int TaperWestSouth = 5;
	public const int TaperEastNorth = 6;
	public const int TaperEastSouth = 7;
	public const int TaperTileCount = 8;

	private static readonly byte[] _canonicalBlob47Masks;
	private static readonly byte[] _blob47Lookup;

	static AutoTileBitmask()
	{
		var canonical = new SortedSet<byte>();
		for (var mask = 0; mask < 256; mask++)
			canonical.Add(NormalizeBlobMask(mask));

		_canonicalBlob47Masks = [.. canonical];
		_blob47Lookup = new byte[256];

		var indexByMask = new Dictionary<byte, byte>(_canonicalBlob47Masks.Length);
		for (byte i = 0; i < _canonicalBlob47Masks.Length; i++)
			indexByMask[_canonicalBlob47Masks[i]] = i;

		for (var mask = 0; mask < 256; mask++)
			_blob47Lookup[mask] = indexByMask[NormalizeBlobMask(mask)];
	}

	public static ReadOnlySpan<byte> CanonicalBlob47Masks => _canonicalBlob47Masks;

	public static byte NormalizeBlobMask(int mask8)
	{
		var result = mask8 & (BlobN | BlobE | BlobS | BlobW);

		if ((mask8 & BlobN) != 0 && (mask8 & BlobE) != 0 && (mask8 & BlobNe) != 0)
			result |= BlobNe;
		if ((mask8 & BlobS) != 0 && (mask8 & BlobE) != 0 && (mask8 & BlobSe) != 0)
			result |= BlobSe;
		if ((mask8 & BlobS) != 0 && (mask8 & BlobW) != 0 && (mask8 & BlobSw) != 0)
			result |= BlobSw;
		if ((mask8 & BlobN) != 0 && (mask8 & BlobW) != 0 && (mask8 & BlobNw) != 0)
			result |= BlobNw;

		return (byte)result;
	}

	public static int ResolveBlob47(int mask8) => _blob47Lookup[mask8 & 0xFF];

	public static int ResolveCardinal16(int mask4) => mask4 & 0x0F;
}
