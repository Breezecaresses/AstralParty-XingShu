using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class ScreenFacts
{
	public float W = 1920f;

	public float H = 1080f;

	public bool Fight;

	public int FightStep;

	public bool Clash;

	public bool Big;

	public bool Silent;

	public bool AnyWindow;

	public bool BigWords;

	public readonly List<Box> Boxes = new List<Box>();

	public Box Board;

	public readonly List<Box> Keep = new List<Box>();

	public readonly List<Box> Talks = new List<Box>();

	public readonly List<Box> Raised = new List<Box>();

	public readonly List<Box> Settled = new List<Box>();

	public float HandTop = 1080f;

	public int Layer = 2000;

	public float SideRight = 1839.4f;

	public float SideBottom = 838f;

	public bool SideLow;

	public float SideEdge = 1230f;

	public bool HasBand;

	public float BandTop;

	public float BandBottom;

	public Zone Zone
	{
		get
		{
			if (!Fight)
			{
				if (!Big || Behind)
				{
					return Zone.Usual;
				}
				return Zone.Big;
			}
			return Zone.Fight;
		}
	}

	private bool Behind
	{
		get
		{
			if (Board != null)
			{
				return Board.Hits(W / 2f - 466f, H / 2f + 185f, W / 2f + 466f, H / 2f + 250f);
			}
			return false;
		}
	}

	public float TalkTop
	{
		get
		{
			float num = SideBottom;
			for (int i = 0; i < Talks.Count; i++)
			{
				if (Talks[i].T < num)
				{
					num = Talks[i].T;
				}
			}
			return num;
		}
	}

	public void CopyBare(ScreenFacts to)
	{
		to.W = W;
		to.H = H;
		to.HandTop = HandTop;
		to.SideRight = SideRight;
		to.SideBottom = SideBottom;
	}
}
