namespace XingShuRuntime.VoiceSubtitle;

internal interface IHeads
{
	bool Find(Line line, out float x, out float y);

	int Faces(Line line, Box area);
}
