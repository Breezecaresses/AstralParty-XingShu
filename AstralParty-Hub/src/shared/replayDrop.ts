// Tauri gives native drops to the whole window. The replay page deliberately
// uses the file picker for read access and requires confirmation before upload.
export const REPLAY_DROP_HINT = 'xingshu:replay-file-dropped';

export function isReplayDrop(pathname: string, paths: readonly string[]) {
  return pathname.replace(/\/+$/, '') === '/player/replay' && paths.some(path => /\.rep$/i.test(path.trim()));
}

export function replayFileError(file: Pick<File, 'name' | 'size'>) {
  if (!/\.rep$/i.test(file.name)) return '请选择扩展名为 .rep 的吉星派对回放文件。';
  if (!file.size) return '回放文件为空，请重新选择。';
  return '';
}
