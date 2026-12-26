import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { confirmProfileBinding, currentQqBinding, profileBindingRetryAt, type PlatformGameBinding } from '../../../../shared/platformAccountClient';
import { qqBotGrant } from '../../../../shared/qqBotProtocol';
import { copyLater } from '../../copyText';

/** 连着复制两次之间至少隔这么久：每次都要向服务器确认一遍账号还绑着。 */
const REST = 5000;

/** copied 复制好了；blocked 浏览器不给用剪贴板；denied 没能确认这个游戏账号还绑着。 */
type Outcome = 'copied' | 'blocked' | 'denied';

/** 复制名片链接：先确认游戏账号还绑在这个星枢账号上，再写进剪贴板。bot 是战绩来自 QQ Bot 的授权，还要看授权在不在。 */
export function useCopying(binding: PlatformGameBinding, bot: boolean, link: string) {
  const [phase, setPhase] = useState<'idle' | 'confirming' | 'writing'>('idle');
  const [ended, setEnded] = useState<{ link: string; as: Outcome }>();
  const [until, setUntil] = useState(profileBindingRetryAt);
  const [now, setNow] = useState(Date.now);
  const left = Math.max(0, Math.ceil((until - now) / 1000));
  useEffect(() => {
    if (!left) return undefined;
    const timer = window.setTimeout(() => setNow(Date.now()), Math.max(0, Math.min(1000, until - Date.now())));
    return () => clearTimeout(timer);
  }, [left, until, now]);

  /** 第几次。内容换了以后，之前那一次的结果不算数。 */
  const turn = useRef(0);
  const busy = useRef(false);
  const here = useRef(false);
  useLayoutEffect(() => {
    here.current = true;
    return () => {
      here.current = false;
      turn.current += 1;
    };
  }, [link]);

  const copy = async () => {
    if (!link || busy.current || left > 0) return;
    const wait = profileBindingRetryAt();
    if (wait > Date.now()) {
      setNow(Date.now());
      setUntil(wait);
      setEnded({ link, as: 'denied' });
      return;
    }
    turn.current += 1;
    const mine = turn.current;
    const end = (as: Outcome) => {
      if (mine === turn.current) setEnded({ link, as });
    };
    busy.current = true;
    setEnded(undefined);
    setPhase('confirming');
    /** 确认过了才交出链接。没有通过的、中途换了内容的都不交，剪贴板里什么也不会多。 */
    const confirm = async () => {
      let allowed = await confirmProfileBinding(binding, true).catch(() => false);
      if (allowed && bot) {
        try {
          allowed = Boolean(qqBotGrant(currentQqBinding(binding)));
        } catch {
          allowed = false;
        }
      }
      if (!allowed || mine !== turn.current) throw new Error('这一次不复制');
      // 已经交给系统剪贴板的收不回来，写完之前名片上的内容不能再换。
      setPhase('writing');
      return link;
    };
    try {
      end(await copyLater(confirm()) ? 'copied' : 'blocked');
    } catch {
      end('denied');
    } finally {
      if (here.current) {
        const at = Date.now();
        busy.current = false;
        setNow(at);
        setUntil(Math.max(mine === turn.current ? at + REST : 0, profileBindingRetryAt()));
        setPhase('idle');
      }
    }
  };
  return { copy, phase, left, ended: ended?.link === link ? ended.as : undefined };
}
