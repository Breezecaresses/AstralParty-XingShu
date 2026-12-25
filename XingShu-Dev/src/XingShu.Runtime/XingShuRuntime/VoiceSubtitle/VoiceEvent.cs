namespace XingShuRuntime.VoiceSubtitle;

internal sealed class VoiceEvent
{
	public readonly int ConfigId;

	public readonly string Name;

	public readonly uint EventId;

	public readonly bool Muted;

	public readonly bool Npc;

	public VoiceEvent(int configId, string name, uint eventId, bool muted, bool npc)
	{
		ConfigId = configId;
		Name = name;
		EventId = eventId;
		Muted = muted;
		Npc = npc;
	}
}
