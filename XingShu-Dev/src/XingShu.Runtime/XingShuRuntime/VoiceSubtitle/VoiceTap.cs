using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class VoiceTap
{
	private const float CheckInterval = 1f;

	private const float PlayTimeout = 40f;

	private const float SummaryInterval = 60f;

	public static bool Trace;

	private static readonly char[] NewLines = new char[2] { '\r', '\n' };

	private readonly IVoiceGame _game;

	private readonly LineTable _lines;

	private readonly Action<string> _log;

	private readonly Action<int> _hook;

	private readonly List<VoicePlay> _pending = new List<VoicePlay>();

	private readonly List<VoiceNotice> _notices = new List<VoiceNotice>();

	private readonly CheerRule _cheers = new CheerRule();

	private string _noticeError;

	private Action<int> _original;

	private bool _taken;

	private bool _enabled;

	private bool _faulted;

	private bool _playing;

	private float _nextCheck;

	private float _nextSummary;

	private int _summarized;

	private TapState _state;

	public Action<VoicePlay, VoiceRecording> OnIdentified;

	public TapState State => _state;

	public int Heard { get; private set; }

	public int Identified { get; private set; }

	public int WithText { get; private set; }

	public int NoSound { get; private set; }

	public int Missed { get; private set; }

	public int HandedBack { get; private set; }

	public int MutedByGame { get; private set; }

	public int OtherSounds { get; private set; }

	public int Twice { get; private set; }

	public int Checked { get; private set; }

	public int Sounding { get; private set; }

	public int PendingCount => _pending.Count;

	public VoiceTap(IVoiceGame game, LineTable lines, Action<string> log)
	{
		_game = game;
		_lines = lines;
		_log = log;
		_hook = OnPlaySound;
	}

	public void SetEnabled(bool on)
	{
		if (on)
		{
			_faulted = false;
			_enabled = true;
			_nextCheck = 0f;
			if (_state == TapState.Off || _state == TapState.Faulted)
			{
				_state = TapState.Waiting;
			}
		}
		else
		{
			_enabled = false;
			GiveBack();
			_state = TapState.Off;
		}
	}

	public void Tick()
	{
		try
		{
			ReadNotices();
		}
		catch (Exception ex)
		{
			_notices.Clear();
			Fault("处理识别结果时出错", ex);
		}
		float now = _game.Now;
		try
		{
			CheckTwice(now);
		}
		catch (Exception ex2)
		{
			Log("数同时播放的份数时出错：" + OneLine(ex2));
		}
		if (now < _nextCheck)
		{
			return;
		}
		_nextCheck = now + 1f;
		if (_enabled && !_faulted)
		{
			try
			{
				CheckHook();
			}
			catch (Exception ex3)
			{
				Fault("接管语音时出错", ex3);
			}
		}
		else
		{
			GiveBack();
		}
		DropStale(now);
		LogSummary(now);
	}

	private void LogSummary(float now)
	{
		int num = Heard + HandedBack + MutedByGame + OtherSounds;
		if (num == _summarized)
		{
			_nextSummary = now + 60f;
		}
		else if (!(now < _nextSummary))
		{
			_summarized = num;
			_nextSummary = now + 60f;
			Log("小结|" + Summary());
		}
	}

	private void CheckHook()
	{
		if (!_game.Ready)
		{
			SetState(TapState.Waiting, null);
			return;
		}
		Action<int> callback = _game.Callback;
		if (object.ReferenceEquals(callback, _hook))
		{
			SetState(TapState.Listening, null);
		}
		else if (_game.IsGameOwn(callback))
		{
			_original = callback;
			_game.Callback = _hook;
			_taken = true;
			SetState(TapState.Listening, null);
		}
		else
		{
			SetState(_taken ? TapState.Shared : TapState.Occupied, _game.OwnerOf(callback));
		}
	}

	private void GiveBack()
	{
		try
		{
			if (_original != null && object.ReferenceEquals(_game.Callback, _hook))
			{
				_game.Callback = _original;
				_taken = false;
			}
		}
		catch (Exception ex)
		{
			Log("恢复游戏原来的回调时出错：" + OneLine(ex));
		}
	}

	private void OnPlaySound(int configId)
	{
		Action<int> original = _original;
		if (!_enabled || _faulted || _playing || !PlayOurselves(configId))
		{
			original?.Invoke(configId);
		}
	}

	private bool PlayOurselves(int configId)
	{
		_playing = true;
		VoicePlay voicePlay;
		uint num;
		try
		{
			if (!_game.TryGetVoice(configId, out var voice))
			{
				OtherSounds++;
				return false;
			}
			if (voice.Muted)
			{
				MutedByGame++;
				return false;
			}
			if (voice.Npc)
			{
				OtherSounds++;
				if (Trace)
				{
					Log("NPC|" + Num(_game.Now) + "|" + voice.Name + "|" + _game.Language);
				}
				return false;
			}
			if (_game.TryInterceptCustomVoice(configId))
			{
				return true;
			}
			voicePlay = new VoicePlay(voice, _game.Language, _game.Now);
			voicePlay.Unheard = _cheers.Muted(voice.Name, voicePlay.StartedAt);
			num = _game.Play(voice, voicePlay);
		}
		catch (Exception ex)
		{
			HandedBack++;
			Fault("播放语音时出错", ex);
			return false;
		}
		finally
		{
			_playing = false;
		}
		if (num == 0)
		{
			HandedBack++;
			Forget(voicePlay);
			Log("没有放出来，已交回游戏：" + voicePlay.Voice.Name);
			return false;
		}
		try
		{
			Heard++;
			voicePlay.PlayingId = num;
			_pending.Add(voicePlay);
			_cheers.Played(voicePlay.Voice.Name, voicePlay.StartedAt);
		}
		catch (Exception ex2)
		{
			Log("记录播放时出错：" + OneLine(ex2));
		}
		return true;
	}

	private void CheckTwice(float now)
	{
		for (int i = 0; i < _pending.Count; i++)
		{
			VoicePlay voicePlay = _pending[i];
			if (voicePlay.Counted || now - voicePlay.StartedAt < 0.1f)
			{
				continue;
			}
			voicePlay.Counted = true;
			int num = 0;
			for (int j = 0; j < _pending.Count; j++)
			{
				if (_pending[j].Voice.EventId == voicePlay.Voice.EventId)
				{
					num++;
				}
			}
			int num2 = _game.CountPlaying(voicePlay.Voice.EventId);
			Checked++;
			if (num2 > 0)
			{
				Sounding++;
			}
			if (num2 > num)
			{
				Twice++;
				Log("同一句可能放了两遍：" + voicePlay.Voice.Name + "，正在播 " + num2 + " 份，其中我们放的 " + num + " 份");
			}
		}
	}

	public void OnRecording(VoicePlay play, uint mediaId, uint nodeId, float seconds)
	{
		VoiceNotice voiceNotice = new VoiceNotice();
		voiceNotice.Play = play;
		voiceNotice.MediaId = mediaId;
		voiceNotice.NodeId = nodeId;
		voiceNotice.Seconds = seconds;
		voiceNotice.At = _game.Now;
		_notices.Add(voiceNotice);
	}

	public void OnEnd(VoicePlay play)
	{
		VoiceNotice voiceNotice = new VoiceNotice();
		voiceNotice.Play = play;
		voiceNotice.Ended = true;
		voiceNotice.At = _game.Now;
		_notices.Add(voiceNotice);
	}

	public void OnNoticeError(VoicePlay play, Exception ex)
	{
		if (play != null)
		{
			play.NoticeFailed = true;
		}
		_noticeError = ex.GetType().Name + "：" + ex.Message;
	}

	private void ReadNotices()
	{
		if (_noticeError != null)
		{
			Log("读取通知内容时出错：" + _noticeError);
			_noticeError = null;
		}
		if (_notices.Count == 0)
		{
			return;
		}
		for (int i = 0; i < _notices.Count; i++)
		{
			VoiceNotice voiceNotice = _notices[i];
			if (_pending.Contains(voiceNotice.Play))
			{
				if (voiceNotice.Ended)
				{
					_pending.Remove(voiceNotice.Play);
					Ended(voiceNotice.Play, voiceNotice.At);
				}
				else
				{
					Identify(voiceNotice);
				}
			}
		}
		_notices.Clear();
	}

	private void Identify(VoiceNotice notice)
	{
		VoicePlay play = notice.Play;
		VoiceRecording voiceRecording = new VoiceRecording();
		voiceRecording.MediaId = notice.MediaId;
		voiceRecording.NodeId = notice.NodeId;
		voiceRecording.Seconds = notice.Seconds;
		voiceRecording.Delay = notice.At - play.StartedAt;
		voiceRecording.Line = _lines.Find(play.Language, notice.MediaId);
		play.Recordings.Add(voiceRecording);
		if (play.Recordings.Count == 1)
		{
			Identified++;
			if (voiceRecording.Line != null)
			{
				WithText++;
			}
		}
		Action<VoicePlay, VoiceRecording> onIdentified = OnIdentified;
		if (onIdentified == null)
		{
			return;
		}
		try
		{
			onIdentified(play, voiceRecording);
		}
		catch (Exception ex)
		{
			Log("更新界面时出错：" + OneLine(ex));
		}
	}

	private void Ended(VoicePlay play, float at)
	{
		string missing = null;
		if (play.Recordings.Count == 0)
		{
			if (play.NoticeFailed)
			{
				Missed++;
				missing = "没有认出，通知的内容读不出来";
			}
			else
			{
				NoSound++;
				missing = "没有出声，只收到结束通知";
			}
		}
		Write(play, "结束", at, missing);
	}

	private void DropStale(float now)
	{
		for (int num = _pending.Count - 1; num >= 0; num--)
		{
			VoicePlay voicePlay = _pending[num];
			if (!(now - voicePlay.StartedAt < 40f))
			{
				_pending.RemoveAt(num);
				Forget(voicePlay);
				if (voicePlay.Recordings.Count == 0)
				{
					Missed++;
				}
				Write(voicePlay, "一直没有收到结束通知", now, "没有认出，也没有收到录音编号");
			}
		}
	}

	public int WriteUnfinished()
	{
		int num = 0;
		try
		{
			ReadNotices();
			float now = _game.Now;
			for (int i = 0; i < _pending.Count; i++)
			{
				num++;
				Write(_pending[i], "还没有结束", now, "还没有收到录音编号");
			}
		}
		catch (Exception ex)
		{
			Log("整理还没结束的语音时出错：" + OneLine(ex));
		}
		_notices.Clear();
		_pending.Clear();
		return num;
	}

	private void Write(VoicePlay play, string how, float at, string missing)
	{
		if (Trace)
		{
			StringBuilder stringBuilder = new StringBuilder(160);
			StringBuilder stringBuilder2 = stringBuilder.Append("语音|").Append(Num(play.StartedAt)).Append('|')
				.Append(play.Voice.Name)
				.Append("|编号 ");
			int configId = play.Voice.ConfigId;
			stringBuilder2.Append(configId.ToString(CultureInfo.InvariantCulture)).Append("|播放号 ").Append(play.PlayingId.ToString(CultureInfo.InvariantCulture))
				.Append('|')
				.Append(play.Language)
				.Append('|')
				.Append(how)
				.Append(' ')
				.Append(Num(at - play.StartedAt))
				.Append(" 秒");
			if (play.Recordings.Count == 0)
			{
				stringBuilder.Append('|').Append(missing);
			}
			if (play.Unheard)
			{
				stringBuilder.Append("|升级后的欢呼，游戏已静音");
			}
			for (int i = 0; i < play.Recordings.Count; i++)
			{
				VoiceRecording voiceRecording = play.Recordings[i];
				stringBuilder.Append("|录音 ").Append(voiceRecording.MediaId.ToString(CultureInfo.InvariantCulture)).Append(" 节点 ")
					.Append(voiceRecording.NodeId.ToString(CultureInfo.InvariantCulture))
					.Append(" 长 ")
					.Append(Num(voiceRecording.Seconds))
					.Append(" 晚 ")
					.Append(Num(voiceRecording.Delay))
					.Append(' ')
					.Append((voiceRecording.Line == null) ? "（没有台词）" : voiceRecording.Line.Zh);
			}
			Log(stringBuilder.ToString());
		}
	}

	public string Summary()
	{
		return "播放 " + Heard + "，认出 " + Identified + "，有台词 " + WithText + "，没有出声 " + NoSound + "，没有认出 " + Missed + "，交回游戏 " + HandedBack + "，游戏屏蔽 " + MutedByGame + "，其他声音 " + OtherSounds + ((Checked > 0) ? ("，数过 " + Checked + "，数到在播 " + Sounding) : "") + ((Twice > 0) ? ("，可能放了两遍 " + Twice) : "");
	}

	private void Fault(string what, Exception ex)
	{
		_faulted = true;
		GiveBack();
		SetState(TapState.Faulted, null);
		Log(what + "，已停止接管，语音由游戏播放，重新开启后会再试：" + OneLine(ex));
	}

	private void Forget(VoicePlay play)
	{
		try
		{
			_game.Forget(play);
		}
		catch (Exception ex)
		{
			Log("清理登记时出错：" + OneLine(ex));
		}
	}

	private void SetState(TapState state, string holder)
	{
		if (state != _state)
		{
			_state = state;
			Log(string.Concat("状态：", state, (holder == null) ? "" : ("，回调现在属于 " + holder)));
		}
	}

	private void Log(string text)
	{
		try
		{
			_log(text);
		}
		catch (Exception)
		{
		}
	}

	public static string OneLine(Exception ex)
	{
		try
		{
			string[] array = ex.ToString().Split(NewLines, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = array[i].Trim();
			}
			return string.Join(" ← ", array);
		}
		catch (Exception)
		{
			return (ex == null) ? "（没有内容）" : ex.GetType().Name;
		}
	}

	private static string Num(float value)
	{
		return value.ToString("0.000", CultureInfo.InvariantCulture);
	}
}
