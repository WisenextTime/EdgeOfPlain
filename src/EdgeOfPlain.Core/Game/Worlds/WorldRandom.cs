using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using EdgeOfPlain.Core.Game.Snapshots;
using EdgeOfPlain.Core.MathLib;
using FixedMathSharp;

namespace EdgeOfPlain.Core.Game.Worlds;

public readonly record struct WorldRandomSeed(ulong Seed, ulong Sequence)
{
	public static WorldRandomSeed Default { get; } = new(Pcg32.DefaultSeed, Pcg32.DefaultSequence);

	public static WorldRandomSeed CreateRandom()
	{
		Span<byte> buffer = stackalloc byte[2 * sizeof(ulong)];
		RandomNumberGenerator.Fill(buffer);
		var seed = BinaryPrimitives.ReadUInt64LittleEndian(buffer[..sizeof(ulong)]);
		var sequence = BinaryPrimitives.ReadUInt64LittleEndian(buffer[sizeof(ulong)..]);
		return new WorldRandomSeed(seed, sequence);
	}
}

public sealed class WorldRandom(WorldRandomSeed seed) : IWorldSnapshotParticipant
{
	public const string SnapshotSectionId = "core:random";

	private Pcg32 _rng = new(seed.Seed, seed.Sequence);

	public WorldRandom() : this(WorldRandomSeed.Default) { }

	public WorldRandom(ulong seed, ulong sequence = Pcg32.DefaultSequence)
		: this(new WorldRandomSeed(seed, sequence)) { }

	public WorldRandomSeed Initial { get; private set; } = seed;

	public ulong InitialSeed => Initial.Seed;

	public ulong InitialSequence => Initial.Sequence;

	public string SectionId => SnapshotSectionId;

	public uint NextUint() => _rng.NextUint();

	public Fixed64 NextFixed() => _rng.NextFixed();

	public Fixed64 RangeFixed(Fixed64 min, Fixed64 max) => _rng.RangeFixed(min, max);

	public bool Chance(Fixed64 p) => _rng.Chance(p);

	public int Range(int min, int max) => _rng.Range(min, max);

	public Fixed64 NextAngle() => _rng.NextAngle();

	public Vector2d InsideUnitCircle() => _rng.InsideUnitCircle();

	public Vector2d InsideCircle(Vector2d center, Fixed64 radius) => _rng.InsideCircle(center, radius);

	public Vector2d OnUnitCircle() => _rng.OnUnitCircle();

	public Vector2d OnCircle(Vector2d center, Fixed64 radius) => _rng.OnCircle(center, radius);

	public Vector2d InsideRect(Vector2d lt, Vector2d rd) => _rng.InsideRect(lt, rd);

	public Fixed64 Gaussian() => _rng.Gaussian();

	public Fixed64 Gaussian(Fixed64 mean, Fixed64 stDev) => _rng.Gaussian(mean, stDev);

	public void Shuffle<T>(IList<T> list) => _rng.Shuffle(list);

	public int PickWeightedIndex(IEnumerable<Fixed64> weights) => _rng.PickWeightedIndex(weights);

	public (ulong State, ulong Inc) GetState() => _rng.GetState();

	public void SetState(ulong state, ulong inc) => _rng.SetState(state, inc);

	public void Reset(WorldRandomSeed seed)
	{
		Initial = seed;
		_rng = new Pcg32(seed.Seed, seed.Sequence);
	}

	public void Reset(ulong seed, ulong sequence = Pcg32.DefaultSequence)
		=> Reset(new WorldRandomSeed(seed, sequence));

	public void WriteSnapshot(WorldSnapshotWriter snapshotWriter, GameWorld world)
	{
		var writer = snapshotWriter.Writer;
		var (state, inc) = _rng.GetState();
		writer.Write(state);
		writer.Write(inc);
		writer.Write(Initial.Seed);
		writer.Write(Initial.Sequence);
	}

	public void ReadSnapshot(WorldSnapshotReader snapshotReader, GameWorld world)
	{
		var reader = snapshotReader.Reader;
		var state = reader.ReadUInt64();
		var inc = reader.ReadUInt64();
		if ((inc & 1ul) == 0ul)
			throw new InvalidDataException("Invalid random generator increment.");

		var initialSeed = reader.ReadUInt64();
		var initialSequence = reader.ReadUInt64();
		_rng.SetState(state, inc);
		Initial = new WorldRandomSeed(initialSeed, initialSequence);
	}
}
