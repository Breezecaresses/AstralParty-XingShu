import { useEffect, useState } from 'react';

type Emotes = typeof import('../../../shared/gameEmotes');

let loaded: Emotes | null = null;

/** 表情的名字和图片地址。清单很长，用到时才载入。 */
export function useEmotes(wanted: boolean): Emotes | null {
  const [emotes, setEmotes] = useState(loaded);
  useEffect(() => {
    if (!wanted || emotes) return undefined;
    let on = true;
    void import('../../../shared/gameEmotes').then((module) => {
      loaded = module;
      if (on) setEmotes(module);
    }, () => {});
    return () => {
      on = false;
    };
  }, [wanted, emotes]);
  return emotes;
}
