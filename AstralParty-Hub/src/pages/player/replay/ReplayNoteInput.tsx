import { useState } from 'react';
import { clearsSavedReplay, type ReplayHistoryRecord } from './replayHistory';

type Props = {
  item: ReplayHistoryRecord;
  recent: boolean;
  current?: boolean;
  save: (key: string, value: string, original: string) => boolean;
};

/** A blank intermediate value (select all, backspace, type) must not unmount the editor. */
export function ReplayNoteInput({ item, recent, current, save }: Props) {
  const [draft, setDraft] = useState<{ value: string; original: string } | null>(null);
  const [failed, setFailed] = useState(false);
  const removesRecord = draft && clearsSavedReplay(item, recent, draft.value);
  const cancel = () => {
    setDraft(null);
    setFailed(false);
  };
  const commit = () => {
    if (!draft || draft.original === draft.value || save(item.key, draft.value, draft.original)) cancel();
    else setFailed(true);
  };

  return <>
    <input
      type="text"
      className="replay-input"
      style={{ flex: current ? '1 1 240px' : '1 1 200px', padding: '6px 10px', fontSize: 12.5 }}
      placeholder={current ? '为当前对局写一段复盘备注…' : '添加本局备注…'}
      aria-label={`对局 ${item.replayId} 备注`}
      value={draft?.value ?? item.note}
      maxLength={200}
      onChange={event => {
        setDraft({ value: event.target.value, original: draft?.original ?? item.note });
        setFailed(false);
      }}
      onBlur={() => { if (!removesRecord) commit(); }}
      onKeyDown={event => {
        if (event.nativeEvent.isComposing) return;
        if (event.key === 'Enter' && !removesRecord) event.currentTarget.blur();
        if (event.key === 'Escape') cancel();
      }}
    />
    {removesRecord && <>
      <span role="status">这局已超出最近记录，清空备注会一起移除这条记录。</span>
      <button type="button" className="btn btn-sm" onClick={commit}>清空并移除</button>
      <button type="button" className="btn btn-sm" onClick={cancel}>取消</button>
    </>}
    {failed && <span role="alert">备注未保存。
      <button type="button" className="btn btn-sm" onClick={cancel}>还原已保存的备注</button>
    </span>}
  </>;
}
