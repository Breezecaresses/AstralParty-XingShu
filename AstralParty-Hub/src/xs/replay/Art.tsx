import { useState } from 'react';
import { steamAnimatedEmoteUrl } from '../../shared/gameEmotes';
import { gameCatalog } from '../../shared/gameLibrary';
import { assetUrl, installedArtworkUrl, isTauriRuntime } from '../../shared/runtime';

/** 游戏里的一张小图：手牌、筹码。启动器里直接读装好的游戏，网页用自己的那份。读不到时写名字的第一个字。 */
export function GameArt({ asset, name }: { asset?: string; name: string }) {
  const raw = asset ? gameCatalog.assets[asset] : '';
  const preview = import.meta.env.DEV && !isTauriRuntime() && asset ? `/catalog/${asset}.webp` : '';
  const src = asset ? installedArtworkUrl(asset) || steamAnimatedEmoteUrl(asset) || (raw ? assetUrl(raw) : '') || preview : '';
  const [failed, setFailed] = useState('');
  if (!src || failed === src) {
    return (
      <span className="xs-replay-art" data-missing role="img" aria-label={name}>
        {[...name.trim()][0] || '？'}
      </span>
    );
  }
  return <img className="xs-replay-art" src={src} alt={name} loading="lazy" draggable={false} onError={() => setFailed(src)} />;
}
