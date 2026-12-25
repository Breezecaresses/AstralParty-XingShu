import { useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import type { LibraryState } from '../../../pages/player/LibraryUI';
import { Swap } from '../controls';
import { pluginBlocks, type PluginIssue } from '../pluginIssue';
import { outOfReach } from './AccountBar';
import { channelName } from './matchWords';

type ReplayResult = { requestId: string; status: string; message: string };

/** 手里有一串回放码：让开着的游戏把它放出来。平时收着，不占地方。issue 是星枢插件现在装不上的原因，这时指挥不了游戏。 */
export function ReplayCode({ state, zh, issue }: { state: LibraryState; zh: boolean; issue?: PluginIssue | null }) {
  const [code, setCode] = useState('');
  const [target, setTarget] = useState('');
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState('');
  const generation = useRef(0);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const available = state.sessions.filter((session) => session.connectionState === 'CONNECTED' && session.livePlayerId);
  const connection = available.find((session) => session.connectionId === target) || state.session || available[0];

  useEffect(
    () => () => {
      generation.current++;
      if (timer.current) clearTimeout(timer.current);
    },
    [],
  );

  const play = async () => {
    if (!/^[0-9]{1,30}$/.test(code.trim())) {
      setNotice(zh ? '回放码应为 1 到 30 位数字。' : 'A replay code is 1 to 30 digits.');
      return;
    }
    if (!connection) {
      const blocked = outOfReach(state, issue);
      setNotice(
        blocked
          ? pluginBlocks(blocked, { zh: '在游戏中播放回放', en: 'replays in the game' }, zh)
          : zh ? '请先从星枢启动游戏，登录后停在大厅。' : 'Launch the game from XingShu and stay in the lobby first.',
      );
      return;
    }
    setBusy(true);
    setNotice(zh ? '正在请求游戏加载回放…' : 'Asking the game to load the replay…');
    const current = ++generation.current;
    try {
      const response = await invoke<ReplayResult>('request_game_replay', { connectionId: connection.connectionId, replayId: code.trim() });
      if (current !== generation.current) return;
      setNotice(response.message);
      const poll = async () => {
        try {
          const result = await invoke<ReplayResult>('get_game_replay_status', { requestId: response.requestId });
          if (current !== generation.current) return;
          setNotice(result.message);
          if (result.status === 'loading') timer.current = setTimeout(() => void poll(), 1000);
          else setBusy(false);
        } catch {
          if (current === generation.current) {
            setBusy(false);
            setNotice(zh ? '未能读取回放的加载状态，请确认游戏仍在运行。' : 'Could not read the replay status; check the game is still running.');
          }
        }
      };
      timer.current = setTimeout(() => void poll(), 800);
    } catch (error) {
      if (current === generation.current) {
        setBusy(false);
        setNotice(
          typeof error === 'object' && error && 'message' in error
            ? String(error.message)
            : zh ? '回放请求失败，请稍后重试。' : 'The replay request failed; try again later.',
        );
      }
    }
  };

  const words = zh ? ['在游戏中播放', '正在加载…'] : ['Play in the game', 'Loading…'];

  return (
    <details className="xs-fold xs-data-code">
      <summary>{zh ? '已有回放码？在游戏中播放' : 'Have a replay code? Play it in the game'}</summary>
      <p>
        {zh
          ? '游戏需正在运行并停在大厅。时间过久或版本不匹配的回放可能无法播放。'
          : 'The game must be running in the lobby. Very old or mismatched replays may not load.'}
      </p>
      <form
        className="xs-chip-row"
        onSubmit={(event) => {
          event.preventDefault();
          if (!busy) void play();
        }}
      >
        <input
          className="xs-input"
          aria-label={zh ? '回放码' : 'Replay code'}
          placeholder={zh ? '输入或粘贴数字回放码' : 'Replay code (digits)'}
          inputMode="numeric"
          maxLength={30}
          value={code}
          readOnly={busy}
          onChange={(event) => setCode(event.target.value)}
        />
        {available.length > 1 && (
          <select
            className="xs-select"
            aria-label={zh ? '选择用于播放的游戏' : 'Which game'}
            value={connection?.connectionId || ''}
            disabled={busy}
            onChange={(event) => setTarget(event.target.value)}
          >
            {available.map((session) => (
              <option key={session.connectionId} value={session.connectionId}>
                {channelName(session.platformId, zh)}
                {zh ? '，' : ', '}UID {session.livePlayerId}
              </option>
            ))}
          </select>
        )}
        <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={busy || undefined} aria-busy={busy || undefined}>
          <Swap words={words} now={words[busy ? 1 : 0]} />
        </button>
      </form>
      {notice && <p role="status">{notice}</p>}
    </details>
  );
}
