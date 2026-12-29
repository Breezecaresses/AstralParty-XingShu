using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;
using XingShu.Runtime;

namespace XingShuRuntime.Utilities;

// A green rim around the hand cards that are worth playing now. It is a part of its card, so it moves and turns with it.
// But the game has one pool of cards for its fights and for the board, and a rim that stayed on a card would come up there.
// That is why Keep looks at each of them in every frame.
internal sealed class FightCardRim
{
    private const int Green = 0xB9EC5C;
    // The face of a card is 440 units wide and is seen in the hand at 0.44 of its size. Its white border begins 5 units inside
    // and has corners of 24. The rim lies around that. On the screen the green is 4 units wide, with 1.75 of ink on both sides:
    // the glow of the game is about as light as the green, and without the ink one cannot be told from the other.
    private const float Line = 4f / .44f, Edge = 1.75f / .44f, Out = 6f, Corner = 35f;
    private const int Most = 3;

    private sealed class Rim
    {
        internal int Guid;
        internal UIHandCard_Button_Card Card;
        internal GComponent Graph;
    }

    private readonly List<Rim> _rims = new List<Rim>(Most);
    private readonly List<int> _wanted = new List<int>(Most);
    private GComponent _hand;
    // It could not be drawn once, so there is no use in trying again in every frame.
    private bool _broken;

    // These cards of this hand from now on, and no others.
    internal void Show(GComponent hand, List<HandFightCard> cards)
    {
        _hand = hand;
        _wanted.Clear();
        for (int i = 0; i < cards.Count; i++) _wanted.Add(cards[i].Guid);
        Keep();
    }

    internal void Clear()
    {
        _hand = null;
        _wanted.Clear();
        for (int i = _rims.Count - 1; i >= 0; i--) Take(i);
    }

    // Has to be called in every frame, after the game has dealt, played and put away its cards.
    internal void Keep()
    {
        for (int i = _rims.Count - 1; i >= 0; i--)
        {
            Rim rim = _rims[i];
            if (!_wanted.Contains(rim.Guid) || rim.Graph.parent != rim.Card || !Lies(rim.Card, rim.Guid)) Take(i);
            else Fit(rim.Graph, rim.Card.com_Card);
        }
        if (_rims.Count == _wanted.Count || _broken) return;
        // The game deals the cards some time after it has opened the hand, and all of them again after one has been played.
        for (int i = 0; i < _hand.numChildren && !_broken; i++)
            if (_hand.GetChildAt(i) is UIHandCard_Button_Card card && card.CardData != null && _wanted.Contains(card.CardData.Guid) &&
                !Has(card.CardData.Guid) && Lies(card, card.CardData.Guid)) Put(card);
    }

    // It is still this card, in this hand and in sight. One that has been played loses its face before the game takes it away,
    // and what is only hidden like that still counts as being on the stage.
    private bool Lies(UIHandCard_Button_Card card, int guid) =>
        !card.isDisposed && !card.IsRelease && card.parent == _hand && card.CardData != null && card.CardData.Guid == guid &&
        card.visible && card.com_Card != null && card.com_Card.visible && card.onStage;

    private bool Has(int guid)
    {
        for (int i = 0; i < _rims.Count; i++)
            if (_rims[i].Guid == guid) return true;
        return false;
    }

    private void Put(UIHandCard_Button_Card card)
    {
        GObject face = card.com_Card;
        var graph = new GComponent { name = "XINGSHU_FightCardRim", touchable = false };
        try
        {
            graph.SetSize(face.width + 2f * Out, face.height + 2f * Out);
            graph.SetPivot(.5f, .5f);
            graph.SetXY(face.x - Out, face.y - Out);
            Fit(graph, face);
            Draw(graph, PanelInk.Ink, Edge);
            Draw(graph, Green, 0f);
            // The game lights up every card that can be played. That glow lies above the face, and the rim would be lost under it.
            card.AddChildAt(graph, card.GetChildIndex(card.effectOutline) + 1);
            _rims.Add(new Rim { Guid = card.CardData.Guid, Card = card, Graph = graph });
        }
        catch (Exception ex)
        {
            _broken = true;
            graph.Dispose();
            XingShuRuntimeHost.LogLifecycle("[XingShu DefenseHint] no rims: " + ex);
        }
    }

    // The face alone grows while the card is pointed at.
    private static void Fit(GComponent graph, GObject face) => graph.SetScale(face.scaleX, face.scaleY);

    // On its own, so that nothing else fails where the game does not have this.
    private static void Draw(GComponent rim, int color, float more)
    {
        var line = new GGraph { touchable = false };
        rim.AddChild(line);
        line.SetXY(-more, -more);
        line.SetSize(rim.width + 2f * more, rim.height + 2f * more);
        float corner = Corner + more;
        line.shape.DrawRoundRect(Line + 2f * more, PanelParts.Color(color), Color.clear, corner, corner, corner, corner);
    }

    private void Take(int index)
    {
        GComponent graph = _rims[index].Graph;
        _rims.RemoveAt(index);
        try
        {
            // This takes it off its card, too, wherever that is by now.
            if (!graph.isDisposed) graph.Dispose();
        }
        catch (Exception ex)
        {
            XingShuRuntimeHost.LogLifecycle("[XingShu DefenseHint] rim: " + ex.Message);
        }
    }
}
