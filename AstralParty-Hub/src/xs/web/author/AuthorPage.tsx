import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { usePlatformAccount } from '../../../shared/platformAccountClient';
import { workshopAssetUrl } from '../../../shared/workshopClient';
import { initialOf } from '../Avatar';
import { setFlight } from '../flight';
import { Browse, useBrowse } from '../mods/Browse';
import { Cover, ModArt, warmCovers, warmLetters } from '../mods/Face';
import { ORDERS } from '../mods/filters';
import { Flip, ModTold, usePointed, type LookAt } from '../mods/Rows';
import { paintOf } from '../mods/types';
import { tellApart, toWebMod, type WebMod } from '../mods/webMod';
import { straight, widthOf } from '../mods/words';
import { Page } from '../Page';
import { useZh } from '../shell';
import { Notice } from '../states';
import { isPlain } from '../twice';
import { useAuthor } from './useAuthor';
import { bioOf, factsOf, isMine, titleOf } from './who';
import './author.css';

/** 从这一页点开了哪个模组。回到浏览器历史里的同一条时，焦点和右边的大方块还在它上面。 */
let went = { key: '', id: '' };

/** 某个人发布的模组。从模组的介绍页点作者的名字进来。 */
export function AuthorPage() {
  const key = (useParams<{ authorKey: string }>().authorKey ?? '').trim();
  return <Screen key={key.toLowerCase()} who={key} />;
}

function Screen({ who }: { who: string }) {
  const zh = useZh();
  const { author, items, name, problem, busy, again } = useAuthor(who);
  const mods = useMemo(() => [...tellApart(items.map((item) => toWebMod(item, zh)))].sort((a, b) => ORDERS.downloads(a.item, b.item)), [items, zh]);

  if (!author && !mods.length) {
    if (busy) return <Page title={zh ? '作者' : 'Author'} className="xsu xsl-thick"><p className="xsw-wrap xsu-first" role="status">{zh ? '正在读取作者的资料…' : 'Loading this author…'}</p></Page>;
    return problem === 'missing' ? (
      <Page title={zh ? '没有找到这位作者' : 'Author not found'}>
        <Notice
          title={zh ? '没有找到这位作者。' : 'Author not found.'}
          text={zh ? '地址可能写错了，也可能这个人还没有发布过模组。' : 'The address may be wrong, or this person has not published a mod yet.'}
        >
          <Link className="xs-btn xs-btn--primary" to="/dashboard">{zh ? '查看全部模组' : 'See every mod'}</Link>
        </Notice>
      </Page>
    ) : (
      <Page title={zh ? '作者的资料没有读到' : 'This author did not load'}>
        <Notice title={zh ? '作者的资料没有读到。' : 'This author did not load.'} text={zh ? '请检查网络连接，然后重新读取。' : 'Check your connection, then try again.'}>
          <button type="button" className="xs-btn xs-btn--primary" onClick={again}>{zh ? '重新读取' : 'Try again'}</button>
          <Link className="xs-btn xs-btn--outline" to="/dashboard">{zh ? '查看全部模组' : 'See every mod'}</Link>
        </Notice>
      </Page>
    );
  }
  return <Told author={author} mods={mods} name={name} failed={problem === 'failed'} busy={busy} again={again} />;
}

type ToldProps = { mods: readonly WebMod[]; failed: boolean } & Pick<ReturnType<typeof useAuthor>, 'author' | 'name' | 'busy' | 'again'>;

function Told({ author, mods, name, failed, busy, again }: ToldProps) {
  const zh = useZh();
  const { user } = usePlatformAccount();
  const { key } = useLocation();
  const box = useRef<HTMLDivElement>(null);
  const [back] = useState(() => (went.key === key ? went.id : ''));
  const { at, wide, slim, hear, cross } = usePointed(box, back);

  const list = useBrowse(mods);

  // 指过去时图和大字都已经在了，不会先空一下。
  useEffect(() => {
    if (!wide) return undefined;
    let stop = () => {};
    const timer = window.setTimeout(() => {
      warmLetters(mods);
      stop = warmCovers(mods);
    }, 1200);
    return () => {
      window.clearTimeout(timer);
      stop();
    };
  }, [mods, wide]);

  const look = useCallback<LookAt>((mod) => ({
    to: mod.to,
    viewTransition: true,
    onClick: (event) => {
      if (!isPlain(event)) return;
      setFlight(mod.to, 'list');
      went = { key, id: mod.id };
    },
  }), [key]);

  const on = at ? list.shown.find((mod) => mod.id === at) : undefined;
  const [who, did] = titleOf(name, mods.length, zh).map((line) => (zh ? line : straight(line)));
  const waiting = busy && !author && !failed;
  const facts = factsOf(author, mods.map((mod) => mod.item), zh, waiting);
  const bio = bioOf(author);
  const mine = isMine(author, user);
  const url = author?.avatarUrl || (name ? mods[0]?.item.authorAvatarUrl : '');
  const face = (
    <>
      {url && <Cover key={url} src={workshopAssetUrl(url)} />}
      <span className="xs-glyph-char">{name && initialOf(name)}</span>
    </>
  );

  return (
    <Page title={name || (zh ? '作者' : 'Author')} className="xsu xsl-thick">
      <div ref={box} className="xsw-wrap xsl-two" onKeyDown={(event) => cross(event, on?.id)}>
        <div {...hear}>
          {/* 指回这一块，右边就翻回他的头像。 */}
          <header className="xsu-head" data-id="" style={{ '--w': Math.max(widthOf(who), widthOf(did), 6).toFixed(2) } as CSSProperties}>
            <h1 className="xs-serif"><span>{who || '\u00a0'}</span> <span>{did}</span></h1>
            {!wide && <div className="xsl-art" aria-hidden="true">{face}</div>}
            {(author?.isOfficial || author?.username || (waiting && mods[0].item.authorUid)) && (
              <p className="xsu-id">
                {author?.isOfficial && <span className="xs-tag xs-tag--plain">{zh ? '星枢官方' : 'Official'}</span>}
                {author?.username && <span>@{author.username}</span>}
                {mine && <Link className="xs-link" to="/account?tab=edit-profile">{zh ? '编辑资料' : 'Edit your profile'}</Link>}
              </p>
            )}
            <dl className={wide ? 'xs-sr' : 'xsu-facts'}>
              {facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}
            </dl>
            {bio && <p className="xsu-bio">{bio}</p>}
            {failed && (
              <p className="xsu-failed" role="status">
                <span>{zh ? '作者的资料没有读到，下面是清单里已有的模组。' : 'The profile did not load. These are the mods already in the list.'}</span>
                <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-busy={busy || undefined} onClick={() => { if (!busy) again(); }}>
                  {busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Try again'}
                </button>
              </p>
            )}
            {!mods.length && (
              <div className="xsw-acts">
                {mine
                  ? <Link className="xs-btn xs-btn--primary" to="/extensions/creator">{zh ? '去投稿' : 'Publish a mod'}</Link>
                  : <Link className="xs-btn xs-btn--primary" to="/dashboard">{zh ? '查看全部模组' : 'See every mod'}</Link>}
              </div>
            )}
          </header>

          <Browse list={list} on={wide ? on?.id ?? '' : back} slim={slim} look={look} title={zh ? '发布的模组' : 'Published mods'} search={zh ? '在这位作者的模组里搜索' : 'Search this author’s mods'} />
        </div>

        {wide && (
          <aside className="xsl-side" aria-label={on ? (zh ? '正在看的模组' : 'The mod you are pointing at') : undefined} aria-hidden={on ? undefined : true}>
            <Flip id={on?.id ?? ''} to={on?.to} type={on?.cover ? paintOf(on.kind) : undefined}>{on ? <ModArt mod={on} /> : face}</Flip>
            {on ? <ModTold mod={on} by={on.kindName} look={look} /> : (
              <dl className="xsu-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
            )}
          </aside>
        )}
      </div>
    </Page>
  );
}
