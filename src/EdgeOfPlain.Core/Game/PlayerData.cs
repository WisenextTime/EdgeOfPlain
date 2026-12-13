using System;
using System.IO;
using System.Text;

namespace EdgeOfPlain.Core.Game;

public sealed class PlayerData
{
	private const byte FormatVersion = 1;

	public const int UnassignedTeam = -2;
	public const int NeutralTeam = -1;

	public int Team
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, UnassignedTeam);
			field = value;
		}
	} = UnassignedTeam;
	
	

	public byte[] Serialize()
	{
		using var stream = new MemoryStream(sizeof(byte) + sizeof(int));
		using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
		{
			writer.Write(FormatVersion);
			writer.Write(Team);
		}

		return stream.ToArray();
	}

	public static PlayerData Deserialize(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length != sizeof(byte) + sizeof(int))
			throw new InvalidDataException("Invalid player data length.");

		using var stream = new MemoryStream([.. bytes], false);
		using var reader = new BinaryReader(stream, Encoding.UTF8, true);
		if (reader.ReadByte() != FormatVersion)
			throw new InvalidDataException("Unknown player data version.");

		var team = reader.ReadInt32();
		return team < UnassignedTeam ? throw new InvalidDataException("Invalid player team.") : new PlayerData { Team = team };

	}

	public PlayerData Clone() => new() { Team = Team };
}
