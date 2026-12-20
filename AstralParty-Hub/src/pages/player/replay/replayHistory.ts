import type { ReplayAnalysisReport } from '../../../shared/webCloudClient';
import { playerSummaryLine, replayOutcome } from './replayShared.ts';

export const HISTORY_KEY = 'xingshu.replay.history.v1';
export const MAX_RECENT = 30;
const MAX_CACHED_REPORTS = 3;

export interface ReplayHistoryRecord {
  key: string;
  replayId: string;
  server: string;
  source: 'id' | 'upload';
  mapName: string;
  difficultyName: string;
  rounds: number;
  win: boolean;
  outcomeLabel?: string;
  savedAt: number;
  favorite: boolean;
  note: string;
  playersSummary: string;
}

export function historyKeyFor(replayId: string, server: string, source: ReplayHistoryRecord['source']): string {
  return (source === 'upload' ? 'upload:' : '') + `${server || 'cn'}:${replayId}`;
}

// Another window may reimport the same ID. A note or favorite edit leaves
// the saved report intact, but a replacement must not inherit cached frames.
export function sameReplayRecord(a: ReplayHistoryRecord, b: ReplayHistoryRecord) {
  return a.key === b.key && a.savedAt === b.savedAt && a.mapName === b.mapName &&
    a.difficultyName === b.difficultyName && a.rounds === b.rounds && a.win === b.win &&
    a.outcomeLabel === b.outcomeLabel && a.playersSummary === b.playersSummary;
}

/** Full frames stay in this page only. An upload cannot masquerade as an online report. */
export class ReplaySession {
  private reports = new Map<string, { report: ReplayAnalysisReport; record: ReplayHistoryRecord }>();

  has(key: string) { return this.reports.has(key); }

  get(key: string) {
    const cached = this.reports.get(key);
    if (cached) {
      this.reports.delete(key);
      this.reports.set(key, cached);
    }
    return cached?.report;
  }

  remember(report: ReplayAnalysisReport, record: ReplayHistoryRecord) {
    const { key } = record;
    this.reports.delete(key);
    this.reports.set(key, { report, record });
    if (this.reports.size > MAX_CACHED_REPORTS) this.reports.delete(this.reports.keys().next().value!);
  }

  retain(history: ReplayHistoryRecord[]) {
    for (const [key, { record }] of this.reports) {
      if (!history.some(item => sameReplayRecord(item, record))) this.reports.delete(key);
    }
  }
}

const MAX_PINNED_RECORDS = 200;

// A favorite or a personal note survives the rolling recent list. Full frames
// remain subject to the separate, much smaller in-memory limit.
function retainSaved(items: ReplayHistoryRecord[]) {
  let pinned = 0;
  return items.filter((item, index) => {
    if (index < MAX_RECENT) return true;
    if (item.favorite || item.note?.trim()) {
      pinned += 1;
      return pinned <= MAX_PINNED_RECORDS;
    }
    return false;
  });
}

function decodeHistory(raw: string | null): ReplayHistoryRecord[] {
  if (!raw) return [];
  const parsed: unknown = JSON.parse(raw);
  if (!Array.isArray(parsed)) throw new Error('Invalid local replay history');
  // Normalize older upload keys in memory. Private links must not rewrite them.
  const seen = new Set<string>();
  const items: ReplayHistoryRecord[] = [];
  for (const item of parsed) {
    if (!item || typeof item !== 'object' || typeof item.replayId !== 'string' || !item.replayId.trim() ||
        typeof item.server !== 'string' ||
        !(item.source === 'upload' || (item.source === 'id' && item.server === 'cn')) ||
        ![item.mapName, item.difficultyName, item.note, item.playersSummary, item.outcomeLabel]
          .every(v => v == null || typeof v === 'string') ||
        (item.rounds != null && !Number.isSafeInteger(item.rounds))) continue;
    const replayId = item.replayId.trim().slice(0, 128);
    const key = historyKeyFor(replayId, item.server, item.source);
    if (seen.has(key)) continue;
    seen.add(key);
    const rawNote = typeof item.note === 'string' ? item.note.slice(0, 200) : '';
    const record: ReplayHistoryRecord = {
      key,
      replayId,
      server: item.server.slice(0, 16),
      source: item.source,
      mapName: typeof item.mapName === 'string' ? item.mapName.slice(0, 120) : '',
      difficultyName: typeof item.difficultyName === 'string' ? item.difficultyName.slice(0, 64) : '',
      rounds: typeof item.rounds === 'number' ? item.rounds : 0,
      win: item.win === true,
      ...(typeof item.outcomeLabel === 'string' ? { outcomeLabel: item.outcomeLabel.slice(0, 32) } : {}),
      savedAt: Number.isFinite(item.savedAt) ? Number(item.savedAt) : 0,
      favorite: item.favorite === true,
      note: rawNote.trim() ? rawNote : '',
      playersSummary: typeof item.playersSummary === 'string' ? item.playersSummary.slice(0, 400) : '',
    };
    items.push(record);
  }
  return retainSaved(items);
}

function readHistory() {
  return decodeHistory(localStorage.getItem(HISTORY_KEY));
}

// Keep deletion protection only for this request. A second tab can both add and
// remove a replay before the first tab receives its response or reads storage.
export class ReplayHistoryWatch {
  private initial: readonly ReplayHistoryRecord[];
  private seen: Set<string>;
  private cleared = false;
  saved?: ReplayHistoryRecord;

  constructor(items: readonly ReplayHistoryRecord[]) {
    this.initial = items;
    this.seen = new Set(items.map(item => item.key));
  }

  observe(event: Pick<StorageEvent, 'key' | 'oldValue' | 'newValue'>) {
    if (event.key !== HISTORY_KEY && event.key !== null) return;
    if (event.key === null || event.newValue === null) {
      this.cleared = true;
      return;
    }
    try {
      for (const raw of [event.oldValue, event.newValue]) {
        for (const item of decodeHistory(raw)) this.seen.add(item.key);
      }
    } catch {
      // Do not repopulate history when a concurrent change cannot be read.
      this.cleared = true;
    }
  }

  canSave(key: string, current?: ReplayHistoryRecord) {
    if (this.cleared) return false;
    if (!current) return !this.seen.has(key);
    // A newer analysis may already have saved this ID while our request ran.
    return this.initial.some(item => sameReplayRecord(item, current));
  }
}

export function readReplayHistory() {
  try {
    return { items: readHistory(), issue: '' };
  } catch {
    return { items: [] as ReplayHistoryRecord[], issue: '无法读取本机回放历史，请检查存储权限或记录格式。' };
  }
}

export function loadReplayHistory() {
  return readReplayHistory().items;
}

// Reads for mutations must fail closed. Never overwrite an unreadable history
// with an empty list, or publish a change to React before persistence succeeds.
function saveReplayHistory(items: ReplayHistoryRecord[]) {
  const retained = retainSaved(items);
  const value = JSON.stringify(retained);
  localStorage.setItem(HISTORY_KEY, value);
  if (localStorage.getItem(HISTORY_KEY) !== value) throw new Error('Replay history write was not retained');
  return retained;
}

export function upsertReplayHistory(
  report: ReplayAnalysisReport,
  source: 'id' | 'upload',
  watch?: ReplayHistoryWatch,
): ReplayHistoryRecord[] {
  const list = readHistory();
  const key = historyKeyFor(report.replayId, report.server, source);
  const prev = list.find((item) => item.key === key);
  // The user may have deleted it in this window or another while analysis ran.
  // For uploads the identity is only known once the server responds.
  if (watch) {
    watch.saved = undefined;
    if (!watch.canSave(key, prev)) return list;
  }
  const next: ReplayHistoryRecord = {
    key,
    replayId: report.replayId,
    server: report.server || 'cn',
    source,
    mapName: report.meta.mapName || `地图 ${report.meta.mapId}`,
    difficultyName: report.meta.difficultyName || '',
    rounds: report.meta.rounds,
    win: report.meta.win,
    outcomeLabel: replayOutcome(report).label,
    savedAt: Date.now(),
    favorite: prev?.favorite ?? false,
    note: prev?.note ?? '',
    playersSummary: playerSummaryLine(report.players),
  };
  const saved = saveReplayHistory([next, ...list.filter((item) => item.key !== key)]);
  if (watch) watch.saved = next;
  return saved;
}

export function toggleReplayFavorite(key: string): ReplayHistoryRecord[] {
  const updated = readHistory().map((item) =>
    item.key === key ? { ...item, favorite: !item.favorite } : item,
  );
  return saveReplayHistory(updated);
}

export function clearsSavedReplay(item: ReplayHistoryRecord, recent: boolean, text: string) {
  return !recent && !item.favorite && !!item.note.trim() && !text.trim();
}

export class ReplayNoteConflict extends Error {}

export function updateReplayNote(key: string, note: string, original?: string): ReplayHistoryRecord[] {
  const clipped = note.slice(0, 200);
  const clean = clipped.trim() ? clipped : '';
  const items = readHistory();
  const entry = items.find(item => item.key === key);
  if (original !== undefined && entry?.note !== original) {
    throw new ReplayNoteConflict('这条记录已在其他窗口更改。请核对最新备注后再保存。');
  }
  const updated = items.map((item) =>
    item.key === key ? { ...item, note: clean } : item,
  );
  return saveReplayHistory(updated);
}

export function removeReplayHistory(key: string): ReplayHistoryRecord[] {
  return saveReplayHistory(readHistory().filter((item) => item.key !== key));
}
