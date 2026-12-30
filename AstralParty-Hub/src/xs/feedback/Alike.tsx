import { useEffect, useState } from 'react';
import { fetchPluginFeedback, togglePluginFeedbackVote, type PluginFeedbackItem } from '../../shared/platformAccountClient';
import { Mark } from '../launcher/Glyph';
import { Once } from '../web/Once';
import { useZh } from '../web/shell';
import { whyNot } from '../web/whyNot';
import { useMe } from './draft';
import { alikeQueries, fbStatusName } from './facts';

/** 停下来这么久才去找，边打字边找会一直换。 */
const PAUSE = 400;
const MOST = 3;

/**
 * 正在写的标题，可能已经有人写过：列出来，点“我也是”就不用再写。
 * 找不到、没有读到都什么也不显示，不耽误提交。title 写 null 是还在用输入法拼字，先保持原样。
 */
export function Alike({ title, busy, onVoted }: {
  title: string | null;
  /** 正在提交，先不要点。 */
  busy: boolean;
  onVoted: (id: string, next: Partial<PluginFeedbackItem>) => void;
}) {
  const zh = useZh();
  const who = useMe().login;
  const [found, setFound] = useState<{ who: number; items: readonly PluginFeedbackItem[] }>({ who, items: [] });
  const [voting, setVoting] = useState('');
  const [failed, setFailed] = useState<{ id: string; text: string } | null>(null);
  const asked = title === null ? null : alikeQueries(title).join('\n');

  useEffect(() => {
    if (asked === null) return undefined;
    let off = false;
    // 找到新的以前，上一次的还留着：一边打字一边消失又出现，下面的输入框会跟着跳。
    const timer = window.setTimeout(async () => {
      let items: readonly PluginFeedbackItem[] = [];
      try {
        for (const q of asked ? asked.split('\n') : []) {
          items = (await fetchPluginFeedback({ q, limit: MOST })).items.slice(0, MOST);
          if (off || items.length) break;
        }
      } catch {
        items = [];
      }
      // 标题又改了、换了账号，晚到的不要。
      if (!off) setFound({ who, items });
    }, asked ? PAUSE : 0);
    return () => {
      off = true;
      window.clearTimeout(timer);
    };
  }, [asked, who]);

  const vote = async (item: PluginFeedbackItem) => {
    if (voting || busy) return;
    setVoting(item.id);
    setFailed(null);
    try {
      const { upvotes, viewerVoted } = await togglePluginFeedbackVote(item.id);
      setFound((cur) => ({ ...cur, items: cur.items.map((one) => (one.id === item.id ? { ...one, upvotes, viewerVoted } : one)) }));
      onVoted(item.id, { upvotes, viewerVoted });
    } catch (reason) {
      setFailed({ id: item.id, text: whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.') });
    } finally {
      setVoting('');
    }
  };

  // 加过没有是跟着人的，换了账号以后先不画。
  const items = found.who === who ? found.items : [];
  const voted = items.some((item) => item.viewerVoted);
  const done = zh ? '已加上，不用再写一遍。' : 'Added. No need to write it again.';

  return (
    <>
      {/* 读屏软件要求这一行先在页面上，话是后写进去的。 */}
      <p className="xs-sr" role="status">
        {failed?.text ?? (voted ? done : items.length ? (zh ? `可能已经有人写过，下面有 ${items.length} 条。` : `This may already be reported. ${items.length} listed below.`) : '')}
      </p>
      {items.length > 0 && (
        <section className="xsws-alike" aria-label={zh ? '可能已经有人写过' : 'May already be reported'}>
          <strong>{zh ? '可能已经有人写过' : 'May already be reported'}</strong>
          <ul>
            {items.map((item) => (
              <li key={item.id} data-voted={item.viewerVoted || undefined}>
                <div>
                  <p>{item.title}</p>
                  <small>
                    <span className="xsws-badge" data-status={item.status}>{fbStatusName(item.status, zh)}</span>
                    {failed?.id === item.id ? failed.text : item.viewerVoted && done}
                  </small>
                </div>
                <Once className="xsws-vote" aria-pressed={item.viewerVoted} aria-busy={voting === item.id || undefined} onPick={() => void vote(item)}>
                  <Mark name={item.viewerVoted ? 'check' : 'plus'} />
                  {zh ? '我也是' : 'Me too'}
                  {item.upvotes > 0 && <b>{item.upvotes}</b>}
                </Once>
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  );
}
