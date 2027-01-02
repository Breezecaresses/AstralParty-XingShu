import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { normalizeModuleSlug } from '../../../pages/launcher/launcherModMeta';
import { ownAltChosen } from '../../../services/altFollow';
import { autoFollowService } from '../../../services/autoFollowService';
import { plainRichGameName } from '../../../shared/richGameName';
import { isTauriRuntime } from '../../../shared/runtime';
import { NoteLine, TaskButton, type Note } from '../account/parts';
import { useCloudLogin } from '../account/useCloudLogin';
import { useLocalRoles } from '../account/useLocalRoles';
import { Mark, ModGlyph } from '../Glyph';
import { useLaunch, useWatchGame } from '../launchController';
import { LaunchHere, LaunchSaid } from '../LaunchKey';
import { useLaunchNotes } from '../launchNotes';
import { ModsNotices, NoteButton, useNoticeScope } from '../ModActions';
import { useModsHold } from '../ModRows';
import { useMods } from '../modsController';
import { pausedNote } from '../pluginIssue';
import { useBackLayer } from '../trail';
import { useWindowReturn } from '../useWindowReturn';
import { AltStep } from './AltStep';
import { foundAlt, handsGuide, mainOf, mainToRecord, poolFull, seenHands, STEPS, type Account, type AltRoute, type GuideInput, type Seen, type StepId } from './handsGuide';
import { LoginStep } from './LoginStep';
import { Option } from './Option';
import { QrDialog } from './QrDialog';
import { usePool } from './usePool';
import './hands.css';

/**
 * 看到队友的手牌：四步带到底，真的看到牌才算完成。
 *
 * 每一步由这一页自己检查，过了就往下走，停在卡住的那一步。游戏里的提示、模组卡片、主页都通到这里。
 * 走到哪一步、说什么，全在 handsGuide.ts 里算；这里只收集情况，放上能点的东西。
 */
export function HandsGuidePage() {
  const { zh } = useLaunch();
  if (isTauriRuntime()) return <Guide />;
  return (
    <div className="xs-page">
      <header className="xs-look-head">
        <h1 className="xs-h-page">{zh ? '看到队友的手牌' : 'See teammates’ hands'}</h1>
        <p>{zh ? '请在星枢启动器中打开这一页。' : 'Open this page in the XingShu launcher.'}</p>
      </header>
    </div>
  );
}

/** 观战方式和星枢观战页是同一个选择，存在同样的两处，见 useSpectatorState 的 setAccountMode。 */
function rememberUse(mode: 'USER_OWNED' | 'XINGSHU_MANAGED') {
  try {
    sessionStorage.setItem('xingshu_spectator_selected_mode', mode);
    localStorage.setItem('xingshu.spectator.accountMode', mode);
  } catch {
    // 存不下时只在这一页有效。
  }
}

const PHONE_KEY = 'xingshu.hands.phoneOnly';
function readPhone(): boolean {
  try {
    return localStorage.getItem(PHONE_KEY) === '1';
  } catch {
    return false;
  }
}

const readFollow = () => {
  const { currentState, failureReason } = autoFollowService.getContext();
  return { failed: currentState === 'AUTO_JOIN_FAILED', reason: failureReason };
};

function useFollow() {
  const [follow, setFollow] = useState(readFollow);
  useEffect(
    () =>
      autoFollowService.subscribe(() => {
        const now = readFollow();
        setFollow((last) => (last.failed === now.failed && last.reason === now.reason ? last : now));
      }),
    [],
  );
  return follow;
}

function Guide() {
  const { key } = useLocation();
  const launch = useLaunch();
  const { zh, target } = launch;
  useWatchGame();
  const mods = useMods();
  useNoticeScope();
  const hold = useModsHold();
  const notes = useLaunchNotes();
  const cloud = useCloudLogin(zh, target.channel);
  const roles = useLocalRoles();
  const follow = useFollow();

  const [ownAlt, setOwnAlt] = useState(ownAltChosen);
  const [phone, setPhone] = useState(readPhone);
  /** 在“准备观战号”里一层层点进去的路，返回时一层层退。 */
  const [path, setPath] = useState<AltRoute[]>([]);
  const [look, setLook] = useState<StepId | null>(null);
  const [claimed, setClaimed] = useState<number | null>(null);
  const [ignored, setIgnored] = useState<number[]>([]);
  const [skipped, setSkipped] = useState<number[]>([]);
  const [hosting, setHosting] = useState('');
  const [hostTarget, setHostTarget] = useState<Account | null>(null);
  const [full, setFull] = useState(false);
  const [seen, setSeen] = useState<Seen | null>(null);
  const [note, setNote] = useState<Note | null>(null);
  const installs = new Map(target.targets.filter((game) => game.is_valid !== false).map((game) => [game.platform, game.id]));
  const loginChannel = useRef<string | null>(null);
  const route = path[path.length - 1] ?? '';

  // -- 收集情况 --------------------------------------------------------------
  const item = mods.items.find((one) => normalizeModuleSlug(one.id) === 'hand-monitor');
  const trouble = notes.conflict ?? notes.plugin ?? notes.skipped ?? (launch.disk ? null : notes.error);
  const hands = cloud.loaded ? cloud.cloudHands : null;
  const uid = cloud.account?.uid ? String(cloud.account.uid).replace(/^0+/, '') : '';
  const expired = cloud.replaceLogin || Boolean(hands?.expired);
  const signedIn = cloud.loaded && !expired && uid !== '';
  const { pool, refresh: readPool } = usePool(signedIn, phone ? uid : roles.main ? String(roles.main.playerId) : undefined);
  const now = seenHands(hands);
  const room = hands?.activeGame?.roomId ?? null;

  const input: GuideInput = {
    hands,
    phone,
    mod: {
      ready: mods.ready,
      enabled: Boolean(item?.enabled),
      paused: item?.paused ? pausedNote(zh, launch.pausedUntil) : '',
      needsUpdate: Boolean(item?.needsNewerPlugin),
    },
    game: {
      reading: !launch.disk && !trouble && (launch.installationId ? true : target.busy),
      channel: target.channel,
      picked: Boolean(launch.installationId),
      running: launch.action === 'running',
      issue: trouble && { title: trouble.title, note: trouble.note },
      updatable: launch.componentUpdate,
    },
    login: {
      state: !cloud.loaded ? 'reading' : cloud.unreadable ? 'unreadable' : expired ? 'expired' : uid ? 'in' : cloud.hasToken ? 'unreadable' : 'out',
      uid,
      nick: plainRichGameName(cloud.account?.nick ?? ''),
    },
    main: roles.main,
    alt: roles.alt,
    running: roles.running,
    pending: roles.pendingCount,
    ownAlt,
    pool,
    follow,
    route,
    claimed,
    ignored,
    skipped,
    full,
    seen: now ?? seen,
  };
  const main = mainOf(input);
  const guide = handsGuide(input, zh);
  const found = foundAlt(input) ?? (claimed === null ? roles.alt : null);
  const shown = look ?? guide.at;
  const view = guide[shown];
  const passed = STEPS.indexOf(shown) < STEPS.indexOf(guide.at);

  // 看到过一次就留着，不因为中间断一下又变回去；退出登录或换了一局，重新看。
  useEffect(() => {
    if (now) setSeen((last) => (last && last.own === now.own && last.source === now.source && last.roomId === now.roomId ? last : now));
    else if (!signedIn) setSeen((last) => (last && last.source !== 'local' ? null : last));
    else if (room) setSeen((last) => (last && last.roomId !== room ? null : last));
  }, [now?.own, now?.source, now?.roomId, room, signedIn]);

  const asksForAlt = guide.alt.kind === 'busy';
  useEffect(() => {
    if (asksForAlt) setFull(true);
  }, [asksForAlt]);

  // 登录后还没有主账号记录，就记下刚登录的这个；已经记了别的号时不动，由玩家选。
  const record = mainToRecord(input, [loginChannel.current, cloud.account?.platform, target.channel]);
  const { bind } = roles;
  const nick = input.login.nick || null;
  useEffect(() => {
    if (record) bind('MAIN', record.playerId, record.platformId, nick);
    // 只看要记的是谁，昵称晚一点读到不用再记一次。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [record?.playerId, record?.platformId, bind]);

  // 游戏里又点了一次提示：回到卡住的那一步，上一次看到过不算。登录或托管做到一半的不动。
  const opened = useRef(key);
  useEffect(() => {
    if (opened.current === key) return;
    opened.current = key;
    setLook(null);
    setSeen(null);
  }, [key]);

  const { recheck } = cloud;
  useWindowReturn(() => {
    // 去开了一次游戏再回来，本机的登录记录可能刚写好。正在登录时不打断。
    if (guide.at === 'login' && !cloud.locked) recheck();
    if (route === 'create' || route === 'have') void target.refresh(true);
  });

  // -- 点了以后 --------------------------------------------------------------
  const go = (next: AltRoute) => {
    setNote(null);
    setLook(null);
    setPath((last) => (next === 'wait' || next === '' ? [next] : [...last.filter((one) => one !== 'wait' && one !== ''), next]));
  };
  const back = () => {
    setNote(null);
    setPath((last) => last.slice(0, -1));
  };
  const settle = () => {
    setPath([]);
    setClaimed(null);
    setHostTarget(null);
    setLook(null);
  };

  const choosePhone = (on: boolean) => {
    try {
      if (on) localStorage.setItem(PHONE_KEY, '1');
      else localStorage.removeItem(PHONE_KEY);
    } catch {
      // 存不下时只在这一次有效。
    }
    setPhone(on);
    settle();
  };

  const inside = shown === 'alt' && route !== '' && route !== 'wait';
  useBackLayer(inside, '返回准备观战号', 'Back to the spectator account', back);

  const keepLocal = (alt: Account) => {
    if (pool.hosted.some((one) => one.uid === String(alt.playerId))) {
      setNote({
        text: zh ? '这个小号已经交给星枢云端。要改成只在这台电脑上用，请先在“星枢观战”里撤回托管。' : 'XingShu already hosts this alt. Withdraw it on the Spectate page before using it on this PC only.',
        tone: 'error',
      });
      return;
    }
    roles.bind('USER_SPECTATOR', alt.playerId, alt.platformId, roles.alt?.playerId === alt.playerId ? roles.alt.displayName : null);
    rememberUse('USER_OWNED');
    setOwnAlt(true);
    setNote(null);
    settle();
  };

  const hosted = async (altUid: string | null) => {
    // 同一个号不要两种都用：交给云端以后，这台电脑上就不再用它跟着进房间。
    if (ownAlt && (!altUid || String(roles.alt?.playerId) === altUid)) {
      rememberUse('XINGSHU_MANAGED');
      autoFollowService.setExecutionMode('PAUSED');
      setOwnAlt(false);
    }
    await readPool();
    settle();
  };

  const isMain = (alt: Account) => {
    setIgnored((last) => [...last, alt.playerId]);
    setClaimed(null);
    setPath(['have']);
    setNote({ text: zh ? '请在小号的游戏里换成另一个账号登录。' : 'Sign in to a different account in the alt’s game.', tone: 'info' });
  };

  /** 以前记成小号的那个，其实是平时玩的号：记为主账号，接着就会停在登录那一步。 */
  const playOn = (account: Account) => {
    setIgnored((last) => [...last, account.playerId]);
    roles.bind('MAIN', account.playerId, account.platformId, roles.alt?.playerId === account.playerId ? roles.alt.displayName : null);
    if (ownAlt) {
      rememberUse('XINGSHU_MANAGED');
      autoFollowService.setExecutionMode('PAUSED');
      setOwnAlt(false);
    }
    setNote(null);
    setSeen(null);
    settle();
  };

  // -- 画面 ------------------------------------------------------------------
  const title = useRef<HTMLHeadingElement>(null);
  const face = `${shown}/${view.kind}`;
  const pressed = useRef(false);
  useEffect(() => {
    // 点了按钮，整块换掉，键盘焦点没有着落时，放到新的标题上。自己检查出来的变化不抢焦点。
    if (pressed.current && (!document.activeElement || document.activeElement === document.body)) title.current?.focus({ preventScroll: true });
    pressed.current = false;
  }, [face]);

  let work: ReactNode = null;
  if (shown === 'mod') {
    const off = hold.held || !item?.canSwitch;
    switch (guide.mod.kind) {
      case 'global':
      case 'folder':
        work = (
          <div className="xs-hands-acts">
            <button type="button" className="xs-btn xs-btn--primary" onClick={() => launch.setLocationOpen(true)}>
              {guide.mod.kind === 'global' ? (zh ? '更改渠道' : 'Change edition') : zh ? '选择游戏位置' : 'Pick the game folder'}
            </button>
          </div>
        );
        break;
      case 'blocked':
        work = (
          <div className="xs-hands-acts">
            {trouble && <NoteButton note={trouble} />}
            <Link className="xs-btn xs-btn--quiet" to="/extensions/launcher">
              {zh ? '前往模组页' : 'Open Mods'}
            </Link>
          </div>
        );
        break;
      case 'off':
        work = (
          <div className="xs-hands-acts">
            {item ? (
              <TaskButton
                look="xs-btn--primary"
                words={zh ? ['启用“手牌监视”', '正在启用…'] : ['Turn on Hand Monitor', 'Turning on…']}
                off={off || mods.pendingKey === item.key}
                working={mods.pendingKey === item.key}
                onClick={() => void mods.toggle(item)}
              />
            ) : (
              <Link className="xs-btn xs-btn--primary" to="/extensions/launcher">
                {zh ? '前往模组页' : 'Open Mods'}
              </Link>
            )}
          </div>
        );
        break;
      case 'old-plugin':
        work = (
          <div className="xs-hands-acts">
            <TaskButton
              look="xs-btn--primary"
              words={zh ? ['更新星枢插件', '正在更新…'] : ['Update the plugin', 'Updating…']}
              off={hold.held || mods.installingCore}
              working={mods.installingCore}
              onClick={() => void mods.installCore()}
            />
          </div>
        );
        break;
    }
    work = (
      <>
        {work}
        {guide.mod.kind !== 'reading' && !phone && <ModsNotices about={item} />}
        {guide.mod.kind !== 'done' && (
          <p className="xs-hands-aside">
            {phone ? (zh ? '在这台电脑上也玩？' : 'Playing on this PC too?') : zh ? '只在手机上玩？' : 'Only playing on a phone?'}
            <button type="button" className="xs-link xs-hands-link" onClick={() => choosePhone(!phone)}>
              {phone ? (zh ? '按电脑的步骤设置' : 'Set up this PC') : zh ? '我只在手机上玩' : 'I only play on a phone'}
            </button>
          </p>
        )}
      </>
    );
  } else if (shown === 'login') {
    const active = hands?.activeGame;
    work = (
      <LoginStep
        kind={guide.login.kind}
        cloud={cloud}
        main={main}
        phone={phone}
        playing={active?.playerId ? { platformId: active.platformId, playerId: active.playerId } : null}
        channel={target.channel}
        onStart={(platformId) => {
          loginChannel.current = platformId;
        }}
        onMain={() => {
          const as = mainToRecord(input, [loginChannel.current, cloud.account?.platform, target.channel], true);
          if (as) roles.bind('MAIN', as.playerId, as.platformId, nick);
        }}
        onAlt={(playerId) => {
          setClaimed(playerId);
          setLook(null);
        }}
        zh={zh}
      />
    );
  } else if (shown === 'alt') {
    work = (
      <AltStep
        kind={guide.alt.kind}
        found={route === 'host' ? (hostTarget && hostTarget.platformId === hosting ? hostTarget : null) : found}
        nick={roles.alt?.playerId === found?.playerId ? plainRichGameName(roles.alt?.displayName ?? '') : null}
        main={main}
        phone={phone}
        owner={input.login.uid}
        installs={installs}
        tapRunning={roles.running.some((game) => game.platformId === 'TAPTAP')}
        full={poolFull(input)}
        agreement={pool.agreement}
        hosting={hosting}
        go={go}
        onHost={(platform, alt = null) => {
          setHosting(platform);
          setHostTarget(alt);
          go('host');
        }}
        onLocal={keepLocal}
        onMain={isMain}
        onSkip={(alt) => {
          setSkipped((last) => [...last, alt.playerId]);
          setClaimed(null);
          go(poolFull(input) ? 'wait' : '');
        }}
        onHosted={hosted}
        zh={zh}
      />
    );
  } else {
    const { kind } = guide.match;
    // 只在这台电脑上记成小号的，可以当场改；托管着的要先撤回，不在这里改。
    const own = roles.alt && hands?.activeGame?.playerId === roles.alt.playerId ? roles.alt : null;
    const playing = own && !pool.hosted.some((one) => one.uid === String(own.playerId)) ? { playerId: own.playerId, platformId: own.platformId } : null;
    const ownWay = (
      <button type="button" className="xs-btn xs-btn--outline" onClick={() => go('choose')}>
        {zh ? '用自己的小号' : 'Use my own alt'}
      </button>
    );
    if (kind === 'seen' || kind === 'phone') {
      work = (
        <>
          {kind === 'seen' && (
            <div className="xs-hands-cards" aria-hidden="true">
              {[0, 1, 2, 3].map((index) => (
                <span key={index}>
                  <ModGlyph id="xingshu.launcher.hand-monitor" name="牌" />
                </span>
              ))}
            </div>
          )}
          <div className="xs-hands-acts">
            <Link className="xs-btn xs-btn--primary" to="/dashboard">
              {zh ? '完成' : 'Done'}
            </Link>
          </div>
        </>
      );
    } else if (kind === 'closed') {
      work = (
        <div className="xs-hands-start">
          <LaunchHere />
          <LaunchSaid />
        </div>
      );
    } else if (kind === 'queue') {
      work = <div className="xs-hands-acts">{ownWay}</div>;
    } else if (kind === 'queue-own') {
      work = (
        <div className="xs-hands-acts">
          <Link className="xs-btn xs-btn--outline" to="/spectator">
            {zh ? '前往星枢观战' : 'Open the Spectate page'}
          </Link>
        </div>
      );
    } else if ((kind === 'alt-playing' || kind === 'main-closed') && playing) {
      work = (
        <>
          <div className="xs-hands-ops">
            <Option
              main={kind === 'alt-playing'}
              title={zh ? `我平时就玩 UID ${playing.playerId}` : `I play on UID ${playing.playerId}`}
              note={zh ? '把它改记为主账号，接着用它登录星枢。' : 'Record it as the main account, then sign in to it in XingShu.'}
              onClick={() => playOn(playing)}
            />
          </div>
          {kind === 'alt-playing' && (
            <p className="xs-hands-aside">
              {zh ? `它确实是小号的话，这一局打完后，换成 UID ${input.login.uid} 再开一局。` : `If it really is your alt, finish this match and start the next one on UID ${input.login.uid}.`}
            </p>
          )}
        </>
      );
    } else if (kind === 'alt-playing') {
      work = (
        <div className="xs-hands-acts">
          <Link className="xs-btn xs-btn--outline" to="/player/accounts">
            {zh ? '前往游戏账号' : 'Game accounts'}
          </Link>
        </div>
      );
    } else if (kind === 'old-plugin') {
      work = (
        <>
          <div className="xs-hands-acts">
            <TaskButton
              look="xs-btn--primary"
              words={zh ? ['更新星枢插件', '正在更新…'] : ['Update the plugin', 'Updating…']}
              off={hold.held || mods.installingCore}
              working={mods.installingCore}
              onClick={() => void mods.installCore()}
            />
          </div>
          <ModsNotices about={item} />
        </>
      );
    } else if (kind === 'alt-refused') {
      work = (
        <div className="xs-hands-acts">
          <button type="button" className="xs-btn xs-btn--primary" onClick={() => void autoFollowService.retry()}>
            {zh ? '让小号再试一次' : 'Try again with the alt'}
          </button>
        </div>
      );
    }
  }

  // 第三步直接算过的时候，在最后一步里留一个入口。
  const offerAlt = shown === 'match' && ['closed', 'open', 'phone'].includes(guide.match.kind) && ['free', 'unread'].includes(guide.alt.kind);
  const reading = view.kind === 'reading';

  return (
    <div className="xs-page xs-hands">
      <nav className="xs-hands-rail" aria-label={zh ? '四个步骤' : 'The four steps'}>
        <h1 className="xs-h-page">{zh ? '看到队友的手牌' : 'See teammates’ hands'}</h1>
        <ol>
          {guide.steps.map(({ id, name, state }, index) => {
            const inner = (
              <>
                <span className="xs-hands-sq" aria-hidden="true">
                  {state === 'done' ? <Mark name="check" /> : index + 1}
                </span>
                <span>{name}</span>
                {state === 'done' && <span className="xs-sr">{zh ? '，已完成' : ', done'}</span>}
              </>
            );
            return (
              <li key={id} data-state={state}>
                {state === 'todo' ? (
                  <span className="xs-hands-step">{inner}</span>
                ) : (
                  <button type="button" className="xs-hands-step" aria-current={shown === id ? 'step' : undefined} onClick={() => setLook(id === guide.at ? null : id)}>
                    {inner}
                  </button>
                )}
              </li>
            );
          })}
        </ol>
      </nav>

      <section
        className="xs-hands-main"
        aria-labelledby="xs-hands-title"
        aria-busy={reading || undefined}
        onClickCapture={() => {
          pressed.current = true;
        }}
      >
        <h2 className="xs-hands-title" id="xs-hands-title" ref={title} tabIndex={-1} aria-live="polite">
          {view.title}
        </h2>
        {view.lines.map((line) => (
          <p key={line}>{line}</p>
        ))}
        {view.list && (
          <ul className="xs-hands-list">
            {view.list.map((line) => (
              <li key={line}>{line}</li>
            ))}
          </ul>
        )}
        {work}
        {shown === 'alt' && <NoteLine note={note} />}
        {offerAlt && (
          <p className="xs-hands-aside">
            {zh ? '人多的时候，公共观战号可能要排队。' : 'There may be a queue for shared accounts at busy times.'}
            <button type="button" className="xs-link xs-hands-link" onClick={() => go('choose')}>
              {zh ? '接上自己的小号' : 'Connect my own alt'}
            </button>
          </p>
        )}
        {passed && !inside && (
          <div className="xs-hands-acts">
            <button type="button" className="xs-btn xs-btn--primary" onClick={() => setLook(null)}>
              {zh ? '继续' : 'Continue'}
            </button>
          </div>
        )}
      </section>

      {cloud.dialogOpen && <QrDialog cloud={cloud} onCancel={cloud.closeLogin} zh={zh} />}
    </div>
  );
}
