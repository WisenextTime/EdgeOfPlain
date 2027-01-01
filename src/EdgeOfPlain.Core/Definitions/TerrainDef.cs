using System.Collections.Generic;

namespace EdgeOfPlain.Core.Definitions;

[ContentTypeName("terrain")]
public class TerrainDef(string id) : ContentDef(id)
{

	public PassageMask Passage { get; set; } = PassageMask.None;
	public int MoveCost { get; set; } = 1;
	public Dictionary<string, int> MoveCosts { get; set; } = [];

	public int GetMoveCost(PassageMask passage)
	{
		if (MoveCosts.Count > 0)
		{
			var key = passage switch
			{
				PassageMask.Ground => nameof(PassageMask.Ground),
				PassageMask.Water => nameof(PassageMask.Water),
				PassageMask.Air => nameof(PassageMask.Air),
				PassageMask.Cliff => nameof(PassageMask.Cliff),
				_ => passage.ToString(),
			};
			if (MoveCosts.TryGetValue(key, out var cost)) return cost;
		}

		return (Passage & passage) != PassageMask.None ? MoveCost : 0;
	}

	public bool Allows(PassageMask required) => (Passage & required) != PassageMask.None;
}