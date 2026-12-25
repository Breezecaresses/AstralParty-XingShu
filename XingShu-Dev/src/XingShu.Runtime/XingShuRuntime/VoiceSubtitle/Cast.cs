using System;
using System.Collections.Generic;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Cast : IHeads
{
	public const int MonsterSeat = 4;

	private const float TypicalHeight = 22.7f;

	private const float FaceUp = 0.58f;

	private const float FaceOut = 0.25f;

	private const string Tall = "101_02 264,102_03 272,107_Max 255,108 275,108_01 265,108_02 260,108_03 275,108_04 275,108_Max 275,109_01 273,109_Max 250,110 253,110_Max 255,112 254,113 248,113_01 243,113_02 243,114_01 256,115_02 249,115_Max 259,116 273,116_01 275,116_02 275,116_Max 268,117 258,118_01 275,120 249,120_01 250,120_02 257,120_04 249,120_Max 248,121_Max 255,122_Max 272,123_03 250";

	private readonly List<Speaker> _known = new List<Speaker>();

	private string _plateFrom = "";

	public string PlateFrom => _plateFrom;

	public void Prepare()
	{
		List<BattlePlayerData> list = Everyone();
		if (list == null)
		{
			return;
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (list[i] != null && list[i].characterType == CharacterType.Hero)
			{
				Know(list[i]);
			}
		}
	}

	public void Clear()
	{
		for (int i = 0; i < _known.Count; i++)
		{
			if (_known[i].Face != null)
			{
				_known[i].Face.Dispose();
			}
		}
		_known.Clear();
	}

	public Speaker Of(string eventName)
	{
		int num = LineTable.VoiceOf(eventName);
		List<BattlePlayerData> list = ((num == 0) ? null : Everyone());
		if (list == null)
		{
			return null;
		}
		BattlePlayerData data = null;
		int num2 = -1;
		string scene = LineTable.SceneOf(eventName);
		for (int i = 0; i < list.Count; i++)
		{
			if (VoiceOf(list[i]) == num)
			{
				int num3 = Score(list[i], scene);
				if (num3 > num2)
				{
					data = list[i];
					num2 = num3;
				}
			}
		}
		Speaker speaker = Know(data);
		if (speaker != null)
		{
			speaker.Raise = 0f;
		}
		return speaker;
	}

	private static int Score(BattlePlayerData data, string scene)
	{
		int num = Corner(data);
		if (num > 0)
		{
			int num2;
			switch (scene)
			{
			default:
				num2 = ((scene == "dead") ? 1 : 0);
				break;
			case "defende":
			case "heavyhurt":
			case "lighthurt":
				num2 = 1;
				break;
			}
			bool flag = (byte)num2 != 0;
			if (flag != (num == 2))
			{
				return 2;
			}
			return 3;
		}
		if (data.player.Id != SimpleSingletonProvider<GameLogicManager>.inst.battle.curPlayerId)
		{
			return 0;
		}
		return 1;
	}

	public static int SeatOf(Speaker who)
	{
		if (who == null)
		{
			return 4;
		}
		if (who.Data.characterType != CharacterType.Monster)
		{
			return Math.Max(0, Math.Min(3, who.Data.player.Slot));
		}
		return 4;
	}

	public static int CornerOf(Speaker who)
	{
		if (who != null)
		{
			return Corner(who.Data);
		}
		return 0;
	}

	private static int Corner(BattlePlayerData data)
	{
		FightLogic fight = SimpleSingletonProvider<GameLogicManager>.inst.fight;
		if (fight == null || !fight.fightStatus)
		{
			return 0;
		}
		BattleSceneController inst = BattleSceneController.inst;
		BattleShowDirector battleShowDirector = ((inst == null) ? null : inst.directorManager);
		if (battleShowDirector == null)
		{
			return 0;
		}
		long id = data.player.Id;
		if (battleShowDirector.attackerId != id)
		{
			if (battleShowDirector.defendeId != id)
			{
				return 0;
			}
			return 2;
		}
		return 1;
	}

	public static string SubOf(Speaker who)
	{
		if (who == null || who.Data.characterType == CharacterType.Monster)
		{
			return "";
		}
		List<BattlePlayerData> list = Everyone();
		int num = VoiceOf(who.Data);
		int num2 = 0;
		int num3 = 0;
		while (list != null && num3 < list.Count)
		{
			if (VoiceOf(list[num3]) == num)
			{
				num2++;
			}
			num3++;
		}
		if (num2 <= 1)
		{
			return "";
		}
		return Short(who.Data.player.GetNick(), 6);
	}

	public static string Short(string name, int max)
	{
		if (name == null)
		{
			return "";
		}
		name = name.Replace('\n', ' ').Trim();
		if (name.Length <= max)
		{
			return name;
		}
		int num = max - 1;
		if (char.IsHighSurrogate(name[num - 1]))
		{
			num--;
		}
		return name.Substring(0, num) + "…";
	}

	public bool Find(Line line, out float x, out float y)
	{
		x = (y = 0f);
		if (!(line.Owner is Speaker { Data: not null } speaker) || speaker.Data.player == null)
		{
			return false;
		}
		UIBattleInfoPanel uIBattleInfoPanel = ScreenReader.Board();
		Character characterInst = speaker.Data.CharacterInst;
		CharacterAnimator characterAnimator = ((characterInst == null) ? null : characterInst.characterAnimator);
		if (uIBattleInfoPanel == null || characterAnimator == null || characterAnimator.IsHide())
		{
			return false;
		}
		if (speaker.Animator != characterAnimator || speaker.Picture == null)
		{
			speaker.Animator = characterAnimator;
			speaker.Picture = characterAnimator.GetComponent<SpriteRenderer>();
			if (speaker.Picture == null)
			{
				return false;
			}
		}
		Camera camera = Eye();
		if (camera == null)
		{
			return false;
		}
		Transform transform = speaker.Picture.transform;
		if (!Screened(camera, transform.position, out var at))
		{
			return false;
		}
		Vector2 at2;
		bool flag = Screened(camera, transform.TransformPoint(0f, speaker.Height / Mathf.Abs(transform.localScale.y), 0f), out at2);
		float num = (flag ? ((at.y - at2.y) * 22.7f / speaker.Height) : 0f);
		line.FaceX = at.x;
		line.FaceY = at.y - num * 0.58f;
		line.FaceHalf = num * 0.25f;
		line.Lean = (Screened(camera, speaker.Picture.bounds.center, out var at3) ? (at3.x - at.x) : 0f);
		line.Plate = null;
		GObject gObject = PlateIn(uIBattleInfoPanel.com_PlayerAttrInfos, speaker.Plate);
		if (gObject == null)
		{
			gObject = PlateIn(uIBattleInfoPanel.com_AttrInfos, speaker.Plate);
		}
		if (gObject != null)
		{
			GObject gObject2 = ((!(gObject is GComponent gComponent)) ? null : gComponent.GetChild("XINGSHU_HeadFigure"));
			float num2 = ((gObject2 == null || gObject2.height <= 0f) ? 0f : Mathf.Max(0f, gObject2.y + gObject2.height - 4f));
			Box box = ScreenReader.On(gObject, 0f, num2, gObject.width, gObject.height - num2);
			x = (box.L + box.R) / 2f;
			y = box.T - 11f;
			if (flag)
			{
				y = Math.Min(y, at2.y + 5f);
			}
			line.Plate = box;
			line.From = (_plateFrom = "状态牌");
		}
		else
		{
			if (!flag)
			{
				return false;
			}
			x = at2.x;
			y = at2.y - 14f;
			line.From = (_plateFrom = "头发顶");
		}
		line.Numbers = at.y - 298f;
		int num3 = (line.Rising = ((characterInst.window != null && characterInst.window.Com_PlayerAttrInfo != null && characterInst.window.Com_PlayerAttrInfo.list_AttrChange != null) ? characterInst.window.Com_PlayerAttrInfo.list_AttrChange.numChildren : 0));
		if (num3 > 0 && y - line.Need < line.Numbers - 8f)
		{
			speaker.Raise = Math.Max(speaker.Raise, y - (at.y - 306f - Math.Min(60f * (float)num3, 290f)));
		}
		y -= speaker.Raise;
		if (x > 0f && x < GRoot.inst.width && y > 0f)
		{
			return y < GRoot.inst.height;
		}
		return false;
	}

	public int Faces(Line line, Box area)
	{
		List<BattlePlayerData> list = Everyone();
		Speaker speaker = line.Owner as Speaker;
		Camera camera = ((list == null) ? null : Eye());
		int num = 0;
		int num2 = 0;
		while (camera != null && num2 < list.Count)
		{
			BattlePlayerData battlePlayerData = list[num2];
			if (battlePlayerData != null && (speaker == null || battlePlayerData != speaker.Data))
			{
				Character characterInst = battlePlayerData.CharacterInst;
				CharacterAnimator characterAnimator = ((characterInst == null) ? null : characterInst.characterAnimator);
				if (!(characterAnimator == null) && !characterAnimator.IsHide())
				{
					Transform transform = characterAnimator.transform;
					if (Screened(camera, transform.TransformPoint(0f, 13.166f / Mathf.Abs(transform.localScale.y), 0f), out var at) && area.Hits(at.x - 40f, at.y - 40f, at.x + 40f, at.y + 40f))
					{
						num++;
					}
				}
			}
			num2++;
		}
		return num;
	}

	private static Camera Eye()
	{
		BattleSceneController inst = BattleSceneController.inst;
		if (!(inst == null) && !(inst.mainCamera == null))
		{
			return inst.mainCamera;
		}
		return Camera.main;
	}

	private static GObject PlateIn(GComponent layer, string name)
	{
		GObject gObject = ((layer == null || layer.isDisposed) ? null : layer.GetChild(name));
		if (gObject == null || gObject.isDisposed || !gObject.visible || !gObject.inContainer || !(gObject.width > 1f))
		{
			return null;
		}
		return gObject;
	}

	private static bool Screened(Camera camera, Vector3 world, out Vector2 at)
	{
		Vector3 vector = camera.WorldToScreenPoint(world);
		at = Vector2.zero;
		if (float.IsNaN(vector.x) || float.IsNaN(vector.y) || vector.z <= camera.nearClipPlane)
		{
			return false;
		}
		at = GRoot.inst.GlobalToLocal(new Vector2(vector.x, (float)Screen.height - vector.y));
		return true;
	}

	internal static NTexture Alive(TextureLoader face)
	{
		if (face == null || face.isDisposed)
		{
			return null;
		}
		NTexture texture = face.texture;
		if (texture == null || !texture.disposed)
		{
			return texture;
		}
		string url = face.url;
		face.url = null;
		face.url = url;
		return null;
	}

	private static List<BattlePlayerData> Everyone()
	{
		if (!ScreenReader.InBattle())
		{
			return null;
		}
		return SimpleSingletonProvider<GameLogicManager>.inst.battle?.PlayerDatas;
	}

	private static int VoiceOf(BattlePlayerData data)
	{
		if (data != null && data.player != null && data.player.standingPainting != null)
		{
			return data.player.standingPainting.Voice / 1000 % 10000;
		}
		return 0;
	}

	private static float HeightOf(string label)
	{
		if (!label.StartsWith("Hero", StringComparison.Ordinal))
		{
			return 22.7f;
		}
		string text = "," + label.Substring(4) + " ";
		int num = ",101_02 264,102_03 272,107_Max 255,108 275,108_01 265,108_02 260,108_03 275,108_04 275,108_Max 275,109_01 273,109_Max 250,110 253,110_Max 255,112 254,113 248,113_01 243,113_02 243,114_01 256,115_02 249,115_Max 259,116 273,116_01 275,116_02 275,116_Max 268,117 258,118_01 275,120 249,120_01 250,120_02 257,120_04 249,120_Max 248,121_Max 255,122_Max 272,123_03 250".IndexOf(text, StringComparison.Ordinal);
		if (num >= 0)
		{
			return (float)int.Parse("101_02 264,102_03 272,107_Max 255,108 275,108_01 265,108_02 260,108_03 275,108_04 275,108_Max 275,109_01 273,109_Max 250,110 253,110_Max 255,112 254,113 248,113_01 243,113_02 243,114_01 256,115_02 249,115_Max 259,116 273,116_01 275,116_02 275,116_Max 268,117 258,118_01 275,120 249,120_01 250,120_02 257,120_04 249,120_Max 248,121_Max 255,122_Max 272,123_03 250".Substring(num + text.Length - 1, 3)) / 10f;
		}
		return 22.7f;
	}

	private Speaker Know(BattlePlayerData data)
	{
		if (data == null || data.player == null)
		{
			return null;
		}
		Speaker speaker = null;
		for (int i = 0; i < _known.Count; i++)
		{
			if (_known[i].Id == data.player.Id)
			{
				speaker = _known[i];
			}
		}
		if (speaker == null)
		{
			speaker = new Speaker();
			speaker.Id = data.player.Id;
			speaker.Plate = "XINGSHU_PlayerHeadHud_" + speaker.Id;
			_known.Add(speaker);
		}
		speaker.Data = data;
		string text = ((data.player.standingPainting == null) ? "" : data.player.standingPainting.CharacterLabel);
		if (text != speaker.Label)
		{
			speaker.Label = text;
			speaker.Height = HeightOf(text);
		}
		string text2 = ((data.player.standingPainting == null) ? "" : data.player.standingPainting.ProfilePhoto);
		if (text2 != speaker.Photo)
		{
			speaker.Photo = text2;
			if (speaker.Face == null)
			{
				speaker.Face = new TextureLoader();
			}
			speaker.Face.url = text2;
		}
		return speaker;
	}
}
