import { invoke } from '@tauri-apps/api/core';
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import {
  DIFFICULTY_OPTIONS,
  OFFICIAL_MAPS,
  OFFICIAL_MODES,
  SPEED_OPTIONS,
  THINK_TIME_OPTIONS,
  UPGRADE_PLAN_OPTIONS,
  applyModeSelection,
  clampDifficulty,
  createDefaultOfficialDraft,
  getMapForMode,
  hasExtreme,
  inExtremeSeason,
  getMapsForMode,
  getModeSpec,
  type ActiveOfficialRoom,
  type LobbyRoomSummary,
  type OfficialRoomDraft,
} from '../../../pages/room/roomTemplateData';
import { isTauriRuntime } from '../../../shared/runtime';
import { sameSnapshot, serialRefresh } from '../../../shared/serialRefresh';

/**
 * 星枢开房的状态和后端调用，从旧的 RoomLobbyPage 原样搬来：
 * 房间是在“正在运行、已经进到大厅的游戏”里直接建的，星枢只是把指令发进去，再读回房间现在的样子。
 */

export interface RoomPlayer {
  playerId: number;
  name: string;
  slot: number;
  level: number;
  ready: boolean;
  isBot: boolean;
  isHost: boolean;
  isSelf: boolean;
}

export interface RoomSnapshot {
  inRoom: boolean;
  roomId: number;
  roomState: string;
  name: string;
  hasPwd: boolean;
  roomPwd: string;
  mode: number;
  mapId: number;
  difficulty: number;
  upgradePlan: number;
  timePlan: number;
  speedType?: number;
  roomLabel?: number;
  skipStory?: boolean;
  masterId: number;
  isHost: boolean;
  maxPlayers: number;
  players: RoomPlayer[];
  /** 现在能开“极限”的地图，账号已解锁的才算。旧版插件不报。 */
  extremeMaps?: number[];
}

interface RoomCommandResult {
  requestId: string;
  action: string;
  ok: boolean;
  errId: number;
  roomId: number;
  message: string;
}

type SentRules = Pick<OfficialRoomDraft, 'speedType' | 'roomLabel' | 'skipStory'>;
type RoomAnswer = RoomCommandResult & { rules?: SentRules; until: number };

interface PendingCommand {
  installationId: string;
  platformId?: string;
  playerId?: number | null;
  roomId: number;
  key: string;
  rules?: SentRules;
  id: string;
  sending: Promise<string | void>;
  sentText: string;
  until: number;
  early: Map<string, RoomCommandResult>;
  leftLobby?: boolean;
  leftBeforeRoom?: boolean;
  resumeSending?: boolean;
  awaitingPlayer?: boolean;
  timer?: number;
}

/** 游戏最多等官方服务器 8.5 秒，另留一点读回结果的时间。 */
const PATIENCE = 12_000;

// 仅在离页时交接这一条操作。回到同一目录只接着等，不重发、不续期、不存房名密码。
let away: PendingCommand | null = null;
// 创建成功且有明确房号时，房间快照可能还没到。离页再回只能交接同一玩家的已确认规则。
let created: { installationId: string; platformId: string; playerId: number; answer: RoomAnswer } | null = null;

export interface InGameRoomState {
  connected: boolean;
  runtimeVersion: string;
  matchState: string;
  platformId: string;
  playerId?: number | null;
  inRoom: boolean;
  snapshot?: RoomSnapshot | null;
  lastResult?: RoomCommandResult | null;
}

type PlayerIdentity = { platformId?: string; playerId?: number | null };

function playerChanged(before: PlayerIdentity, next: InGameRoomState) {
  return Boolean((before.platformId && next.platformId && before.platformId !== next.platformId)
    || ((before.playerId ?? 0) > 0 && (next.playerId ?? 0) > 0 && before.playerId !== next.playerId));
}

function missingPlayer(before: PlayerIdentity, next: PlayerIdentity) {
  return Boolean((before.platformId && !next.platformId)
    || ((before.playerId ?? 0) > 0 && (next.playerId ?? 0) <= 0));
}

// 宿主可能在发出指令后才报出玩家。首次读到的身份也约束后续回话。
function identifyCommand(pending: PendingCommand, next: InGameRoomState) {
  if (!next.connected || !missingPlayer(next, pending)) return false;
  pending.platformId = next.platformId;
  pending.playerId = next.playerId;
  return true;
}

function roomNumber(state?: InGameRoomState | null) {
  return state?.inRoom && state.snapshot?.inRoom ? state.snapshot.roomId : 0;
}

function stillApplies(pending: PendingCommand, next: InGameRoomState) {
  if (playerChanged(pending, next)) return false;
  if (pending.leftBeforeRoom && (!pending.installationId || !pending.platformId || !pending.playerId ||
      pending.playerId <= 0)) return false;
  const id = roomNumber(next);
  if (id) return pending.roomId ? pending.roomId === id : pending.key === 'create' && next.snapshot?.isHost;
  // 退出和开始的回执可能与离房快照一起到达。
  return !pending.roomId || pending.key === 'exit' || pending.key === 'start';
}

export interface RoomNotice {
  text: string;
  bad: boolean;
  /** 这个玩法现在官方没开，给一个“换回合作挑战”的按钮。 */
  modeClosed?: boolean;
}

export interface RoomSearchResult {
  found: boolean;
  roomId: string;
  isPwd?: boolean;
  error?: string;
}

function errorText(error: unknown, zh: boolean): string {
  if (!error) return zh ? '操作失败，请稍后重试。' : 'That did not work. Try again in a moment.';
  if (typeof error === 'string') return error;
  if (typeof error === 'object') {
    const record = error as { message?: string; error?: string };
    if (record.message) return record.message;
    if (record.error) return record.error;
  }
  return String(error);
}

function isModeClosed(error: unknown, message: string): boolean {
  const code = error && typeof error === 'object' ? (error as { code?: string }).code : '';
  return code === 'OFFICIAL_MODE_NOT_OPEN' || message.includes('10015') || message.includes('NotOpen');
}

export function useRoom(installationId: string, uid: string, zh: boolean) {
  const desktop = isTauriRuntime();
  const [currentState, setState] = useState<InGameRoomState | null>(null);
  const [currentDraft, setDraft] = useState<OfficialRoomDraft>(() => createDefaultOfficialDraft());
  const [checkingPlayer, setCheckingPlayer] = useState(false);
  // null 表示首次检测前的手填单，空字符串表示后端已自动选中运行中的游戏。
  const draftSource = useRef<string | null>(null);
  const switching = draftSource.current !== null && draftSource.current !== installationId;
  // 切目录的这次渲染也不能让页面把旧快照里的密码写回新单。
  const concealed = checkingPlayer || switching;
  const state = concealed ? null : currentState;
  const written = concealed ? createDefaultOfficialDraft() : currentDraft;
  const writtenMap = getMapForMode(written.modeId, written.mapId).id;
  // 游戏在大厅里就听它的。没开、还在登录或在对局里时按开放期算，不然没开游戏的人看不到这一档。
  const reported = Boolean(state?.connected && state.matchState === 'LOBBY' && state.snapshot);
  const extremeOpen = hasExtreme(writtenMap, state?.snapshot) || (!reported && inExtremeSeason(writtenMap));
  // 选了“极限”又换到没有这一档的地图：当场按“疯狂”算，下面的 effect 再写进单子。
  const draft = !extremeOpen && written.difficulty > clampDifficulty(written.difficulty, false)
    ? { ...written, difficulty: clampDifficulty(written.difficulty, false) }
    : written;
  // 只在显示时改、单子里仍留着“极限”的话，应用以后单子和房间对不上，换回那张图还会自己变成极限。
  // 只是断线时不动单子：游戏连回来，那张图可能仍开着。
  const lastMap = useRef(writtenMap);
  const lowered = draft !== written && (Boolean(state?.snapshot) || lastMap.current !== writtenMap);
  useLayoutEffect(() => {
    lastMap.current = writtenMap;
    if (lowered) setDraft((previous) => ({ ...previous, difficulty: clampDifficulty(previous.difficulty, false) }));
  }, [lowered, writtenMap]);
  const [fillBots, setFillBots] = useState(false);
  const [lobbyMode, setLobbyMode] = useState(4);
  const [lobbyRooms, setLobbyRooms] = useState<LobbyRoomSummary[] | null>(null);
  const [lobbyLoading, setLobbyLoading] = useState(false);
  const [lobbyError, setLobbyError] = useState('');
  const [search, setSearch] = useState<RoomSearchResult | null>(null);
  const [busy, setBusy] = useState('');
  const [modeOpen, setModeOpen] = useState<Record<number, boolean>>({});
  const [notice, setNotice] = useState<RoomNotice | null>(null);

  const [waiting, setWaiting] = useState('');
  const [answer, setAnswer] = useState<RoomAnswer | null>(null);
  const command = useRef<PendingCommand | null>(null);
  const language = useRef(zh);
  language.current = zh;
  const syncedRoomId = useRef(0);
  const roomPoll = useRef<ReturnType<typeof serialRefresh> | null>(null);
  const targetRevision = useRef(0);
  const lastRead = useRef<InGameRoomState | null>(null);
  const player = useRef<PlayerIdentity>({});
  const identityDeadline = useRef(0);
  const lobbyRequest = useRef(0);
  const lobbyReads = useRef(new Map<number, Promise<{ rooms?: LobbyRoomSummary[] }>>());
  const searchRead = useRef<Promise<Partial<RoomSearchResult>> | null>(null);
  const sheet = useRef(currentDraft);
  sheet.current = currentDraft;
  /** 现在在哪间房，在里面当没当过房主。own 是进房前自己写的单子：离开别人的房间后，房间名和密码换回那上面的。 */
  const visit = useRef<{ room: RoomSnapshot; filledName: string; hosted: boolean; own: OfficialRoomDraft } | null>(null);

  const snapshot = state?.snapshot ?? null;
  const inLobby = Boolean(state?.connected && state.matchState === 'LOBBY');
  const inRoom = Boolean(inLobby && state?.inRoom && snapshot && snapshot.roomId > 0);
  const isHost = Boolean(inRoom && snapshot?.isHost);
  const roomKey = JSON.stringify([installationId, state?.platformId, state?.playerId, roomNumber(state)]);

  const mode = useMemo(() => getModeSpec(draft.modeId), [draft.modeId]);
  const maps = useMemo(() => getMapsForMode(draft.modeId), [draft.modeId]);
  const map = useMemo(() => getMapForMode(draft.modeId, draft.mapId), [draft.modeId, draft.mapId]);

  const leaveRoom = useCallback((clearPrivateFields = false) => {
    const last = visit.current;
    visit.current = null;
    syncedRoomId.current = 0;
    if (clearPrivateFields) {
      sheet.current = { ...sheet.current, roomName: '', password: '' };
      setDraft(sheet.current);
      setFillBots(false);
      return;
    }
    if (!last || last.hosted) return;
    // 离开别人的房间时，撤掉自动填入的房名和密码，保留玩家后来的手动修改。
    const restore = (previous: OfficialRoomDraft) => ({
      ...previous,
      roomName: previous.roomName === last.filledName ? last.own.roomName : previous.roomName,
      password: previous.password === last.room.roomPwd ? last.own.password : previous.password,
    });
    // 新目录可能在下一次渲染前就读到了另一间房，不能把旧客房的资料当成自己的。
    sheet.current = restore(sheet.current);
    setDraft(restore);
  }, []);

  const finish = useCallback(() => {
    const pending = command.current;
    if (!pending) return;
    window.clearTimeout(pending.timer);
    command.current = null;
    setWaiting('');
    setBusy(action => action === pending.key ? '' : action);
  }, []);

  // 旧宿主和编号还没返回的请求只能读到最近一条。无论哪种宿主，都只认本次编号。
  const accept = useCallback((result?: RoomCommandResult | null) => {
    const pending = command.current;
    if (!pending) return;
    if (Date.now() >= pending.until) return finish();
    if (!result?.requestId) return;
    if (!pending.id || pending.awaitingPlayer) {
      if (!pending.id || pending.id === result.requestId) pending.early.set(result.requestId, result);
      return;
    }
    if (pending.id !== result.requestId) return;
    finish();
    if (result.roomId && pending.roomId && result.roomId !== pending.roomId) {
      setNotice(null);
      return;
    }
    // 离页时还没见到创建的房间，回话也没有房号，就不能把回来时所在的房间当成那一间。
    const rules = pending.leftBeforeRoom && !result.roomId ? undefined : pending.rules;
    const reply = { ...result, roomId: result.roomId || pending.roomId, rules, until: pending.until };
    if (pending.key === 'create' && !pending.roomId && result.ok && result.roomId > 0 && rules && pending.installationId &&
        pending.platformId && pending.playerId && pending.playerId > 0) {
      created = {
        installationId: pending.installationId, platformId: pending.platformId, playerId: pending.playerId,
        answer: { ...reply, message: '' },
      };
    }
    setAnswer(reply);
    const zh = language.current;
    if (result.ok) {
      setNotice({ text: result.message || (zh ? '游戏已执行此操作。' : 'Done in game.'), bad: false });
    } else {
      const text = result.message || (zh ? `游戏未执行此操作（错误码 ${result.errId}）。` : `The game refused (code ${result.errId}).`);
      setNotice({ text, bad: true, modeClosed: result.errId === 10015 || text.includes('10015') });
    }
  }, [finish]);

  const readRoom = useCallback(async (current: () => boolean) => {
    const revision = targetRevision.current;
    // 空串只取快照。未收到编号时沿用旧宿主的最近回执，拿到编号后定向查询。
    const requestId = command.current ? command.current.id || null : '';
    try {
      const { lastResult, ...next } = await invoke<InGameRoomState>('in_game_room_state', {
        installationId: installationId || null,
        requestId,
      });
      if (revision !== targetRevision.current) return;
      // 主动刷新会淘汰在途快照，但其中可能正好带着这条指令唯一一次可见的回话。
      if (!current()) {
        const pending = command.current;
        if (pending && lastResult?.requestId && (!pending.id || pending.id === lastResult.requestId) && stillApplies(pending, next)) {
          // 过期快照首次报出身份时，仍要等当前快照核实才能接收回话。
          if (missingPlayer(pending, next) || identifyCommand(pending, next)) pending.awaitingPlayer = true;
          accept(lastResult);
        }
        return;
      }
      const previous = lastRead.current;
      const expected = command.current;
      const owner = expected ?? created ?? player.current;
      const changedPlayer = playerChanged(owner, next);
      const moved = roomNumber(previous) && roomNumber(previous) !== roomNumber(next);
      const missing = !changedPlayer && next.connected && missingPlayer(owner, next);
      // 同一间房的身份有时会暂缺一帧。保留上次的单子和轮询期限，先收下回话，核实身份后再显示。
      // 从未提供身份的旧插件仍按原来的房号判断。
      const sameRoom = expected ? !expected.roomId || expected.roomId === roomNumber(next)
        : roomNumber(previous) === roomNumber(next);
      if (missing && next.matchState === 'LOBBY' && (created || sameRoom)) {
        // 身份长期缺失时，按全新匿名宿主重新读，不能无限等待或延长原指令期限。
        identityDeadline.current ||= expected?.until ?? created?.answer.until ?? Date.now() + PATIENCE;
        if (Date.now() < identityDeadline.current) {
          setCheckingPlayer(true);
          if (expected) {
            expected.awaitingPlayer = true;
            accept(lastResult);
          }
          return;
        }
      }
      identityDeadline.current = 0;
      setCheckingPlayer(false);
      if (expected) expected.awaitingPlayer = false;
      if (changedPlayer || moved || missing) {
        leaveRoom();
        setAnswer(null);
        setNotice(null);
      }
      if (changedPlayer || missing) {
        sheet.current = createDefaultOfficialDraft();
        setDraft(sheet.current);
        setFillBots(false);
        created = null;
        finish();
      }
      if (next.connected) player.current = { platformId: next.platformId, playerId: next.playerId };
      if (expected && (missingPlayer(expected, next) || !stillApplies(expected, next))) {
        finish();
        setNotice(null);
      } else if (expected) {
        identifyCommand(expected, next);
        // 创建时尚无房号，看到自己当房主的第一间房后就只认这一间。
        if (!expected.roomId) expected.roomId = roomNumber(next);
        accept(expected.early.get(expected.id) ?? lastResult);
      }
      if (created) {
        const same = created.installationId === installationId && created.platformId === next.platformId &&
          created.playerId === next.playerId && next.connected && next.matchState === 'LOBBY' && Date.now() < created.answer.until;
        const roomId = roomNumber(next);
        if (!same || roomId) {
          setAnswer(same && roomId === created.answer.roomId && next.snapshot?.isHost ? created.answer : null);
          created = null;
        }
      }
      // 待核实的发送在旧快照期间完成时，即使状态没变也要触发下方的接收。
      if (!expected?.resumeSending && sameSnapshot(previous, next)) return;
      const pending = command.current;
      // 开始、退出时，离开大厅的快照可能比编号或回执先到。身份没变且仍连接，就沿用原期限接着等。
      if (pending && (!next.connected || (next.matchState !== 'LOBBY' && pending.key !== 'start' && pending.key !== 'exit'))) {
        if (pending.id) finish();
        else pending.leftLobby = true;
      }
      lastRead.current = next;
      setState(next);

      const room = next.snapshot;
      const last = visit.current;
      if (room?.inRoom && room.roomId > 0) {
        // 未指定目录时，后端仍可能自动选中运行中的游戏。
        draftSource.current = installationId;
        const same = last?.room.roomId === room.roomId;
        visit.current = {
          room,
          filledName: same && last ? last.filledName : room.name,
          hosted: room.isHost || Boolean(same && last?.hosted),
          // 从别人的房间直接到了另一间，要换回的仍是最早自己写的那张。
          own: last && (same || !last.hosted) ? last.own : sheet.current,
        };
        // 刚进到一个房间：把表单对齐成房间现在的规则，之后玩家自己改的不再被覆盖。
        if (syncedRoomId.current !== room.roomId) {
          syncedRoomId.current = room.roomId;
          setDraft((previous) => ({
            ...previous,
            modeId: room.mode > 0 ? room.mode : previous.modeId,
            mapId: room.mapId > 0 ? room.mapId : previous.mapId,
            difficulty: clampDifficulty(room.difficulty ?? previous.difficulty),
            upgradePlan: room.upgradePlan > 0 ? room.upgradePlan : previous.upgradePlan,
            timePlan: room.timePlan > 0 ? room.timePlan : previous.timePlan,
            speedType: typeof room.speedType === 'number' && room.speedType > 0 ? room.speedType : previous.speedType,
            roomLabel: typeof room.roomLabel === 'number' && room.roomLabel >= 0 ? room.roomLabel : previous.roomLabel,
            skipStory: typeof room.skipStory === 'boolean' ? room.skipStory : previous.skipStory,
            roomName: room.name || previous.roomName,
            password: room.roomPwd ?? previous.password,
          }));
        }
      } else {
        leaveRoom();
      }
    } catch {
      // 读不到就保留上一次看到的样子。
    }
  }, [installationId, accept, finish, leaveRoom]);

  // 大厅和查房跟登录账号走，游戏里的房间和玩家正在填写的单子不受切账号影响。
  useLayoutEffect(() => {
    setLobbyRooms(null);
    setLobbyError('');
    setLobbyLoading(false);
    setSearch(null);
    setBusy((action) => action === 'search' ? '' : action);
    const reads = lobbyReads.current;
    return () => {
      lobbyRequest.current++;
      reads.clear();
      searchRead.current = null;
    };
  }, [uid]);

  const loadLobby = useCallback(
    async (modeId: number) => {
      if (!desktop || !uid) return;
      // 只复用本账号同玩法还没读完的请求，切回该玩法仍然只认最后一次选择。
      const mine = ++lobbyRequest.current;
      const latest = () => mine === lobbyRequest.current;
      setLobbyLoading(true);
      setLobbyError('');
      const reads = lobbyReads.current;
      const request = reads.get(modeId) ?? invoke<{ rooms?: LobbyRoomSummary[] }>('account_room_lobby', { mode: modeId });
      reads.set(modeId, request);
      try {
        const response = await request;
        if (latest()) setLobbyRooms(Array.isArray(response?.rooms) ? response.rooms : []);
      } catch (error) {
        if (latest()) {
          setLobbyRooms(null);
          setLobbyError(errorText(error, language.current));
        }
      } finally {
        if (reads.get(modeId) === request) reads.delete(modeId);
        if (latest()) setLobbyLoading(false);
      }
    },
    [desktop, uid],
  );

  // 哪些玩法官方现在开着（拿不到就按都开着算，本地的玩法表照常能用）。
  useEffect(() => {
    if (!desktop) return;
    invoke<{ modes?: Array<{ id?: number; officialOpen?: boolean }> }>('account_room_catalog')
      .then((catalog) => {
        if (!Array.isArray(catalog?.modes)) return;
        const next: Record<number, boolean> = {};
        for (const item of catalog.modes) if (typeof item.id === 'number') next[item.id] = item.officialOpen !== false;
        setModeOpen(next);
      })
      .catch(() => undefined);
  }, [desktop]);

  const watch = useCallback((pending: PendingCommand) => {
    command.current = pending;
    pending.timer = window.setTimeout(() => {
      if (command.current === pending) finish();
    }, Math.max(0, pending.until - Date.now()));
    if (pending.id) setWaiting(pending.key);
    else setBusy(pending.key);
  }, [finish]);

  // 页内发送和导航回来共用同一个 IPC Promise。切目录、换房、超时后旧调用不能解锁新操作。
  const observe = useCallback(async (pending: PendingCommand): Promise<string> => {
    const revision = targetRevision.current;
    const canApply = () => {
      if (command.current !== pending || revision !== targetRevision.current) return false;
      if (Date.now() >= pending.until) {
        finish();
        return false;
      }
      if (pending.awaitingPlayer) pending.resumeSending = true;
      return !pending.awaitingPlayer;
    };
    try {
      const id = await pending.sending;
      if (!canApply()) return '';
      setBusy('');
      if (pending.key === 'exit') syncedRoomId.current = 0;
      setNotice({ text: pending.sentText, bad: false });
      if (id) {
        pending.id = id;
        const early = pending.early.get(id);
        pending.early.clear();
        if (early) accept(early);
        else if (pending.leftLobby) finish();
        else setWaiting(pending.key);
      } else {
        finish();
      }
      roomPoll.current?.refresh(350);
      return id || '';
    } catch (error) {
      if (!canApply()) return '';
      finish();
      const text = errorText(error, language.current);
      setNotice({ text, bad: true, modeClosed: isModeClosed(error, text) });
      return '';
    }
  }, [accept, finish]);

  useLayoutEffect(() => {
    lastRead.current = null;
    player.current = {};
    identityDeadline.current = 0;
    setCheckingPlayer(false);
    leaveRoom(draftSource.current !== null && draftSource.current !== installationId);
    draftSource.current = installationId || null;
    setState(null);
    setNotice(null);
    setAnswer(null);
    setWaiting('');
    setBusy((action) => action === 'search' ? action : '');
    const resume = away;
    away = null;
    if (created && (created.installationId !== installationId || created.answer.until <= Date.now())) created = null;
    if (resume?.installationId === installationId && resume.until > Date.now()) {
      resume.resumeSending = !resume.id;
      watch(resume);
    }
    return () => {
      targetRevision.current++;
      away = command.current;
      if (away && !away.roomId) away.leftBeforeRoom = true;
      window.clearTimeout(command.current?.timer);
      command.current = null;
    };
  }, [installationId, leaveRoom, watch]);

  // 回来后第一帧先由 readRoom 核对房间，再接收离页时完成的发送结果（包括失败）。
  useLayoutEffect(() => {
    const pending = command.current;
    if (state && pending?.resumeSending) {
      pending.resumeSending = false;
      void observe(pending);
    }
  }, [state, observe]);

  useEffect(() => {
    if (!desktop) return;
    const poll = serialRefresh(readRoom, 1200);
    roomPoll.current = poll;
    return () => {
      poll.stop();
      roomPoll.current = null;
    };
  }, [desktop, readRoom]);
  const refresh = useCallback(() => roomPoll.current?.refresh(), []);

  useLayoutEffect(() => {
    setLobbyRooms(null);
    void loadLobby(lobbyMode);
  }, [loadLobby, lobbyMode]);

  /** 发一条指令进游戏；游戏照没照做，要等下一次读状态时才知道。返回这条指令的编号，没发出去的是空。 */
  const send = async (key: string, sentText: string, run: () => Promise<string | void>): Promise<string> => {
    if (busy || command.current || searchRead.current) return '';
    created = null;
    setAnswer(null);
    const { speedType, roomLabel, skipStory } = draft;
    const pending: PendingCommand = {
      installationId, platformId: state?.platformId, playerId: state?.playerId, roomId: roomNumber(state),
      key, sentText, id: '', early: new Map(), until: Date.now() + PATIENCE, sending: run(),
      rules: key === 'create' || key === 'modify' ? { speedType, roomLabel, skipStory: Boolean(map.hasStory && skipStory) } : undefined,
    };
    watch(pending);
    return observe(pending);
  };

  const rules = () => ({
    roomPwd: draft.password.trim().slice(0, 12),
    mapId: map.id,
    difficulty: mode.hasDifficulty ? clampDifficulty(draft.difficulty, extremeOpen) : 0,
    upgradePlan: mode.hasUpgrade ? draft.upgradePlan : mode.defaultUpgrade,
    timePlan: draft.timePlan,
    speedType: draft.speedType,
    skipStory: Boolean(map.hasStory && draft.skipStory),
    roomLabel: draft.roomLabel,
  });

  const create = () => {
    if (!inLobby || inRoom) return;
    return send('create', zh ? '已通知游戏创建房间，请留意游戏窗口，房间稍后会显示在这里。' : 'Asked the game to create the room. It will show up here in a moment.', () =>
      invoke<string>('in_game_room_create', {
        installationId: installationId || null,
        request: {
          ...rules(),
          roomName: draft.roomName.trim().slice(0, 36),
          mode: mode.id,
        },
      }),
    );
  };

  const modify = () => {
    if (!inRoom || !isHost) return;
    return send('modify', zh ? '已将新规则发送给游戏，等待游戏确认。' : 'Sent the new rules to the game. Waiting for it to confirm.', () =>
      invoke<string>('in_game_room_modify', {
        installationId: installationId || null,
        request: rules(),
      }),
    );
  };

  const start = () => {
    if (!inRoom || !isHost) return;
    return send('start', zh ? '已通知游戏开始对局。' : 'Asked the game to start the match.', () =>
      invoke<string>('in_game_room_start', {
        installationId: installationId || null,
        isAddBot: fillBots,
      }),
    );
  };

  const kick = (player: RoomPlayer) => {
    if (!inRoom || !isHost || player.playerId <= 0) return;
    return send(`kick:${player.playerId}`, zh ? `已通知游戏将 ${player.name || player.playerId} 移出房间。` : `Asked the game to remove ${player.name || player.playerId}.`, () =>
      invoke<string>('in_game_room_kick', {
        installationId: installationId || null,
        targetPlayerId: player.playerId,
      }),
    );
  };

  const exit = () => {
    if (!inRoom) return;
    return send('exit', zh ? '已通知游戏退出房间。' : 'Asked the game to leave this room.', () =>
      invoke<string>('in_game_room_exit', {
        installationId: installationId || null,
      }),
    );
  };

  const find = async (raw: string) => {
    if (!desktop || !uid || busy || searchRead.current || command.current?.id === '') return;
    const clean = raw.replace(/\D+/g, '').trim();
    if (!clean) {
      setSearch({
        found: false,
        roomId: '',
        error: zh ? '房间号为一串数字，请输入后再查找。' : 'A room number is all digits. Type one first.',
      });
      return;
    }
    setBusy('search');
    const request = invoke<Partial<RoomSearchResult>>('account_room_search', { roomId: clean });
    searchRead.current = request;
    try {
      const response = await request;
      if (searchRead.current !== request) return;
      setSearch({
        found: Boolean(response?.found),
        roomId: response?.roomId || clean,
        isPwd: Boolean(response?.isPwd),
        error: response?.error,
      });
    } catch (error) {
      if (searchRead.current === request) setSearch({ found: false, roomId: clean, error: errorText(error, language.current) });
    } finally {
      if (searchRead.current === request) {
        searchRead.current = null;
        setBusy('');
      }
    }
  };

  /** 复制出去的邀请文字要用的那份房间资料。 */
  const invite = useMemo<ActiveOfficialRoom | null>(() => {
    if (!snapshot || !inRoom) return null;
    // 游戏里新出的玩法、地图，单子上还没有：写编号，后面的难度和升级方案不写。
    // 不能用 getModeSpec、getMapForMode，它们找不到时会拿第一个顶上，发给朋友的就是另一个玩法。
    const modeId = snapshot.mode || draft.modeId;
    const mapId = snapshot.mapId || draft.mapId;
    const roomMode = OFFICIAL_MODES.find((option) => option.id === modeId);
    const roomMap = OFFICIAL_MAPS.find((option) => option.id === mapId);
    const numbered = (id: number) => (zh ? `编号 ${id}` : `No. ${id}`);
    const difficulty = DIFFICULTY_OPTIONS.find((option) => option.id === snapshot.difficulty);
    const upgrade = UPGRADE_PLAN_OPTIONS.find((option) => option.id === snapshot.upgradePlan);
    const time = THINK_TIME_OPTIONS.find((option) => option.id === snapshot.timePlan);
    const speedType = typeof snapshot.speedType === 'number' && snapshot.speedType > 0 ? snapshot.speedType : draft.speedType;
    const speed = SPEED_OPTIONS.find((option) => option.id === speedType);
    const roomLabel = typeof snapshot.roomLabel === 'number' && snapshot.roomLabel >= 0 ? snapshot.roomLabel : draft.roomLabel;
    const roomLabelName = roomMode?.labels.find((option) => option.id === roomLabel)?.label ?? '';
    const skipStory = typeof snapshot.skipStory === 'boolean' ? snapshot.skipStory : draft.skipStory;
    return {
      roomId: String(snapshot.roomId),
      name: snapshot.name || `房间 #${snapshot.roomId}`,
      mode: modeId,
      modeName: roomMode?.name ?? numbered(modeId),
      mapId,
      mapName: roomMap?.name ?? numbered(mapId),
      difficulty: snapshot.difficulty,
      difficultyName: roomMap && roomMode?.hasDifficulty && difficulty ? difficulty.label : '',
      timePlan: snapshot.timePlan,
      timePlanName: time ? time.label : '',
      speedType,
      speedName: speed ? speed.label : '',
      upgradePlan: snapshot.upgradePlan,
      upgradeName: roomMap && roomMode?.hasUpgrade && upgrade ? upgrade.label : '',
      roomLabel,
      roomLabelName,
      skipStory,
      hasPwd: snapshot.hasPwd,
      pwd: snapshot.roomPwd,
      masterId: String(snapshot.masterId),
      playerCount: snapshot.players.length,
      maxPlayers: snapshot.maxPlayers || 4,
      status: snapshot.roomState || 'WAIT',
      handedOff: true,
      message: '',
      ttlSecondsRemaining: 0,
      canUpdate: snapshot.isHost,
      canKick: snapshot.isHost,
      players: [],
    };
  }, [draft.modeId, draft.mapId, draft.roomLabel, draft.skipStory, draft.speedType, inRoom, snapshot, zh]);

  // 只有玩家在表单上主动改动才撤掉失败提示。首个快照自动填单时可能正好收到失败回话。
  const editDraft = (next: Parameters<typeof setDraft>[0]) => {
    setNotice(previous => previous?.bad ? null : previous);
    setDraft(next);
  };
  return {
    desktop,
    installationId,
    roomKey,
    checkingPlayer,
    state,
    snapshot,
    inLobby,
    inRoom,
    isHost,
    draft,
    setDraft: editDraft,
    syncDraft: setDraft,
    pickMode: (modeId: number) => editDraft((previous) => applyModeSelection(previous, modeId)),
    mode,
    maps,
    map,
    extremeOpen,
    extremeReported: reported,
    modeOpen,
    fillBots: concealed ? false : fillBots,
    setFillBots,
    busy,
    waiting,
    answer: concealed ? null : answer,
    notice: concealed ? null : notice,
    setNotice,
    refresh,
    create,
    modify,
    start,
    kick,
    exit,
    invite,
    lobbyMode,
    setLobbyMode,
    lobbyRooms: lobbyRooms ?? [],
    lobbyReady: lobbyRooms !== null,
    lobbyLoading,
    lobbyError,
    reloadLobby: () => loadLobby(lobbyMode),
    search,
    find,
  };
}

export type RoomController = ReturnType<typeof useRoom>;
