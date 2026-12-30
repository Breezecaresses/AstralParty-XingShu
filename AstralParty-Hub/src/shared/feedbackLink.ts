import type { PluginFeedbackKind, PluginFeedbackPlatform } from './platformAccountClient';

/**
 * 从启动器、游戏里点“写反馈”时，把已经知道的带到网页的表单里，玩家不用自己找版本号。
 * 地址会留在浏览器的历史记录里，所以只带版本、渠道和出问题的地方，不带报错原文、文件位置和账号。
 */
export interface FeedbackSeed {
  /** 出问题的插件编号，或者 system.launcher、system.runtime 这类。 */
  mod?: string;
  kind?: PluginFeedbackKind;
  platform?: PluginFeedbackPlatform;
  version?: string;
}

const KINDS: readonly string[] = ['bug', 'crash', 'compat', 'ux', 'other'];
const PLATFORMS: readonly string[] = ['pc', 'android', 'web', 'both'];
/** 和表单里“版本号”一格的上限一样。 */
const VERSION_MOST = 48;
/** 编号都很短，长过这么多的不是编号。 */
const MOD_MOST = 120;

export function feedbackSearch({ mod, kind, platform, version }: FeedbackSeed): string {
  const params = new URLSearchParams({ write: '1' });
  if (mod) params.set('mod', mod);
  if (kind) params.set('kind', kind);
  if (platform) params.set('on', platform);
  if (version) params.set('v', version.slice(0, VERSION_MOST));
  return params.toString();
}

// eslint-disable-next-line no-control-regex
const plain = (text: string | null) => (text ?? '').replace(/[\u0000-\u001f\u007f]/g, ' ').trim();

/** 地址谁都能改，认不出来的一律当作没写。 */
export function readFeedbackSeed(params: URLSearchParams): FeedbackSeed {
  const kind = params.get('kind') ?? '';
  const platform = params.get('on') ?? '';
  const mod = plain(params.get('mod'));
  return {
    mod: mod.length <= MOD_MOST ? mod || undefined : undefined,
    kind: KINDS.includes(kind) ? (kind as PluginFeedbackKind) : undefined,
    platform: PLATFORMS.includes(platform) ? (platform as PluginFeedbackPlatform) : undefined,
    version: plain(params.get('v')).slice(0, VERSION_MOST) || undefined,
  };
}
