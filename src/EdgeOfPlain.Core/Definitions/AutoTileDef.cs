namespace EdgeOfPlain.Core.Definitions;

public enum AutoTileMode
{
	None = 0,
	Cardinal16 = 1,
	Blob47 = 2,
}

public sealed class AutoTileDef
{
	public AutoTileMode Mode { get; set; } = AutoTileMode.Blob47;
	public int BaseTile { get; set; }
	public string[]? ConnectTo { get; set; }
	public bool ClampToEdge { get; set; } = true;
	public int[]? InteriorRandom { get; set; }
	public int TaperBaseTile { get; set; } = -1;
	public string[]? TaperOnGroups { get; set; }
	public string TaperRenderer { get; set; } = "";
}

public sealed class TileTransitionDef
{
	public string SourceGroup { get; set; } = "";
	public string[]? SourceGroups { get; set; }
	public string[] TargetGroups { get; set; } = [];
	public int BaseTile { get; set; }
	public int Priority { get; set; }
	public string Renderer { get; set; } = "";
}
