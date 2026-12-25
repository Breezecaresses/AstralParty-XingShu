namespace XingShuRuntime.VoiceSubtitle;

internal interface ISubtitleControl
{
	SubtitleSettings Settings { get; }

	string Problem { get; }

	bool Preview(float seconds);

	void StopPreview();

	void Log(string text);
}
