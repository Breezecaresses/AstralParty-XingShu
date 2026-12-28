namespace XingShuRuntime.MatchPort;

internal sealed class StatsWidgetFrame
{
	internal bool Enabled;

	internal bool Partial;

	// The numbers are those of the server.
	internal bool Settled;

	internal string Status;

	internal string Footer;

	internal string Details;

	internal readonly string[,] Cells = new string[4, 5];
	internal readonly Player[] Players = new Player[4];
	internal sealed class Player
	{
		internal string Name, Character, HeadUrl, Score = "—", State = "实时参考";
		internal int HeroId;
		internal long Id;
		internal bool Mvp, Estimated;
		internal double? Rating;
		internal double OffenseScore, SupportScore, BalancedScore, SupportPoints, SupportEquivAtk;
		internal string TrackLabel = "", SupportSummary = "";
		internal readonly string[] Metrics = new string[10];
		// The same as numbers. Nothing for what nobody knows, and at least that much where Least says so.
		internal readonly long?[] Values = new long?[10];
		internal readonly bool[] Least = new bool[10];
	}
}
