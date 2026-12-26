import type { ReplayHistoryRecord } from '../../../pages/player/replay/replayHistory.ts';
import { replayFileError } from '../../../shared/replayDrop.ts';

/** 地址里说“看哪一局、从哪一步看起”的几项。history 只管要不要记下来，它变了不用重新定位。 */
const TARGET = ['mid', 'server', 'step', 'at', 'moment', 'support'] as const;

export const targetOf = (params: URLSearchParams) => TARGET.map((name) => `${name}=${params.getAll(name).join(',')}`).join('&');

/** 看文件的那一条历史上记的号。文件没有网址，刷新以后要重新选。 */
export const fileMarkOf = (state: unknown): number | undefined => {
  const mark = (state as { replayFile?: unknown } | null)?.replayFile;
  return typeof mark === 'number' ? mark : undefined;
};

/** 现在看的是哪一局。换了一局整页都换了，换到同一局的另一步不算。 */
export const replayAt = (search: string, state: unknown) => `${new URLSearchParams(search).get('mid') ?? ''}|${fileMarkOf(state) ?? ''}`;

/** 打开着的这一局，和现在的地址对不对得上。对不上的先留在内存里，前进回来时不用重新读。 */
export function isAt(
  opened: { source: ReplayHistoryRecord['source']; replayId: string; time: number },
  { mid, invalid, fileMark }: { mid: string; invalid: boolean; fileMark: number | undefined },
) {
  if (invalid) return false;
  return opened.source === 'upload' ? !mid && fileMark === opened.time : opened.replayId === mid;
}

/** 这个文件能不能读。能读就是空的。 */
export function fileIssue(file: Pick<File, 'name' | 'size'>, zh: boolean) {
  const issue = replayFileError(file);
  if (!issue || zh) return issue;
  if (!/\.rep$/iu.test(file.name)) return 'Choose an Astral Party replay file that ends in .rep.';
  return file.size ? 'This file is over 16 MB. Check that it is the right .rep file.' : 'This replay file is empty. Choose another one.';
}
