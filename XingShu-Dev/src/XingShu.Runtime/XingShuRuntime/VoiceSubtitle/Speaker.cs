using Core.Unit;
using FairyGUI;
using GameLogic;
using UI;
using UnityEngine;

namespace XingShuRuntime.VoiceSubtitle;

internal sealed class Speaker
{
	public long Id;

	public BattlePlayerData Data;

	public TextureLoader Face;

	public string Photo = "";

	internal string Plate;

	internal CharacterAnimator Animator;

	internal SpriteRenderer Picture;

	internal float Raise;

	internal string Label;

	internal float Height;

	public NTexture FaceTexture => Cast.Alive(Face);
}
