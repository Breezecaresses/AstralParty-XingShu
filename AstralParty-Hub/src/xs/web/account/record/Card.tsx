import { useCallback, useMemo, useState } from 'react';
import { characterName } from '../../../../shared/gameLibrary';
import { heroCareerResults } from '../../../../shared/heroUsage';
import type { ProfileCard } from '../../../../shared/profileCard';
import { Hero, HeroBig, HeroTile } from '../../figures/Hero';
import { Shape, SHAPES } from '../../shapes';
import { useZh } from '../../shell';
import { SMALL, useMedia } from '../../useMedia';
import { Head } from '../Head';
import { Clauses } from '../../Clauses';
import { Days, Legend } from './Days';
import { cardLead, cardLines, cardUntil, dateOf, dayTold, percent, say, spanOf, weekOf } from './facts';
import { Rate } from './Rate';

/**
 * 名片的正文：链接里带了什么就画什么。
 * preview 是分享时的小样，和真的名片一样的内容，摆得紧一些。
 */
export function Card({ card, preview = false }: { card: ProfileCard; preview?: boolean }) {
  const zh = useZh();
  const small = useMedia(SMALL) || preview;
  const { career, results, game, start, end, days: counts } = card;
  const [point, setPoint] = useState<number | null>(null);
  /** 点过的那一天。手指抬起来以后，下面写的还是它。 */
  const [held, setHeld] = useState<number>();
  const hold = useCallback((next: number) => setHeld((old) => (old === next ? undefined : next)), []);
  const days = useMemo(() => counts?.map((count) => ({ count })), [counts]);
  const heroes = card.careerHeroes?.map((hero) => {
    const result = heroCareerResults(hero);
    return { id: hero.id, matches: hero.fightCount, rate: result && percent(result.wins, result.matches) };
  }) ?? card.heroes?.map((id) => ({ id, matches: undefined, rate: undefined })) ?? [];
  const sum = career ? { wins: career.wins, decided: career.matches } : results;
  const ten = results?.form.map((outcome, i) => ({ won: outcome === 'win', id: results.formHeroIds?.[i] ?? null })).reverse() ?? [];
  const lines = cardLines(card, zh);
  const until = cardUntil(card, zh);
  const at = point ?? held ?? null;
  const one = at === null ? undefined : counts?.[at - start];
  // 小样在弹窗里，名字已经是第三级标题。
  const Title = preview ? 'h4' : 'h2';

  const face = sum?.decided ? <Rate wins={sum.wins} decided={sum.decided} />
    : (
      <div className="xsl-art xsr-face" aria-hidden="true">
        {heroes.length ? <HeroBig heroes={[{ id: heroes[0].id, name: characterName(heroes[0].id) }]} /> : <Shape paths={SHAPES.calendar} />}
      </div>
    );
  const about = (
    <>
      <p className="xsa-lead"><Clauses text={cardLead(card, zh)} /></p>
      {(game?.uid || (game?.nick && card.name) || until) && (
        <p className="xsr-ids">
          {game?.uid && <span>UID {game.uid}</span>}
          {game?.nick && card.name && <span>{zh ? '星枢显示名称 ' : 'XingShu display name '}<bdi>{card.name}</bdi></span>}
          {until && <span>{until}</span>}
        </p>
      )}
    </>
  );
  return (
    <article className="xsr-card" data-preview={preview || undefined}>
      <div className="xsl-main xsr-main">
        {preview ? <><h3 className="xs-serif">{lines.map((line) => <span key={line}>{line} </span>)}</h3>{about}</> : <Head lines={lines}>{small && <div className="xsl-side xsr-side">{face}</div>}{about}</Head>}
      </div>
      {(preview || !small) && <div className="xsl-side xsr-side">{face}</div>}
      <div className="xsr-wide">
        {(heroes.length > 0 || ten.length > 0) && (
          <div className="xsr-both">
            {heroes.length > 0 && (
              <section>
                <Title className="xs-serif">{card.careerHeroes ? (zh ? '生涯常用角色' : 'Most played overall') : zh ? '这段时间常用的角色' : 'Most played then'}</Title>
                <ol className="xsr-five">
                  {heroes.map(({ id, matches, rate }) => (
                    <li key={id}>
                      <HeroTile id={id} name={characterName(id)} className="xsr-tile" />
                      <strong>{characterName(id)}</strong>
                      {/* 五块挤在一起的时候，只留数字。 */}
                      {matches !== undefined && <small>{say(matches)}{zh ? ' 局' : <i> played</i>}</small>}
                      {rate && <small>{zh && <i>胜率 </i>}{rate}{!zh && <i> won</i>}</small>}
                    </li>
                  ))}
                </ol>
              </section>
            )}
            {ten.length > 0 && (
              <section>
                {/* 链接里只有分得出输赢的，和战绩主页上的“最近十局”不是同一批。 */}
                <Title className="xs-serif">{zh ? `分出输赢的最后${ten.length === 10 ? '十' : ` ${ten.length} `}局` : `Last ${ten.length === 10 ? 'ten' : ten.length} with a result`}</Title>
                <ol className="xsr-road" data-still>
                  {ten.map(({ won, id }, i) => {
                    const name = id === null ? '' : characterName(id);
                    return (
                      <li key={i} data-won={won || undefined}>
                        <span className="xs-sr">{name ? `${name}${zh ? '，' : ', '}` : ''}{won ? (zh ? '赢了' : 'won') : zh ? '没有赢' : 'not won'}</span>
                        {id === null ? <b className="xs-serif" aria-hidden="true">{won ? (zh ? '胜' : 'W') : zh ? '负' : 'L'}</b> : <Hero id={id} name={name} />}
                        {name && <small aria-hidden="true">{won ? (zh ? '胜' : 'Win') : zh ? '负' : 'Loss'}</small>}
                      </li>
                    );
                  })}
                </ol>
              </section>
            )}
          </div>
        )}
        {days && days.length > 1 && (
          <section className="xsr-year">
            <header>
              <Title className="xs-serif">{zh ? '每天打了几局' : 'Matches per day'}</Title>
              <Legend />
            </header>
            {preview ? <Days start={start} days={days} today={end} label={spanOf(start, end, zh)} onPoint={setPoint} />
              : <Days start={start} days={days} day={held} today={end} label={zh ? '每天打了几局，按方向键切换日期' : 'Matches per day. Use the arrow keys to move between days.'} onDay={hold} onPoint={setPoint} />}
            {!preview && (
              <p className="xsr-tell">
                {at !== null && one !== undefined
                  ? <><b>{dateOf(at, end, zh)}{zh ? '，' : ', '}{weekOf(at, zh)}</b>{dayTold({ count: one }, zh)}</>
                  : `${spanOf(start, end, zh)}${zh ? '。' : '.'}`}
              </p>
            )}
          </section>
        )}
      </div>
    </article>
  );
}
