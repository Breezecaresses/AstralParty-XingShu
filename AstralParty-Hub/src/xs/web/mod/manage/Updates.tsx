import { useEffect, useMemo, useRef, useState } from 'react';
import { getPlatformAccountSnapshot, updateWorkshopProject } from '../../../../shared/platformAccountClient';
import type { WorkshopChangelogEntry, WorkshopModItem } from '../../../../shared/workshopClient';
import { Mark } from '../../../launcher/Glyph';
import { inTurn } from '../../inTurn';
import { useZh } from '../../shell';
import { TwoStep } from '../../TwoStep';
import { textTrouble } from '../../form/edits';
import { handFocus } from '../../focus';
import { Field, Result, Rows, SaveRow } from '../../form/parts';
import type { Said } from '../../form/useSaving';
import { Prose } from '../ProseView';
import { readDetail } from '../readDetail';
import { dayOf } from '../when';
import { Part } from './Part';
import { addUpdate, dateOf, MOST_UPDATES, removeUpdate, replaceUpdate, sameUpdate, updateKeys, updateRows, versionToTell } from './rules';
import { useForm, useManage, useTask } from './useManage';

/** 提到某一条时怎么称呼。很多标题开头已经写着版本号，不重复写。 */
const titleOf = ({ version, title }: WorkshopChangelogEntry) => (title.includes(version) ? title : `${version} ${title}`.trim());

/**
 * 服务器每次收的都是整份记录，后保存的会盖掉先保存的。
 * 所以保存前先读一次最新的，在它上面改，免得把另一个网页里刚写的那条盖掉。
 * 这一页里接连保存几条时排着队来：上一条还没有存好就去读，读到的是旧的，会把它盖掉。
 */
function saveList(item: WorkshopModItem, change: (list: readonly WorkshopChangelogEntry[], latest: WorkshopModItem) => WorkshopChangelogEntry[]): Promise<WorkshopModItem> {
  return inTurn(`updates:${item.id}`, async () => {
    const { item: latest } = await readDetail(item.id, getPlatformAccountSnapshot().token);
    if (!latest) throw new Error();
    return updateWorkshopProject(item.id, { changelog: change(latest.changelog ?? [], latest) });
  });
}

type Draft = Pick<WorkshopChangelogEntry, 'version' | 'title' | 'notes'>;

/**
 * 写一条记录，新增和修改用的是同一张表。修改旧记录时只查改动过的几项：以前有的没写说明，不逼着现在补。
 * 保存好以后这张表就收起来了，等的时候再写的会丢，所以那几秒不能改。
 * stuck：已经没有地方可以保存了，写的内容还留着给人复制。warning 写为什么。
 */
function Write({ base, fresh = false, stuck = false, label, warning, job, onSaved, onClose }: {
  base: Draft;
  fresh?: boolean;
  stuck?: boolean;
  label: string;
  warning?: string;
  job: (draft: Draft) => Promise<WorkshopModItem>;
  onSaved: (draft: Draft) => void;
  onClose: () => void;
}) {
  const zh = useZh();
  const { form, now, dirty, troubles, busy, said, set, save } = useForm('updates', base, (draft, changes) => ({
    version: fresh || changes.version !== undefined ? textTrouble(draft.version, { least: 1 }, zh) : '',
    title: fresh || changes.title !== undefined ? textTrouble(draft.title, { least: 1, most: 80 }, zh) : '',
    notes: fresh || changes.notes !== undefined ? textTrouble(draft.notes, { least: 1, most: 600 }, zh) : '',
  }));

  // 打开以后直接能写：焦点放在第一个空着的框里。
  useEffect(() => {
    const boxes = Array.from(form.current?.querySelectorAll<HTMLInputElement | HTMLTextAreaElement>('.xs-input') ?? []);
    (boxes.find((box) => !box.value) ?? boxes[0])?.focus();
  }, [form]);

  return (
    <form
      ref={form}
      className="xsf-form"
      noValidate
      onSubmit={(event) => {
        const draft = { version: now.version.trim(), title: now.title.trim(), notes: now.notes.trim() };
        if (stuck) event.preventDefault();
        else void save(event, () => job(draft), '').then((item) => item && onSaved(draft));
      }}
    >
      <Field label={zh ? '版本号' : 'Version'} trouble={troubles.version}>
        {(control) => <input {...control} className="xs-input" autoComplete="off" spellCheck={false} readOnly={busy} value={now.version} onChange={(event) => set({ version: event.target.value })} />}
      </Field>
      <Field label={zh ? '标题' : 'Title'} text={now.title} most={80} trouble={troubles.title} hint={zh ? '用一句话写清这一版最重要的变化。' : 'The most important change, in one sentence.'}>
        {(control) => <input {...control} className="xs-input" autoComplete="off" readOnly={busy} value={now.title} onChange={(event) => set({ title: event.target.value })} />}
      </Field>
      <Field label={zh ? '说明' : 'Notes'} text={now.notes} most={600} trouble={troubles.notes}>
        {(control) => <textarea {...control} className="xs-input" rows={5} readOnly={busy} value={now.notes} onChange={(event) => set({ notes: event.target.value })} />}
      </Field>
      {warning && <p className="xsw-error">{warning}</p>}
      <SaveRow label={label} dirty={dirty && !stuck} busy={busy} said={said}>
        {!busy && (dirty
          ? <TwoStep className="xs-btn xs-btn--quiet" label={zh ? '取消' : 'Cancel'} sure={zh ? '确定放弃填写的内容？' : 'Discard what you wrote?'} onSure={onClose} />
          : <button type="button" className="xs-btn xs-btn--quiet" onClick={onClose}>{zh ? '取消' : 'Cancel'}</button>)}
      </SaveRow>
    </form>
  );
}

/** 表收起来以后，焦点回到打开它的那个按钮上。 */
function useOpener(open: boolean, from = open) {
  const button = useRef<HTMLButtonElement>(null);
  const before = useRef(from);
  useEffect(() => {
    if (before.current && !open) handFocus(button.current);
    before.current = open;
  }, [open]);
  return button;
}

/**
 * 一条记录，open 时是正在修改。gone：清单里已经没有它了，写到一半的内容还留着。
 * saved 是刚保存好的那句话：内容改了就是另一条记录，这一行会重新出现一次，结果由外面交进来。
 */
function Entry({ entry, open, gone, saved, onOpen, onSaved, onGone }: {
  entry: WorkshopChangelogEntry;
  open: boolean;
  gone: boolean;
  saved: Said | null;
  onOpen: (on: boolean) => void;
  onSaved: (next: WorkshopChangelogEntry) => void;
  onGone: (text: string, box: Element | null | undefined) => void;
}) {
  const zh = useZh();
  const { item } = useManage();
  const { busy, said, run } = useTask('updates');
  const opener = useOpener(open, Boolean(saved));
  const base = useMemo<Draft>(() => ({ version: entry.version, title: entry.title, notes: entry.notes }), [entry]);
  const lost = zh ? '这条记录已经在别处修改或删除，不能在这里保存。需要保留的文字请先复制，再重新载入这一页。' : 'This entry was changed or deleted elsewhere, so it cannot be saved here. Copy any text you need, then reload the page.';

  if (open) {
    return (
      <li>
        <Write
          base={base}
          stuck={gone}
          warning={gone ? lost : ''}
          label={zh ? '保存这条记录' : 'Save this entry'}
          job={(draft) => saveList(item, (list) => {
            const next = replaceUpdate(list, entry, { ...entry, ...draft });
            if (!next) throw new Error(lost);
            return next;
          })}
          onSaved={(draft) => onSaved({ ...entry, ...draft })}
          onClose={() => onOpen(false)}
        />
      </li>
    );
  }
  return (
    <li>
      <p className="xsf-row-head">
        <strong>{entry.version}</strong>
        <span>{entry.title}</span>
        <time dateTime={entry.date}>{dayOf(entry.date, zh)}</time>
      </p>
      {entry.notes.trim() && <details className="xsm-more"><summary>{zh ? '说明' : 'Notes'}<Mark name="down" /></summary><Prose text={entry.notes} /></details>}
      <div className="xsf-save">
        <button ref={opener} type="button" className="xs-btn xs-btn--outline" disabled={busy} aria-label={zh ? `修改“${titleOf(entry)}”` : `Edit “${titleOf(entry)}”`} onClick={() => onOpen(true)}>{zh ? '修改' : 'Edit'}</button>
        <TwoStep
          className="xs-btn xs-btn--quiet"
          label={zh ? '删除' : 'Delete'}
          sure={zh ? '确定删除这条记录？' : 'Delete this entry?'}
          busy={busy}
          onSure={() => {
            const text = zh ? `已删除“${titleOf(entry)}”。` : `Deleted “${titleOf(entry)}”.`;
            void run(() => saveList(item, (list) => {
              const next = removeUpdate(list, entry);
              if (!next) throw new Error(lost);
              return next;
            }), text).then((next) => (next ? onGone(text, opener.current?.closest('li')) : handFocus(opener.current)));
          }}
        />
        <Result said={said ?? saved} />
      </div>
    </li>
  );
}

/** 更新记录：新增、修改、删除，每条单独保存。 */
export function Updates() {
  const zh = useZh();
  const { item, took } = useManage();
  const [adding, setAdding] = useState(false);
  /** 刚才做成的事。key 是哪一条，那一条还在就写在它旁边，不在了写在最上面。没有话说的，是刚收起来的那一条。 */
  const [last, setLast] = useState<{ key: string; said: Said } | null>(null);
  /** 正在修改的几条。按内容认，别处改掉了也还记得原来的样子。 */
  const [editing, setEditing] = useState<ReadonlyMap<string, { entry: WorkshopChangelogEntry; at: number }>>(new Map());
  const opener = useOpener(adding);
  const list = item.changelog ?? [];
  const rows = updateRows(list, editing);
  const beside = Boolean(last && rows.some((row) => row.key === last.key));
  const edit = (key: string, one: { entry: WorkshopChangelogEntry; at: number } | null) => setEditing((old) => {
    const next = new Map(old);
    if (one) next.set(key, one);
    else next.delete(key);
    return next;
  });
  const base = useMemo<Draft>(() => ({ version: versionToTell(item), title: '', notes: '' }), [item]);
  const { dropped } = addUpdate(list, { version: '', date: '', title: '', notes: '' });
  const warning = !dropped.length ? '' : zh
    ? `最多保留 ${MOST_UPDATES} 条。添加以后，${dropped.length > 1 ? `最早的 ${dropped.length} 条` : `最早的一条“${titleOf(dropped[0])}”`}会被去掉。`
    : `At most ${MOST_UPDATES} entries are kept. Adding this one removes ${dropped.length > 1 ? `the ${dropped.length} oldest` : `the oldest, “${titleOf(dropped[0])}”`}.`;

  // 会去掉哪一条，要先说过才能去掉。填写的时候别处又多了一条，去掉的就不是说好的那条了，这时停下来让作者再看一眼。
  const add = (draft: Draft) => saveList(item, (now, latest) => {
    const next = addUpdate(now, { ...draft, date: dateOf(new Date()) });
    if (next.dropped.some((entry) => !dropped.some((told) => sameUpdate(told, entry)))) {
      took(latest);
      throw new Error(zh ? '更新记录刚刚在别处有改动，这一条还没有添加。请核对上面会去掉的是哪一条，再添加一次。' : 'The list was just changed elsewhere, so nothing was added yet. Check which entry will be removed, then add it again.');
    }
    return next.list;
  });

  return (
    <Part id="updates" title={zh ? '更新记录' : 'Updates'} lead={zh ? '每个版本有哪些变化。显示在模组页上，新的在前。' : 'What changed in each version. Shown on the mod page, newest first.'}>
      {adding ? (
        <Write
          fresh
          base={base}
          label={zh ? '添加这条记录' : 'Add this entry'}
          warning={warning}
          job={add}
          onSaved={() => {
            setAdding(false);
            setLast({ key: '', said: { good: true, text: zh ? '已添加。' : 'Added.' } });
          }}
          onClose={() => setAdding(false)}
        />
      ) : (
        <div className="xsf-save">
          <button ref={opener} type="button" className="xs-btn xs-btn--outline" onClick={() => { setAdding(true); setLast(null); }}>{zh ? '添加更新记录' : 'Add an entry'}</button>
          <Result said={beside ? null : (last?.said ?? null)} />
        </div>
      )}
      {rows.length > 0 ? (
        <Rows list={rows} more={zh ? `显示全部 ${list.length} 条` : `Show all ${list.length}`} keep={(row) => row.open || row.key === last?.key}>
          {({ key, entry, open, gone }, at) => (
            <Entry
              key={key}
              entry={entry}
              open={open}
              gone={gone}
              saved={last?.key === key ? last.said : null}
              onOpen={(on) => {
                edit(key, on ? { entry, at } : null);
                // 收起来以后这一行还要在：排在后面的，不改的时候本来是不列出来的，焦点要回到它的按钮上。
                setLast(on || gone ? null : { key, said: { good: true, text: '' } });
                // 清单里已经没有的，收起来以后整行都不在了。
                if (gone) document.getElementById('xsm-updates-title')?.focus({ preventScroll: true });
              }}
              onSaved={(next) => {
                edit(key, null);
                setLast({ key: updateKeys([next])[0], said: { good: true, text: zh ? '已保存。' : 'Saved.' } });
              }}
              onGone={(text, box) => {
                setLast({ key: '', said: { good: true, text } });
                handFocus(document.getElementById('xsm-updates-title'), box);
              }}
            />
          )}
        </Rows>
      ) : (
        <p className="xsf-fine">{zh ? '尚未写过更新记录。' : 'No entries yet.'}</p>
      )}
    </Part>
  );
}
