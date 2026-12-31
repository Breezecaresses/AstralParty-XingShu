using System;
using System.Collections.Generic;
using Google.Protobuf.Collections;
using Core.Net;
using Core.Unit;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>
/// What the shops offer to the player of this computer, read from the questions of the server. The game keeps the offer of the card shop
/// only, so the others are remembered here. Nothing is sent and nothing is changed.
/// </summary>
internal static class OwnShops
{
    private const int CardsPvp = 5029, CardsPve = 5215, Chips = 5249, Candy = 5323, Plants = 5399;
    // The skill that lowers the price of a single card, a chip event, and the mutator under which chips do not get dearer.
    private const int SinglePriceSkill = 10112, ChipSaleEvent = 30209, FlatChipMutator = 60012;

    private static readonly ShopOffer[] Last = new ShopOffer[4];
    private static readonly ChipPriceBook Book = new ChipPriceBook();
    private static long _room = -1L, _started;
    private static object _player;

    internal static ShopOffer Get(ShopKind kind) => Last[(int)kind];

    private static GameLogicManager Logic => SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;

    private static bool Own(long player)
    {
        GameLogicManager logic = Logic;
        return logic?.account != null && logic.account.IsSelf(player);
    }

    // The question has been answered, by us or because its time was over.
    internal static bool Answered(long sn)
    {
        List<long> done = Logic?.room?.curRoomInfo?._finishSn;
        return done != null && done.Contains(sn);
    }

    internal static void Forget(ShopKind kind, long sn)
    {
        int i = (int)kind;
        if (i >= 0 && i < Last.Length && Last[i] != null && Last[i].Sn == sn) Last[i] = null;
    }

    internal static void Observe(PredictActionS2C model)
    {
        RepeatedField<global::party.model.Action> actions = model?.Actions;
        for (int i = 0; actions != null && i < actions.Count; i++)
        {
            global::party.model.Action action = actions[i];
            if (action?.Data == null || action.Data.Length == 0 || !Own(action.PlayerId)) continue;
            ShopOffer offer = null;
            try
            {
                Follow();
                offer = Read(action);
            }
            catch (Exception ex) { XingShu.Runtime.XingShuRuntimeHost.LogLifecycle("[XingShu Shops] " + action.Id + ": " + ex.GetType().Name); }
            if (offer != null) Last[(int)offer.Kind] = offer;
        }
    }

    private static ShopOffer Read(global::party.model.Action action)
    {
        switch (action.Id)
        {
            case CardsPvp:
            {
                ShopBuyC2S shop = ByteBuf.ReadObject<ShopBuyC2S>(action.Data.ToByteArray());
                var offer = new ShopOffer { Kind = ShopKind.Cards, Sn = action.Sn, Remote = shop.IsRemote, Used = AnySold(shop.Alreadys), Bought = AnySold(shop.Alreadys) };
                for (int i = 0; i < shop.Cards.Count; i++) if (!Sold(shop.Alreadys, i)) offer.Prices.Add(shop.FreeCard > 0 || shop.FreeCardNum > 0 ? 0 : shop.Gold);
                return offer;
            }
            case CardsPve:
            {
                PVEShopBuyC2S shop = ByteBuf.ReadObject<PVEShopBuyC2S>(action.Data.ToByteArray());
                var offer = new ShopOffer
                {
                    Kind = ShopKind.Cards, Sn = action.Sn, Remote = shop.IsRemote, GiftFrom = shop.AssistPlayer == 0L && shop.AssistGold > 0 ? shop.AssistGold : -1,
                    Used = shop.AssistPlayer != 0L || AnySold(shop.Alreadys), Bought = AnySold(shop.Alreadys)
                };
                int single = 0;
                if (StaticConfigure.Skill.InfoDict.TryGetValue(SinglePriceSkill, out var skill) && skill.Params.Count > 0) single = skill.Params[skill.Params.Count - 1];
                for (int i = 0; i < shop.Cards.Count; i++)
                    if (!Sold(shop.Alreadys, i))
                        offer.Prices.Add(shop.FreeCard > 0 || shop.FreeCardNum > 0 ? 0
                            : ShopOffer.CardPrice(shop.Gold, shop.DisCountGold, i < shop.TalentSkillFreeCard.Count && shop.TalentSkillFreeCard[i], single));
                return offer;
            }
            case Chips:
            {
                BuyRelicC2S shop = ByteBuf.ReadObject<BuyRelicC2S>(action.Data.ToByteArray());
                Book.Ask(shop.RelicGold, shop.Discount);
                return One(ShopKind.Chips, action.Sn, shop.RelicGold);
            }
            case Candy:
                return One(ShopKind.Candy, action.Sn, ByteBuf.ReadObject<VendorBuyCardC2S>(action.Data.ToByteArray()).Gold);
            case Plants:
                return One(ShopKind.Plants, action.Sn, ByteBuf.ReadObject<BuyPlantC2S>(action.Data.ToByteArray()).Gold);
            default:
                return null;
        }
    }

    private static bool AnySold(RepeatedField<bool> sold)
    {
        if (sold == null) return false;
        for (int i = 0; i < sold.Count; i++) if (sold[i]) return true;
        return false;
    }

    private static bool Sold(RepeatedField<bool> sold, int at) => sold != null && at < sold.Count && sold[at];

    private static ShopOffer One(ShopKind kind, long sn, int price)
    {
        var offer = new ShopOffer { Kind = kind, Sn = sn };
        offer.Prices.Add(price);
        return offer;
    }

    internal static void Bought(BuyRelicS2C model)
    {
        // 2 is the shop. Below that nothing has been bought there.
        if (model == null || model.Select != 2 || !Own(model.PlayerId)) return;
        Follow();
        Book.Buy();
    }

    // The event is for everybody, whoever has drawn it.
    internal static void Happened(int eventId)
    {
        if (eventId != ChipSaleEvent) return;
        int by = 5;
        if (StaticConfigure.Event.InfoDict.TryGetValue(eventId, out var config) && config.Params.Count > 1) by = config.Params[1];
        Follow();
        Book.Cut(by);
    }

    // What the next chip costs, or false outside of a match and for whoever only watches.
    internal static bool ChipPrice(out int price)
    {
        price = 0;
        if (!Follow()) return false;
        price = Book.Price;
        return true;
    }

    private static bool Follow()
    {
        RoomInfo room = Logic?.room?.curRoomInfo;
        Player player = room?.GetSelfInfo()?.serverPlayer;
        if (player?.Hero == null) return false;
        bool flat = room.RoomTerms != null && room.RoomTerms.Contains(FlatChipMutator);
        // The same room can hold one match after another.
        long id = room.info?.Id ?? 0L, started = room.info?.StartTime ?? 0L;
        if (id != _room || started != _started)
        {
            _room = id;
            _started = started;
            Array.Clear(Last, 0, Last.Length);
            _player = player;
            int start = ChipPriceBook.UsualStart, step = ChipPriceBook.UsualStep;
            if (StaticConfigure.Land.InfoDict.TryGetValue((int)LandType.Relic, out var land) && land.Params.Count > 2)
            {
                start = land.Params[1];
                step = land.Params[2];
            }
            Book.Open(start, step, flat, player.Hero.BuyRelicNum, player.Hero.ExtraRelicGold);
        }
        else
        {
            // Some monsters add a mutator in the middle of a match.
            Book.Flat(flat);
            if (!ReferenceEquals(player, _player))
            {
                _player = player;
                Book.Return(player.Hero.BuyRelicNum, player.Hero.ExtraRelicGold);
            }
        }
        return true;
    }
}
