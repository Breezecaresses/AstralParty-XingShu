using System;

namespace XingShuRuntime.VoiceSubtitle;

internal interface IVoiceGame
{
	bool Ready { get; }

	Action<int> Callback { get; set; }

	string Language { get; }

	float Now { get; }

	bool IsGameOwn(Action<int> callback);

	string OwnerOf(Action<int> callback);

	bool TryGetVoice(int configId, out VoiceEvent voice);

	bool TryInterceptCustomVoice(int configId);

	uint Play(VoiceEvent voice, VoicePlay play);

	void Forget(VoicePlay play);

	int CountPlaying(uint eventId);
}
