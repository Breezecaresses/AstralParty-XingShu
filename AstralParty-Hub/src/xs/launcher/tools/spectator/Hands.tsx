import { groupCardsForDisplay, type CardDefinition } from '../../../../shared/cardRegistry';
import { plainGameText } from '../../../../shared/gameLibrary';
import { assetUrl } from '../../../../shared/runtime';
import type { PlayerHandSummary } from '../../../../shared/types';
import type { SpectatorRoomState } from '../../../../pages/spectator/spectatorTransition';

const SEATS = 4;

/** 指着一张牌时看到的名字和效果。个别图标查不到名字，留一个方块占着，和卡牌图鉴一样。 */
const cardTip = (card: CardDefinition) => `${card.name}\n${plainGameText((card.description || card.category).replace(/<img\b[^>]*>/gi, '◆'))}`;

function Hand({ player, mine, stale, zh }: { player: PlayerHandSummary; mine: boolean; stale: boolean; zh: boolean }) {
  const cards = groupCardsForDisplay(player.cardIds);
  return (
    <li className="xs-spec-seat" data-stale={stale || undefined}>
      <div className="xs-spec-seat-head">
        <span className="xs-spec-seat-name">
          <b data-mine={mine || undefined}>{mine ? (zh ? '你' : 'You') : zh ? '玩家' : 'Player'}</b> UID {player.playerId}
        </span>
        <span className="xs-spec-seat-count">
          <b>{player.handSize}</b> {zh ? '张' : player.handSize === 1 ? 'card' : 'cards'}
        </span>
      </div>
      {cards.length > 0 ? (
        <ul className="xs-spec-cards">
          {cards.map((item) => (
            <li className="xs-spec-card" key={item.cardId} title={cardTip(item.card)}>
              <img
                src={assetUrl(item.card.icon)}
                alt=""
                onError={(event) => {
                  const img = event.currentTarget;
                  const fallback = assetUrl('/cards/card_fallback.svg');
                  if (!img.src.endsWith('card_fallback.svg')) img.src = fallback;
                }}
              />
              <span className="xs-spec-card-name">{item.card.name}</span>
              {item.count > 1 && <span className="xs-spec-card-count">{zh ? `${item.count} 张` : `${item.count} cards`}</span>}
            </li>
          ))}
        </ul>
      ) : (
        <p className="xs-spec-seat-none">{player.handSize === 0 ? (zh ? '没有手牌。' : 'No cards in hand.') : zh ? '手牌内容尚未同步。' : 'The cards have not synced yet.'}</p>
      )}
    </li>
  );
}

/**
 * 四家手牌。只显示小号在观战里真实收到的数据。
 * 收到的数据里没有座位号和名字，所以不写几号位，只把你自己放在第一个。
 */
export function Hands({ room, connected, mainPlayerId, zh }: { room: SpectatorRoomState; connected: boolean; mainPlayerId: number | null; zh: boolean }) {
  const players = Object.values(room.roomPlayers || {});
  const mine = (player: PlayerHandSummary) => mainPlayerId !== null && player.playerId === mainPlayerId;
  const seats = [...players.filter(mine), ...players.filter((player) => !mine(player))];
  // 牌最多的那一家有几种牌。多到摆不下时，四家一起排紧一点，打开就能看全。
  const most = Math.max(0, ...seats.map((player) => new Set(player.cardIds).size));
  return (
    <section aria-labelledby="xs-spec-hands" id="spectator-hand-grid">
      <h2 className="xs-sr" id="xs-spec-hands">
        {zh ? '四家手牌' : 'All four hands'}
      </h2>
      <ul className={`xs-spec-seats${most > 5 ? ' is-full' : ''}${most > 6 ? ' is-over' : ''}`}>
        {seats.map((player) => (
          <Hand key={player.playerId} player={player} mine={mine(player)} stale={!connected} zh={zh} />
        ))}
        {Array.from({ length: Math.max(0, SEATS - seats.length) }, (_, index) => (
          <li key={index} className="xs-spec-seat">
            <p className="xs-spec-seat-none">{zh ? '尚未收到这一家的手牌。' : 'This hand has not come in yet.'}</p>
          </li>
        ))}
      </ul>
    </section>
  );
}
