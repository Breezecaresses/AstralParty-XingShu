import { invoke } from '@tauri-apps/api/core';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  DIFFICULTY_OPTIONS,
  OFFICIAL_MAPS,
  OFFICIAL_MODES,
  SPEED_OPTIONS,
  THINK_TIME_OPTIONS,
  UPGRADE_PLAN_OPTIONS,
  applyModeSelection,
  createDefaultOfficialDraft,
  getMapForMode,
  getMapsForMode,
  getModeSpec,
  type ActiveOfficialRoom,
  type LobbyRoomSummary,
  type OfficialRoomDraft,
} from '../../../pages/room/roomTemplateData';
import { isTauriRuntime } from '../../../shared/runtime';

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
}

interface RoomCommandResult {
  requestId: string;
  action: string;
  ok: boolean;
  errId: number;
  roomId: number;
  message: string;
}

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

export function useRoom(installationId: string, hasAccount: boolean, zh: boolean) {
  const desktop = isTauriRuntime();
  const [state, setState] = useState<InGameRoomState | null>(null);
  const [draft, setDraft] = useState<OfficialRoomDraft>(() => createDefaultOfficialDraft());
  const [fillBots, setFillBots] = useState(false);
  const [lobbyMode, setLobbyMode] = useState(4);
  const [lobbyRooms, setLobbyRooms] = useState<LobbyRoomSummary[]>([]);
  const [lobbyLoading, setLobbyLoading] = useState(false);
  const [lobbyError, setLobbyError] = useState('');
  const [search, setSearch] = useState<RoomSearchResult | null>(null);
  const [busy, setBusy] = useState('');
  const [modeOpen, setModeOpen] = useState<Record<number, boolean>>({});
  const [notice, setNotice] = useState<RoomNotice | null>(null);

  const lastResultId = useRef('');
  const syncedRoomId = useRef(0);
  const lobbyRequest = useRef(0);
  const sheet = useRef(draft);
  sheet.current = draft;
  /** 现在在哪间房，在里面当没当过房主。own 是进房前自己写的单子：离开别人的房间后，房间名和密码换回那上面的。 */
  const visit = useRef<{ room: RoomSnapshot; hosted: boolean; own: OfficialRoomDraft } | null>(null);

  const snapshot = state?.snapshot ?? null;
  const inLobby = Boolean(state?.connected && state.matchState === 'LOBBY');
  const inRoom = Boolean(inLobby && state?.inRoom && snapshot && snapshot.roomId > 0);
  const isHost = Boolean(inRoom && snapshot?.isHost);

  const mode = useMemo(() => getModeSpec(draft.modeId), [draft.modeId]);
  const maps = useMemo(() => getMapsForMode(draft.modeId), [draft.modeId]);
  const map = useMemo(() => getMapForMode(draft.modeId, draft.mapId), [draft.modeId, draft.mapId]);

  const refresh = useCallback(async () => {
    if (!desktop) return;
    try {
      const next = await invoke<InGameRoomState>('in_game_room_state', {
        installationId: installationId || null,
      });
      setState(next);

      const room = next.snapshot;
      const last = visit.current;
      if (room?.inRoom && room.roomId > 0) {
        const same = last?.room.roomId === room.roomId;
        visit.current = {
          room,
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
            difficulty: Math.max(0, Math.min(3, room.difficulty ?? previous.difficulty)),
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
        syncedRoomId.current = 0;
        visit.current = null;
        // 自己当房主的房照旧留着。对局中也能改这张单子，那时已经另写过的不换。
        if (last && !last.hosted) {
          setDraft((previous) => ({
            ...previous,
            roomName: previous.roomName === last.room.name ? last.own.roomName : previous.roomName,
            password: previous.password === last.room.roomPwd ? last.own.password : previous.password,
          }));
        }
      }

      const result = next.lastResult;
      if (result?.requestId && result.requestId !== lastResultId.current) {
        lastResultId.current = result.requestId;
        if (result.ok) {
          setNotice({
            text: result.message || (zh ? '游戏已执行此操作。' : 'Done in game.'),
            bad: false,
          });
        } else {
          const text = result.message || (zh ? `游戏未执行此操作（错误码 ${result.errId}）。` : `The game refused (code ${result.errId}).`);
          setNotice({
            text,
            bad: true,
            modeClosed: result.errId === 10015 || text.includes('10015'),
          });
        }
      }
    } catch {
      // 读不到就保留上一次看到的样子。
    }
  }, [desktop, installationId, zh]);

  const loadLobby = useCallback(
    async (modeId: number) => {
      if (!desktop || !hasAccount) return;
      // 上一个玩法还没读完就换了，只认最后这一次读到的。
      const mine = ++lobbyRequest.current;
      const latest = () => mine === lobbyRequest.current;
      setLobbyLoading(true);
      setLobbyError('');
      try {
        const response = await invoke<{ rooms?: LobbyRoomSummary[] }>('account_room_lobby', { mode: modeId });
        if (latest()) setLobbyRooms(Array.isArray(response?.rooms) ? response.rooms : []);
      } catch (error) {
        if (latest()) setLobbyError(errorText(error, zh));
      } finally {
        if (latest()) setLobbyLoading(false);
      }
    },
    [desktop, hasAccount, zh],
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

  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => void refresh(), 1200);
    return () => window.clearInterval(timer);
  }, [refresh]);

  useEffect(() => {
    void loadLobby(lobbyMode);
  }, [loadLobby, lobbyMode]);

  /** 发一条指令进游戏；游戏照没照做，要等下一次读状态时才知道。返回这条指令的编号，没发出去的是空。 */
  const send = async (key: string, sentText: string, run: () => Promise<string | void>): Promise<string> => {
    if (busy) return '';
    setBusy(key);
    try {
      const id = await run();
      setNotice({ text: sentText, bad: false });
      window.setTimeout(() => void refresh(), 350);
      return id || '';
    } catch (error) {
      const text = errorText(error, zh);
      setNotice({ text, bad: true, modeClosed: isModeClosed(error, text) });
      return '';
    } finally {
      setBusy('');
    }
  };

  const rules = () => ({
    roomPwd: draft.password.trim().slice(0, 12),
    mapId: map.id,
    difficulty: mode.hasDifficulty ? Math.max(0, Math.min(3, Math.trunc(draft.difficulty))) : 0,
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
    return send('exit', zh ? '已通知游戏退出房间。' : 'Asked the game to leave this room.', async () => {
      await invoke<string>('in_game_room_exit', {
        installationId: installationId || null,
      });
      syncedRoomId.current = 0;
    });
  };

  const find = async (raw: string) => {
    const clean = raw.replace(/\D+/g, '').trim();
    if (!clean) {
      setSearch({
        found: false,
        roomId: '',
        error: zh ? '房间号为一串数字，请输入后再查找。' : 'A room number is all digits. Type one first.',
      });
      return;
    }
    if (busy) return;
    setBusy('search');
    try {
      const response = await invoke<{
        found?: boolean;
        roomId?: string;
        isPwd?: boolean;
        error?: string;
      }>('account_room_search', { roomId: clean });
      setSearch({
        found: Boolean(response?.found),
        roomId: response?.roomId || clean,
        isPwd: Boolean(response?.isPwd),
        error: response?.error,
      });
    } catch (error) {
      setSearch({ found: false, roomId: clean, error: errorText(error, zh) });
    } finally {
      setBusy('');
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

  return {
    desktop,
    state,
    snapshot,
    inLobby,
    inRoom,
    isHost,
    draft,
    setDraft,
    pickMode: (modeId: number) => setDraft((previous) => applyModeSelection(previous, modeId)),
    mode,
    maps,
    map,
    modeOpen,
    fillBots,
    setFillBots,
    busy,
    notice,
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
    lobbyRooms,
    lobbyLoading,
    lobbyError,
    reloadLobby: () => loadLobby(lobbyMode),
    search,
    find,
  };
}

export type RoomController = ReturnType<typeof useRoom>;
