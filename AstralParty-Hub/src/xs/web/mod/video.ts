import { linkOf } from './site.ts';

/** 视频网站的名字，写给人看的。 */
export const siteName = (site: string, zh: boolean): string => (site === 'B站' ? (zh ? 'B 站' : 'Bilibili') : site);

/** 演示视频：认得出的网站直接在页面里放，认不出的只给一个链接。作者贴的多半是普通的网页地址，这里换成播放器的。 */
export function videoOf(raw?: string | null): { play: string; open: string; site: string } | null {
  const open = linkOf(raw);
  if (!open) return null;
  const url = new URL(open);
  const host = url.hostname.replace(/^(?:www|m)\./u, '');
  const at = (name: string) => host === name || host.endsWith(`.${name}`);
  if (at('bilibili.com')) {
    const bvid = (url.searchParams.get('bvid') ?? url.pathname.match(/\/video\/(BV\w+)/u)?.[1] ?? '').match(/^BV\w+$/u)?.[0];
    return { play: bvid ? `https://player.bilibili.com/player.html?bvid=${bvid}&autoplay=1&danmaku=0` : '', open, site: 'B站' };
  }
  if (at('youtube.com') || at('youtube-nocookie.com') || host === 'youtu.be') {
    const id = (host === 'youtu.be' ? url.pathname.slice(1) : (url.searchParams.get('v') ?? url.pathname.match(/\/(?:embed|shorts)\/([\w-]+)/u)?.[1] ?? '')).match(/^[\w-]{6,20}$/u)?.[0];
    return { play: id ? `https://www.youtube-nocookie.com/embed/${id}?autoplay=1` : '', open, site: 'YouTube' };
  }
  return { play: '', open, site: host };
}
