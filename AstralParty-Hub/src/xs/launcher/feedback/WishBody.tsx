import { useEffect, useRef, useState, type ReactNode } from 'react';
import { platformSessionGeneration, usePlatformAccount, type ModWishItem } from '../../../shared/platformAccountClient';
import { openExternalUrl } from '../../../shared/runtime';
import { freshItem } from '../../feedback/facts';
import { MineLost } from '../../feedback/MineLost';
import { modOf } from '../../feedback/targets';
import { useFull, useSeen } from '../../feedback/useItems';
import { useZh } from '../../web/shell';
import { wishStatusName } from '../../web/wishes/facts';
import { useWishBoard, type WishRow } from '../../web/wishes/useWishBoard';
import { wishTrouble, wishWords } from '../../web/wishes/useWriteWish';
import { WishDetail } from '../../web/wishes/WishDetail';
import { hushWish, useWishSending } from '../../web/wishes/wishSending';
import { useMods } from '../modsController';
import { WEB_BASE_URL } from '../useHomeStats';
import { Foot } from './Foot';
import { PanelHead } from './PanelHead';
import { LIST, stepBack, type Step } from './steps';
import { usePanel } from './usePanel';
import { WishList } from './WishList';
import { WishWrite } from './WishWrite';

/** 启动器里的许愿台，和网页上的是同一份：看清单，看一条，许一个愿，同一时间只画一步。 */
export function WishBody({ startMine, switched, tabs, onClose }: { startMine: boolean; switched: boolean; tabs: ReactNode; onClose: () => void }) {
  const zh = useZh();
  const { items: mods } = useMods();
  const board = useWishBoard({ startMine });
  const [step, setStep] = useState<Step<ModWishItem>>(LIST);
  // 换了账号，正看着的那一条不留着：能不能删、投没投过是跟着人的。
  const login = platformSessionGeneration();
  const [reader, setReader] = useState(login);
  if (reader !== login) {
    setReader(login);
    if (step.at === 'one') setStep(LIST);
  }

  const mineRow = step.at === 'one' ? board.mine.rows.find((own) => own.mine.id === step.row.id) : undefined;
  const row: WishRow | undefined = step.at === 'one'
    ? board.rows.find(({ id }) => id === step.row.id) ?? { ...step.row, item: mineRow ? freshItem(mineRow.mine, mineRow.item, step.row.item) : step.row.item, own: mineRow }
    : undefined;
  // 点开就是来看它的，画出来就算看过。
  useSeen(row, board.mine.see, 0);
  useFull(row, board.mine.want, 0);

  const sending = useWishSending(String(usePlatformAccount().user?.id ?? ''), ({ at }) => {
    if (at !== 'sent') return;
    board.sent();
    // 正在看别的，就不把他带走。
    if (step.at !== 'write') return;
    panel.toTop();
    setStep(LIST);
  });
  // “已经放进许愿台”画出来过，关掉面板、换到另一块以后就不再写着。
  const told = useRef(false);
  const sent = sending.at === 'sent';
  useEffect(() => {
    told.current = false;
    if (!sent) return undefined;
    const timer = window.setTimeout(() => { told.current = true; });
    return () => {
      window.clearTimeout(timer);
      if (told.current) hushWish();
    };
  }, [sent]);

  const go = (next: Step<ModWishItem>) => {
    if (step.at === 'list') panel.leave(next.at === 'one' ? next.row.id : '');
    // 在写的那一步看过为什么没有成功；去写的时候，原因要带过去。
    if (sent || step.at === 'write') hushWish();
    setStep(next);
  };
  const back = () => {
    const next = stepBack(step);
    if (next) go(next);
    else onClose();
  };
  const panel = usePanel({ step: step.at, switched, page: board.page, data: board.data, back });

  /** 正看着的这一条换上新的。筛着的清单里可能已经没有它了，光改清单不够。 */
  const renew = (id: string, next: Partial<ModWishItem>) =>
    setStep((cur) => (cur.at === 'one' && cur.row.id === id && cur.row.item ? { at: 'one', row: { ...cur.row, item: { ...cur.row.item, ...next } } } : cur));

  const names = zh ? { list: 'MOD 许愿', one: '愿望详情', write: '许个愿' } : { list: 'Wishes', one: 'Wish', write: 'Make a wish' };
  const words = wishWords(zh);
  // 清单没有读到时，原因写在清单的位置；其余的写在下面。
  const trouble = board.trouble && (board.data || board.showMine) && step.at !== 'write' ? board.trouble : null;

  return (
    <div ref={panel.root} className="xs-fb" tabIndex={-1}>
      <PanelHead
        titleRef={panel.title}
        title={names[step.at]}
        tabs={step.at === 'list' ? tabs : null}
        backTo={zh ? '返回许愿清单' : 'Back to the list'}
        onBack={back}
        write={zh ? '许个愿' : 'Wish'}
        onWrite={() => go({ at: 'write' })}
        onClose={onClose}
      />

      {/* 读屏软件要求这一行先在页面上，话是后写进去的。 */}
      <p className="xs-fb-sent" role="status">{sent ? words.sent : sending.at === 'busy' && step.at !== 'write' ? words.still : ''}</p>

      {step.at === 'write' ? (
        <WishWrite zh={zh} />
      ) : (
        <>
          <div ref={panel.body} className="xs-fb-body">
            {step.at === 'list' && <WishList board={board} zh={zh} onOpen={(next) => go({ at: 'one', row: next })} />}
            {row && (() => {
              const linkedMod = row.item
                ? modOf(
                    mods.filter((mod) => mod.source !== 'local').map((mod) => ({ id: mod.workshopId ?? mod.id, slug: mod.slug, name: mod.name })),
                    row.item.implementedModId,
                  )
                : undefined;
              return (
              <article className="xs-fb-one">
                {row.item ? (
                  <WishDetail
                    item={row.item}
                    busy={board.isBusy(row.id)}
                    linkedModName={linkedMod?.name}
                    hasModPage={Boolean(linkedMod)}
                    onOpenMod={onClose}
                    onVote={() => void board.vote(row.item!, (next) => renew(row.id, next))}
                    // 要选关联哪个模组，面板里放不下，到网页上做。
                    onHandle={() => void openExternalUrl(`${WEB_BASE_URL}/wishes`)}
                    onDelete={() => void board.remove(row.item!).then((done) => done && go(LIST))}
                  />
                ) : (
                  row.own && <MineLost row={row.own} statusName={wishStatusName} onAgain={() => board.mine.again(row.id)} onForget={() => { board.mine.forget(row.id); go(LIST); }} />
                )}
              </article>
              );
            })()}
          </div>
          {sending.at === 'failed' && (
            <p className="xs-fb-trouble" role="alert">
              {words.failed}{wishTrouble(sending.reason, zh)}
              <button type="button" className="xs-link" onClick={() => go({ at: 'write' })}>{words.goOn}</button>
            </p>
          )}
          {trouble && (
            <p className="xs-fb-trouble" role="alert">
              {trouble.text}
              {trouble.at === 'load' && <button type="button" className="xs-link" onClick={() => void board.load()}>{zh ? '重试' : 'Try again'}</button>}
            </p>
          )}
          <Foot zh={zh} page="/wishes" />
        </>
      )}
    </div>
  );
}
