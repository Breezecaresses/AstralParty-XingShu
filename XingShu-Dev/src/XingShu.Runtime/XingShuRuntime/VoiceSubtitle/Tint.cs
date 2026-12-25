using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal static class Tint
{
	public static readonly Color32 Ink = Of(1512479);

	public static readonly Color32 White = Of(16777215);

	public static readonly Color32 Grey = Of(5985384);

	public static readonly Color32[] Seats = new Color32[5]
	{
		Of(16729670),
		Of(9699142),
		Of(4490739),
		Of(16757574),
		Of(10507220)
	};

	public static readonly Color32[] Dots = new Color32[5]
	{
		Of(13181483),
		Of(5224479),
		Of(2053565),
		Of(14253840),
		Of(8074413)
	};

	private static Color32 Of(int rgb)
	{
		return new Color32((byte)(rgb >> 16), (byte)((uint)(rgb >> 8) & 0xFFu), (byte)((uint)rgb & 0xFFu), byte.MaxValue);
	}
}
