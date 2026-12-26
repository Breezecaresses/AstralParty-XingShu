import { useEffect, useId, useRef, useState, type ReactNode, type RefObject } from 'react';
import type { WorkshopArchiveFileInfo } from '../../../shared/workshopClient';
import { sizeOf } from '../mod/when';
import { useMiddle } from '../mods/Rows';
import { Lens } from '../shapes';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { handFocus, mainSpot } from '../focus';
import { useSettled } from '../useSettled';
import { useSlash } from '../useSlash';
import { momentOf, pagesOf, stampOf, stateName } from './rules';
import type { Reading } from './useRead';

/** 后台几格共用的小部件：筛选、搜索、读取的情况、翻页、文件清单。 */

/** 一排筛选。count 不写的就不标个数。 */
export function Filter({ label, value, steps, onChange }: { label: string; value: string; steps: ReadonlyArray<{ id: string; label: string; count?: number }>; onChange: (id: string) => void }) {
  const box = useRef<HTMLDivElement>(null);
  useMiddle(box, value);
  return (
    <div ref={box} className="xsl-types" role="group" aria-label={label}>
      {steps.map((step) => (
        <button key={step.id} type="button" aria-pressed={step.id === value} onClick={() => step.id !== value && onChange(step.id)}>{step.label}{step.count !== undefined && <b>{step.count.toLocaleString('en-US')}</b>}</button>
      ))}
    </div>
  );
}

const SOON = 300;

/** 搜索框。停下来一会儿才去问服务器，按回车马上问；正在拼中文时不问。按 / 到这里。 */
export function Search({ value, label, placeholder, onSearch }: { value: string; label: string; placeholder: string; onSearch: (text: string) => void }) {
  const [text, setText] = useState(value);
  const [composing, setComposing] = useState(false);
  const field = useRef<HTMLInputElement>(null);
  const send = useRef(onSearch);
  useEffect(() => {
    send.current = onSearch;
  });
  useSlash(field);
  const asked = text.trim();
  useEffect(() => {
    if (composing || asked === value) return undefined;
    const timer = window.setTimeout(() => send.current(asked), asked ? SOON : 0);
    return () => window.clearTimeout(timer);
  }, [asked, composing, value]);
  return (
    <label className="xsl-search">
      <Lens />
      <input
        ref={field}
        type="search"
        value={text}
        enterKeyHint="search"
        placeholder={placeholder}
        aria-label={label}
        onChange={(event) => setText(event.target.value)}
        onCompositionStart={() => setComposing(true)}
        onCompositionEnd={() => setComposing(false)}
        onKeyDown={(event) => {
          if (event.key === 'Enter' && !event.nativeEvent.isComposing && event.keyCode !== 229 && asked !== value) onSearch(asked);
        }}
      />
    </label>
  );
}

/**
 * 清单上面的一行：读得怎么样、一共多少。没有读到的写原因和重试。
 * said 是读到以后写的那一句；没有读到过、也还没有读到时，写“正在读取”。next 是读到的东西：“重试”跟着就没有了，焦点交给它。
 */
export function Told({ read, said, next }: { read: Pick<Reading<unknown>, 'data' | 'old' | 'busy' | 'trouble' | 'again'>; said: string; next?: RefObject<HTMLElement | null> }) {
  const zh = useZh();
  const { data, old, busy, trouble, again } = read;
  const retry = useOnce(again);
  const text = trouble ? '' : data === undefined || old ? (zh ? '正在读取…' : 'Loading…') : said;
  const told = useSettled(text);
  const before = useRef(trouble);
  useEffect(() => {
    if (before.current && !trouble) handFocus(next?.current ?? mainSpot());
    before.current = trouble;
  }, [next, trouble]);
  return (
    <>
      {trouble ? (
        <div className="xsw-error xsg-trouble" role="alert">
          <p>{trouble}</p>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在重试…' : 'Trying again…') : zh ? '重试' : 'Try again'}</button>
        </div>
      ) : <p className="xsg-said" aria-hidden="true">{text}</p>}
      <p className="xs-sr" role="status">{told}</p>
    </>
  );
}

/** 时间。指着看得到完整的年月日。 */
export function Stamp({ at }: { at: string | number | null | undefined }) {
  const zh = useZh();
  const ms = momentOf(at);
  if (ms === null) return null;
  return <time dateTime={new Date(ms).toISOString()} title={new Date(ms).toLocaleString(zh ? 'zh-CN' : 'en-US')}>{stampOf(ms, zh)}</time>;
}

/** 处理到哪一步。待审核的是黄的，其余的只有描边。 */
export const State = ({ status }: { status?: string }) => <span className="xsg-state" data-on={status === 'pending' || undefined}>{stateName(status, useZh())}</span>;

/** 一项：名字和内容。宽的地方名字写在最上面那一行表头里，这里的只给读屏软件听；手机上没有表头，就写出来。 */
export const Cell = ({ name, className = '', children }: { name: string; className?: string; children: ReactNode }) => (
  <div className={`xsg-cell ${className}`}><b>{name}</b>{children}</div>
);

/** 表头。只给眼睛看：每一格自己带着名字。 */
export const Heads = ({ names }: { names: readonly string[] }) => <div className="xsg-heads" aria-hidden="true">{names.map((name) => <span key={name}>{name}</span>)}</div>;

const FEW = 8;

/** 压缩包里的文件。代码和要当心的一定写出来，图片这些多了就收起来。 */
export function Files({ files, name }: { files: readonly WorkshopArchiveFileInfo[]; name: string }) {
  const zh = useZh();
  const [all, setAll] = useState(false);
  const box = useRef<HTMLUListElement>(null);
  const id = useId();
  const odd = files.filter((file) => file.suspiciousPe).length;
  const code = files.filter((file) => file.isDll).length;
  const shown = all ? files : files.filter((file, i) => i < FEW || file.isDll || file.suspiciousPe);
  // 展开以后，焦点到新出现的第一个文件上。
  useEffect(() => {
    const next = all && box.current?.children[FEW];
    if (next instanceof HTMLElement && document.activeElement === document.body) next.focus({ preventScroll: true });
  }, [all]);
  if (!files.length) return null;
  return (
    <section className="xsg-files" aria-labelledby={id}>
      <h4 id={id}><span className="xs-sr">{name} </span>{zh ? `压缩包里的文件，共 ${files.length} 个${code ? `，其中 ${code} 个 DLL` : ''}` : `${files.length} file${files.length === 1 ? '' : 's'} in the archive${code ? `, ${code} DLL` : ''}`}</h4>
      {odd > 0 && <p><strong>{zh ? `有 ${odd} 个文件的扩展名不是程序，里面却是程序。请先弄清楚它是什么。` : `${odd === 1 ? '1 file hides' : `${odd} files hide`} a program behind another extension. Find out what it is first.`}</strong></p>}
      {(code > 0 || odd > 0) && <p>{zh ? '请下载以后反编译核对，重点看 Assembly.Load、反射、Process 和网络请求。通过时会带上这一份的 SHA-256，审核期间换了文件就不会通过。' : 'Decompile it and check for Assembly.Load, reflection, Process and network calls. Approval is tied to this SHA-256, so a swapped file will not get through.'}</p>}
      <ul ref={box}>
        {shown.map((file) => (
          <li key={file.name} tabIndex={-1} data-odd={file.suspiciousPe || undefined}>
            <code>{file.name}</code>
            {file.suspiciousPe ? <span className="xs-tag">{zh ? '可疑程序' : 'Suspicious'}</span> : file.isDll && <span className="xs-tag">DLL</span>}
            <span>{sizeOf(file.sizeBytes)}</span>
            {file.sha256 && <code title={file.sha256}>{file.sha256.slice(0, 16)}</code>}
            {file.assemblyName && <small>{file.assemblyName}</small>}
          </li>
        ))}
      </ul>
      {shown.length < files.length && <button type="button" className="xs-btn xs-btn--quiet" onClick={() => setAll(true)}>{zh ? `显示全部 ${files.length} 个文件` : `Show all ${files.length} files`}</button>}
    </section>
  );
}

/** 翻页。页数多的可以直接填第几页。 */
export function Pages({ page, pages, label, onTurn }: { page: number; pages: number; label: string; onTurn: (page: number) => void }) {
  const zh = useZh();
  const [text, setText] = useState('');
  if (pages <= 1) return null;
  const go = (to: number) => {
    const next = Math.min(pages, Math.max(1, to));
    if (next !== page) onTurn(next);
  };
  return (
    <nav className="xsg-pages" aria-label={label}>
      <button type="button" className="xs-btn xs-btn--outline" aria-disabled={page <= 1 || undefined} onClick={() => go(page - 1)}>{zh ? '上一页' : 'Previous'}</button>
      <ol>
        {pagesOf(page, pages).map((one, i) => (one
          ? <li key={one}><button type="button" aria-current={one === page ? 'page' : undefined} aria-label={zh ? `第 ${one} 页` : `Page ${one}`} onClick={() => go(one)}>{one}</button></li>
          : <li key={`gap-${i}`} aria-hidden="true">…</li>))}
      </ol>
      <span className="xsg-pages-now">{zh ? `第 ${page} 页，共 ${pages} 页` : `Page ${page} of ${pages}`}</span>
      <button type="button" className="xs-btn xs-btn--outline" aria-disabled={page >= pages || undefined} onClick={() => go(page + 1)}>{zh ? '下一页' : 'Next'}</button>
      {pages > 7 && (
        <form
          onSubmit={(event) => {
            event.preventDefault();
            if (/^\s*\d+\s*$/u.test(text)) go(Number(text));
            setText('');
          }}
        >
          <label>{zh ? '跳到第' : 'Go to page'}<input className="xs-input" inputMode="numeric" value={text} onChange={(event) => setText(event.target.value)} />{zh ? '页' : ''}</label>
          <button type="submit" className="xs-btn xs-btn--quiet">{zh ? '跳转' : 'Go'}</button>
        </form>
      )}
    </nav>
  );
}

/** 翻了页，新的一页读到以后回到清单开头，焦点也放到那里。 */
export function useTurned(top: RefObject<HTMLElement | null>, ready: boolean) {
  const turned = useRef(false);
  useEffect(() => {
    if (!turned.current || !ready) return;
    turned.current = false;
    top.current?.scrollIntoView({ block: 'start' });
    top.current?.focus({ preventScroll: true });
  });
  return () => {
    turned.current = true;
  };
}
