using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using EdgeOfPlain.Core.Definitions;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Worlds;

public sealed class PlayerData
{
	private const byte FormatVersion = 2;

	public const int UnassignedTeam = -2;
	public const int NeutralTeam = -1;

	private readonly SortedDictionary<string, Fixed64> _globalResources = new(StringComparer.Ordinal);
	private readonly SortedDictionary<string, Fixed64> _globalStorageLimits = new(StringComparer.Ordinal);

	public int Team
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, UnassignedTeam);
			field = value;
		}
	} = UnassignedTeam;

	public string? FactionId
	{
		get;
		set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
	}

	public IReadOnlyDictionary<string, Fixed64> GlobalResources => _globalResources;

	public int GlobalResourceCount => _globalResources.Count;

	public IReadOnlyDictionary<string, Fixed64> GlobalStorageLimits => _globalStorageLimits;

	public int GlobalStorageLimitCount => _globalStorageLimits.Count;

	public Fixed64 GetGlobalResource(string resourceId)
	{
		ValidateResourceId(resourceId);
		return _globalResources.GetValueOrDefault(resourceId);
	}

	public bool TryGetGlobalResource(string resourceId, out Fixed64 amount)
	{
		ValidateResourceId(resourceId);
		return _globalResources.TryGetValue(resourceId, out amount);
	}

	public void SetGlobalResource(string resourceId, Fixed64 amount)
	{
		ValidateResourceId(resourceId);
		_globalResources[resourceId] = amount;
	}

	public bool EnsureGlobalResource(string resourceId)
	{
		ValidateResourceId(resourceId);
		if (_globalResources.ContainsKey(resourceId)) return false;
		_globalResources.Add(resourceId, Fixed64.Zero);
		return true;
	}

	public bool RemoveGlobalResource(string resourceId)
	{
		ValidateResourceId(resourceId);
		return _globalResources.Remove(resourceId);
	}

	public bool TryGetGlobalStorageLimit(string resourceId, out Fixed64 limit)
	{
		ValidateResourceId(resourceId);
		return _globalStorageLimits.TryGetValue(resourceId, out limit);
	}

	public void SetGlobalStorageLimit(string resourceId, Fixed64 limit)
	{
		ValidateResourceId(resourceId);
		if (limit < ResourceDef.UnlimitedStorageLimit)
			throw new ArgumentOutOfRangeException(nameof(limit), limit,
				"Storage limit must be non-negative or -1 for unlimited.");
		_globalStorageLimits[resourceId] = limit;
	}

	public bool RemoveGlobalStorageLimit(string resourceId)
	{
		ValidateResourceId(resourceId);
		return _globalStorageLimits.Remove(resourceId);
	}

	public byte[] Serialize()
	{
		using var stream = new MemoryStream();
		using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
		{
			writer.Write(FormatVersion);
			writer.Write(Team);
			writer.Write(FactionId ?? string.Empty);
			writer.Write(_globalResources.Count);
			foreach (var (tag, amount) in _globalResources)
			{
				writer.Write(tag);
				writer.Write(amount.m_rawValue);
			}

			writer.Write(_globalStorageLimits.Count);
			foreach (var (tag, limit) in _globalStorageLimits)
			{
				writer.Write(tag);
				writer.Write(limit.m_rawValue);
			}
		}

		return stream.ToArray();
	}

	public static PlayerData Deserialize(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length < sizeof(byte) + sizeof(int) + sizeof(byte) + sizeof(int))
			throw new InvalidDataException("Invalid player data length.");

		using var stream = new MemoryStream([.. bytes], false);
		using var reader = new BinaryReader(stream, Encoding.UTF8, true);
		try
		{
			if (reader.ReadByte() != FormatVersion)
				throw new InvalidDataException("Unknown player data version.");

			var team = reader.ReadInt32();
			if (team < UnassignedTeam) throw new InvalidDataException("Invalid player team.");

			var factionRaw = reader.ReadString();
			if (factionRaw.Length > 0 && string.IsNullOrWhiteSpace(factionRaw))
				throw new InvalidDataException("Invalid player faction id.");

			var data = new PlayerData
			{
				Team = team,
				FactionId = factionRaw.Length == 0 ? null : factionRaw,
			};
			var count = reader.ReadInt32();
			var remaining = stream.Length - stream.Position;
			if (count < 0 || count > remaining / (1 + sizeof(long)))
				throw new InvalidDataException("Invalid player global resource count.");

			for (var i = 0; i < count; i++)
			{
				var resourceId = reader.ReadString();
				var amount = Fixed64.FromRaw(reader.ReadInt64());
				if (string.IsNullOrWhiteSpace(resourceId))
					throw new InvalidDataException("Invalid player global resource id.");
				if (!data._globalResources.TryAdd(resourceId, amount))
					throw new InvalidDataException("Duplicate player global resource id.");
			}

			var storageLimitCount = reader.ReadInt32();
			var remainingStorageLimits = stream.Length - stream.Position;
			if (storageLimitCount < 0 || storageLimitCount > remainingStorageLimits / (1 + sizeof(long)))
				throw new InvalidDataException("Invalid player global storage limit count.");

			for (var i = 0; i < storageLimitCount; i++)
			{
				var resourceId = reader.ReadString();
				var limit = Fixed64.FromRaw(reader.ReadInt64());
				if (string.IsNullOrWhiteSpace(resourceId))
					throw new InvalidDataException("Invalid player global storage limit id.");
				if (limit < ResourceDef.UnlimitedStorageLimit)
					throw new InvalidDataException("Invalid player global storage limit.");
				if (!data._globalStorageLimits.TryAdd(resourceId, limit))
					throw new InvalidDataException("Duplicate player global storage limit id.");
			}

			if (stream.Position != stream.Length)
				throw new InvalidDataException("Invalid player data length.");

			return data;
		}
		catch (Exception e) when (e is EndOfStreamException or FormatException)
		{
			throw new InvalidDataException("Invalid player data contents.", e);
		}
	}

	public PlayerData Clone()
	{
		var clone = new PlayerData { Team = Team, FactionId = FactionId };
		foreach (var (tag, amount) in _globalResources)
			clone._globalResources.Add(tag, amount);
		foreach (var (tag, limit) in _globalStorageLimits)
			clone._globalStorageLimits.Add(tag, limit);
		return clone;
	}

	private static void ValidateResourceId(string resourceId)
	{
		if (string.IsNullOrWhiteSpace(resourceId))
			throw new ArgumentException("Resource id must be non-empty.", nameof(resourceId));
	}
}
