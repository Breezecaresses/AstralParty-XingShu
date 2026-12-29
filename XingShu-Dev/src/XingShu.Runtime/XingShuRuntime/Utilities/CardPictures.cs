using System.Collections.Generic;
using Core;
using GameLogic;
using Tools;
using UI;

namespace XingShuRuntime.Utilities;

/// <summary>
/// The pictures a card can be shown with, best first. This is on its own, because whoever only
/// wants a picture must not depend on everything HandCardDisplayManager uses: when an update of
/// the game takes one of those things away, every module that reaches it is paused.
/// </summary>
internal static class CardPictures
{
	// owner: whose card it is, as a player can have a picture of his own for it. With 0 only
	// isSelf counts: the player at this computer.
	internal static List<string> Of(CardInfoConfigure config, long owner, bool isSelf, out bool isAltArt, out string altArtTitle)
	{
		isAltArt = false;
		altArtTitle = "";
		List<string> list = new List<string>();
		if (config == null)
		{
			return list;
		}
		int altArtCardId = 0;
		CardView cardView = null;
		try
		{
			if (owner != 0L)
			{
				cardView = config.GetBattlePlayerCardView(owner);
				if (cardView != null && cardView.IsAltArtCard && cardView.AltArtCardId != 0)
				{
					altArtCardId = cardView.AltArtCardId;
				}
			}
		}
		catch
		{
		}
		if (altArtCardId == 0 && isSelf)
		{
			try
			{
				cardView = config.GetMainPlayerCardView();
				if (cardView != null && cardView.IsAltArtCard && cardView.AltArtCardId != 0)
				{
					altArtCardId = cardView.AltArtCardId;
				}
			}
			catch
			{
			}
		}
		if (altArtCardId == 0)
		{
			try
			{
				if (owner != 0L)
				{
					((SimpleSingletonProvider<GameLogicManager>.inst?.battle)?.GetPlayerDataById(owner))?.TryGetAltArtCardId(config.Id, out altArtCardId);
				}
			}
			catch
			{
			}
		}
		if (altArtCardId == 0 && isSelf)
		{
			try
			{
				SimpleSingletonProvider<GameLogicManager>.inst?.altArtCardLogic?.TryGetAltArtCardId(config.Id, out altArtCardId);
			}
			catch
			{
			}
		}
		if (altArtCardId != 0 && altArtCardId != config.Id)
		{
			isAltArt = true;
			try
			{
				if (StaticConfigure.Card.AltArtDict.TryGetValue(config.Id, out var value) && value != null)
				{
					foreach (CardAltArtConfigureItem cardAltArtConfigureItem in value.CardAltArtConfigureItems)
					{
						if (cardAltArtConfigureItem.AltArtId == altArtCardId)
						{
							if (GameSettings.angelMode && !string.IsNullOrEmpty(cardAltArtConfigureItem.AccountBackgroundSfw))
							{
								list.Add(cardAltArtConfigureItem.AccountBackgroundSfw);
							}
							if (!string.IsNullOrEmpty(cardAltArtConfigureItem.AccountBackground))
							{
								list.Add(cardAltArtConfigureItem.AccountBackground);
							}
							break;
						}
					}
				}
			}
			catch
			{
			}
			try
			{
				if (StaticConfigure.Item.InfoDict.TryGetValue(altArtCardId, out var value2) && value2 != null)
				{
					if (!string.IsNullOrEmpty(value2.ShowIcon))
					{
						list.Add(value2.ShowIcon);
					}
					try
					{
						string local = value2.NameID.GetLocal(UIStringType.Item);
						if (!string.IsNullOrEmpty(local))
						{
							altArtTitle = local;
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
			if (cardView != null && !cardView.IsVideo && !string.IsNullOrEmpty(cardView.Key))
			{
				list.Add(cardView.Key);
			}
		}
		else if (cardView != null && !cardView.IsVideo && !string.IsNullOrEmpty(cardView.Key))
		{
			list.Add(cardView.Key);
		}
		try
		{
			string image = config.GetImage();
			if (!string.IsNullOrEmpty(image))
			{
				list.Add(image);
			}
		}
		catch
		{
		}
		try
		{
			if (!string.IsNullOrEmpty(config.Image))
			{
				list.Add(config.Image);
			}
		}
		catch
		{
		}
		List<string> list2 = new List<string>();
		foreach (string item in list)
		{
			if (!string.IsNullOrEmpty(item) && !list2.Contains(item))
			{
				list2.Add(item);
			}
		}
		return list2;
	}
}
