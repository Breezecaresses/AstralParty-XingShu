import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { readCurrentPresetName } from '../../../pages/launcher/modPresets';
import { isLauncherPreview } from '../../../shared/runtime';
import { useLaunch } from '../launchController';
import { useLaunchKey } from '../LaunchKey';
import { useMods } from '../modsController';
import { conflictIssue } from '../pluginIssue';
import { deskBall, useBallEvent } from './useDeskBall';

interface Ask {
  what: 'launch' | 'preset';
  name?: string | null;
}

/**
 * 主窗口替悬浮球做事：启动游戏、换方案。走的是启动栏上那个按钮同一条路，会先检查游戏、装好插件。
 * 没做成、或者要人选的，把主窗口叫出来停在主页，原因那里都写着。
 */
export function useBallAsks() {
  const launch = useLaunch();
  const mods = useMods();
  const key = useLaunchKey();
  const navigate = useNavigate();
  const { zh, installationId, watch, confirmSession } = launch;
  /** 还没做的。先换方案再启动。fresh：这之后问过游戏在不在运行了。 */
  const [asks, setAsks] = useState<{ preset?: string; launch?: boolean; fresh?: boolean }>({});
  /** 正在进行的这一次启动：是不是球要的，走没走到真正启动那一步。 */
  const attempt = useRef<{ asked: boolean; began: boolean } | null>(null);
  const [problem, setProblem] = useState('');
  const launching = launch.busy || mods.launchQueued;

  const callUser = () => {
    navigate('/dashboard');
    void deskBall.openHub();
  };

  useBallEvent<Ask>('desk-ball://ask', ({ what, name }) => {
    if (what === 'launch') setAsks((now) => ({ ...now, launch: true, fresh: false }));
    else if (what === 'preset' && name) setAsks((now) => ({ ...now, preset: name, fresh: false }));
  });

  // 有的页面平时不看游戏在不在运行，留着的是上次看到的。先问一次再决定做不做。
  const asked = Boolean(asks.launch) || asks.preset !== undefined;
  const needed = asked || launching;
  useEffect(() => (needed ? watch() : undefined), [needed, watch]);
  const unsure = asked && !asks.fresh;
  useEffect(() => {
    if (!unsure) return;
    let active = true;
    void confirmSession().then(() => active && setAsks((now) => ({ ...now, fresh: true })));
    return () => {
      active = false;
    };
    // 每来一次请求问一次。confirmSession 里用到的都是 ref。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [unsure]);

  // 这一次启动结束了没有、成没成。
  useEffect(() => {
    if (launching) {
      attempt.current ??= { asked: false, began: false };
      if (launch.busy) attempt.current.began = true;
      if (problem) setProblem('');
      return;
    }
    const over = attempt.current;
    if (!over) return;
    attempt.current = null;
    if (over.began && launch.phase !== 'idle') return;
    setProblem(
      launch.activeError ||
        (launch.conflict && conflictIssue(zh).title) ||
        (mods.notice?.kind === 'error' && mods.notice.text) ||
        (zh ? '游戏没有启动' : 'The game did not start'),
    );
    if (over.asked) callUser();
  });

  useEffect(() => {
    if (unsure) return;
    if (asks.preset !== undefined) {
      const running = launch.action === 'running' || launch.busy;
      // 游戏位置、清单没读完，别的开关还在改，等它们做完。游戏已经开着就改不了了。
      if (!running && (launch.target.busy || (installationId && (!mods.ready || mods.pendingKey || mods.applying)))) return;
      setAsks(({ launch: also, fresh }) => ({ launch: also, fresh }));
      const preset = running ? undefined : mods.presets.find((one) => one.name === asks.preset);
      if (!preset) {
        callUser();
        return;
      }
      void mods.applyPreset(preset).then(() => {
        if (readCurrentPresetName(installationId) !== preset.name) callUser();
      });
      return;
    }
    // 游戏文件改到一半不能启动，等它改完。
    if (!asks.launch || key.locked) return;
    setAsks({});
    if (key.going) return;
    if (key.running || key.pickFolder || key.checkFailed) {
      if (!key.running) key.press();
      callUser();
      return;
    }
    attempt.current = { asked: true, began: false };
    key.press();
  });

  /** 游戏开起来以后会不会有插件连上来。还没查完的先当会有。 */
  const plugin = !launch.disk || launch.hasPlugin;
  useEffect(() => {
    if (!isLauncherPreview) void deskBall.report({ installationId, launching, problem, plugin });
  }, [installationId, launching, problem, plugin]);
}

/** 放在外壳里，启动器开着就一直在。 */
export function BallAsks() {
  useBallAsks();
  return null;
}
