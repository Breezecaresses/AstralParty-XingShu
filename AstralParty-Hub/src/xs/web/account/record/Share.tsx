import { useMemo } from 'react';
import type { CareerHero } from '../../../../shared/heroUsage';
import type { CareerTotals } from '../../../../shared/personalStats';
import type { PlatformGameBinding } from '../../../../shared/platformAccountClient';
import type { ProfilePeriod } from '../../../../shared/playerProfile';
import { createCard, shareableCardHash, validCardUid, type ShareFields } from '../../../../shared/profileCard';
import type { ShareRange } from '../../../../shared/profileView';
import { routerBasename } from '../../../../shared/runtime';
import { Dialog } from '../../Dialog';
import { Pick } from '../../Pick';
import { useZh } from '../../shell';
import { useOnce } from '../../useOnce';
import { Wait } from '../Wait';
import { Card } from './Card';
import { say } from './facts';
import { useCopying } from './useCopying';

/** 分享名片：左边选带哪些内容，右边就是别人会看到的样子，最后复制链接。名片的内容全写在链接里。 */
export function Share({ binding, bot, period, scope, career, heroes, nick, name, few, checking, missed, range, fields, onRange, onFields, onClose }: {
  binding: PlatformGameBinding;
  /** 战绩来自 QQ Bot 的只读授权。 */
  bot: boolean;
  period: ProfilePeriod;
  /** 挑剩下的对局。没有挑选时和 period 是同一个。 */
  scope: ProfilePeriod;
  career?: CareerTotals;
  heroes?: CareerHero[];
  /** 游戏昵称。 */
  nick: string;
  /** 星枢上的显示名称。 */
  name: string;
  /** 只有公开的最近几局。画不出日历：格子里空着的那些天，看的人会当成没有打。 */
  few: boolean;
  /** 正在补查生涯总数。 */
  checking: boolean;
  /** 补查过，没有查到。 */
  missed: boolean;
  range: ShareRange;
  fields: ShareFields;
  onRange: (next: ShareRange) => void;
  onFields: (next: ShareFields) => void;
  onClose: () => void;
}) {
  const zh = useZh();
  const { total } = period.stats;
  // 正在补查的先照查得到写，免得选项上的字变来变去。
  const totals = Boolean(career) || checking;
  const lifetime = totals || Boolean(heroes?.length);
  // 选好的范围没有了，要请人重新选。不能自己换成更大的：那样会多发出去没打算发的。
  const lost = (range === 'filtered' && scope === period) || (range === 'career' && !lifetime) || (range === 'all' && !total);
  const chosen = range === 'filtered' ? scope : period;
  const top = range === 'career' ? heroes : undefined;
  const { gameUid } = binding;
  const card = useMemo(
    () => createCard(chosen, name, few ? { ...fields, calendar: false } : fields, range === 'filtered', range === 'career' ? career : undefined, top, { nick, uid: gameUid }),
    [chosen, name, few, fields, range, career, top, nick, gameUid],
  );
  const some = Boolean(card.career || card.results || card.heroes?.length || card.careerHeroes || card.days);
  const hash = useMemo(() => (some && !lost && !checking ? shareableCardHash(card) : null), [card, some, lost, checking]);
  const link = hash ? `${window.location.origin}${routerBasename() || ''}/player/card${hash}` : '';
  const { copy, phase, left, ended } = useCopying(binding, bot, link);
  const press = useOnce(() => void copy());
  const busy = phase !== 'idle';

  const matches = (n: number) => (zh ? `${say(n)} 局` : `${say(n)} ${n === 1 ? 'match' : 'matches'}`);
  const choices: [keyof ShareFields, string, boolean][] = [
    ['gameNick', zh ? '游戏昵称' : 'Game nickname', Boolean(nick)],
    ['gameUid', zh ? '游戏 UID' : 'Game UID', validCardUid(gameUid)],
    ['name', zh ? '星枢显示名称' : 'XingShu display name', Boolean(name)],
    ['results', chosen.stats.recentHeroIds.some((id) => id != null)
      ? zh ? '战绩和最后十局的输赢、角色' : 'Results and last ten outcomes, with characters'
      : zh ? '战绩和最后十局的输赢' : 'Results and last ten outcomes', Boolean(career || chosen.stats.total)],
    ['heroes', top?.length
      ? fields.results && top.some(({ winCount }) => winCount != null)
        ? zh ? '常用角色、生涯场次和胜率' : 'Most played characters, matches and win rates'
        : zh ? '常用角色和生涯场次' : 'Most played characters and matches'
      : few ? (zh ? '这几局常用的角色' : 'Most played characters lately')
        : zh ? '这段时间常用的角色' : 'Most played characters in this period', Boolean(top?.length || chosen.heroes.length)],
    ['calendar', zh ? '每天打了几局' : 'Matches per day', !few && chosen.stats.total > 0],
  ];
  // 那段时间没有对局的，只写生涯那一半。
  const both = zh ? `${totals ? '生涯总数' : '生涯常用角色'}${total ? (few ? `和最近 ${matches(total)}` : '和这段时间') : ''}`
    : `${totals ? 'Career totals' : 'Career characters'}${total ? (few ? ` and the last ${matches(total)}` : ' and this period') : ''}`;

  const trouble = checking ? (zh ? '正在读取生涯总数…' : 'Loading career totals…')
    : lost ? (zh ? '之前选择的范围已经没有了，请重新选择。' : 'That range is no longer available. Please choose again.')
      : range === 'filtered' && !scope.stats.total ? (zh ? '现在没有列出任何对局，请换一个范围。' : 'No matches are listed. Choose another range.')
        : !some ? (zh ? '请至少勾选一项战绩。' : 'Tick at least one part of the record.')
          : !hash ? (zh ? '内容太多，链接放不下。请少勾选几项。' : 'Too much for one link. Untick a few items.') : '';
  return (
    <Dialog wide title={zh ? '分享名片' : 'Share my card'} busy={phase === 'writing'} onClose={onClose}>
      <div className="xsr-share">
        <div className="xsr-share-pick">
          <div className="xsr-share-range">
            <span aria-hidden="true">{zh ? '分享哪些对局' : 'Which matches'}</span>
            <Pick boxed label={zh ? '分享哪些对局' : 'Which matches to share'} value={lost ? '' : range} onChange={(value) => phase !== 'writing' && onRange(value as ShareRange)}>
              {lost && <option value="" disabled>{zh ? '请选择' : 'Choose'}</option>}
              {lifetime && <option value="career">{both}</option>}
              {total > 0 && <option value="all">{few ? (zh ? `只有最近 ${matches(total)}` : `Only the last ${matches(total)}`) : zh ? `只有这段时间的 ${matches(total)}` : `This period only, ${matches(total)}`}</option>}
              {scope !== period && <option value="filtered">{zh ? `只有现在列出的 ${matches(scope.stats.total)}` : `Only the ${matches(scope.stats.total)} listed now`}</option>}
            </Pick>
          </div>
          <fieldset>
            <legend>{zh ? '名片上显示哪些内容' : 'What the card shows'}</legend>
            {choices.map(([key, label, there]) => there && (
              <label key={key} className="xsw-check">
                <input type="checkbox" checked={Boolean(fields[key])} onChange={({ target }) => phase !== 'writing' && onFields({ ...fields, [key]: target.checked })} />
                <span>{label}</span>
              </label>
            ))}
          </fieldset>
          <p className="xsr-share-note">
            {card.game?.uid && <strong>{zh ? '这张名片会公开游戏 UID。' : 'This card shows your game UID. '}</strong>}
            {(range === 'career' || (missed && range === 'all')) && !totals && card.results && (zh ? '没有取到生涯总数，胜率只统计收录的对局。' : 'Career totals could not be loaded, so the win rate covers only the matches on file. ')}
            {zh ? '拿到链接的人都能查看和转发所选内容。链接不含邮箱、对局时间和对局编号，不会自动更新，发出后无法撤回。'
              : 'Anyone with the link can view and forward what you picked. It carries no email, match times or match IDs, never updates itself, and cannot be taken back once sent.'}
          </p>
        </div>
        <div className="xsr-share-out">
          <div className="xsr-share-look" role="group" aria-label={zh ? '名片的样子' : 'Preview of the card'}>
            {trouble ? <p className="xsr-share-none" role="status">{trouble}</p> : <Card card={card} preview />}
          </div>
          <div className="xsr-share-acts">
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={!link || busy || left > 0 || undefined} aria-busy={busy || undefined} {...press}>
              {phase === 'writing' ? (zh ? '正在复制…' : 'Copying…')
                : phase === 'confirming' ? (zh ? '正在确认账号…' : 'Checking the account…')
                  : ended === 'copied' && left > 0 ? (zh ? '链接已复制' : 'Link copied')
                    : <>{zh ? '复制名片链接' : 'Copy the link'}<Wait seconds={left} /></>}
            </button>
            <p role="status">
              {ended === 'copied' ? (zh ? '链接已经复制，发给朋友就能打开这张名片。' : 'Copied. Send the link to a friend; the card opens in any browser.')
                : ended === 'denied' ? (zh ? '暂时无法确认账号绑定，请稍后重试。' : 'Could not confirm the linked account. Please try again later.')
                  : ended === 'blocked' ? (zh ? '浏览器不允许自动复制，请选中下面的链接手动复制。' : 'The browser blocked copying. Select the link below and copy it yourself.') : ''}
            </p>
            {ended === 'blocked' && <input className="xs-input" readOnly value={link} aria-label={zh ? '名片链接' : 'Card link'} onFocus={({ currentTarget }) => currentTarget.select()} />}
          </div>
        </div>
      </div>
    </Dialog>
  );
}
