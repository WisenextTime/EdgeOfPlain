using System;
using System.IO;
using EdgeOfPlain.Net;
using LiteNetLib.Utils;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class TurnProtocolTests
{
	[Theory]
	[InlineData(-1, 0)]
	[InlineData(9, 9)]
	[InlineData(8, 7)]
	[InlineData(7, 8)]
	public void SubmissionRejectsNegativeOversizedTruncatedAndTrailingPayloads(int declaredLength, int actualLength)
	{
		var writer = new NetDataWriter();
		writer.Put(1L);
		writer.Put(declaredLength);
		writer.Put(new byte[actualLength]);
		var reader = new NetDataReader(writer.Data, 0, writer.Length);
		Assert.Throws<InvalidDataException>(() => TurnProtocol.ReadSubmission(reader,
			new BattleRoomOptions { MaxPayloadBytes = 8 }));
	}

	[Fact]
	public void FrameRejectsImpossiblePlayerCountBeforeAllocating()
	{
		var writer = new NetDataWriter();
		writer.Put(1L);
		writer.Put(int.MaxValue);
		var reader = new NetDataReader(writer.Data, 0, writer.Length);
		Assert.Throws<InvalidDataException>(() => TurnProtocol.ReadFrame(reader, BattleRoomOptions.Default));
	}

	[Fact]
	public void RosterRejectsANameThatExtendsPastThePacket()
	{
		var writer = new NetDataWriter();
		writer.Put(1);
		writer.Put(0);
		writer.Put((ushort)10);
		writer.Put((byte)'A');
		var reader = new NetDataReader(writer.Data, 0, writer.Length);
		var exception = Record.Exception(() => TurnProtocol.ReadRoster(reader, BattleRoomOptions.Default));
		Assert.NotNull(exception);
		Assert.True(TurnProtocol.IsPacketException(exception));
	}

	[Theory]
	[InlineData(0, 4096, 1024, 1024, 32)]
	[InlineData(8, 1, 1024, 1024, 32)]
	[InlineData(8, 4096, 0, 1024, 32)]
	[InlineData(8, 4096, 1024, 0, 32)]
	[InlineData(8, 4096, 1024, 1024, 0)]
	[InlineData(8, 4096, 1024, 1024, ushort.MaxValue)]
	[InlineData(int.MaxValue, int.MaxValue, 1024, 1024, 32)]
	public void InvalidRulesAreRejectedBeforeOpeningConnections(int players, int payload, int map, int snapshot, int name)
	{
		var options = new BattleRoomOptions
		{
			MaxPlayers = players, MaxPayloadBytes = payload, MaxMapBytes = map, MaxSnapshotBytes = snapshot, MaxPlayerNameLength = name,
		};
		Assert.Throws<ArgumentOutOfRangeException>(() => new BattleRoom("checksum", options));
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	[InlineData(17)]
	[InlineData(int.MaxValue)]
	public void SnapshotReceptionRejectsInvalidAndOversizedLengthsBeforeAllocating(int declaredLength)
	{
		var writer = new NetDataWriter();
		writer.Put(declaredLength);
		writer.Put(new byte[32]);
		var reader = new NetDataReader(writer.Data, 0, writer.Length);
		Assert.Throws<InvalidDataException>(() => new Net.Synchronization.SnapshotReception(reader, maxSnapshotBytes: 16));
	}

	[Fact]
	public void SnapshotReceptionAcceptsExactMaximumLength()
	{
		var writer = new NetDataWriter();
		writer.Put(16);
		writer.Put(new byte[32]);
		var reader = new NetDataReader(writer.Data, 0, writer.Length);
		var reception = new Net.Synchronization.SnapshotReception(reader, maxSnapshotBytes: 16);
		Assert.NotNull(reception);
	}

	[Fact]
	public void SnapshotTransmissionRejectsEmptyAndOversizedSnapshots()
	{
		Assert.Throws<InvalidDataException>(() => Net.Synchronization.SnapshotTransmission.Create(1, [], maxSnapshotBytes: 16));
		Assert.Throws<InvalidDataException>(() => Net.Synchronization.SnapshotTransmission.Create(1, new byte[17], maxSnapshotBytes: 16));
		var transmission = Net.Synchronization.SnapshotTransmission.Create(1, new byte[16], maxSnapshotBytes: 16);
		Assert.NotNull(transmission);
	}

	[Fact]
	public void WorldSeedRequestAndResponseRoundTripAndRejectMalformedPackets()
	{
		var key = new Core.Game.Worlds.WorldKey(3);
		var seed = new Core.Game.Worlds.WorldRandomSeed(0x0102030405060708ul, 0x1112131415161718ul);

		var reqWriter = TurnProtocol.WorldSeedRequest(key);
		var reqReader = new NetDataReader(reqWriter.Data, 1, reqWriter.Length);
		Assert.Equal(key, TurnProtocol.ReadWorldSeedRequest(reqReader));

		var seedWriter = TurnProtocol.WorldSeed(key, seed);
		var seedReader = new NetDataReader(seedWriter.Data, 1, seedWriter.Length);
		var (readKey, readSeed) = TurnProtocol.ReadWorldSeed(seedReader);
		Assert.Equal(key, readKey);
		Assert.Equal(seed, readSeed);

		var badKeyReq = new NetDataWriter();
		badKeyReq.Put(0);
		Assert.Throws<InvalidDataException>(() =>
			TurnProtocol.ReadWorldSeedRequest(new NetDataReader(badKeyReq.Data, 0, badKeyReq.Length)));

		var trailingReq = new NetDataWriter();
		trailingReq.Put(1);
		trailingReq.Put((byte)0);
		Assert.Throws<InvalidDataException>(() =>
			TurnProtocol.ReadWorldSeedRequest(new NetDataReader(trailingReq.Data, 0, trailingReq.Length)));

		var truncatedSeed = new NetDataWriter();
		truncatedSeed.Put(1);
		truncatedSeed.Put(42ul);
		Assert.Throws<InvalidDataException>(() =>
			TurnProtocol.ReadWorldSeed(new NetDataReader(truncatedSeed.Data, 0, truncatedSeed.Length)));

		var badKeySeed = new NetDataWriter();
		badKeySeed.Put(-1);
		badKeySeed.Put(1ul);
		badKeySeed.Put(2ul);
		Assert.Throws<InvalidDataException>(() =>
			TurnProtocol.ReadWorldSeed(new NetDataReader(badKeySeed.Data, 0, badKeySeed.Length)));

		var trailingSeed = new NetDataWriter();
		trailingSeed.Put(1);
		trailingSeed.Put(1ul);
		trailingSeed.Put(2ul);
		trailingSeed.Put((byte)0);
		Assert.Throws<InvalidDataException>(() =>
			TurnProtocol.ReadWorldSeed(new NetDataReader(trailingSeed.Data, 0, trailingSeed.Length)));
	}
}