using System;
using Core;
using FairyGUI;
using Tools;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class GameVoice : IVoiceGame
{
	private const string VoicePrefix = "Voice_";

	private const string NpcPrefix = "Npc_";

	private const uint Notices = 9u;

	private readonly AkCallbackManager.EventCallback _callback;

	private readonly uint[] _playing = new uint[32];

	private readonly double _clockOrigin = XingShuRuntime.Utilities.ThinkingClock.RealSeconds();

	public VoiceTap Tap;

	public bool Ready
	{
		get
		{
			if (SimpleSingletonProvider<AudioManager>.hasInstance)
			{
				return StaticConfigure.Audio != null;
			}
			return false;
		}
	}

	public Action<int> Callback
	{
		get
		{
			return Stage.inst.playSoundCallback;
		}
		set
		{
			Stage.inst.playSoundCallback = value;
		}
	}

	public string Language => AkSoundEngine.GetCurrentLanguage();

	public float Now
	{
		get
		{
			double elapsed = XingShuRuntime.Utilities.ThinkingClock.RealSeconds() - _clockOrigin;
			return elapsed > 0d ? (float)elapsed : 0f;
		}
	}

	public GameVoice()
	{
		_callback = OnWwiseNotice;
	}

	public bool IsGameOwn(Action<int> callback)
	{
		if (callback == null)
		{
			return false;
		}
		Delegate[] invocationList = callback.GetInvocationList();
		if (invocationList.Length == 1)
		{
			return invocationList[0].Target is AudioManager;
		}
		return false;
	}

	public string OwnerOf(Action<int> callback)
	{
		if (callback == null)
		{
			return "（空）";
		}
		Delegate[] invocationList = callback.GetInvocationList();
		string text = "";
		for (int i = 0; i < invocationList.Length; i++)
		{
			object target = invocationList[i].Target;
			text = text + ((i == 0) ? "" : " + ") + ((target == null) ? "静态方法" : target.GetType().FullName);
		}
		return text;
	}

	public bool TryGetVoice(int configId, out VoiceEvent voice)
	{
		voice = null;
		if (configId == 0)
		{
			return false;
		}
		if (!StaticConfigure.Audio.EventDict.TryGetValue(configId, out var value) || value == null)
		{
			return false;
		}
		string eventName = value.EventName;
		if (eventName == null)
		{
			return false;
		}
		bool flag = eventName.StartsWith("Npc_", StringComparison.Ordinal);
		if (!flag && !eventName.StartsWith("Voice_", StringComparison.Ordinal))
		{
			return false;
		}
		voice = new VoiceEvent(configId, eventName, value.EventID, GameSettings.angelMode && value.IsBlock, flag);
		return true;
	}

	public bool TryInterceptCustomVoice(int configId)
	{
		try
		{
			GameObject host = Stage.inst != null ? Stage.inst.gameObject : null;
			return XingShuRuntime.SkinEngine.XingShuSkinRuntime.TryInterceptAudioEvent(configId, host);
		}
		catch
		{
			return false;
		}
	}

	public uint Play(VoiceEvent voice, VoicePlay play)
	{
		return AkSoundEngine.PostEvent(voice.EventId, Stage.inst.gameObject, 9u, _callback, play);
	}

	public void Forget(VoicePlay play)
	{
		AkCallbackManager.RemoveEventCallbackCookie(play);
	}

	public int CountPlaying(uint eventId)
	{
		uint io_ruNumItems = (uint)_playing.Length;
		if (AkSoundEngine.GetPlayingIDsFromGameObject(Stage.inst.gameObject, ref io_ruNumItems, _playing) != AKRESULT.AK_Success)
		{
			return 0;
		}
		int num = 0;
		for (int i = 0; i < io_ruNumItems && i < _playing.Length; i++)
		{
			if (AkSoundEngine.GetEventIDFromPlayingID(_playing[i]) == eventId)
			{
				num++;
			}
		}
		return num;
	}

	private void OnWwiseNotice(object cookie, AkCallbackType type, AkCallbackInfo info)
	{
		VoicePlay voicePlay = null;
		try
		{
			voicePlay = cookie as VoicePlay;
			if (voicePlay != null)
			{
				switch (type)
				{
				case AkCallbackType.AK_Duration:
				{
					AkDurationCallbackInfo akDurationCallbackInfo = (AkDurationCallbackInfo)info;
					Tap.OnRecording(voicePlay, akDurationCallbackInfo.mediaID, akDurationCallbackInfo.audioNodeID, akDurationCallbackInfo.fDuration / 1000f);
					break;
				}
				case AkCallbackType.AK_EndOfEvent:
					Tap.OnEnd(voicePlay);
					break;
				}
			}
		}
		catch (Exception ex)
		{
			Tap.OnNoticeError(voicePlay, ex);
		}
	}
}
