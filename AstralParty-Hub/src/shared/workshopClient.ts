import { webApiBaseUrl } from './runtime.ts';

export type WorkshopCategory = 'all' | 'optimization' | 'card' | 'skin' | 'voice_vfx';

export interface WorkshopModFile {
  target: string;
  sha256: string;
  originalSha256?: string;
  size: number;
  assets: string[];
  payloadUrl?: string | null;
}

export interface WorkshopDllFileInfo {
  name: string;
  sizeBytes: number;
  sha256: string;
  assemblyName?: string;
}

export interface WorkshopArchiveFileInfo {
  name: string;
  sizeBytes: number;
  sha256: string;
  isDll?: boolean;
  assemblyName?: string;
  suspiciousPe?: boolean;
}

export interface WorkshopVersionEntry {
  id?: string;
  version: string;
  title?: string;
  channel?: 'release' | 'beta' | 'optional' | string;
  fileName: string;
  sizeBytes: number;
  sha256: string;
  gameVersion: string;
  platforms: string[];
  platformLabel?: string;
  installKind: string;
  containsCode?: boolean;
  dllFiles?: WorkshopDllFileInfo[];
  archiveFiles?: WorkshopArchiveFileInfo[];
  downloadUrl?: string | null;
  publishedAt: string;
  downloads?: number;
  notes?: string;
  reviewStatus?: string;
  reviewNote?: string;
}

export interface WorkshopChangelogEntry {
  version: string;
  date: string;
  title: string;
  notes: string;
}

export interface WorkshopReactionCount {
  emoteId: string;
  count: number;
}

export interface WorkshopGalleryImage {
  id: string;
  url: string;
  caption: string;
  featured: boolean;
  mime: string;
  sizeBytes: number;
  uploadedAt: string;
}

export interface WorkshopModViewerState {
  following: boolean;
  bookmarked: boolean;
  viewerEmoteId?: string | null;
  viewerEmoteIds?: string[];
  isOwner: boolean;
}

export interface WorkshopModItem {
  id: string;
  slug?: string;
  name: string;
  author: string;
  authorUid?: number | null;
  authorAvatarUrl?: string | null;
  authorAvatarColor?: string | null;
  authorIsOfficial?: boolean;
  authorKey?: string | null;
  ownerUserId?: string | null;
  ownerUsername?: string | null;
  visibility?: 'public' | 'unlisted' | 'private' | string;
  license?: string;
  category: Exclude<WorkshopCategory, 'all'> | string;
  secondaryCategories?: string[];
  categoryLabel: string;
  installKind: 'bundle_mod' | 'xspkg' | 'external_archive' | string;
  containsCode?: boolean;
  dllFiles?: WorkshopDllFileInfo[];
  archiveFiles?: WorkshopArchiveFileInfo[];
  status: string;
  isSeed: boolean;
  isOfficialSeed?: boolean;
  version?: string | null;
  versionCount?: number;
  platformLabels?: string[];
  gameVersion: string;
  platforms: string[];
  packageFile?: string | null;
  sizeBytes: number;
  sha256: string;
  tags: string[];
  description: string;
  longDescription?: string;
  targetInfo: string;
  assets: string[];
  targets: string[];
  files: WorkshopModFile[];
  versions?: WorkshopVersionEntry[];
  changelog?: WorkshopChangelogEntry[];
  downloadable: boolean;
  downloadUrl?: string | null;
  externalUrl?: string | null;
  previewUrl?: string | null;
  featuredImageUrl?: string | null;
  galleryCount?: number;
  promoHeadline?: string;
  promoVideoUrl?: string;
  gallery?: WorkshopGalleryImage[];
  submittedAt?: string | null;
  updatedAt?: string | null;
  downloads?: number;
  follows?: number;
  bookmarks?: number;
  reactions?: WorkshopReactionCount[];
  reactionTotal?: number;
  viewerState?: WorkshopModViewerState;
  reviewNote?: string;
  reviewedAt?: string | null;
  reviewedBy?: string | null;
  pendingVersionCount?: number;
}

export interface WorkshopCategoryCount {
  id: Exclude<WorkshopCategory, 'all'>;
  label: string;
  count: number;
}

export interface WorkshopListResponse {
  items: WorkshopModItem[];
  total: number;
  counts: Record<string, number>;
  categories: WorkshopCategoryCount[];
}

export interface WorkshopSubmitInput {
  name: string;
  author: string;
  category: Exclude<WorkshopCategory, 'all'>;
  description: string;
  tags: string;
  targetInfo: string;
  externalUrl: string;
  gameVersion?: string;
  platforms?: string;
  token?: string | null;
  archiveFile?: File | null;
  previewFile?: File | null;
}

export interface WorkshopSubmitResponse {
  ok: boolean;
  id: string;
  status: string;
  sha256: string;
  installKind: string;
  message: string;
  item: WorkshopModItem;
}

export const WORKSHOP_CATEGORIES: Array<{ id: WorkshopCategory; labelZh: string; labelEn: string }> = [
  { id: 'all', labelZh: '全部', labelEn: 'All' },
  { id: 'optimization', labelZh: '优化 Mod', labelEn: 'Optimization' },
  { id: 'card', labelZh: '卡牌替换', labelEn: 'Cards' },
  { id: 'skin', labelZh: '角色皮肤', labelEn: 'Skins' },
  { id: 'voice_vfx', labelZh: '语音·特效', labelEn: 'Voice & VFX' },
];

export const MAX_WORKSHOP_UPLOAD_BYTES = 32 * 1024 * 1024;
export const MAX_WORKSHOP_PREVIEW_BYTES = 2 * 1024 * 1024;

export function formatModBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) return '—';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function installKindLabel(kind: string): string {
  switch (kind) {
    case 'xspkg':
      return '.xspkg 扩展包';
    case 'native_config':
      return '独立 Mod · 免框架';
    case 'bundle_mod':
      return 'Bundle 替换';
    case 'plugin_mod':
      return '星枢插件 (.dll)';
    case 'skin_pack':
      return '精细皮肤包';
    case 'external_archive':
      return '外部整包';
    default:
      return kind || '模组包';
  }
}

const PC_PLATFORM_SET = new Set(['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME', 'STEAM_GLOBAL', 'PC']);
const MOBILE_PLATFORM_SET = new Set(['ANDROID_CN', 'PE', 'MOBILE']);

export const WORKSHOP_CHANNEL_FILTER_OPTIONS = [
  { id: 'STEAM_CN', labelZh: 'Steam 国服', labelEn: 'Steam CN' },
  { id: 'TAPTAP', labelZh: 'TapTap', labelEn: 'TapTap' },
  { id: 'BILIBILI', labelZh: '哔哩哔哩', labelEn: 'Bilibili' },
  { id: 'WEGAME', labelZh: 'WeGame', labelEn: 'WeGame' },
  { id: 'ANDROID_CN', labelZh: '手机端 (安卓 / PE)', labelEn: 'Mobile (Android / PE)' },
] as const;

export const WORKSHOP_UPLOAD_CHANNEL_PRESETS = [
  {
    value: 'STEAM_CN,TAPTAP,BILIBILI,WEGAME',
    labelZh: 'PC 全渠道 (Steam / TapTap / B站 / WeGame)',
    labelEn: 'PC All Channels',
  },
  {
    value: 'STEAM_CN,TAPTAP,BILIBILI,WEGAME,ANDROID_CN',
    labelZh: 'PC / 手机端通用 (桌面与安卓 PE)',
    labelEn: 'PC & Mobile Universal',
  },
  {
    value: 'PE,ANDROID_CN',
    labelZh: '手机端 / PE (安卓 / modimg 贴图包)',
    labelEn: 'Mobile / PE (Android / modimg)',
  },
  {
    value: 'STEAM_CN',
    labelZh: '仅 Steam 国服',
    labelEn: 'Steam CN Only',
  },
] as const;

export function sanitizeWorkshopPlatforms(platforms?: readonly string[] | null): string[] {
  const out: string[] = [];
  for (const raw of platforms || []) {
    const up = String(raw || '').trim().toUpperCase();
    if (!up || up === 'IOS' || up === 'IOS_CN' || up.includes('IOS')) continue;
    if (!out.includes(up)) out.push(up);
  }
  return out;
}

export function formatWorkshopChannelName(code: string, zh = true): string {
  switch (String(code || '').trim().toUpperCase()) {
    case 'STEAM_CN':
      return zh ? 'Steam 国服' : 'Steam CN';
    case 'STEAM_GLOBAL':
      return zh ? 'Steam 国际服' : 'Steam Global';
    case 'TAPTAP':
      return 'TapTap';
    case 'BILIBILI':
      return zh ? '哔哩哔哩' : 'Bilibili';
    case 'WEGAME':
      return 'WeGame';
    case 'ANDROID_CN':
    case 'PE':
    case 'MOBILE':
      return zh ? '手机端 (安卓 / PE)' : 'Mobile (Android / PE)';
    default:
      return code;
  }
}

export function modSupportsChannelFilter(
  item: Pick<WorkshopModItem, 'platforms' | 'versions'>,
  filterCode: string,
): boolean {
  const target = String(filterCode || '').trim().toUpperCase();
  if (!target || target === 'ALL') return true;
  const collected = new Set<string>(sanitizeWorkshopPlatforms(item.platforms));
  for (const ver of item.versions || []) {
    for (const p of sanitizeWorkshopPlatforms(ver.platforms)) {
      collected.add(p);
    }
  }
  if (target === 'ANDROID_CN') {
    for (const m of MOBILE_PLATFORM_SET) {
      if (collected.has(m)) return true;
    }
    return false;
  }
  return collected.has(target);
}

export function modPlatformSummaryBadge(
  item: Pick<WorkshopModItem, 'platforms' | 'platformLabels' | 'versionCount' | 'versions'>,
  zh = true,
): string | null {
  const collected = new Set<string>(sanitizeWorkshopPlatforms(item.platforms));
  for (const ver of item.versions || []) {
    for (const p of sanitizeWorkshopPlatforms(ver.platforms)) {
      collected.add(p);
    }
  }
  const hasPc = Array.from(collected).some((p) => PC_PLATFORM_SET.has(p));
  const hasMobile = Array.from(collected).some((p) => MOBILE_PLATFORM_SET.has(p));
  const versionCount = Number(item.versionCount ?? 0);

  if (versionCount > 1) {
    const cleanLabels = (item.platformLabels || [])
      .map((l) => String(l || '').replace(/\s*\/\s*iOS/gi, '').replace(/iOS\s*\/\s*/gi, '').trim())
      .filter((l) => l && !/ios/i.test(l));
    const suffix = cleanLabels.length ? ` · ${cleanLabels.slice(0, 2).join(' / ')}` : '';
    return `${versionCount} ${zh ? '个版本' : 'versions'}${suffix}`;
  }

  if (hasPc && hasMobile) {
    return zh ? 'PC / 手机端通用' : 'PC & Mobile';
  }
  if (hasMobile) {
    return zh ? '手机端 (安卓 / PE)' : 'Mobile (Android / PE)';
  }
  return null;
}

export function workshopAssetUrl(pathOrUrl?: string | null): string {
  if (!pathOrUrl) return '';
  if (/^https?:\/\//i.test(pathOrUrl)) return pathOrUrl;
  const base = webApiBaseUrl();
  const clean = pathOrUrl.startsWith('/') ? pathOrUrl : `/${pathOrUrl}`;
  return `${base}${clean}`;
}

const WORKSHOP_CATALOG_CACHE_KEY = 'xingshu.workshop.catalog.cache.v1';

// 旧缓存也可能含有缺少编号或名字的行。先排除这些行，不能让整批坏数据替换上次的清单。
function checkedList(data: WorkshopListResponse): WorkshopListResponse | null {
  if (!Array.isArray(data?.items)) return null;
  const valid = (item: WorkshopModItem) =>
    typeof item?.id === 'string' && item.id.trim() && typeof item.name === 'string' && item.name.trim();
  if (data.items.every(valid)) return data;
  const items = data.items.filter(valid);
  return items.length ? { ...data, items } : null;
}

export function readCachedWorkshopMods(): WorkshopListResponse | null {
  return readWorkshopSnapshot()?.data ?? null;
}

export function readWorkshopSnapshot(): { data: WorkshopListResponse; savedAt: number } | null {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return null;
    const raw = window.localStorage.getItem(WORKSHOP_CATALOG_CACHE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as { savedAt?: number; data?: WorkshopListResponse };
    if (!parsed?.data || !Array.isArray(parsed.data.items)) return null;
    // Accept cached catalog up to 24h for instant first-frame SWR hydration
    if (typeof parsed.savedAt === 'number' && Date.now() - parsed.savedAt > 86_400_000) {
      return null;
    }
    const data = checkedList(parsed.data);
    return data && { data, savedAt: typeof parsed.savedAt === 'number' ? parsed.savedAt : 0 };
  } catch {
    return null;
  }
}

export function writeCachedWorkshopMods(data: WorkshopListResponse): boolean {
  try {
    if (typeof window === 'undefined' || !window.localStorage) return false;
    const valid = checkedList(data);
    if (!valid) return false;
    if (!valid.items.length) {
      // 服务端确认已清空时，下次离线也不能再显示已下架的项目。
      if (valid.total !== 0) return false;
      window.localStorage.removeItem(WORKSHOP_CATALOG_CACHE_KEY);
      return true;
    }
    window.localStorage.setItem(
      WORKSHOP_CATALOG_CACHE_KEY,
      JSON.stringify({ savedAt: Date.now(), data: valid }),
    );
    return true;
  } catch {
    return false;
  }
}

function workshopTimeoutSignal(ms: number): AbortSignal {
  if (typeof AbortSignal !== 'undefined' && typeof AbortSignal.timeout === 'function') {
    return AbortSignal.timeout(ms);
  }
  const controller = new AbortController();
  setTimeout(() => controller.abort(new DOMException('Timeout', 'TimeoutError')), ms);
  return controller.signal;
}

function workshopCombineAbortSignals(signals: AbortSignal[]): AbortSignal {
  if (signals.length === 1) return signals[0];
  if (typeof AbortSignal !== 'undefined' && typeof (AbortSignal as { any?: (s: AbortSignal[]) => AbortSignal }).any === 'function') {
    return AbortSignal.any(signals);
  }
  const controller = new AbortController();
  const onAbort = (ev: Event) => {
    const target = ev.target as AbortSignal | null;
    controller.abort(target?.reason);
  };
  for (const s of signals) {
    if (s.aborted) {
      controller.abort(s.reason);
      return controller.signal;
    }
    s.addEventListener('abort', onAbort, { once: true });
  }
  return controller.signal;
}

export async function fetchWorkshopMods(
  category: WorkshopCategory = 'all',
  query = '',
  signal?: AbortSignal,
): Promise<WorkshopListResponse> {
  const result = await requestWorkshopMods(category, query, signal);
  // 旧请求的正文可能已读完。被替换或离页后，不再用它覆盖新的清单。
  if (!signal?.aborted && (!category || category === 'all') && !query.trim()) writeCachedWorkshopMods(result);
  return result;
}

/** 网页先校验、整理和比对清单，再决定是否写缓存。原有调用者继续使用 fetchWorkshopMods。 */
export async function requestWorkshopMods(
  category: WorkshopCategory,
  query: string,
  signal?: AbortSignal,
): Promise<WorkshopListResponse> {
  const base = webApiBaseUrl();
  const params = new URLSearchParams();
  if (category && category !== 'all') params.set('category', category);
  if (query.trim()) params.set('q', query.trim());
  const qs = params.toString();
  const url = `${base}/api/workshop/mods${qs ? `?${qs}` : ''}`;

  let res: Response;
  let text: string;
  try {
    const deadline = workshopTimeoutSignal(12_000);
    res = await fetch(url, {
      cache: 'no-store',
      signal: signal ? workshopCombineAbortSignals([signal, deadline]) : deadline,
    });
    text = await res.text();
  } catch {
    throw new Error('暂时无法连接模组工坊，请检查网络后点击刷新列表。');
  }
  let parsed: Record<string, unknown> = {};
  try {
    parsed = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    throw new Error(`工坊数据解析失败（HTTP ${res.status}）`);
  }
  if (!res.ok) {
    throw new Error(
      (typeof parsed?.error === 'string' && parsed.error) || `加载工坊失败（HTTP ${res.status}）`,
    );
  }
  const result = checkedList(parsed as unknown as WorkshopListResponse);
  const complete = (!category || category === 'all') && !query.trim();
  if (!result || (complete && !result.items.length && result.total !== 0)) {
    throw new Error('工坊列表格式异常，请刷新重试。');
  }
  return result;
}

export async function fetchWorkshopModDetail(
  modIdOrSlug: string,
  token?: string | null,
  signal?: AbortSignal,
): Promise<WorkshopModItem> {
  const base = webApiBaseUrl();
  const clean = encodeURIComponent(modIdOrSlug.trim());
  const url = `${base}/api/workshop/mods/${clean}`;
  const headers: Record<string, string> = {};
  if (token) headers.Authorization = `Bearer ${token}`;

  let res: Response;
  let text: string;
  try {
    const deadline = workshopTimeoutSignal(12_000);
    res = await fetch(url, {
      headers,
      cache: 'no-store',
      signal: signal ? workshopCombineAbortSignals([signal, deadline]) : deadline,
    });
    text = await res.text();
  } catch {
    throw new Error('暂时无法连接模组工坊详情接口，请检查网络后重试。');
  }
  let parsed: Record<string, unknown> = {};
  try {
    parsed = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    throw new Error(`模组详情解析失败（HTTP ${res.status}）`);
  }
  if (!res.ok || !parsed.item) {
    throw new Error(
      (typeof parsed.error === 'string' && parsed.error) || `未找到该模组详情（HTTP ${res.status}）`,
    );
  }
  return parsed.item as WorkshopModItem;
}

export function validateWorkshopSubmission(input: WorkshopSubmitInput): string | null {
  if (input.name.trim().length < 2) return '模组名称至少需要 2 个字符';
  if (input.author.trim().length < 1) return '请填写作者署名';
  if (input.description.trim().length < 4) return '模组说明至少需要 4 个字符';
  const ext = input.externalUrl.trim();
  if (!input.archiveFile && !ext) {
    return '请上传 .zip / .xspkg 模组压缩包，或填写安全的 https:// 发布页/网盘链接';
  }
  if (ext && !/^https:\/\/[^/\s]+\.[^/\s]+/i.test(ext)) {
    return '外部下载链接必须使用安全的 https:// 地址';
  }
  if (input.archiveFile) {
    const lowerName = input.archiveFile.name.toLowerCase();
    if (!lowerName.endsWith('.zip') && !lowerName.endsWith('.xspkg')) {
      return '在线投稿压缩包仅支持 .zip 或 .xspkg 格式';
    }
    if (input.archiveFile.size <= 0 || input.archiveFile.size > MAX_WORKSHOP_UPLOAD_BYTES) {
      return '上传压缩包大小需在 1B ~ 32MB 之间';
    }
  }
  if (input.previewFile) {
    const mime = (input.previewFile.type || '').toLowerCase();
    const pname = input.previewFile.name.toLowerCase();
    const okType =
      mime === 'image/png' ||
      mime === 'image/jpeg' ||
      mime === 'image/webp' ||
      /\.(png|jpe?g|webp)$/i.test(pname);
    if (!okType) return '预览图仅支持 PNG、JPG 或 WebP 格式';
    if (input.previewFile.size <= 0 || input.previewFile.size > MAX_WORKSHOP_PREVIEW_BYTES) {
      return '预览图大小不能超过 2MB';
    }
  }
  return null;
}

export async function submitWorkshopMod(input: WorkshopSubmitInput): Promise<WorkshopSubmitResponse> {
  const errMsg = validateWorkshopSubmission(input);
  if (errMsg) throw new Error(errMsg);

  const form = new FormData();
  form.set('name', input.name.trim());
  form.set('author', input.author.trim());
  form.set('category', input.category);
  form.set('description', input.description.trim());
  if (input.tags.trim()) form.set('tags', input.tags.trim());
  if (input.targetInfo.trim()) form.set('targetInfo', input.targetInfo.trim());
  if (input.externalUrl.trim()) form.set('externalUrl', input.externalUrl.trim());
  if (input.gameVersion?.trim()) form.set('gameVersion', input.gameVersion.trim());
  if (input.platforms?.trim()) form.set('platforms', input.platforms.trim());
  if (input.archiveFile) form.set('archive', input.archiveFile);
  if (input.previewFile) form.set('preview', input.previewFile);

  const headers: Record<string, string> = {};
  if (input.token?.trim()) {
    headers['Authorization'] = `Bearer ${input.token.trim()}`;
  }

  const res = await fetch(`${webApiBaseUrl()}/api/workshop/submit`, {
    method: 'POST',
    headers,
    body: form,
  });
  const text = await res.text();
  let parsed: Record<string, unknown> = {};
  try {
    parsed = text ? (JSON.parse(text) as Record<string, unknown>) : {};
  } catch {
    throw new Error(`投稿提交失败（HTTP ${res.status}）`);
  }
  if (!res.ok) {
    throw new Error(
      (typeof parsed.error === 'string' && parsed.error) || `投稿提交失败（HTTP ${res.status}）`,
    );
  }
  return parsed as unknown as WorkshopSubmitResponse;
}

export function modHeatScore(item: WorkshopModItem): number {
  return (
    (item.downloads || 0) * 3 +
    (item.reactionTotal || 0) * 5 +
    (item.follows || 0) * 4 +
    (item.bookmarks || 0) * 2
  );
}

export function compareModsByHeat(a: WorkshopModItem, b: WorkshopModItem, locale = 'zh-CN'): number {
  const heatDiff = modHeatScore(b) - modHeatScore(a);
  if (heatDiff !== 0) return heatDiff;
  const dlDiff = (b.downloads || 0) - (a.downloads || 0);
  if (dlDiff !== 0) return dlDiff;
  const reactDiff = (b.reactionTotal || 0) - (a.reactionTotal || 0);
  if (reactDiff !== 0) return reactDiff;
  return a.name.localeCompare(b.name, locale);
}

export interface WorkshopDownloadProgress {
  loaded: number;
  total: number;
  percent: number | null;
}

export interface WorkshopDownloadResult {
  completed: boolean;
  cancelled: boolean;
  bytesReceived: number;
  counted?: boolean;
  downloads?: number;
  versionDownloads?: number;
}

interface WritableSaveFileStream {
  write: (data: Uint8Array) => Promise<void>;
  close: () => Promise<void>;
  abort: () => Promise<void>;
}

interface SaveFileHandleLike {
  createWritable: () => Promise<WritableSaveFileStream>;
}

type ShowSaveFilePickerFn = (opts?: { suggestedName?: string }) => Promise<SaveFileHandleLike>;

// 缓存命中时 read() 可能接连同步就绪。让浏览器有机会处理取消、进度和重绘。
function yieldDownloadTask(): Promise<void> {
  if (typeof globalThis.scheduler?.yield === 'function') return globalThis.scheduler.yield();
  return new Promise((resume) => {
    if (typeof MessageChannel === 'undefined') {
      setTimeout(resume, 0);
      return;
    }
    const { port1, port2 } = new MessageChannel();
    port1.onmessage = () => {
      port1.close();
      port2.close();
      resume();
    };
    port2.postMessage(null);
  });
}

function triggerBlobDownload(blob: Blob, filename: string): void {
  const objUrl = URL.createObjectURL(blob);
  try {
    const a = document.createElement('a');
    a.href = objUrl;
    a.download = filename;
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  } finally {
    setTimeout(() => URL.revokeObjectURL(objUrl), 10_000);
  }
}

export async function reportWorkshopDownloadComplete(
  modId: string,
  payload: { versionId?: string | null; bytesReceived: number },
  token?: string | null,
): Promise<{ counted: boolean; downloads?: number; versionDownloads?: number }> {
  const cleanId = encodeURIComponent(String(modId || '').trim());
  const headers: Record<string, string> = { 'Content-Type': 'application/json' };
  if (token?.trim()) {
    headers.Authorization = `Bearer ${token.trim()}`;
  }
  const res = await fetch(`${webApiBaseUrl()}/api/workshop/mods/${cleanId}/download-complete`, {
    method: 'POST',
    headers,
    body: JSON.stringify({
      versionId: payload.versionId || undefined,
      bytesReceived: payload.bytesReceived,
    }),
  });
  if (!res.ok) {
    return { counted: false };
  }
  try {
    const data = (await res.json()) as {
      counted?: boolean;
      downloads?: number;
      versionDownloads?: number;
    };
    return {
      counted: Boolean(data?.counted),
      downloads: typeof data?.downloads === 'number' ? data.downloads : undefined,
      versionDownloads: typeof data?.versionDownloads === 'number' ? data.versionDownloads : undefined,
    };
  } catch {
    return { counted: false };
  }
}

export async function reportOfficialModulesInstalled(
  moduleIds: string[],
  client: 'pc' | 'android' = 'pc',
  token?: string | null,
): Promise<{ countedIds: string[]; counts: Record<string, number> } | null> {
  const cleaned = Array.from(
    new Set(
      moduleIds
        .map((id) => String(id || '').trim())
        .filter((id) => id.length > 0),
    ),
  );
  if (cleaned.length === 0) {
    return null;
  }
  const headers: Record<string, string> = { 'Content-Type': 'application/json' };
  if (token?.trim()) {
    headers.Authorization = `Bearer ${token.trim()}`;
  }
  try {
    const res = await fetch(`${webApiBaseUrl()}/api/workshop/official/install-complete`, {
      method: 'POST',
      headers,
      body: JSON.stringify({ moduleIds: cleaned, client }),
    });
    if (!res.ok) {
      return null;
    }
    const data = (await res.json()) as {
      countedIds?: string[];
      counts?: Record<string, number>;
    };
    return {
      countedIds: Array.isArray(data?.countedIds) ? data.countedIds : [],
      counts: data?.counts && typeof data.counts === 'object' ? data.counts : {},
    };
  } catch {
    return null;
  }
}

export async function downloadWorkshopModWithVerification(options: {
  modId: string;
  urlOrPath: string;
  fileName: string;
  versionId?: string | null;
  expectedBytes?: number | null;
  token?: string | null;
  countCompletion?: boolean;
  signal?: AbortSignal;
  onProgress?: (progress: WorkshopDownloadProgress) => void;
}): Promise<WorkshopDownloadResult> {
  const fullUrl = workshopAssetUrl(options.urlOrPath);
  if (!fullUrl) throw new Error('下载地址为空');
  const fileName = (options.fileName || 'mod-package.zip').trim() || 'mod-package.zip';
  const expectedHint = Number(options.expectedBytes || 0);

  let loaded = 0;
  const cancelled = () => ({ completed: false, cancelled: true, bytesReceived: loaded });
  const checkActive = () => {
    if (options.signal?.aborted) throw new DOMException('Download cancelled', 'AbortError');
  };
  if (options.signal?.aborted) return cancelled();
  let writable: WritableSaveFileStream | null = null;
  const picker =
    typeof window !== 'undefined'
      ? (window as unknown as { showSaveFilePicker?: ShowSaveFilePickerFn }).showSaveFilePicker
      : undefined;
  if (picker && expectedHint >= 64 * 1024 * 1024) {
    try {
      const handle = await picker.call(window, { suggestedName: fileName });
      if (options.signal?.aborted) return cancelled();
      writable = await handle.createWritable();
    } catch (err) {
      if ((err instanceof DOMException && err.name === 'AbortError') || options.signal?.aborted) return cancelled();
    }
  }

  const headers: Record<string, string> = {};
  if (options.token?.trim()) headers.Authorization = `Bearer ${options.token.trim()}`;

  let reader: ReadableStreamDefaultReader<Uint8Array> | undefined;
  let stopping = false;
  const stopReading = () => {
    if (!reader || stopping) return;
    stopping = true;
    // cancel 会结束未决的 read。底层连接清理可能很慢，不要让它占住保存对话框和下一次下载。
    void reader.cancel().catch(() => {});
  };
  try {
    checkActive();
    const res = await fetch(fullUrl, { headers, signal: options.signal });
    if (!res.ok) {
      if (writable) {
        await writable.abort().catch(() => {});
        writable = null;
      }
      let msg = `下载失败 (${res.status})`;
      try {
        const errJson = (await res.json()) as { error?: string };
        if (errJson?.error) msg = errJson.error;
      } catch {
        // 非 JSON 响应仍保留状态码。
      }
      throw new Error(msg);
    }

    const headerLen = Number(res.headers.get('Content-Length') || 0);
    const totalBytes = headerLen > 0 ? headerLen : expectedHint > 0 ? expectedHint : 0;
    let lastReportAt = 0;
    const clock = () => typeof performance !== 'undefined' ? performance.now() : Date.now();
    const emitProgress = (force = false) => {
      if (!options.onProgress) return;
      const now = clock();
      if (!force && now - lastReportAt < 80) return;
      lastReportAt = now;
      const pct = totalBytes > 0 ? Math.min(100, Math.round((loaded / totalBytes) * 100)) : null;
      options.onProgress({ loaded, total: totalBytes, percent: pct });
    };

    // 直接写入时合并小分片，大块原样等待写完。只在一次写入完成后复用缓冲区。
    const writeSize = 256 * 1024;
    let buffer: Uint8Array | undefined;
    let used = 0;
    const flush = async () => {
      if (!writable || !buffer || !used) return;
      await writable.write(buffer.subarray(0, used));
      checkActive();
      used = 0;
    };

    // 没有文件选择器时分段封成 Blob，避免最后一帧才复制整包。最终文件仍需由浏览器保存。
    const parts: Blob[] = [];
    const raw: Uint8Array[] = [];
    const partSize = 2 * 1024 * 1024;
    let sliceStart = clock();
    let held = 0;
    // 每次只取一段，过大的单个分片也可以分次处理。
    const appendPart = (value: Uint8Array, at: number) => {
      const end = Math.min(value.byteLength, at + partSize - held);
      raw.push(!at && end === value.byteLength ? value : value.subarray(at, end));
      held += end - at;
      if (held === partSize || raw.length >= 128) {
        parts.push(new Blob(raw as BlobPart[]));
        raw.length = 0;
        held = 0;
      }
      return end;
    };

    reader = res.body?.getReader?.();
    if (reader) options.signal?.addEventListener('abort', stopReading, { once: true });
    checkActive();
    emitProgress(true);
    while (true) {
      checkActive();
      const chunk = reader ? await reader.read() : { done: false, value: new Uint8Array(await res.arrayBuffer()) };
      checkActive();
      if (chunk.done) break;
      const value = chunk.value;
      if (!reader && (!value.byteLength || (headerLen > 0 && value.byteLength !== headerLen))) {
        throw new Error('文件下载不完整，请重试。');
      }
      if (!value.byteLength) continue;
      loaded += value.byteLength;
      if (headerLen > 0 && loaded > headerLen) throw new Error('文件传输未完整结束，请重试。');
      if (writable) {
        if (used && used + value.byteLength > writeSize) await flush();
        if (!reader || value.byteLength >= writeSize) {
          await writable.write(value);
          checkActive();
        } else {
          buffer ??= new Uint8Array(writeSize);
          buffer.set(value, used);
          used += value.byteLength;
        }
      } else {
        let at = 0;
        while (at < value.byteLength) {
          at = appendPart(value, at);
          if (!held && clock() - sliceStart >= 10) {
            await yieldDownloadTask();
            checkActive();
            sliceStart = clock();
          }
        }
      }
      if (!reader) break;
      emitProgress();
    }
    if ((headerLen > 0 && loaded !== headerLen) || !loaded) throw new Error('文件传输未完整结束，请重试。');
    if (used) await flush();

    checkActive();
    if (writable) {
      await writable.close();
      writable = null;
    } else {
      triggerBlobDownload(new Blob([...parts, ...raw] as BlobPart[], { type: 'application/octet-stream' }), fileName);
    }
    emitProgress(true);
  } catch (err) {
    stopReading();
    if (writable) await writable.abort().catch(() => {});
    if ((err instanceof DOMException && err.name === 'AbortError') || options.signal?.aborted) return cancelled();
    throw err;
  } finally {
    options.signal?.removeEventListener('abort', stopReading);
    reader?.releaseLock();
  }

  if (options.countCompletion !== false) {
    try {
      const receipt = await reportWorkshopDownloadComplete(
        options.modId,
        { versionId: options.versionId, bytesReceived: loaded },
        options.token,
      );
      return {
        completed: true,
        cancelled: false,
        bytesReceived: loaded,
        counted: receipt.counted,
        downloads: receipt.downloads,
        versionDownloads: receipt.versionDownloads,
      };
    } catch {
      return { completed: true, cancelled: false, bytesReceived: loaded };
    }
  }
  return { completed: true, cancelled: false, bytesReceived: loaded };
}
