import { useLayoutEffect, useRef, type RefObject } from 'react';
import type { PlatformGameBinding } from '../../../../shared/platformAccountClient';
import { plainRichGameName } from '../../../../shared/richGameName';
import { Mark } from '../../../launcher/Glyph';
import { initialOf } from '../../Avatar';
import { useZh } from '../../shell';
import { channelOf } from '../Games';

/** 看的是哪个游戏账号。绑了几个的，整块点开可以换。 */
export function Who({ bindings, binding, name, level, switched, onChange }: {
  bindings: readonly PlatformGameBinding[];
  binding: PlatformGameBinding;
  /** 战绩里带来的名字，比绑定时记下的新。 */
  name?: string;
  level?: number;
  /** 刚换过账号，这一块是重新画出来的：焦点放回下拉框，方向键才能接着往下选。 */
  switched: RefObject<boolean>;
  onChange: (id: string) => void;
}) {
  const zh = useZh();
  const list = useRef<HTMLSelectElement>(null);
  useLayoutEffect(() => {
    if (!switched.current) return;
    switched.current = false;
    list.current?.focus({ preventScroll: true });
  }, [switched]);
  const shown = plainRichGameName(name || binding.gameNick, binding.gameUid);
  return (
    <div className="xsr-who" data-many={bindings.length > 1 || undefined}>
      <span className="xs-serif" aria-hidden="true">{initialOf(shown)}</span>
      <strong>{shown}</strong>
      <small>UID {binding.gameUid}</small>
      {level != null && <small className="xsr-level">{zh ? `${level} 级` : `Level ${level}`}</small>}
      {bindings.length > 1 && (
        <>
          <Mark name="down" />
          <select
            ref={list}
            aria-label={zh ? '查看哪个游戏账号的战绩' : 'Whose record to show'}
            value={binding.id}
            onChange={({ target }) => {
              switched.current = true;
              onChange(target.value);
            }}
          >
            {bindings.map((one) => (
              <option key={one.id} value={one.id}>
                {`${plainRichGameName(one.gameNick, one.gameUid)}  ${channelOf(one, zh)}  UID ${one.gameUid}`}
              </option>
            ))}
          </select>
        </>
      )}
    </div>
  );
}
