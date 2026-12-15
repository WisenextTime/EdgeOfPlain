using System;
using System.IO;
using EdgeOfPlain.Core.Game.Worlds;
using Xunit;

namespace EdgeOfPlain.Tests;

public sealed class PlayerDataTests
{
	[Fact]
	public void SerializeDeserializeRoundTripsTeam()
	{
		var data = new PlayerData { Team = 3 };
		var restored = PlayerData.Deserialize(data.Serialize());
		Assert.Equal(3, restored.Team);
	}

	[Fact]
	public void DefaultPlayerDataRoundTripsAsUnassigned()
	{
		var restored = PlayerData.Deserialize(new PlayerData().Serialize());
		Assert.Equal(PlayerData.UnassignedTeam, restored.Team);
	}

	[Fact]
	public void NeutralTeamRoundTrips()
	{
		var restored = PlayerData.Deserialize(new PlayerData { Team = PlayerData.NeutralTeam }.Serialize());
		Assert.Equal(PlayerData.NeutralTeam, restored.Team);
	}

	[Fact]
	public void DeserializeRejectsMalformedData()
	{
		var bytes = new PlayerData { Team = 1 }.Serialize();
		Assert.Throws<InvalidDataException>(() => PlayerData.Deserialize(bytes.AsSpan(0, bytes.Length - 1)));
		Assert.Throws<InvalidDataException>(() => PlayerData.Deserialize([.. bytes, 0]));

		var invalidVersion = (byte[])bytes.Clone();
		invalidVersion[0] = byte.MaxValue;
		Assert.Throws<InvalidDataException>(() => PlayerData.Deserialize(invalidVersion));
	}
}
