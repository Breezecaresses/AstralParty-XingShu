using System;
using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal static class Layout
{
	public const float Slant = 12f;

	private const string NotFirst = "，。！？、；：…—~～”’）」』】》〉・ー々ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮ!?,.;:)";

	private const string NotLast = "“‘（「『【《〈(";

	private const string GoodEnd = "，。！？、；：…—~～”’）」』】》〉!?,.;: \u3000";

	public static float Width(IMeasure m, string text, int size)
	{
		if (string.IsNullOrEmpty(text))
		{
			return 0f;
		}
		float[] array = m.Advances(text, size);
		float num = 0f;
		for (int i = 0; i < array.Length; i++)
		{
			num += array[i];
		}
		return num;
	}

	public static string[] Wrap(IMeasure m, string text, int size, float max)
	{
		if (string.IsNullOrEmpty(text))
		{
			return new string[0];
		}
		float[] array = m.Advances(text, size);
		int length = text.Length;
		float[] array2 = new float[length + 1];
		for (int i = 0; i < length; i++)
		{
			array2[i + 1] = array2[i] + array[i];
		}
		if (array2[length] <= max || length < 2)
		{
			return new string[1] { text };
		}
		float[] array3 = new float[length];
		for (int j = 1; j < length; j++)
		{
			char c = text[j - 1];
			char c2 = text[j];
			bool flag = "，。！？、；：…—~～”’）」』】》〉・ー々ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮ!?,.;:)".IndexOf(c2) >= 0 || "“‘（「『【《〈(".IndexOf(c) >= 0 || c2 == ' ' || (Latin(c) && Latin(c2)) || char.IsLowSurrogate(c2);
			array3[j] = (flag ? (-1f) : (("，。！？、；：…—~～”’）」』】》〉!?,.;: \u3000".IndexOf(c) >= 0) ? 0f : 0.8f));
		}
		int num = Math.Max(2, (int)Math.Ceiling(array2[length] / max));
		for (int k = num; k <= num + 2; k++)
		{
			int[] array4 = Cut(array2, array3, length, k, max);
			if (array4 != null)
			{
				string[] array5 = new string[k];
				for (int l = 0; l < k; l++)
				{
					array5[l] = text.Substring(array4[l], array4[l + 1] - array4[l]).Trim();
				}
				return array5;
			}
		}
		return Chop(text, array2, max);
	}

	private static bool Latin(char c)
	{
		if (c < '\u0080')
		{
			return char.IsLetterOrDigit(c);
		}
		return false;
	}

	private static int[] Cut(float[] upTo, float[] cost, int n, int lines, float max)
	{
		int[] array = new int[lines + 1];
		int[] best = null;
		float bestCost = float.MaxValue;
		array[lines] = n;
		Try(upTo, cost, n, lines, max, 1, 0f, array, ref best, ref bestCost);
		return best;
	}

	private static void Try(float[] upTo, float[] cost, int n, int lines, float max, int at, float paid, int[] cut, ref int[] best, ref float bestCost)
	{
		int num = cut[at - 1];
		if (at == lines)
		{
			if (!(upTo[n] - upTo[num] > max))
			{
				float num2 = 0f;
				float num3 = paid;
				for (int i = 0; i < lines; i++)
				{
					num2 = Math.Max(num2, upTo[cut[i + 1]] - upTo[cut[i]]);
				}
				for (int j = 0; j < lines; j++)
				{
					num3 += (num2 - (upTo[cut[j + 1]] - upTo[cut[j]])) / max;
				}
				if (!(num3 >= bestCost))
				{
					bestCost = num3;
					best = (int[])cut.Clone();
				}
			}
			return;
		}
		for (int k = num + 1; k < n && !(upTo[k] - upTo[num] > max); k++)
		{
			if (!(cost[k] < 0f) && !(upTo[n] - upTo[k] > max * (float)(lines - at)))
			{
				cut[at] = k;
				Try(upTo, cost, n, lines, max, at + 1, paid + cost[k], cut, ref best, ref bestCost);
			}
		}
	}

	private static string[] Chop(string text, float[] upTo, float max)
	{
		List<string> list = new List<string>();
		int num = 0;
		for (int i = 1; i <= text.Length; i++)
		{
			if (i >= text.Length || !(upTo[i + 1] - upTo[num] <= max))
			{
				list.Add(text.Substring(num, i - num));
				num = i;
			}
		}
		return list.ToArray();
	}

	public static float Stay(string zh, float voice)
	{
		return Math.Max(voice + 0.35f, 0.9f + 0.11f * (float)zh.Length);
	}

	public static Plan Make(IMeasure m, Shape shape, Words words, bool slim, float max, float face)
	{
		Plan plan = new Plan();
		plan.Shape = shape;
		plan.Slim = slim;
		plan.Words = words;
		switch (shape)
		{
		case Shape.Caption:
			Tag(m, plan, 28, 15f);
			Rows(m, plan, 44, 26, max, 1010f);
			plan.Line = 56f;
			plan.Step = 36f;
			plan.Seat = plan.TagWidth + 13f;
			plan.Width = plan.Seat + Span(m, plan);
			plan.Height = (float)plan.Rows.Length * 56f + (float)plan.Small.Length * 36f;
			plan.Gap = 6f;
			break;
		case Shape.Bar:
		{
			plan.Face = (slim ? 50f : 84f);
			plan.FaceWidth = face * plan.Face / 84f;
			plan.NameSize = (slim ? 24 : ((words.Sub.Length > 0) ? 25 : 28));
			plan.SubSize = (slim ? 18 : 20);
			plan.NameWidth = Width(m, words.Name, plan.NameSize);
			plan.SubWidth = Width(m, words.Sub, plan.SubSize);
			float num4 = (slim ? (plan.NameWidth + ((plan.SubWidth > 0f) ? (plan.SubWidth + 8f) : 0f)) : Math.Max(plan.NameWidth, plan.SubWidth));
			plan.Seat = plan.FaceWidth + num4 + 34f;
			Rows(m, plan, slim ? 32 : 38, slim ? 20 : 22, max, 900f);
			plan.Line = 46f;
			plan.Step = 29f;
			plan.Width = plan.Seat + Span(m, plan) + 58f;
			plan.Height = (slim ? 46f : 58f) + 46f * (float)(plan.Rows.Length - 1) + 29f * (float)plan.Small.Length;
			plan.Gap = 28f;
			break;
		}
		case Shape.Bubble:
		case Shape.Duel:
			Tag(m, plan, 23, 12f);
			Rows(m, plan, 34, 20, max, 460f);
			plan.Line = 44f;
			plan.Step = 27f;
			plan.Width = Math.Max(Span(m, plan) + 52f, plan.TagWidth + 26f);
			plan.Height = (float)plan.Rows.Length * 44f + (float)plan.Small.Length * 27f + 34f;
			break;
		case Shape.Fallen:
			Tag(m, plan, slim ? 24 : 28, 15f);
			Rows(m, plan, slim ? 30 : 34, slim ? 19 : 20, max, 900f);
			plan.Line = (slim ? 36f : 44f);
			plan.Step = 27f;
			plan.Width = plan.Body + Span(m, plan) + 52f;
			plan.Height = (slim ? 46f : ((float)plan.Rows.Length * 44f + (float)plan.Small.Length * 27f + 14f));
			plan.Gap = 26f;
			break;
		case Shape.Side:
			Tag(m, plan, 21, 11f);
			plan.Face = 96f;
			plan.FaceWidth = face * 96f / 84f;
			Rows(m, plan, 32, 19, max, 430f);
			plan.Line = 41f;
			plan.Step = 26f;
			plan.Seat = 92f;
			plan.Width = plan.Seat + Math.Max(Span(m, plan), plan.TagWidth - 34f) + 52f;
			plan.Height = 60f + 41f * (float)(plan.Rows.Length - 1) + 26f * (float)plan.Small.Length;
			plan.Gap = 46f;
			break;
		default:
		{
			plan.Slim = true;
			plan.Face = 50f;
			plan.FaceWidth = face * 50f / 84f;
			plan.NameSize = 22;
			plan.NameWidth = Width(m, words.Name, 22);
			float num = plan.FaceWidth + 18f;
			float num2 = num + plan.NameWidth + 10f;
			float num3 = max - 46f;
			plan.Named = Width(m, words.Zh, 28) + num2 <= num3;
			plan.Seat = (plan.Named ? num2 : num);
			Rows(m, plan, 28, 18, num3 - plan.Seat, num3 - plan.Seat);
			plan.Line = 46f;
			plan.Step = 26f;
			plan.Width = plan.Seat + Span(m, plan) + 46f;
			plan.Height = 46f;
			plan.Gap = 28f;
			break;
		}
		}
		return plan;
	}

	public static float Around(Plan p)
	{
		return p.Shape switch
		{
			Shape.Caption => p.Seat, 
			Shape.Bar => p.Seat + 58f, 
			Shape.Fallen => p.Body + 52f, 
			_ => 52f, 
		};
	}

	private static void Tag(IMeasure m, Plan p, int size, float pad)
	{
		p.NameSize = size;
		p.SubSize = (int)Math.Round((float)size * 0.8f);
		p.TagPad = pad;
		p.NameWidth = Width(m, p.Words.Name, size);
		p.SubWidth = Width(m, p.Words.Sub, p.SubSize);
		p.TagWidth = p.NameWidth + ((p.SubWidth > 0f) ? (p.SubWidth + 8f) : 0f) + pad * 2f + ((float)size + 16f) * 0.2f;
	}

	private static void Rows(IMeasure m, Plan p, int size, int small, float room, float own)
	{
		float num = Math.Min(room, own);
		string zh = p.Words.Zh;
		string ja = p.Words.Ja;
		p.SmallSize = small;
		p.Small = new string[0];
		p.Size = size;
		if (!p.Slim)
		{
			p.Rows = Wrap(m, zh, size, num);
			if (ja.Length > 0)
			{
				p.Small = Wrap(m, ja, small, num);
			}
			p.RowWidth = Width(m, p.Rows[0], size);
			return;
		}
		p.Rows = new string[1] { zh };
		p.RowWidth = Width(m, zh, size);
		int num2 = 1;
		while (p.RowWidth > num && num2 < 4)
		{
			p.Size = (int)Math.Floor((float)size * (1f - 0.0934f * (float)num2));
			p.RowWidth = Width(m, zh, p.Size);
			num2++;
		}
		p.Shrunk = p.Size < size;
		p.Fits = p.RowWidth <= num + 0.5f;
		p.NextGap = (float)p.Size * 0.5f;
		if (ja.Length > 0 && p.RowWidth + p.NextGap + Width(m, ja, small) <= Math.Min(room, own * 1.12f))
		{
			p.Next = ja;
		}
	}

	public static float Span(IMeasure m, Plan p)
	{
		float num = p.RowWidth + ((p.Next.Length > 0) ? (p.NextGap + Width(m, p.Next, p.SmallSize)) : 0f);
		for (int i = 1; i < p.Rows.Length; i++)
		{
			num = Math.Max(num, Width(m, p.Rows[i], p.Size));
		}
		for (int j = 0; j < p.Small.Length; j++)
		{
			num = Math.Max(num, Width(m, p.Small[j], p.SmallSize));
		}
		return num;
	}
}
