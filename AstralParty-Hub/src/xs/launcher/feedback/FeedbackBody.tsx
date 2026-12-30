import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import type { FeedbackSeed } from '../../../shared/feedbackLink';
import { platformSessionGeneration, usePlatformAccount, type PluginFeedbackItem } from '../../../shared/platformAccountClient';
import { freshItem, whoOf } from '../../feedback/facts';
import '../../feedback/feedback.css';
import { FeedbackDetail } from '../../feedback/FeedbackDetail';
import { MineLost } from '../../feedback/MineLost';
import { hushFailed, hushSent, useSending } from '../../feedback/sending';
import { modOf } from '../../feedback/targets';
import { useFeedbackBoard, useFull, useSeen, type FeedbackRow } from '../../feedback/useFeedbackBoard';
import { sendTrouble } from '../../feedback/useWriteFeedback';
import { writeWords } from '../../feedback/writeWords';
import { useZh } from '../../web/shell';
import { Mark } from '../Glyph';
import { versionShort } from '../help';
import { useMods } from '../modsController';
import { useVersions } from '../useVersions';
import './feedback.css';
import { feedbackDesk } from './feedbackDesk';
import { FeedbackList } from './FeedbackList';
import { FeedbackWrite } from './FeedbackWrite';
import { Foot } from './Foot';
import { HandleDialog } from './HandleDialog';
import { escIsMine, firstStep, LIST, seedOf, stepBack, type Step } from './steps';

/** 外框和小猫在 FeedbackSpot，这里填它里面的。 */
const SPOT = '.xs-spot';
const DIALOG = '.xs-dialog-backdrop';

/**
 * 启动器里的问题反馈，和网页上的是同一份：看清单，看一条，写一条，同一时间只画一步。
 * 不是对话框，开着时后面的页面照常能用。
 */
export default function FeedbackBody({ seed, onClose }: { seed: FeedbackSeed | null; onClose: () => void }) {
  const zh = useZh();
  const who = whoOf(usePlatformAccount());
  const versions = useVersions();
  const { items: allMods } = useMods();
  /** 工坊清单里有的才能选、才能点过去；自己从文件装的，别人不知道是什么。 */
  const mods = useMemo(
    () => allMods.filter((mod) => mod.source !== 'local').map((mod) => ({ id: mod.workshopId ?? mod.id, slug: mod.slug, name: mod.name })),
    [allMods],
  );
  const board = useFeedbackBoard();
  const [step, setStep] = useState<Step>(() => firstStep(seed));
  const [brought, setBrought] = useState(seed);
  const [handling, setHandling] = useState<PluginFeedbackItem | null>(null);
  // 换了账号，正看着的那一条不留着：管理员看到的带着联系方式。账号没有读到时也要分得清，所以看的是第几次登录。
  const login = platformSessionGeneration();
  const [reader, setReader] = useState(login);
  if (reader !== login) {
    setReader(login);
    setHandling(null);
    if (step.at === 'one') setStep(LIST);
  }

  const mineRow = step.at === 'one' ? board.mine.rows.find((own) => own.mine.id === step.row.id) : undefined;
  const row: FeedbackRow | undefined = step.at === 'one'
    ? board.rows.find(({ id }) => id === step.row.id) ?? { ...step.row, item: mineRow ? freshItem(mineRow.mine, mineRow.item, step.row.item) : step.row.item, own: mineRow }
    : undefined;
  // 点开就是来看它的，画出来就算看过。
  useSeen(row, board.mine.see, 0);
  useFull(row, board.mine.want, 0);

  const { mineNews } = board;
  useEffect(() => {
    if (who !== null) feedbackDesk.setNews(mineNews);
  }, [who, mineNews]);

  const root = useRef<HTMLDivElement>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const body = useRef<HTMLDivElement>(null);
  /** 清单滚到哪，点开的是哪一条：退回来时还在原处。 */
  const left = useRef({ top: 0, id: '' });

  const sending = useSending((done) => {
    if (done.at === 'failed') {
      // 说不准有没有交上去的，要去清单里看，清单得是新的。
      if (done.unsure) void board.load();
      return;
    }
    board.sent();
    // 接着再写的多半是另一个问题。
    setBrought(null);
    if (step.at !== 'write') return;
    left.current = { top: 0, id: '' };
    setStep(LIST);
  });

  const go = (next: Step) => {
    if (step.at === 'list') left.current = { top: body.current?.scrollTop ?? 0, id: next.at === 'one' ? next.row.id : '' };
    hushSent();
    if (step.at === 'write') {
      if (hushFailed()) void board.load();
      // 退回清单再写的，不再带着上一次带来的。
      setBrought(null);
    }
    setStep(next);
  };
  const back = () => {
    const next = stepBack(step);
    if (next) go(next);
    else onClose();
  };

  // 换了一步：清单回到原来的地方。焦点等外框记下是从哪里打开的以后再放，不然关掉时回不去。
  useLayoutEffect(() => {
    if (body.current) body.current.scrollTop = step.at === 'list' ? left.current.top : 0;
    const timer = window.setTimeout(() => {
      const from = step.at === 'list' && left.current.id ? root.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(left.current.id)}"]`) : null;
      (from ?? title.current)?.focus({ preventScroll: true });
    });
    return () => window.clearTimeout(timer);
    // 只看换没换步，同一步里的变化不动焦点。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [step.at]);

  // 翻了页，从头看起。
  const { page } = board;
  const turned = useRef(page);
  useEffect(() => {
    if (turned.current !== page && body.current) body.current.scrollTop = 0;
    turned.current = page;
  }, [page, board.data]);

  const latest = useRef(back);
  useEffect(() => {
    latest.current = back;
  });
  useEffect(() => {
    let dialog = false;
    // 对话框自己收到 Esc 就关掉了，轮到这里时已经看不出它开着过，所以在它之前先记下。
    const before = () => {
      dialog = Boolean(document.querySelector(DIALOG));
    };
    const press = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      const at = document.activeElement;
      const inside = !at || at === document.body || Boolean(at.closest(SPOT)) || Boolean(root.current?.contains(at));
      if (escIsMine({ dialog, prevented: event.defaultPrevented, composing: event.isComposing, inside })) latest.current();
    };
    window.addEventListener('keydown', before, true);
    window.addEventListener('keydown', press);
    return () => {
      window.removeEventListener('keydown', before, true);
      window.removeEventListener('keydown', press);
    };
  }, []);

  /** 正看着的这一条换上新的。按进度筛着的清单里可能已经没有它了，光改清单不够。 */
  const renew = (id: string, next: Partial<PluginFeedbackItem>) =>
    setStep((cur) => (cur.at === 'one' && cur.row.id === id && cur.row.item ? { at: 'one', row: { ...cur.row, item: { ...cur.row.item, ...next } } } : cur));

  const version = versions.launcher === '?' ? '' : versionShort(versions, zh);
  const names = zh ? { list: '问题反馈', one: '反馈详情', write: '写反馈' } : { list: 'Feedback', one: 'Report', write: 'Report a problem' };
  // 清单没有读到时，原因写在清单的位置；其余的写在下面。
  const words = writeWords(zh);
  const trouble = board.trouble && (board.data || board.showMine) && step.at !== 'write' ? board.trouble : null;

  return (
    <div ref={root} className="xs-fb" tabIndex={-1}>
      <header className="xs-fb-head">
        {step.at !== 'list' && (
          <button type="button" className="xs-fb-icon" aria-label={zh ? '返回反馈清单' : 'Back to the list'} title={zh ? '返回反馈清单' : 'Back to the list'} onClick={back}>
            <Mark name="back" />
          </button>
        )}
        <h2 ref={title} className="xs-h-section" tabIndex={-1}>{names[step.at]}</h2>
        {step.at === 'list' && (
          <button type="button" className="xs-btn xs-btn--primary xs-btn--sm" onClick={() => go({ at: 'write' })}>
            <Mark name="plus" />
            {zh ? '写反馈' : 'Report'}
          </button>
        )}
        <button type="button" className="xs-fb-icon" aria-label={zh ? '关闭' : 'Close'} title={zh ? '关闭' : 'Close'} onClick={onClose}>
          <Mark name="close" />
        </button>
      </header>

      {/* 读屏软件要求这一行先在页面上，话是后写进去的。 */}
      <p className="xs-fb-sent" role="status">
        {sending.at === 'sent' ? words.sent : sending.at === 'busy' && step.at !== 'write' ? words.still : ''}
      </p>

      {step.at === 'write' ? (
        <FeedbackWrite
          seed={seedOf(brought, board.modFilter, version)}
          mods={mods}
          zh={zh}
          onVoted={board.patch}
        />
      ) : (
        <>
          <div ref={body} className="xs-fb-body">
            {step.at === 'list' && <FeedbackList board={board} mods={mods} zh={zh} onOpen={(next) => go({ at: 'one', row: next })} />}
            {row && (
              <article className="xs-fb-one">
                {row.item ? (
                  <FeedbackDetail
                    item={row.item}
                    busy={board.isBusy(row.id)}
                    hasModPage={Boolean(modOf(mods, row.item.targetModId))}
                    onVote={() => void board.vote(row.item!, (next) => renew(row.id, next))}
                    onHandle={() => setHandling(row.item)}
                    onDelete={() => void board.remove(row.item!).then((done) => done && go(LIST))}
                  />
                ) : (
                  row.own && <MineLost row={row.own} onAgain={() => board.mine.again(row.id)} onForget={() => { board.mine.forget(row.id); go(LIST); }} />
                )}
              </article>
            )}
          </div>
          {sending.at === 'failed' && (
            <p className="xs-fb-trouble" role="alert">
              {sending.unsure ? '' : words.failed + (zh ? '' : ' ')}{sendTrouble(sending, zh)}
              <button type="button" className="xs-link" onClick={() => go({ at: 'write' })}>{words.goOn}</button>
            </p>
          )}
          {trouble && (
            <p className="xs-fb-trouble" role="alert">
              {trouble.text}
              {trouble.at === 'load' && <button type="button" className="xs-link" onClick={() => void board.load()}>{zh ? '重试' : 'Try again'}</button>}
            </p>
          )}
          <Foot zh={zh} />
        </>
      )}

      {handling && (
        <HandleDialog
          item={handling}
          zh={zh}
          onClose={() => setHandling(null)}
          onDone={(next) => {
            const { id } = handling;
            board.patch(id, next);
            renew(id, next);
            setHandling(null);
            void board.load();
          }}
        />
      )}
    </div>
  );
}
