namespace XingShuRuntime.VoiceSubtitle;

internal interface IMeasure
{
	float[] Advances(string text, int size);
}
