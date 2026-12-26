import { useEffect, useMemo, useRef } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { decodeCard } from '../../../../shared/profileCard';
import { Page } from '../../Page';
import { useZh } from '../../shell';
import { Notice } from '../../states';
import { tell } from '../../tell';
import { Card } from './Card';
import { cardLines } from './facts';
import '../../mods/rows.css';
import './record.css';

/** 别人打开分享的名片链接看到的一页。内容全在链接里，不向服务器问任何东西。 */
export function CardPage() {
  const zh = useZh();
  const { hash } = useLocation();
  const card = useMemo(() => decodeCard(hash), [hash]);
  // 在同一个标签页里换成另一张名片：地址只变了后半截，外壳不会念，这里念一下现在是谁的。
  const now = card ? cardLines(card, zh).join(zh ? '' : ' ') : zh ? '这张名片打不开。' : 'This card cannot be read.';
  const before = useRef(hash);
  useEffect(() => {
    if (before.current === hash) return;
    before.current = hash;
    tell(now);
  }, [hash, now]);
  if (!card) {
    return (
      <Page title={zh ? '名片打不开' : 'Card not readable'}>
        <Notice
          title={zh ? '这张名片打不开。' : 'This card cannot be read.'}
          text={zh ? '链接可能没有复制完整。请让分享的人重新复制，再把整段链接发给你。' : 'The link may be cut off. Ask the sender to copy the whole link again.'}
        >
          <Link className="xs-btn xs-btn--primary" to="/account">{zh ? '查看我的战绩' : 'See my own record'}</Link>
          <Link className="xs-btn xs-btn--outline" to="/dashboard">{zh ? '回到首页' : 'Back to the start'}</Link>
        </Notice>
      </Page>
    );
  }
  const [who] = cardLines(card, zh);
  return (
    <Page title={zh ? `${who}的战绩` : `${who}’s record`} className="xsl-thick">
      <div className="xsw-wrap">
        <Card key={hash} card={card} />
        <footer className="xsr-foot">
          <p>{zh ? '这是玩家自己分享的战绩，停在分享的那一天，可能只包含部分对局，没有经过官方核验。' : 'Shared by the player as of the day it was sent. It may cover only some matches and is not officially verified.'}</p>
          <Link className="xs-btn xs-btn--primary" to="/account">{zh ? '查看我的战绩' : 'See my own record'}</Link>
        </footer>
      </div>
    </Page>
  );
}
