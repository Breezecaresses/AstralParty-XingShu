namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Plan
{
	public Shape Shape;

	public bool Slim;

	public Words Words;

	public string[] Rows;

	public string[] Small;

	public string Next = "";

	public int Size;

	public int SmallSize;

	public float RowWidth;

	public float NextGap;

	public bool Fits = true;

	public bool Shrunk;

	public float Width;

	public float Height;

	public float Gap;

	public int NameSize;

	public int SubSize;

	public float NameWidth;

	public float SubWidth;

	public float TagPad;

	public float TagWidth;

	public float Face;

	public float FaceWidth;

	public float Seat;

	public bool Named = true;

	public float Line;

	public float Step;

	public float Body
	{
		get
		{
			if (Shape != Shape.Fallen)
			{
				return 0f;
			}
			return TagWidth - 14f;
		}
	}
}
