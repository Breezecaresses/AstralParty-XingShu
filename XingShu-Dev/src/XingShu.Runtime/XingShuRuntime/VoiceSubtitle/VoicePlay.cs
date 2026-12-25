using System.Collections.Generic;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class VoicePlay
{
	public readonly VoiceEvent Voice;

	public readonly string Language;

	public readonly float StartedAt;

	public readonly List<VoiceRecording> Recordings = new List<VoiceRecording>();

	public uint PlayingId;

	public bool NoticeFailed;

	public bool Unheard;

	public bool Counted;

	public VoicePlay(VoiceEvent voice, string language, float startedAt)
	{
		Voice = voice;
		Language = language;
		StartedAt = startedAt;
	}
}
