namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Box
{
	public float L;

	public float T;

	public float R;

	public float B;

	public Box(float l, float t, float r, float b)
	{
		L = l;
		T = t;
		R = r;
		B = b;
	}

	public bool Hits(float l, float t, float r, float b)
	{
		if (L < r && R > l && T < b)
		{
			return B > t;
		}
		return false;
	}

	public bool Holds(Box other)
	{
		if (L <= other.L && T <= other.T && R >= other.R)
		{
			return B >= other.B;
		}
		return false;
	}
}
