// Tauri gives native drops to the whole window. The replay page deliberately
// uses the file picker for read access and requires confirmation before upload.
export const REPLAY_DROP_HINT = 'xingshu:replay-file-dropped';

export function isReplayDrop(pathname: string, paths: readonly string[]) {
  return pathname.replace(/\/+$/, '') === '/player/replay' && paths.some(path => /\.rep$/i.test(path.trim()));
}

export const MAX_REPLAY_UPLOAD_BYTES = 16 * 1024 * 1024;

export function replayFileError(file: Pick<File, 'name' | 'size'>) {
  if (!/\.rep$/i.test(file.name)) return '请选择扩展名为 .rep 的吉星派对回放文件。';
  if (!file.size) return '回放文件为空，请重新选择。';
  if (file.size > MAX_REPLAY_UPLOAD_BYTES) return '回放文件过大（上限 16 MB），请确认选择了正确的 .rep 文件。';
  return '';
}
