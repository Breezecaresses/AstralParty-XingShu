namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Line
{
	public Words Words;

	public Look Look;

	public object Owner;

	public int Seat;

	public float FaceWidth;

	public float Voice;

	public bool Sample;

	public bool Grounded;

	public bool Dice;

	public bool Brief;

	public int Corner;

	public string From = "";

	public float FaceX;

	public float FaceY;

	public float FaceHalf;

	public float Lean;

	public Box Plate;

	public float Numbers;

	public float Need;

	public int Rising;

	public bool Paired;

	public Home Home;

	public Spot Spot;

	public float X;

	public float Y;

	public float TipX;

	public float TipY;

	public float PivotX;

	public float PivotY;

	public float ScaleX;

	public float ScaleY;

	public float Turn;

	public bool Leaving;

	internal float Due;

	internal float Until;

	internal float Born;

	internal float LeftAt;

	internal float MovedAt = -9f;

	internal float FromX;

	internal float FromFloor;

	internal float ShowX;

	internal float ShowFloor;

	internal float Mid;

	internal float Covered;

	internal float CoverSeen;

	internal float Shown;

	internal float Hidden;

	internal int Moves;

	internal int Pushes;

	internal bool Lost;

	internal bool Told;

	internal string Why = "";
}
