import { useEffect, useState, useSyncExternalStore, type ReactNode } from 'react';
import { platformSessionGeneration, subscribePlatformAccount } from '../../../../shared/platformAccountClient';
import { Link } from 'react-router-dom';
import { useSpectatorState } from '../../../../pages/spectator/useSpectatorState';
import { cloudHeadline } from '../../../../pages/spectator/cloudWatch';
import { gameAccountService } from '../../../../services/gameAccountService';
import { liveMatchContext, livePlayerId } from '../../../../services/runtimeTruth';
import { isTauriRuntime } from '../../../../shared/runtime';
import { Swap } from '../../controls';
import { Mark } from '../../Glyph';
import { LaunchHere, LaunchSaid } from '../../LaunchKey';
import { useLaunch, useWatchGame } from '../../launchController';
import { usePluginGate } from '../../launchNotes';
import { pluginBlocks } from '../../pluginIssue';
import { AccountChoice } from './AccountChoice';
import { AltPathHint, FollowDetails, FollowFailed, FollowStatus, wasDropped } from './FollowStatus';
import { Hands } from './Hands';
import { HostedObserverPanel } from './HostedObserverPanel';
import { SessionFacts } from './SessionFacts';
import { handsText, platformText } from './words';
import './spectator.css';

/**
 * 星枢观战：用另一个账号（小号）观战自己正在打的对局，把四家手牌显示在这里。
 * 状态和后端调用都在 pages/spectator/useSpectatorState.ts 里，这个文件只管怎么摆。
 */
export function SpectatorPage() {
  // Retire lists, approvals, manual codes and in-flight callbacks on a platform account change.
  const session = useSyncExternalStore(subscribePlatformAccount, platformSessionGeneration, platformSessionGeneration);
  return <SpectatorSessionPage key={session} />;
}

function SpectatorSessionPage() {
  const { zh, target } = useLaunch();
  useWatchGame();
  const blocker = usePluginGate();
  const desktop = isTauriRuntime();
  const {
    lifecycleState,
    roomState,
    isConnected,
    isGameRunning,
    accountMode,
    setAccountMode,
    userAccountInfo,
    managedAccountInfo,
    startLocalManagedValidation,
    useCloudManagedPool,
    cloudPoolMode,
    poolRead,
    resumeCloudWatch,
    cloudWatchState,
    cloudManualCode,
    startCloudWatchByCode,
    stopCloudWatch,
    isRefreshing,
    manualRefresh,
    onPoolChanged,
    resolvedSessions,
    mainSession,
    spectatorSession,
    spectatorPrompt,
    launchSpectatorClient,
    autoFollowState,
    autoFollowContext,
    retryAutoFollow,
    manualJoinAutoFollow,
  } = useSpectatorState();

  // 第一次读完之前，userAccountInfo 还是打开时的那一份；读的时候出错，则是连接状态先变。
  // 没读完就不能说“未启动”，也不能摆出“启动游戏”。
  const [infoAtOpen] = useState(userAccountInfo);
  const reading = desktop && userAccountInfo === infoAtOpen && lifecycleState === 'NOT_CONNECTED';

  const [launching, setLaunching] = useState(false);
  const [launchNote, setLaunchNote] = useState<string | null>(null);
  const [launchFailed, setLaunchFailed] = useState(false);
  const [copied, setCopied] = useState<'done' | 'failed' | null>(null);
  const [cloudCodeInput, setCloudCodeInput] = useState('');

  const altBinding = gameAccountService.getBindingByRole('USER_SPECTATOR');
  const altPlatformId = spectatorSession?.platformId ?? altBinding?.platformId ?? null;
  const altPlatform = platformText(altPlatformId, zh);

  const hasRoom = roomState.roomId !== null && Object.keys(roomState.roomPlayers || {}).length > 0;
  /** 小号断开后又连上、还没收到新手牌时，留着的仍是断开前的那一份，不能算正在看。 */
  const live = cloudPoolMode ? isConnected : isConnected && (autoFollowState === 'SPECTATING' || (lifecycleState !== 'DISCONNECTED' && lifecycleState !== 'CONNECTED_NOT_SPECTATING'));
  const spectating = live && (hasRoom || autoFollowState === 'SPECTATING');
  const mainInMatch = liveMatchContext(mainSession?.session)?.matchState === 'MAIN_IN_MATCH';
  const watchCode = liveMatchContext(mainSession?.session)?.spectatorCode || cloudWatchState.watchCode || '';
  /** 选了托管、但云端池暂不可用且未开本机验证 */
  const managedIdle =
    accountMode === 'XINGSHU_MANAGED' &&
    managedAccountInfo.executionMode !== 'LOCAL_VALIDATION' &&
    (!cloudPoolMode || managedAccountInfo.status === 'SERVICE_NOT_CONFIGURED');
  // 自动跟随要两边的游戏都连上星枢。还没连上的那一边玩的就是当前选的这处游戏、星枢插件又装不上时，会一直等不到。
  // 这个渠道已经有游戏连着的，说明插件在起作用，差的只是认出是哪个账号。
  const mainBinding = gameAccountService.getBindingByRole('MAIN');
  const linked = resolvedSessions.some((client) => client.platformId === target.channel && client.status === 'CONNECTED');
  const altIssue = !linked && !spectatorSession && altPlatformId === target.channel ? blocker : null;
  const mainIssue = !linked && !altIssue && !mainSession && (!mainBinding || mainBinding.platformId === target.channel) ? blocker : null;
  const followIssue = altIssue ?? mainIssue;
  // 没有记录主账号，就不知道该跟随谁的对局。小号连上了但还没认出来时，先说小号的事。
  const needsMain = !mainBinding && !mainSession && (isConnected || !spectatorSession);
  // 确定跟不了时，不再说“小号已经就位”“进入对局后，小号会自动跟随”。
  const cannotFollow = followIssue !== null && followIssue.kind !== 'files' && (autoFollowState === 'IDLE' || autoFollowState === 'MAIN_MATCH_ENDED');
  const others = resolvedSessions.filter((client) => client.connectionId !== mainSession?.connectionId && client.connectionId !== spectatorSession?.connectionId);
  /** 小号的渠道上开着游戏，登录的却不是记录的那个账号：再启动、再等都不会有结果，要换账号或者改记录。 */
  const stranger = !spectatorSession && !cannotFollow && altBinding ? others.find((client) => client.platformId === altBinding.platformId && client.playerId !== null) : undefined;

  // 从别处带着 ?view=hands 过来时，直接滚到手牌
  useEffect(() => {
    if (!window.location.search.includes('view=hands')) return;
    const timer = window.setTimeout(() => document.getElementById('spectator-hand-grid')?.scrollIntoView({ block: 'start' }), 600);
    return () => window.clearTimeout(timer);
  }, []);

  // 小号的游戏连上了，或者后来断开了，启动时说的那句都过去了。
  const altLinked = spectatorSession !== null || stranger !== undefined;
  useEffect(() => setLaunchNote(null), [altLinked]);

  const launchAlt = async () => {
    setLaunching(true);
    setLaunchNote(null);
    const result = await launchSpectatorClient();
    setLaunching(false);
    setLaunchFailed(!result?.success && !result?.alreadyRunning);
    const unreachable = altIssue && pluginBlocks(altIssue, { zh: '让小号连接星枢', en: 'connecting the alt' }, zh);
    if (!result) {
      setLaunchNote(
        spectatorPrompt ||
          (zh
            ? `无法启动 ${altPlatform} 上的游戏。请确认这个渠道已安装游戏并安装星枢插件后重试。`
            : `Could not start the game on ${altPlatform}. Check that it is installed with XingShu plugin, then try again.`),
      );
    } else if (result.alreadyRunning) {
      setLaunchNote(`${zh ? '小号的游戏已在运行。' : 'The alt’s game is already running. '}${unreachable ?? (zh ? '连接星枢后，这里会自动更新。' : 'This page updates once it connects.')}`);
    } else if (!result.success && /(程序|完整)路径$/.test(result.message || '')) {
      // 没填好小号的游戏装在哪。后面跟着的那句会说去哪里填，不用把后端的话再写一遍。
      setLaunchNote(zh ? `无法启动 ${altPlatform} 上的游戏。` : `Could not start the game on ${altPlatform}.`);
    } else if (!result.success) {
      setLaunchNote(zh ? `启动失败：${result.message || '游戏没有回应'}。` : `Could not start: ${result.message || 'the game did not respond'}.`);
    } else {
      setLaunchNote(`${zh ? `已通知 ${altPlatform} 启动游戏。` : `Asked ${altPlatform} to start the game. `}${unreachable ?? (zh ? '在游戏中登录小号后，这里会自动更新。' : 'Log the alt in there and this page updates by itself.')}`);
    }
  };

  const copyCode = () => {
    if (!watchCode) return;
    const say = (result: 'done' | 'failed') => {
      setCopied(result);
      window.setTimeout(() => setCopied(null), 2000);
    };
    void navigator.clipboard.writeText(watchCode).then(
      () => say('done'),
      () => say('failed'),
    );
  };

  // 手牌已经传过来了，之前那次没进成就不用再提。
  const failed = !cloudPoolMode && autoFollowState === 'AUTO_JOIN_FAILED' && !(hasRoom && live) && !stranger;
  /** 那次没进成以后手牌还是来过，说明小号进去了，是后来才断开的。当时没进成的原因就不用再提。 */
  const failure = hasRoom && (roomState.lastUpdatedMs ?? 0) > autoFollowContext.stateTimestamp ? { ...autoFollowContext, failureReason: 'SPECTATOR_DISCONNECTED' as const } : autoFollowContext;
  /** 小号的游戏正在启动，或者小号正在进房：等着就行，没有要点的 */
  const underWay = ['LAUNCHING_SPECTATOR_CLIENT', 'WAITING_SPECTATOR_RUNTIME', 'AUTO_JOINING', 'SPECTATING'].includes(autoFollowState);
  /** 眼下该做的是启动小号的游戏，或者先记录哪个是小号 */
  const altActionFirst = !cloudPoolMode && !hasRoom && accountMode !== null && !managedIdle && !failed && !underWay && !cannotFollow && !spectatorSession;

  const cloudLoginRequired = cloudPoolMode && (cloudWatchState.status === 'auth' ||
    (poolRead && ['LOGIN_REQUIRED', 'EXPIRED'].includes(managedAccountInfo.status)));
  const poolVisible = cloudPoolMode && poolRead && !cloudLoginRequired && cloudWatchState.status !== 'error'
    && !['OFFLINE', 'ERROR', 'SERVICE_NOT_CONFIGURED'].includes(managedAccountInfo.status)
    && managedAccountInfo.poolIdle != null && managedAccountInfo.poolTotal != null;
  const headline = (() => {
    if (!desktop) return zh ? '观战要在电脑上的星枢里用。' : 'Spectating works in the desktop app.';
    if (reading) return zh ? '正在读取两个账号的状态…' : 'Reading the two accounts…';
    if (cloudPoolMode) {
      return cloudHeadline(cloudWatchState.status, poolRead ? managedAccountInfo : null, hasRoom, live, roomState.roomId, zh);
    }
    if (hasRoom && !isConnected) return zh ? '小号断开了，下面是它最后看到的手牌。' : 'The alt disconnected. Below are the last hands it saw.';
    if (hasRoom && !live) return zh ? '小号重新连上了，下面仍是它断开前看到的手牌。' : 'The alt is back. Below are still the hands from before it disconnected.';
    if (hasRoom) return zh ? `正在看房间 #${roomState.roomId} 的四家手牌。` : `Watching all four hands in room #${roomState.roomId}.`;
    if (accountMode === null) return zh ? '先选择用来观战的账号。' : 'First choose which account will spectate.';
    if (managedIdle) return zh ? '星枢云端托管池暂不可用，可先用自己的小号。' : 'Cloud pool is temporarily unavailable. Use your own alt for now.';
    if (stranger) return zh ? '小号的游戏登录的不是你记录的账号。' : 'The alt’s game is logged in to a different account.';
    if (failed && wasDropped(autoFollowContext)) return zh ? '小号断开了，这一局的观战已停止。' : 'The alt disconnected, so spectating this match stopped.';
    if (failed) return zh ? '小号未能进入你的对局。' : 'The alt could not join your match.';
    if (autoFollowState === 'AUTO_JOINING') return zh ? '正在让小号进入你的对局。' : 'Sending the alt into your match.';
    if (autoFollowState === 'SPECTATING') return zh ? '小号进房了，正在等第一份手牌。' : 'The alt is in the room; waiting for the first hands.';
    if (autoFollowState === 'LAUNCHING_SPECTATOR_CLIENT') return zh ? '正在启动小号的游戏。' : 'Starting the game on the alt.';
    if (autoFollowState === 'WAITING_SPECTATOR_RUNTIME') return zh ? '小号的游戏已启动，正在等待它连接星枢。' : 'The game on the alt is up; waiting for it to connect to XingShu.';
    if (cannotFollow) return zh ? '现在还不能自动跟随你的对局。' : 'Auto-follow is not available right now.';
    if (!spectatorSession) {
      if (!altBinding) return zh ? '先告诉星枢，哪个账号是你的小号。' : 'First tell XingShu which account is your alt.';
      return zh ? '先启动小号的游戏。' : 'Start the game on the alt first.';
    }
    if (!isConnected) return zh ? '小号的游戏已连接，还没认出登录的是哪个账号。' : 'The game on the alt is connected, but its account is not recognised yet.';
    if (needsMain) return zh ? '再告诉星枢，哪个账号是你的主账号。' : 'Now tell XingShu which account is your main.';
    if (autoFollowState === 'MAIN_MATCH_ENDED') return zh ? '这一局打完了，等你开下一局。' : 'That match is over. Waiting for your next one.';
    if (mainInMatch) return zh ? '你已经在对局里，小号马上跟进来。' : 'You are in a match; the alt is about to follow.';
    return zh ? '小号已经就位，等你开一局。' : 'The alt is ready. Waiting for you to start a match.';
  })();

  // 启动小号的游戏：是眼下该做的那一步时放在标题下面，当主按钮；别的时候跟在小号那一格里，那里已经写着是哪个渠道。
  const altKey = `xs-btn ${altActionFirst ? 'xs-btn--primary' : 'xs-btn--outline xs-btn--sm'}`;
  const altWord = altActionFirst
    ? zh
      ? `启动 ${altPlatform} 上的游戏`
      : `Start the game on ${altPlatform}`
    : underWay
      ? zh
        ? '再次启动'
        : 'Start it again'
      : zh
        ? '启动小号的游戏'
        : 'Start its game';
  const altWords = [altWord, zh ? '正在启动…' : 'Starting…'];
  const altAction = spectatorSession ? null : altBinding && !stranger ? (
    <button
      type="button"
      className={altKey}
      aria-disabled={launching || isGameRunning}
      aria-busy={launching || undefined}
      title={isGameRunning ? (zh ? '小号的游戏已在运行。' : 'The alt’s game is already running.') : undefined}
      onClick={() => !launching && !isGameRunning && void launchAlt()}
    >
      <Swap words={altWords} now={altWords[launching ? 1 : 0]} />
    </button>
  ) : (
    <Link className={altKey} to="/player/accounts">
      {stranger ? (zh ? '前往更换记录' : 'Change the bound alt') : zh ? '前往记录小号' : 'Bind the alt'}
    </Link>
  );
  const copyWords = zh ? ['复制观战码', '已复制', '未能复制'] : ['Copy watch code', 'Copied', 'Could not copy'];
  // 小号的游戏连上以后，“无法启动”“在游戏中登录小号后”这些都过去了。
  const launchResult = launchNote && !altLinked && (
    <p className="xs-spec-result" role="status">
      {launchNote}
      {launchFailed && <AltPathHint platformId={altPlatformId} zh={zh} />}
    </p>
  );

  /** 标题下面的那一步。小号已经在看，或者只差等它进房时，没有要做的。 */
  const nextStep = (): ReactNode => {
    if (accountMode === null) {
      return (
        <>
          <p className="xs-muted">{zh
            ? '选择云端观战后，星枢会接收设备标识、主账号 UID（如有）和已有的登录凭证。开始观战时还会发送对局信息或观战码。'
            : 'Cloud spectating sends a device ID, your main UID (if known) and available sign-in tokens to XingShu. Watching also sends match details or a watch code.'}</p>
          <button type="button" className="xs-btn xs-btn--primary" onClick={() => setAccountMode('USER_OWNED')}>
            {zh ? '使用自己的小号' : 'Use my own alt'}
          </button>
          <button type="button" className="xs-btn xs-btn--quiet" onClick={() => setAccountMode('XINGSHU_MANAGED')}>
            {zh ? '使用星枢托管的账号' : 'Use a managed account'}
          </button>
        </>
      );
    }
    if (cloudPoolMode) {
      return (
        <form
          className="xs-spec-cloud-form"
          onSubmit={(e) => {
            e.preventDefault();
            if (cloudCodeInput.trim()) {
              void startCloudWatchByCode(cloudCodeInput);
            }
          }}
        >
          <input
            className="xs-input xs-spec-cloud-input"
            value={cloudCodeInput}
            onChange={(e) => setCloudCodeInput(e.target.value.toUpperCase())}
            aria-label={zh ? '观战码' : 'Watch code'}
            placeholder={zh ? '输入 4 至 16 位观战码' : 'Enter a 4–16 character watch code'}
            maxLength={16}
          />
          <button type="submit" className="xs-btn xs-btn--primary" disabled={!/^[A-Z0-9]{4,16}$/.test(cloudCodeInput.trim())}>
            {zh ? '云端托管观战' : 'Watch via cloud'}
          </button>
          {(cloudWatchState.status === 'stopped' || cloudWatchState.status === 'ended') ? (
            <button type="button" className="xs-btn xs-btn--outline" onClick={resumeCloudWatch}>
              {cloudWatchState.status === 'ended' ? (zh ? '重试观战' : 'Retry') : (zh ? '重新观看这一局' : 'Watch this match again')}
            </button>
          ) : (cloudManualCode || mainInMatch) && (
            <button type="button" className="xs-btn xs-btn--quiet" onClick={() => void stopCloudWatch()}>
              {zh ? '停止观战' : 'Stop'}
            </button>
          )}
          <button type="button" className="xs-btn xs-btn--outline" onClick={() => setAccountMode('USER_OWNED')}>
            {zh ? '改用自己的小号' : 'Use my own alt'}
          </button>
        </form>
      );
    }
    if (managedIdle) {
      return (
        <button type="button" className="xs-btn xs-btn--primary" onClick={() => setAccountMode('USER_OWNED')}>
          {zh ? '改用自己的小号' : 'Switch to my own alt'}
        </button>
      );
    }
    if (failed || underWay) return null;
    if (cannotFollow) {
      return (
        <Link className="xs-btn xs-btn--primary" to="/extensions/launcher">
          {zh ? '前往模组页查看' : 'See the Mods page'}
        </Link>
      );
    }
    if (altActionFirst) return altAction;
    if (needsMain) {
      return (
        <Link className="xs-btn xs-btn--primary" to="/player/accounts">
          {zh ? '前往记录主账号' : 'Bind the main account'}
        </Link>
      );
    }
    // 小号就位了，只差主账号开游戏。当前选的这处游戏就是主账号的，才给这个按钮。
    return !mainSession && (!mainBinding || mainBinding.platformId === target.channel) ? (
      <>
        <LaunchHere />
        <LaunchSaid />
      </>
    ) : null;
  };
  const step = hasRoom ? null : nextStep();

  /** 标题下面那行字：还没开始用时说这一页是做什么的，开始以后说跟到哪一步了。 */
  const explaining = accountMode === null || managedIdle || (altActionFirst && !stranger && (!altBinding || autoFollowState === 'IDLE' || autoFollowState === 'MAIN_MATCH_ENDED'));
  // 要进的就是主账号这一局时，房间和观战码下面那一栏里有，不再说一遍。
  const mainMatch = liveMatchContext(mainSession?.session);
  const joining = autoFollowContext.activeTarget;
  const sameMatch = !!joining && (joining.watchCode || joining.spectatorCode || '') === watchCode && (joining.internalRoomId ?? joining.roomId) === mainMatch?.internalRoomId;
  const followLine =
    !cloudPoolMode &&
    !managedIdle &&
    accountMode !== null &&
    !cannotFollow &&
    !failed &&
    (stranger ? (
      <p className="xs-muted" role="status">
        {zh
          ? `${altPlatform} 上登录的是 UID ${stranger.playerId}，记录的小号是 UID ${altBinding?.playerId}。请在游戏中换成记录的账号，或更换记录。`
          : `${altPlatform} is logged in as UID ${stranger.playerId}, but the bound alt is UID ${altBinding?.playerId}. Switch accounts in the game, or change the bound alt.`}
      </p>
    ) : needsMain ? (
      <p className="xs-muted">{zh ? '记录主账号后，星枢才知道该跟随哪个账号的对局。' : 'Once your main is bound, XingShu knows whose matches to follow.'}</p>
    ) : (
      <FollowStatus state={autoFollowState} context={autoFollowContext} recognised={isConnected || !spectatorSession} showTarget={!sameMatch} zh={zh} />
    ));
  const issueNote = !cloudPoolMode && followIssue && !managedIdle && accountMode !== null && (
    <p className="xs-note xs-look-note">
      {pluginBlocks(followIssue, altIssue ? { zh: '让小号连接星枢', en: 'connecting the alt' } : { zh: '自动跟随主账号的对局', en: 'following your matches' }, zh)}
      {(hasRoom || !cannotFollow) && (
        <>
          {' '}
          <Link className="xs-look-note-link" to="/extensions/launcher">
            {zh ? '前往模组页查看' : 'See the Mods page'}
          </Link>
        </>
      )}
    </p>
  );

  // 手动填的就是这一局的观战码时，和“让小号重新进房”是同一件事，走那条路。手动进房不会记下新的指令编号，
  // 又被拒绝时收不到回应，会一直停在“正在让小号进入你的对局”。填别的码不会这样：不到两秒就会重新跟随这一局。
  const joinByCode = (code: string) => (code.toUpperCase() === watchCode.toUpperCase() ? retryAutoFollow() : manualJoinAutoFollow(code));

  if (!desktop || reading) {
    return (
      <div className="xs-page xs-spec">
        <div className="xs-page-main xs-look-main">
          <h1 className="xs-h-page">{headline}</h1>
        </div>
      </div>
    );
  }

  return (
    <div className="xs-page xs-spec">
      <div className="xs-page-main xs-look-main">
        <header className="xs-look-head">
          <h1 className="xs-h-page">{headline}</h1>
          {!hasRoom && (
            <>
              {cloudPoolMode ? (
                <p className="xs-muted" role="status">
                  {cloudWatchState.status === 'stopped'
                    ? zh ? '本局不会自动重新连接，下一局会恢复自动观战。' : 'Automatic spectating resumes with the next match.'
                    : cloudWatchState.status === 'ended'
                      ? zh ? '下一局会自动跟随。也可以输入新的观战码。' : 'The next match will be followed automatically. You can also enter another code.'
                    : cloudLoginRequired
                      ? <Link className="xs-link" to="/player/accounts">{zh ? '前往游戏账号登录' : 'Sign in to a game account'}</Link>
                      : cloudWatchState.message || (cloudWatchState.status === 'idle' && poolRead && managedAccountInfo.message) ||
                        (zh ? '输入观战码或等待主账号开局。' : 'Enter a watch code or wait for your main to start a match.')}
                </p>
              ) : explaining ? (
                <p className="xs-muted">
                  {zh
                    ? '用另一个账号（小号，支持全部 PC 渠道）或星枢云端托管账号观战你正在进行的对局，四家手牌会显示在这里。主账号照常游戏，无需退出。'
                    : 'A second PC account (any PC platform) or a XingShu cloud-hosted alt spectates your match so all four hands show up here.'}
                </p>
              ) : (
                followLine
              )}
              <p className="xs-note xs-look-note">
                {zh ? (
                  <>
                    只想在合作局内自动看队友手牌、不想双开小号？无需在本页配置，直接前往
                    <Link className="xs-look-note-link" to="/player/accounts">
                      游戏账号
                    </Link>
                    登录游戏账号并启用
                    <Link className="xs-look-note-link" to="/extensions/mods/xingshu.launcher.hand-monitor">
                      手牌监视
                    </Link>
                    即可自动云端同步。
                  </>
                ) : (
                  <>
                    Just want teammates’ hands in co-op without running an alt? Sign in on{' '}
                    <Link className="xs-look-note-link" to="/player/accounts">
                      Game accounts
                    </Link>{' '}
                    and enable{' '}
                    <Link className="xs-look-note-link" to="/extensions/mods/xingshu.launcher.hand-monitor">
                      Hand Monitor
                    </Link>{' '}
                    for automatic cloud sync.
                  </>
                )}
              </p>
              {issueNote}
              {step && <div className="xs-look-actions">{step}</div>}
              {altActionFirst && launchResult}
            </>
          )}
          {hasRoom && !failed && (
            <div className="xs-spec-live-bar">
              <p className="xs-muted" role="status">
                <span className="xs-dot xs-spec-dot" data-on={live} aria-hidden="true" />
                {cloudPoolMode
                  ? !live
                    ? cloudWatchState.status === 'undated'
                      ? zh ? '仅显示收到的手牌，时间未知。' : 'Showing hands without a timestamp.'
                      : zh ? '手牌已暂停更新，仅显示最后一次记录。' : 'Updates paused. Showing only the last snapshot.'
                    : cloudWatchState.observerIsOwnHosted
                    ? zh
                      ? `专属托管小号（UID ${cloudWatchState.observerId ?? '—'}）优先服务中 · 实时更新`
                      : `Your priority hosted alt (UID ${cloudWatchState.observerId ?? '—'}) · live`
                    : zh
                      ? `星枢云端托管小号（UID ${cloudWatchState.observerId ?? '—'}）观战中 · 实时更新`
                      : `XingShu cloud alt (UID ${cloudWatchState.observerId ?? '—'}) · live`
                  : handsText(lifecycleState, live, zh)}
              </p>
              {cloudPoolMode && (
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => void stopCloudWatch()}>
                  {zh ? '退出云端观战' : 'Stop cloud watch'}
                </button>
              )}
            </div>
          )}
          {hasRoom && !live && followLine}
          {failed && (
            <FollowFailed
              context={failure}
              connected={isConnected}
              lead={hasRoom ? handsText(lifecycleState, live, zh) : undefined}
              onRetry={() => void retryAutoFollow()}
              onManualJoin={(code) => void joinByCode(code)}
              zh={zh}
            />
          )}
        </header>

        {hasRoom && <Hands room={roomState} connected={live} mainPlayerId={livePlayerId(mainSession?.session)} zh={zh} />}

        <section aria-labelledby="xs-spec-sides">
          <div className="xs-look-section-head">
            <h2 className="xs-h-section" id="xs-spec-sides">
              {zh ? '两个账号的当前状态' : 'Where the two accounts are'}
            </h2>
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" aria-disabled={isRefreshing || undefined} aria-busy={isRefreshing || undefined} onClick={() => !isRefreshing && void manualRefresh()}>
              <Swap words={zh ? ['刷新', '正在刷新…'] : ['Check again', 'Checking…']} now={isRefreshing ? (zh ? '正在刷新…' : 'Checking…') : zh ? '刷新' : 'Check again'} />
            </button>
          </div>
          {hasRoom && issueNote}
          <SessionFacts
            mainSession={mainSession}
            spectatorSession={spectatorSession}
            spectatorPlatformId={altPlatformId}
            mainRecorded={mainBinding !== null}
            spectatorRecorded={altBinding !== null}
            spectating={spectating}
            others={others}
            isZh={zh}
            matchAction={
              watchCode ? (
                <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={copyCode}>
                  <Swap words={copyWords} now={copyWords[copied === 'done' ? 1 : copied === 'failed' ? 2 : 0]} />
                </button>
              ) : null
            }
            spectatorAction={cloudPoolMode || altActionFirst || accountMode === null ? null : altAction}
          />
          {!altActionFirst && launchResult}
          <div className="xs-rows xs-spec-more">
            {accountMode !== null && (
              <AccountChoice
                selectedMode={accountMode}
                onSelectMode={setAccountMode}
                userAccountInfo={userAccountInfo}
                managedAccountInfo={managedAccountInfo}
                cloudSummary={!cloudPoolMode ? undefined : !live ? headline : zh
                  ? `正在用${cloudWatchState.observerIsOwnHosted ? '你托管的小号' : '云端小号'} UID ${cloudWatchState.observerId ?? '—'} 观战房间 #${roomState.roomId}。`
                  : `Watching room #${roomState.roomId} with ${cloudWatchState.observerIsOwnHosted ? 'your hosted alt' : 'a cloud alt'} (UID ${cloudWatchState.observerId ?? '—'}).`}
                onStartLocalValidation={startLocalManagedValidation}
                onUseCloudPool={useCloudManagedPool}
                onAllocateSession={
                  cloudPoolMode
                    ? cloudWatchState.status !== 'idle' ? undefined : () => {
                        if (watchCode) void startCloudWatchByCode(watchCode);
                        else void manualRefresh();
                      }
                    : startLocalManagedValidation
                }
                isZh={zh}
              />
            )}
            <Link className="xs-row xs-spec-link" to="/player/accounts">
              <span className="xs-row-main">
                <span className="xs-row-title">{zh ? '哪个是主账号，哪个是小号' : 'Which account is which'}</span>
                <span className="xs-row-note">
                  {zh
                    ? '在游戏账号页记录。使用自己的小号时支持全部 PC 渠道（Steam 国服 / 国际服 / TapTap / B 站 / WeGame），两个账号分处不同渠道即可同时在线。'
                    : 'Set on Game accounts. Your own alt can use any PC platform (Steam CN / Global / TapTap / Bilibili / WeGame) as long as main and alt use different channels.'}
                </span>
              </span>
              <Mark name="go" />
            </Link>
          </div>
        </section>

        <HostedObserverPanel
          cloudSelected={cloudPoolMode}
          currentPool={poolVisible ? { idle: managedAccountInfo.poolIdle!, total: managedAccountInfo.poolTotal! } : null}
          zh={zh}
          mainPlayerId={livePlayerId(mainSession?.session) ?? mainBinding?.playerId ?? null}
          onPoolChanged={onPoolChanged}
        />

        <FollowDetails state={autoFollowState} context={autoFollowContext} epoch={roomState.epoch} sequence={roomState.sequenceNumber} zh={zh} />
      </div>
    </div>
  );
}
