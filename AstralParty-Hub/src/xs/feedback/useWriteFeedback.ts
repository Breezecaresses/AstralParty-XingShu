import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { FeedbackSeed } from '../../shared/feedbackLink';
import { usePlatformAccount } from '../../shared/platformAccountClient';
import type { Said } from '../web/form/useSaving';
import { readNickname, saveNickname } from '../web/guest';
import { useZh } from '../web/shell';
import { whyNot } from '../web/whyNot';
import { claimed, hasWords, keepDraft, openDraft, pick, readDraft, useMe, type Kept } from './draft';
import { fbTroublesOf, seeded, SYSTEM_TARGETS, type FeedbackDraft } from './facts';
import { hushFailed, sendFeedback, useSending, type Sending } from './sending';
import { modOf, type TargetMod } from './targets';
import { writeWords } from './writeWords';

/** 为什么没有提交成功。说不准的，先叫人去看一眼，免得交两遍。 */
export const sendTrouble = ({ unsure, reason }: Sending, zh: boolean) =>
  unsure ? writeWords(zh).maybe : whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.', { keep: true });

/**
 * 写一条反馈要用的：草稿、哪里没填对、提交，网页和启动器共用。
 * seed 是已经知道的，先替人填上；版本晚一点才读到的，读到了再填，自己改过的不动。mods 是清单里的模组。
 * 交上去以后怎么样由 useSending 告诉外面：那时表单可能已经关掉了。
 */
export function useWriteFeedback({ seed, mods }: { seed: FeedbackSeed; mods: readonly TargetMod[] }) {
  const zh = useZh();
  const { loaded } = usePlatformAccount();
  const me = useMe();
  /** 替人填好的一份。 */
  const filled = (kept: Kept): Kept => {
    const found = modOf(mods, seed.mod);
    const sys = SYSTEM_TARGETS.find((s) => s.id === seed.mod);
    const name = found?.name ?? (sys ? (zh ? sys.zh : sys.en) : seed.mod ?? '');
    return { ...kept, draft: seeded(kept.draft, { ...seed, mod: found?.id ?? seed.mod }, name, kept.ownVersion) };
  };
  /** 正写着的，连同是给谁看的。放在一起：分开放时，React 可能只换上其中一个，上一个人写的又会画出来。 */
  const [held, setHeld] = useState(() => ({ me, cur: filled(readDraft()) }));
  const [checked, setChecked] = useState(false);
  let { cur } = held;
  // 写着的时候登录变了：不归现在的人看的，在画出来以前就换掉；变成没有登录的接着写。
  if (held.me !== me) {
    const next = claimed(pick([me.guest ? { ...cur, guest: true } : cur, readDraft()], me), me);
    const same = next.draft === cur.draft;
    if (!same) setChecked(false);
    cur = same ? next : filled(next);
    setHeld({ me, cur });
  }
  useEffect(openDraft, []);
  const now = cur.draft;
  const setNow = (next: (draft: FeedbackDraft) => FeedbackDraft) => setHeld((last) => {
    const draft = next(last.cur.draft);
    return draft === last.cur.draft ? last : { ...last, cur: { ...last.cur, draft } };
  });
  /** 正在用输入法拼标题：拼到一半的字母不拿去找相似的。 */
  const [spelling, setSpelling] = useState(false);
  const [saved] = useState(readNickname);
  const name = cur.nick ?? saved;
  const form = useRef<HTMLFormElement>(null);
  const sending = useSending();
  const busy = sending.at === 'busy';

  // 冷启动深链带入 ?mod=xxx 时，工坊清单稍后到达则自动把原始 ID 解析为可读模组名。
  useEffect(() => {
    if (!now.targetModId || (now.targetModName && now.targetModName !== now.targetModId)) return;
    const found = modOf(mods, now.targetModId);
    if (found?.name) {
      setNow((cur) => (cur.targetModId === now.targetModId ? { ...cur, targetModId: found.id, targetModName: found.name } : cur));
    }
  }, [mods, now.targetModId, now.targetModName]);

  const { version } = seed;
  useEffect(() => {
    if (version) setHeld((last) => (last.cur.ownVersion || last.cur.draft.appVersion === version ? last : { ...last, cur: { ...last.cur, draft: { ...last.cur.draft, appVersion: version } } }));
  }, [version]);

  const change = (next: Partial<Kept>) => {
    const to: Kept = { ...cur, ...next, owner: me.guest ? cur.owner : me, guest: me.guest };
    setHeld({ me, cur: to });
    keepDraft(to);
    // 都删光了，上一次为什么没有成功也不用再说。
    if (!hasWords(to.draft)) hushFailed();
  };
  const edit = (next: Partial<FeedbackDraft>) =>
    change({
      draft: { ...now, ...next },
      // 改回和替人填的一样，就还算没有改过。
      ownVersion: next.appVersion === undefined ? cur.ownVersion : next.appVersion.trim() !== (version ?? ''),
    });

  const selectTarget = (val: string) => {
    if (!val) {
      edit({ targetModId: '', targetModName: '' });
      return;
    }
    const sys = SYSTEM_TARGETS.find((s) => s.id === val);
    if (sys) {
      edit({ targetModId: sys.id, targetModName: zh ? sys.zh : sys.en });
      return;
    }
    const found = mods.find((m) => m.id === val);
    edit({ targetModId: val, targetModName: found?.name ?? val });
  };

  const send = (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setChecked(true);
    const first = Object.keys(fbTroublesOf(now, zh))[0];
    if (first) {
      form.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }
    if (me.guest) saveNickname(name.trim());
    keepDraft(cur);
    void sendFeedback({
      kind: now.kind,
      platform: now.platform,
      targetModId: now.targetModId.trim(),
      targetModName: now.targetModName.trim(),
      appVersion: now.appVersion.trim(),
      title: now.title.trim(),
      detail: now.detail.trim(),
      contact: now.contact.trim(),
      guestName: me.guest ? name.trim() : undefined,
    }, now);
  };

  /** 没有成功的原因。成功了表单就收起来，不在这里说。 */
  const said: Said | null = sending.at === 'failed' ? { good: false, text: sendTrouble(sending, zh) } : null;

  return {
    form,
    now,
    edit,
    selectTarget,
    /** 选着的是清单里有的。从旧版本的启动器带来、清单里没有的，下拉框里要另加一项，看得到填的是什么。 */
    known: !now.targetModId || SYSTEM_TARGETS.some((s) => s.id === now.targetModId) || mods.some((m) => m.id === now.targetModId),
    troubles: checked ? fbTroublesOf(now, zh) : {},
    /** 拿去找相似的标题，正在拼字时是空的。 */
    asking: spelling ? null : now.title,
    /** 放在标题那一格上。 */
    spell: { onCompositionStart: () => setSpelling(true), onCompositionEnd: () => setSpelling(false) },
    /** 没有登录，要写昵称。登录了、账号没有读到的不算。 */
    guest: loaded && me.guest,
    name,
    rename: (nick: string) => change({ nick }),
    busy,
    said,
    send,
  };
}
