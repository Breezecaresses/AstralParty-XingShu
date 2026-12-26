import { normalizeSafeExternalUrl } from '../../../shared/licenseCatalog.ts';

/** 网址里的网站名，例如 space.bilibili.com。网址写坏了时是空的。 */
export function siteOf(address: string): string {
  try {
    return new URL(address).hostname;
  } catch {
    return '';
  }
}

/** 作者填的站外网址。不是网址的、写坏了打不开的，都是空的。 */
export function linkOf(raw?: string | null): string {
  const link = normalizeSafeExternalUrl(raw);
  return siteOf(link) ? link : '';
}
