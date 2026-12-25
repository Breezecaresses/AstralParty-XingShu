using FairyGUI;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class FontMeasure : IMeasure
{
	public const string Font = "JingNanBoBoHei";

	private readonly TextFormat _format = new TextFormat();

	private float[][][] _known;

	private float _scale;

	public float[] Advances(string text, int size)
	{
		if (_known == null || _scale != UIContentScaler.scaleFactor)
		{
			_scale = UIContentScaler.scaleFactor;
			_known = new float[64][][];
		}
		float[][] array = _known[size];
		if (array == null)
		{
			array = (_known[size] = new float[256][]);
		}
		float[] array2 = new float[text.Length];
		BaseFont baseFont = null;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (char.IsLowSurrogate(c))
			{
				continue;
			}
			if (char.IsHighSurrogate(c))
			{
				c = ' ';
			}
			float[] array3 = array[(int)c >> 8];
			if (array3 == null)
			{
				array3 = (array[(int)c >> 8] = new float[256]);
			}
			if (array3[c & 0xFF] == 0f)
			{
				if (baseFont == null)
				{
					baseFont = FontManager.GetFont("JingNanBoBoHei");
					_format.size = size;
					baseFont.SetFormat(_format, 1f);
					baseFont.PrepareCharacters(text);
				}
				array3[c & 0xFF] = (baseFont.GetGlyph(c, out var width, out var _, out var _) ? width : 0f) + 1f;
			}
			array2[i] = array3[c & 0xFF] - 1f;
		}
		return array2;
	}
}
