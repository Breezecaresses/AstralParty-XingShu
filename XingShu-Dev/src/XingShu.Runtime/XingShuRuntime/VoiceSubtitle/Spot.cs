namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Spot
{
	public Plan Plan;

	public float X;

	public float Floor;

	public Zone Zone;

	public bool Lifted;

	public bool Lane;

	public float L;

	public float R;

	public int Side;

	public float Out;

	public bool Dice;

	public float Top => Floor - Plan.Height;
}
