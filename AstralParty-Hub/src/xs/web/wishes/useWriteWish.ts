import { useRef, useState, type FormEvent } from 'react';
import { usePlatformAccount } from '../../../shared/platformAccountClient';
import { whoOf } from '../../feedback/facts';
import { readNickname, saveNickname } from '../guest';
import { useZh } from '../shell';
import { whyNot } from '../whyNot';
import { EMPTY_WISH, wishTroublesOf, type WishDraft } from './facts';
import { sendWish, useWishSending } from './wishSending';

/** 写到一半关掉，再打开还在。换了账号就不给看。 */
let draft: WishDraft = EMPTY_WISH;
let by = '';
let nick: string | null = null;

/** 没有成功的原因。 */
export const wishTrouble = (reason: unknown, zh: boolean) =>
  whyNot(reason, zh, zh ? '没有成功，请稍后重试。' : 'That did not work. Please try again later.', { keep: true });

/** 许一个愿要用的：草稿、哪里没填对、提交，网页和启动器共用。结果从 useWishSending 听。 */
export function useWriteWish() {
  const zh = useZh();
  const account = usePlatformAccount();
  const { user, loaded } = account;
  const who = String(user?.id ?? '');
  const [held, setHeld] = useState(() => ({ who, now: !by || by === who ? draft : EMPTY_WISH }));
  const [name, setName] = useState(() => nick ?? readNickname());
  const [checked, setChecked] = useState(false);
  let { now } = held;
  if (held.who !== who) {
    // 写着的时候切换账号或退出登录：游客草稿可以带进登录，其他账号写的不能暴露给当前人。
    const next = held.who === '' && who !== '' ? held.now : !by || by === who ? draft : EMPTY_WISH;
    if (held.who === '' && who !== '' && by === '') {
      draft = next;
      by = who;
    }
    if (next !== now) setChecked(false);
    now = next;
    setHeld({ who, now: next });
  }
  const form = useRef<HTMLFormElement>(null);
  const sending = useWishSending(who);
  const busy = sending.at === 'busy';

  const edit = (next: Partial<WishDraft>) => {
    draft = { ...now, ...next };
    by = who;
    setHeld({ who, now: draft });
  };

  const send = (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setChecked(true);
    const first = Object.keys(wishTroublesOf(now, zh))[0];
    if (first) {
      form.current?.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
      return;
    }
    if (!user) saveNickname(name.trim());
    const sentDraft = now;
    void sendWish(
      {
        category: now.category,
        platform: now.platform,
        title: now.title.trim(),
        detail: now.detail.trim(),
        referenceNote: now.referenceNote.trim(),
        guestName: user ? undefined : name.trim(),
      },
      who,
      whoOf(account),
      () => {
        // 途中换了账号，另一个人可能已经在写了，他的留着。
        if (draft !== sentDraft) return;
        draft = EMPTY_WISH;
        by = '';
        nick = null;
      },
    );
  };

  return {
    form,
    now,
    edit,
    troubles: checked ? wishTroublesOf(now, zh) : {},
    /** 没有登录，要写昵称。 */
    guest: loaded && !user,
    name,
    rename: (next: string) => {
      nick = next;
      setName(next);
    },
    busy,
    said: sending.at === 'failed' ? { good: false, text: wishTrouble(sending.reason, zh) } : null,
    send,
  };
}

/** 许愿时那几项的名字和说明，网页和启动器写的是同一份。 */
export const wishWords = (zh: boolean) =>
  zh
    ? {
        category: '想要的类别',
        platform: '希望支持哪一端',
        title: '一句话说出最想要的 Mod',
        titleHint: '例如：合作模式一键标点路线 / 某角色全套换肤',
        detail: '期望实现的效果与场景',
        detailNote: '写清楚在局内或大厅里想要什么效果，方便作者评估实现难度。所有人都能看到并为你投票。',
        ref: '涉及角色或灵感参考（可选）',
        refHint: '例如：阿兰娜、类似手牌监视的浮窗风格',
        name: '昵称（可以不填）',
        signIn: '登录后用自己的名字，换了设备也能收到回复提醒',
        send: '放进许愿台',
        sending: '正在许愿…',
        still: '刚才许的愿正在提交…',
        failed: '刚才许的愿没有提交成功。',
        goOn: '接着写',
        sent: '愿望已经放进许愿台，你也自动投上了第一票！官方回复后会提醒你。',
      }
    : {
        category: 'Category',
        platform: 'Target platform',
        title: 'What mod do you want most?',
        titleHint: 'For example: Co-op route ping overlay or character skin pack',
        detail: 'How should it work?',
        detailNote: 'Describe what you want it to do so creators can gauge scope. Everyone can read and vote on it.',
        ref: 'Character or inspiration (optional)',
        refHint: 'e.g. Character name or reference style',
        name: 'Your name (optional)',
        signIn: 'Sign in to use your own name and get replies on any device',
        send: 'Post wish',
        sending: 'Sending…',
        still: 'Your wish is being sent…',
        failed: 'Your wish was not sent. ',
        goOn: 'Continue',
        sent: 'Your wish is live with your first vote. You will be told when there is a reply.',
      };
