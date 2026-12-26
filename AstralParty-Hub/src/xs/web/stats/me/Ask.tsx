import { useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Wait } from '../../account/Wait';
import { useZh } from '../../shell';
import { readUid } from './facts';

/** 填 UID 的一行。uid 是现在看着的那个人；text 是一开始写在框里的。查谁由地址说了算，这里只管填。 */
export function Ask({ uid, written, text, busy, failed, wait, onAsk, onAgain, children }: {
  uid: string;
  /** 地址里写的是谁。 */
  written: string;
  text: string;
  busy: boolean;
  /** 上一次没有查到。 */
  failed: boolean;
  /** 查得太频繁，还要等几秒。 */
  wait: number;
  onAsk: (uid: string) => void;
  onAgain: () => void;
  children?: ReactNode;
}) {
  const zh = useZh();
  const box = useRef<HTMLInputElement>(null);
  const [typed, setTyped] = useState(text);
  const [from, setFrom] = useState({ written, text });
  /** 点过查询以后才说哪里不对，改一个字就收起来。 */
  const [bad, setBad] = useState(false);
  if (from.written !== written || from.text !== text) {
    setFrom({ written, text });
    // 地址换了人（返回、点了别的玩家），框里一定跟着换；只是读到了登录的是谁，已经动手填的不换。
    if (from.written !== written || typed === from.text) {
      setTyped(text);
      setBad(false);
    }
  }

  const now = readUid(typed);
  const same = Boolean(now.uid) && now.uid === uid;
  const waiting = same && busy;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!now.uid) {
      setBad(true);
      box.current?.focus();
      return;
    }
    if (waiting || wait > 0) return;
    // 手机上收起键盘，让出地方看结果。
    if (matchMedia('(pointer: coarse)').matches) box.current?.blur();
    if (same) onAgain();
    else onAsk(now.uid);
  };
  return (
    <form className="xsme-ask" role="search" aria-label={zh ? '查询战绩' : 'Look up a record'} onSubmit={submit}>
      <label className="xsl-search xsme-uid">
        <b>UID</b>
        <input
          ref={box}
          type="text"
          name="uid"
          inputMode="numeric"
          enterKeyHint="search"
          autoComplete="off"
          spellCheck={false}
          value={typed}
          aria-invalid={bad || undefined}
          aria-describedby={bad ? 'xsme-bad' : undefined}
          onChange={({ target }) => {
            setTyped(target.value);
            setBad(false);
          }}
          onFocus={({ currentTarget }) => currentTarget.select()}
        />
      </label>
      <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={waiting || wait > 0 || undefined} aria-busy={waiting || undefined}>
        {waiting ? (zh ? '正在查询…' : 'Looking up…') : <>{same && failed ? (zh ? '重试' : 'Try again') : zh ? '查询战绩' : 'Look up'}<Wait seconds={wait} /></>}
      </button>
      {children}
      {bad && <p id="xsme-bad" className="xsw-error" role="alert">{now.bad ? (zh ? 'UID 是最多 18 位的数字，不带字母和符号。' : 'A UID is digits only, up to 18 of them.') : zh ? '请先填写 UID。' : 'Enter a UID first.'}</p>}
    </form>
  );
}
