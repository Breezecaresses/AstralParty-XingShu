using System;
using System.Collections.Generic;
using Core;
using UnityEngine;
using XingShuRuntime.Engine;

namespace XingShuRuntime.Utilities;

// What the game keeps over a head as an effect in the scene, not on its display: signs
// that stay for some turns, and the bubble of somebody who is thinking. The camera of
// the board draws them, so every plate would hide them and has to make room.
internal static class PlayerHeadSigns
{
    private sealed class Look
    {
        internal Vector3 Middle;
        internal float HalfWidth, HalfHeight;
        internal bool Thought;
    }

    // By the name of the effect: from its own place to the middle of its picture, and half
    // the size of what can be seen of it, in units of the scene. Nothing on the effect tells
    // that, so it was measured on the pictures. Effects that are not listed are ignored.
    private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
    {
        // 传递炸弹, the bomb that players pass on. Several of them are piled up.
        ["ShouBenglei"] = new Look { Middle = new Vector3(0f, 22f, 0f), HalfWidth = 3.4f, HalfHeight = 4.2f },
        // 金钱炸弹 with its burning fuse. Every few seconds a coin takes its place.
        ["Event_30208_Buff"] = new Look { Middle = new Vector3(-8.61f, 24.45f, 11.44f), HalfWidth = 4.97f, HalfHeight = 5f },
        // 嘎呜的关注
        ["Buff_1071_Lock"] = new Look { Middle = new Vector3(-12f, 20f, 12f), HalfWidth = 5.9f, HalfHeight = 4.9f },
        // 辉冠
        ["Lockin_loop"] = new Look { Middle = new Vector3(-1.25f, 26.75f, 2.4f), HalfWidth = 6.2f, HalfHeight = 4.8f },
        // 小天使请安 and 联结
        ["301_Buff"] = new Look { Middle = new Vector3(-9.8f, 22.2f, 3.5f), HalfWidth = 6.4f, HalfHeight = 3f },
        // The mark that 蓝海晴 leaves on others, without its lower tip: half of the plates reach
        // up to there, and hide less with it than they would lose far above the whole mark.
        ["Skill_lanhaiqing"] = new Look { Middle = new Vector3(-.56f, 40.82f, .59f), HalfWidth = 2.98f, HalfHeight = 2.71f },
        // The same while she wears 优雅身姿
        ["Buff_114_Lock"] = new Look { Middle = new Vector3(2.38f, 30.24f, .9f), HalfWidth = 3.1f, HalfHeight = 3.1f },
        // 白泽, the beast that comes with 姬梦朝 in 祥瑞天章. It stands behind its owner and is
        // twice as wide: only its head counts.
        ["Buff_123_02"] = new Look { Middle = new Vector3(-14.2f, 21.38f, 4.18f), HalfWidth = 3.52f, HalfHeight = 5.35f },
        ["Thinking"] = new Look { Middle = new Vector3(-5.33f, 22.91f, 5.92f), HalfWidth = 6.6f, HalfHeight = 3.2f, Thought = true }
    };

    // Where they are on the screen, with some space around them. Empty when there are none.
    // x: middle of the head. reach: half the width of the plate. Some signs hang closer to the
    // camera than the head, so towards the sides of the screen they are seen next to it.
    internal static void Find(Transform effects, Camera camera, float x, float reach, float margin, out PlateBox sign, out PlateBox thought)
    {
        sign = thought = default(PlateBox);
        if (effects == null) return;
        Transform view = camera.transform;
        for (int i = 0; i < effects.childCount; i++)
        {
            Transform child = effects.GetChild(i);
            Effect effect = child.GetComponent<Effect>();
            // Without a name the game has already put it away.
            if (effect == null || effect.effectPoolKey == null || !child.gameObject.activeInHierarchy ||
                !Looks.TryGetValue(effect.effectPoolKey, out Look look)) continue;
            // The bubble is shrunk to nothing while nobody is thinking.
            float size = child.lossyScale.y;
            if (size <= 0f) continue;
            Vector3 middle = child.TransformPoint(look.Middle);
            Vector3 at = camera.WorldToScreenPoint(middle);
            // The effects of a defeated character are kept far away from the board.
            if (!(at.z > camera.nearClipPlane)) continue;
            Vector3 corner = camera.WorldToScreenPoint(middle + (view.right * look.HalfWidth + view.up * look.HalfHeight) * size);
            float halfWidth = corner.x - at.x + margin, halfHeight = corner.y - at.y + margin;
            if (Math.Abs(at.x - x) >= halfWidth + reach) continue;
            var box = new PlateBox(at.x - halfWidth, Screen.height - at.y - halfHeight, 2f * halfWidth, 2f * halfHeight);
            if (look.Thought) thought = thought.Union(box);
            else sign = sign.Union(box);
        }
    }
}
