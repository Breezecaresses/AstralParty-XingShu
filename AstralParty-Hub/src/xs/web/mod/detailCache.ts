import type { WorkshopModItem } from '../../../shared/workshopClient.ts';
import { readDetail, type Answer } from './readDetail.ts';

interface Kept {
  item: WorkshopModItem;
  token: string;
}

export type Change = Partial<WorkshopModItem> | ((item: WorkshopModItem) => Partial<WorkshopModItem>);

interface Pending {
  target: string;
  token: string;
  task: Promise<Answer | null>;
  stop: AbortController;
  edits: Array<{ id: string; change: Change }>;
}

// key 沿用「登录代次 + 地址」。同一地址改过名或换过凭据时不能共用旧请求。
const pending = new Map<string, Pending>();
const seen = new Map<string, Kept>();
const MOST = 64;

export const keptDetail = (key: string) => seen.get(key);

// 审核或保存可以在离开后完成。只把结果交给此刻还在看的页面，包括返回后新挂载的实例。
interface Reader {
  token: string;
  target: () => string;
  receive: (answer: Answer | null) => void;
}

const readers = new Map<string, Set<Reader>>();

export function watchDetail(key: string, reader: Reader) {
  const active = readers.get(key) ?? new Set<Reader>();
  readers.set(key, active);
  active.add(reader);
  void loadDetail(key, reader.target(), reader.token);
  return () => {
    active.delete(reader);
    if (!active.size && readers.get(key) === active) readers.delete(key);
  };
}

function deliver(key: string, token: string, answer: Answer) {
  readers.get(key)?.forEach((reader) => {
    if (reader.token === token) reader.receive(answer);
  });
}

/** 回执没带详情时，撤销变更前发出的读取。没人看时不主动联网。 */
export function reloadDetail(key: string, token: string) {
  if (pending.get(key)?.token === token) supersede(key);
  readers.get(key)?.forEach((reader) => {
    if (reader.token !== token) return;
    reader.receive(null);
    void loadDetail(key, reader.target(), token);
  });
}

export function supersede(key: string) {
  const active = pending.get(key);
  pending.delete(key);
  active?.stop.abort();
}

export function clearDetails() {
  seen.clear();
  readers.clear();
  for (const key of pending.keys()) supersede(key);
}

function keep(key: string, value: Kept) {
  seen.delete(key);
  seen.set(key, value);
  if (seen.size > MOST) seen.delete(seen.keys().next().value!);
}

export function saveDetail(key: string, value: Kept) {
  supersede(key);
  keep(key, value);
  deliver(key, value.token, { item: value.item, problem: '' });
}

const apply = (item: WorkshopModItem, change: Change) =>
  ({ ...item, ...(typeof change === 'function' ? change(item) : change) });

// 记录确认过的局部变动。迟到的详情仍能补上新版本、作者身份，或明确告知下架。
export function updateDetail(key: string, change: Change) {
  const old = seen.get(key);
  if (!old) return;
  const item = apply(old.item, change);
  keep(key, { ...old, item });
  const active = pending.get(key);
  if (active?.token === old.token) active.edits.push({ id: old.item.id, change });
  deliver(key, old.token, { item, problem: '' });
  return item;
}

/** 同一份读取只结算一次。重试、保存或换目标后，旧请求连“已删除”的结果也不能覆盖。 */
export function loadDetail(key: string, target: string, token: string): Promise<Answer | null> {
  const active = pending.get(key);
  if (active && active.target === target && active.token === token) return active.task;
  if (active) supersede(key);
  const stop = new AbortController();
  const edits: Pending['edits'] = [];
  const task: Promise<Answer | null> = readDetail(target, token, undefined, stop.signal).catch((): Answer => ({
    item: null, problem: 'failed',
  })).then((answer) => {
    if (pending.get(key)?.task !== task) return null;
    pending.delete(key);
    if (answer.item) {
      let item = answer.item;
      for (const edit of edits) if (edit.id === item.id) item = apply(item, edit.change);
      keep(key, { item, token });
      answer = { item, problem: '' };
    } else if (answer.problem === 'missing') seen.delete(key);
    deliver(key, token, answer);
    return answer;
  });
  pending.set(key, { target, token, task, stop, edits });
  return task;
}
