import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { sdkSubmissionFailure, submissionDefaults } from '../../../pages/extensions/sdkSubmission';
import { createWorkshopProject, isPlatformAdmin, openPlatformAuthModal, refreshPlatformAccount, usePlatformAccount } from '../../../shared/platformAccountClient';
import { submitWorkshopMod } from '../../../shared/workshopClient';
import { addMine, setLost } from '../account/myMods';
import { useHandOver } from '../focus';
import { pictureTrouble } from '../form/edits';
import { Result } from '../form/parts';
import { changedWords, readable } from '../form/readable';
import { useSaving } from '../form/useSaving';
import { guarded } from '../leaving';
import { COVER_LIMIT } from '../mod/manage/rules';
import { reloadCatalog } from '../mods/catalog';
import { Page } from '../Page';
import { useZh } from '../shell';
import { isCalm } from '../useMedia';
import { useSettled } from '../useSettled';
import { Told, whyNot } from '../whyNot';
import { Hello } from './Hello';
import { lookInside } from './inside';
import { Learn } from './Learn';
import { blank, followed, headline, isCode, isTucked, missing, pickTrouble, spotName, spotOf, toCreate, tooBig, toSubmit, troublesOf, withFile, type Draft, type Sdk, type Spot, type Way } from './rules';
import { Sent, type Done } from './Sent';
import { Sheet } from './Sheet';
import { Side } from './Side';
import { Strip } from './Strip';
import { Uploads } from './Uploads';
import { useDrop } from './useDrop';
import { useLeave } from './useLeave';
import { usePicture } from './usePicture';
import './publish.css';

const title = () => document.getElementById('xsp-title');
const isPicture = ({ name, type }: File) => type.startsWith('image/') || /\.(?:png|jpe?g|webp)$/iu.test(name);
const spare = () => `mod-${Math.random().toString(36).slice(2, 8).padEnd(6, '0')}`;

/** 一次投稿：空着的大格子，放进文件后变成一张表，投好了写结果。 */
function Desk({ sdk: from }: { sdk: Sdk }) {
  const zh = useZh();
  /** 地址里带来的插件 ID 只给第一个用，再投一个时不能又填上它。 */
  const [sdk, setSdk] = useState(from);
  const { key } = useLocation();
  const { user, token } = usePlatformAccount();
  const [draft, setDraft] = useState(() => blank(sdk));
  /** 人动手填过哪几项。换一个文件时，这几项不动。 */
  const [hand, setHand] = useState<ReadonlySet<keyof Draft>>(new Set());
  const [other, setOther] = useState(spare);
  const [more, setMore] = useState(false);
  /** 选了不能用的文件，写在选文件的地方。 */
  const [wrong, setWrong] = useState('');
  /** 点过投稿以后，没有填好的都写出来；点了上面列的某一项，也把那一项写出来。 */
  const [asked, setAsked] = useState<ReadonlySet<Spot> | 'all'>(new Set());
  /** 服务器没有收下的一项，和它的话。 */
  const [refused, setRefused] = useState<{ spot: Spot; text: string } | null>(null);
  const [aim, setAim] = useState<{ spot: Spot } | null>(null);
  const [done, setDone] = useState<Done | null>(null);
  const task = useSaving();
  const giveTo = useHandOver();
  const turn = useRef(0);

  const now = useMemo(() => followed(draft, hand, sdk, other), [draft, hand, other, sdk]);
  const code = isCode(now, sdk);
  const troubles = useMemo(() => troublesOf(now, sdk, zh), [now, sdk, zh]);
  const left = missing(troubles);
  const open = now.way !== 'file' || Boolean(now.file) || hand.size > 0;
  const phase = done ? 'sent' : open ? 'sheet' : 'hello';
  const picture = usePicture(now.cover && !pictureTrouble(now.cover, COVER_LIMIT, zh) ? now.cover : null);
  const say = headline(left.length, now.way, zh);
  const settled = useSettled(phase === 'sheet' ? `${say}${zh ? '' : ' '}${left.map((spot) => spotName(spot, zh)).join(zh ? '、' : ', ')}` : '');
  const leave = useLeave({
    dirty: !done && hand.size > 0,
    busy: task.busy,
    sent: Boolean(done),
    onFail: () => {
      if (refused) setAim({ spot: refused.spot });
      else document.querySelector<HTMLElement>('.xsp-send > button')?.focus();
    },
  });
  /** 人已经不在这一页了。 */
  const gone = useRef(false);
  useEffect(() => {
    gone.current = false;
    return () => {
      gone.current = true;
    };
  }, []);
  // 重新登录好了，“登录已过期”就不再写着。
  const { setSaid } = task;
  const who = user?.id;
  useEffect(() => {
    if (who) setSaid(null);
  }, [setSaid, who]);

  const set = (part: Partial<Draft>) => {
    if (task.busy) return;
    setHand((old) => new Set([...old, ...(Object.keys(part) as Array<keyof Draft>)]));
    setDraft((old) => ({ ...old, ...part }));
    setRefused((old) => (old && old.spot in part ? null : old));
  };

  const take = async (files: File[]) => {
    if (task.busy || done) return;
    const cover = files.find(isPicture);
    const [file, extra] = files.filter((one) => one !== cover);
    if (cover) {
      set({ cover });
      setMore(true);
    }
    if (!file) {
      giveTo(title);
      return;
    }
    const trouble = extra ? (zh ? '一次只能投稿一个模组，请只选择一个文件。' : 'Send one mod at a time: choose a single file.') : pickTrouble(file, sdk, zh);
    setWrong(trouble);
    if (trouble) return;
    turn.current += 1;
    const mine = turn.current;
    const inside = await lookInside(file);
    if (mine !== turn.current) return;
    // 已经改为填写下载地址的，再选一个大文件只是换一份来看内容。
    setDraft((old) => ({ ...withFile(old, hand, file, inside, sdk), way: old.way === 'link' && tooBig(file) ? 'link' : 'file' }));
    setRefused(null);
    giveTo(title);
  };
  const over = useDrop(task.busy || Boolean(done), (files) => void take(files));

  const goWay = (way: Way) => {
    setDraft((old) => ({ ...old, way }));
    setWrong('');
    giveTo(title);
  };

  const again = useCallback(() => {
    turn.current += 1;
    const next = { ...sdk, id: '' };
    setSdk(next);
    setDraft(blank(next));
    setHand(new Set());
    setOther(spare());
    setMore(false);
    setAsked(new Set());
    setDone(null);
    giveTo(title);
  }, [giveTo, sdk]);

  // 投好了以后再点一次“开发者”，回到刚打开的样子。
  const seen = useRef(key);
  useEffect(() => {
    if (seen.current === key) return;
    seen.current = key;
    if (done) again();
  }, [again, done, key]);

  // 换了一种样子，从最上面看起。
  const was = useRef(phase);
  useLayoutEffect(() => {
    if (was.current === phase) return;
    was.current = phase;
    window.scrollTo({ top: 0, behavior: 'instant' });
  }, [phase]);

  /** 带到没有填好的那一项去。收起来的先展开。 */
  const goTo = (spot: Spot) => {
    if (isTucked(spot)) setMore(true);
    setAsked((old) => (old === 'all' ? old : new Set([...old, spot])));
    setAim({ spot });
  };
  useEffect(() => {
    if (!aim) return;
    const box = document.querySelector<HTMLElement>(`.xsp [data-spot="${aim.spot}"]`);
    box?.scrollIntoView({ block: 'center', behavior: isCalm() ? 'auto' : 'smooth' });
    box?.querySelector<HTMLElement>('input, textarea, select, button')?.focus({ preventScroll: true });
  }, [aim]);

  const send = async () => {
    if (task.busy) return;
    if (left.length) {
      setAsked('all');
      goTo(left[0]);
      return;
    }
    if (!user) {
      openPlatformAuthModal('login');
      return;
    }
    if (now.way === 'file' && now.file && !(await readable(now.file))) {
      setDraft((old) => ({ ...old, file: null }));
      setWrong(changedWords(zh));
      setAim({ spot: 'file' });
      return;
    }
    if (now.cover && !(await readable(now.cover))) {
      setDraft((old) => ({ ...old, cover: null }));
      setRefused({ spot: 'cover', text: changedWords(zh) });
      setMore(true);
      setAim({ spot: 'cover' });
      return;
    }
    setRefused(null);
    setWrong('');
    setLost(null);
    const sent = await task.run(async () => {
      try {
        const next = await guarded<Done>(async () => {
          const about = { name: now.name.trim(), later: now.way === 'later', seen: code ? 'public' as const : now.visibility };
          if (code) {
            const { id, status, item } = await submitWorkshopMod(toSubmit(now, sdk, user.displayName || user.username, token));
            return { ...about, id: item?.id ?? id, status: item?.status || status || 'pending', item: item ?? null };
          }
          const item = await createWorkshopProject(toCreate(now));
          return { ...about, id: item.id, status: item.status || 'approved', item };
        });
        // 写在这里：人已经去了别的页面，也要记下来。
        if (next.item) addMine(user.id, next.item);
        if (next.status === 'approved') void reloadCatalog();
        setDone(next);
        return next;
      } catch (reason) {
        const said = reason instanceof Error ? reason.message : '';
        const expired = /登录|session expired|HTTP 401/iu.test(said) && (zh ? '登录已过期，请重新登录后再投稿。' : 'Your sign-in has expired. Sign in again, then send it.');
        const whyOr = (otherwise: string) => expired || whyNot(reason, zh, otherwise, { keep: true });
        // 原来的投稿接口不会顺手把登录状态改过来，再问一次：真的过期了，按钮就换成“登录后投稿”。
        if (expired) void refreshPlatformAccount().catch(() => undefined);
        // 人已经走了，这一页上写什么都看不到。
        if (gone.current) setLost({ user: user.id, name: now.name.trim(), why: sdkSubmissionFailure(whyOr(zh ? '服务器没有说明原因。' : 'The server did not say why.'), zh) });
        if (expired) throw new Told(expired);
        const why = whyOr(zh ? '没有投稿成功，请稍后重试。' : 'It was not sent. Please try again later.');
        const spot = spotOf(said, code);
        if (!spot) throw new Told(sdkSubmissionFailure(why, zh));
        setRefused({ spot, text: why });
        if (isTucked(spot)) setMore(true);
        setAim({ spot });
        throw new Told(zh ? `“${spotName(spot, zh)}”一项没有通过，请修改后重试。` : `Please change the ${spotName(spot, zh)} and try again.`);
      }
    }, '');
    if (sent) giveTo(title);
  };

  // 选了不能用的图片，马上就说；别的等到点投稿，免得还没写完就催。
  const showing = (spot: Spot) => asked === 'all' || asked.has(spot) || (spot === 'cover' && Boolean(now.cover));
  const trouble = (spot: Spot) => (refused?.spot === spot ? refused.text : showing(spot) ? troubles[spot] : undefined);
  const by = user ? user.displayName || user.username : zh ? '你的名字' : 'Your name';
  const side = { draft: now, by, version: code ? now.inside?.version ?? '' : now.version.trim(), picture };

  if (phase === 'hello') {
    return (
      <div className="xsw-wrap" data-over={over || undefined}>
        <Hello sdk={sdk} wrong={wrong} onPick={(files) => void take(files)} onWay={goWay} />
        <Uploads />
        <Learn />
      </div>
    );
  }
  if (done) {
    return (
      <div className="xsw-wrap">
        <section className="xsp-two">
          <Sent done={done} onAgain={again} />
          <Side {...side} />
        </section>
        <Uploads />
        <Learn />
      </div>
    );
  }
  // 太大的、含有代码却不是 .zip 的：是这个文件的事，选好就说，不等到点投稿。
  const fileBad = wrong || (now.file && !tooBig(now.file) ? troubles.file ?? '' : asked === 'all' && !now.file ? troubles.file ?? '' : '');
  const label = task.busy
    ? now.way === 'later' ? (zh ? '正在建立…' : 'Creating…') : now.way === 'link' ? (zh ? '正在投稿…' : 'Sending…') : zh ? '正在上传…' : 'Uploading…'
    : now.way === 'later' ? (user ? (zh ? '建立页面' : 'Create the page') : zh ? '登录后建立页面' : 'Sign in to create it')
      : user ? (zh ? '投稿' : 'Send') : zh ? '登录后投稿' : 'Sign in to send';
  const note = task.busy
    ? zh ? '文件较大时需要几分钟，请不要关闭网页。' : 'Large files take a few minutes. Keep this page open.'
    : !user ? (zh ? '登录时，填写的内容会保留。' : 'What you filled in stays while you sign in.')
      : isPlatformAdmin(user) ? (zh ? '你是管理员，投稿后可能直接上架。' : 'You are an admin: it may go live right away.')
        : zh ? '由管理员审核，进度可以在这一页查看。' : 'An admin reviews it. Follow its progress on this page.';
  return (
    <form
      className="xsw-wrap xsp-two"
      data-over={over || undefined}
      noValidate
      onSubmit={(event) => {
        event.preventDefault();
        void send();
      }}
      onKeyDown={(event) => {
        // 投出去就收不回来：在输入框里按回车不算投稿。
        if (event.key === 'Enter' && event.target instanceof HTMLInputElement && event.target.type !== 'file') event.preventDefault();
      }}
    >
      <div className="xsp-sheet" inert={task.busy}>
        <h1 id="xsp-title" className="xs-serif" tabIndex={-1}>{say}</h1>
        <p className="xs-sr" role="status">{settled}</p>
        <p className="xsp-left">
          {left.length ? left.map((spot) => <button key={spot} type="button" className="xs-link" onClick={() => goTo(spot)}>{spotName(spot, zh)}</button>) : <span>{zh ? '以后仍可以在管理页里修改名称和简介。' : 'You can still change the name and description later.'}</span>}
        </p>
        <Strip draft={now} hand={hand} sdk={sdk} wrong={fileBad} onPick={(files) => void take(files)} onWay={goWay} />
        <Sheet draft={now} sdk={sdk} trouble={trouble} set={set} more={more} onMore={setMore} picture={picture} />
      </div>
      <Side {...side}>
        <div className="xsp-send">
          <button type="submit" className="xs-btn xs-btn--primary" aria-busy={task.busy || undefined}>{label}</button>
          <p>{note}</p>
          <Result said={task.said?.good ? null : task.said} />
        </div>
      </Side>
      {leave}
    </form>
  );
}

/** 开发者中心：投稿、看审核进度，写插件的教程和 SDK 也从这里进。 */
export function PublishPage() {
  const zh = useZh();
  const [params] = useSearchParams();
  const { sdk: on, pluginId } = submissionDefaults(params.toString());
  const sdk = useMemo<Sdk>(() => ({ on, id: pluginId }), [on, pluginId]);
  return (
    <Page title={zh ? '开发者中心' : 'Creators'} className="xsp">
      <Desk key={`${on}/${pluginId}`} sdk={sdk} />
    </Page>
  );
}
