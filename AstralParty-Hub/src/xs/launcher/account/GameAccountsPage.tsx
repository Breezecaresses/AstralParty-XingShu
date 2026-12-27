import { invoke } from '@tauri-apps/api/core';
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { openUrl } from '@tauri-apps/plugin-opener';
import { Link, useSearchParams } from 'react-router-dom';
import { RichGameName } from '../../../components/common/RichGameName';
import { api } from '../../../shared/api/tauri';
import { isTauriRuntime } from '../../../shared/runtime';
import type { GameAccountBinding } from '../../../services/gameAccountService';
import type { GameAccountRole } from '../../../types/gameAccount';
import { SettingRow, SwitchRow } from '../controls';
import { useLaunch } from '../launchController';
import { usePluginGate } from '../launchNotes';
import { modalLayer, useModalKeys } from '../modal';
import { platformText } from '../tools/spectator/words';
import { channelText, useCloudLogin, type CloudHandState, type CloudLogin } from './useCloudLogin';
import { readGamePath, saveGamePath, useLocalRoles } from './useLocalRoles';
import { BlankRows, ConfirmButton, Field, InlineForm, ItemRow, NoteLine, TaskButton, initialOf, useReturnFocus } from './parts';
import './account.css';

const PC_PLATFORMS = ['STEAM_CN', 'STEAM_GLOBAL', 'TAPTAP', 'BILIBILI', 'WEGAME'] as const;

const roleText = (role: GameAccountRole, zh: boolean) => (role === 'MAIN' ? (zh ? '主账号' : 'main account') : zh ? '小号' : 'alt');

/** 刚才点的是哪一处，结果就写在哪一处。 */
type Spot = 'head' | 'rows' | 'qq';

/** 正在忙的是刚才点的哪个按钮：只有它换成“正在……”，别处发起的忙，按钮只是不能点。 */
function useAsked(busy: boolean): [asked: string, ask: (what: string) => void] {
  const [asked, ask] = useState('');
  useEffect(() => {
    if (!busy) ask('');
  }, [busy, asked]);
  return [busy ? asked : '', ask];
}

function seenText(iso: string | null, zh: boolean): string {
  if (!iso) return '';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return '';
  const text = date.toLocaleString(zh ? 'zh-CN' : 'en-US', { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' });
  return zh ? `上次在游戏中出现：${text}` : `last seen in game ${text}`;
}

/** 扫码登录的弹框：二维码、在浏览器里打开、先收起来。 */
function QrDialog({ cloud, onCancel, zh }: { cloud: CloudLogin; onCancel: () => void; zh: boolean }) {
  const closeButton = useRef<HTMLButtonElement>(null);
  const [openFailed, setOpenFailed] = useState(false);
  const [asked, setAsked] = useAsked(cloud.busy);
  const { grant, stage } = cloud;

  useEffect(() => closeButton.current?.focus(), []);

  useModalKeys(true, (event) => {
    if (event.key === 'Escape') onCancel();
  });

  const scanning = !!grant && stage === 'pending';

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) onCancel();
      }}
    >
      <div className="xs-card xs-dialog xs-dialog--narrow xs-acct-dialog" role="dialog" aria-modal="true" aria-labelledby="xs-acct-qr-title">
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-acct-qr-title">
            {scanning ? (zh ? '用手机扫这个码登录。' : 'Scan this code with your phone.') : grant ? (zh ? '在打开的页面里完成登录。' : 'Finish signing in on the page that opened.') : zh ? '这次登录没有成功。' : 'This sign-in did not finish.'}
          </h2>
          {scanning && (
            <p className="xs-muted">
              {zh
                ? '首次验证可能会使该游戏账号掉线，重启游戏即可。也可以在浏览器中使用手机号、Steam、B 站、TapTap、WeGame、小米或 4399 登录。手机号和验证码只用于本次登录，不会写入日志。'
                : 'First verification may disconnect you. Restart the game to reconnect. Browser options include phone, Steam, Bilibili, TapTap, WeGame, Xiaomi and 4399. We never log your number or code or use them beyond sign-in.'}
            </p>
          )}
          {!scanning && grant && <p className="xs-muted">{zh ? '登录成功后，这个对话框会自动关闭。' : 'This closes by itself once you are signed in.'}</p>}
          {!grant && cloud.notice && <p className="xs-muted">{cloud.notice.text}</p>}
        </div>
        {scanning && grant && <img className="xs-acct-qr-code" src={`data:image/png;base64,${grant.qrPng}`} width={232} height={232} alt={zh ? '登录二维码' : 'Sign-in QR code'} />}
        <div className="xs-dialog-foot">
          {openFailed && <NoteLine note={{ text: zh ? '浏览器未能打开，请直接使用手机扫码。' : 'The browser did not open. Scan the code with your phone instead.', tone: 'error' }} />}
          <button type="button" className="xs-btn xs-btn--quiet" ref={closeButton} onClick={onCancel}>
            {grant ? (zh ? '取消登录' : 'Cancel sign-in') : zh ? '关闭' : 'Close'}
          </button>
          <div className="xs-acct-dialog-side">
            {grant && (
              <button type="button" className="xs-btn xs-btn--outline" onClick={cloud.hideDialog}>
                {zh ? '暂时收起' : 'Hide for now'}
              </button>
            )}
            {scanning && grant && (
              <button
                type="button"
                className="xs-btn xs-btn--primary"
                onClick={() => {
                  setOpenFailed(false);
                  if (!/^https:\/\//i.test(grant.loginUrl)) {
                    setOpenFailed(true);
                    return;
                  }
                  void openUrl(grant.loginUrl).catch(() => setOpenFailed(true));
                }}
              >
                {zh ? '在浏览器中登录' : 'Use the browser'}
              </button>
            )}
            {!grant && (
              <TaskButton
                look="xs-btn--primary"
                words={zh ? ['重新获取二维码', '正在连接…'] : ['Get a new code', 'Connecting…']}
                off={cloud.busy}
                working={asked === 'scan'}
                onClick={() => {
                  setAsked('scan');
                  void cloud.start();
                }}
              />
            )}
          </div>
        </div>
      </div>
    </div>
  );
}

/** 把 QQ Bot 发来的登录链接贴进来，用本机的游戏给它授权。 */
function QqPairing({ cloud, problem, onAsk, zh }: { cloud: CloudLogin; problem: string; onAsk: () => void; zh: boolean }) {
  const [open, setOpen] = useState(false);
  const [link, setLink] = useState('');
  const [empty, setEmpty] = useState(false);
  const [done, setDone] = useState('');
  const [asked, setAsked] = useAsked(cloud.busy);
  const opener = useReturnFocus(open);
  const { channels, selectedChannel } = cloud;
  const wrong = empty ? (zh ? '请先粘贴 QQ Bot 发来的登录链接。' : 'Paste the link the QQ Bot sent first.') : problem;

  const submit = async () => {
    if (cloud.busy) return;
    setEmpty(!link.trim());
    if (!link.trim()) return;
    setDone('');
    onAsk();
    setAsked('pair');
    if (await cloud.pairQq(link)) {
      setLink('');
      setOpen(false);
      setDone(zh ? '已授权给 QQ Bot。' : 'The QQ Bot is authorized.');
    }
  };

  return (
    <SettingRow
      stack={open}
      title={zh ? '授权给 QQ Bot' : 'Authorize the QQ Bot'}
      note={
        cloud.qqBanner ??
        (done ||
          (zh
            ? '在 QQ 中让 Bot 发送登录链接（指令为“趴登录”），粘贴到这里，即可使用这台电脑上的游戏为它授权。'
            : 'Ask the bot in QQ for a sign-in link, paste it here, and this PC’s game authorizes it.'))
      }
    >
      {open ? (
        <form
          className="xs-acct-path"
          onSubmit={(event) => {
            event.preventDefault();
            void submit();
          }}
          onKeyDown={(event) => {
            if (event.key === 'Escape' && !event.nativeEvent.isComposing) setOpen(false);
          }}
        >
          {channels.length > 1 && (
            <select
              className="xs-select"
              aria-label={zh ? '选择用于授权的游戏渠道' : 'Which game channel authorizes'}
              value={selectedChannel ? cloud.channelKey(selectedChannel) : ''}
              onChange={(event) => cloud.selectChannel(event.target.value)}
            >
              {channels.map((channel) => (
                <option key={cloud.channelKey(channel)} value={cloud.channelKey(channel)}>
                  {channelText(channel, zh)}
                </option>
              ))}
            </select>
          )}
          <input
            className="xs-input"
            autoFocus
            value={link}
            onChange={(event) => {
              setLink(event.target.value);
              setEmpty(false);
            }}
            placeholder={zh ? '粘贴 QQ Bot 发来的登录链接' : 'Paste the sign-in link from the QQ Bot'}
            aria-label={zh ? 'QQ Bot 发来的登录链接' : 'Sign-in link from the QQ Bot'}
            aria-invalid={wrong ? true : undefined}
          />
          {wrong && (
            <p className="xs-acct-problem" role="alert">
              <span className="xs-preset-mark" aria-hidden="true" />
              {wrong}
            </p>
          )}
          <div className="xs-acct-form-actions">
            <TaskButton submit look="xs-btn--primary xs-btn--sm" words={zh ? ['授权 QQ Bot', '正在授权…'] : ['Authorize the bot', 'Authorizing…']} off={cloud.busy} working={asked === 'pair'} />
            <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={() => setOpen(false)}>
              {zh ? '取消' : 'Never mind'}
            </button>
          </div>
        </form>
      ) : (
        <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" ref={opener} aria-disabled={cloud.busy || undefined} onClick={() => !cloud.busy && setOpen(true)}>
          {zh ? '粘贴链接授权' : 'Paste a link'}
        </button>
      )}
    </SettingRow>
  );
}

/** 要先在游戏里装上星枢插件才行。游戏正连着星枢的，说明插件在起作用，不用再说。 */
function useNeedsPlugin(): boolean {
  const { session } = useLaunch();
  const gate = usePluginGate();
  return gate !== null && !session?.runtimeVersion;
}

/** 登录设置就存在这台电脑上，点一下马上有结果。还是没读到也要说一声，不然像没点到。 */
function ReadAgain({ cloud, look, zh }: { cloud: CloudLogin; look: string; zh: boolean }) {
  const [tried, setTried] = useState(false);
  const [reading, setReading] = useState(false);
  const again = async () => {
    setReading(true);
    // 读得很快。已经写着那句的，先隐去一小会儿再出来，才看得出又试了一次。
    await Promise.all([cloud.readPreference(), tried && new Promise((done) => window.setTimeout(done, 300))]);
    setReading(false);
    setTried(true);
  };
  return (
    <>
      <button type="button" className={look} onClick={() => !reading && void again()}>
        {zh ? '重试' : 'Try again'}
      </button>
      {tried && (
        <>
          {' '}
          {/* 隐去的时候位置留着，下面的东西不动。 */}
          <span className="xs-muted xs-small" role="status" style={{ visibility: reading ? 'hidden' : undefined }}>
            {zh ? '重试后仍未成功。' : 'Still no luck after trying again.'}
          </span>
        </>
      )}
    </>
  );
}

/** 没登录时，标题下面只放一个主按钮，外加最多一个文字按钮。登录途中只换按钮和说明的第一句，下面的东西不动。 */
function StartActions({ cloud, preferred, doing, onAsk, onCancel, zh }: { cloud: CloudLogin; preferred: string | null; doing: string; onAsk: () => void; onCancel: () => void; zh: boolean }) {
  const { channels, grant, polling } = cloud;
  const channel = channels.find((item) => item.platform === preferred) ?? channels[0];
  const name = channel && channelText(channel, zh);
  const [asked, setAsked] = useAsked(cloud.busy);

  const ask = (what: 'check' | 'clear' | 'channel' | 'scan', action: () => unknown) => () => {
    onAsk();
    setAsked(what);
    void action();
  };

  if (cloud.unreadable) {
    return (
      <div className="xs-look-actions">
        <ReadAgain cloud={cloud} look="xs-btn xs-btn--primary" zh={zh} />
      </div>
    );
  }

  // 存着一份登录但读不出账号：先重试；要换账号就清掉它。
  if (!cloud.canStart) {
    return (
      <div className="xs-look-actions">
        <TaskButton look="xs-btn--primary" words={zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…']} off={cloud.busy} working={asked === 'check'} onClick={ask('check', cloud.recheck)} />
        <TaskButton look="xs-btn--quiet" words={zh ? ['清除此登录', '正在清除…'] : ['Clear this sign-in', 'Clearing…']} off={cloud.busy} working={asked === 'clear'} onClick={ask('clear', cloud.logout)} />
      </div>
    );
  }

  // 要到二维码才弹框，网慢时要等十几秒，这段时间由按钮自己说。
  const scan = (look: string) => (
    <TaskButton
      look={look}
      words={cloud.replaceLogin ? (zh ? ['重新扫码登录', '正在连接…'] : ['Scan to sign in again', 'Connecting…']) : zh ? ['扫码登录', '正在连接…'] : ['Scan to sign in', 'Connecting…']}
      off={cloud.locked}
      working={asked === 'scan'}
      onClick={ask('scan', cloud.start)}
    />
  );
  // 用本机渠道登录，等结果的时候还是点的那个按钮，宽度、位置和键盘焦点都不变，只把右边的换成“取消登录”。
  const actions = (
    <>
      {polling && grant ? (
        <button type="button" className="xs-btn xs-btn--primary" onClick={cloud.showDialog}>
          {zh ? '返回二维码' : 'Back to the code'}
        </button>
      ) : channel ? (
        <TaskButton
          look="xs-btn--primary"
          words={zh ? [`使用 ${name} 登录`, '正在登录…'] : [`Use ${name}`, 'Signing in…']}
          off={cloud.locked}
          working={asked === 'channel' || cloud.waitingFor === cloud.channelKey(channel)}
          onClick={ask('channel', () => cloud.startChannel(channel))}
        />
      ) : (
        scan('xs-btn--primary')
      )}
      {polling ? (
        <button type="button" className="xs-btn xs-btn--quiet" onClick={onCancel}>
          {zh ? '取消登录' : 'Cancel sign-in'}
        </button>
      ) : (
        channel && scan('xs-btn--quiet')
      )}
    </>
  );

  const lead =
    doing ||
    (polling && grant
      ? zh
        ? '请使用手机扫码，或在浏览器中完成登录。'
        : 'Scan the code with your phone, or finish signing in from the browser.'
      : channel
        ? zh
          ? `这台电脑运行过 ${name} 的游戏，可直接用它登录，无需扫码。`
          : `This PC has run the ${name} version of the game, so no code is needed.`
        : zh
          ? '支持手机号、Steam、B 站、TapTap、WeGame、小米和 4399。'
          : 'Phone number, Steam, Bilibili, TapTap, WeGame, Xiaomi and 4399 all work.');

  return (
    <>
      {!cloud.leaving && (
        <p className="xs-row-note xs-acct-foot">
          <strong>{zh ? '首次验证时，如果此账号正在游戏中，游戏可能会掉线一次。重新启动游戏即可。'
            : 'First verification may disconnect this account from a running game once. Restart the game to reconnect.'}</strong>
        </p>
      )}
      <div className="xs-look-actions">{actions}</div>
      {!cloud.leaving && (
        <p className="xs-row-note xs-acct-foot" role="status">
          {lead}
          <br />
          {zh
            ? '局内手牌同步不会顶号。手动同步战绩时，检测到在线会自动跳过。隐身在线可能无法识别，手动同步可能导致游戏掉线。'
            : 'In-game hand sync keeps you signed in. Manual match sync skips accounts detected online. If you are invisible, syncing may disconnect your game.'}
        </p>
      )}
    </>
  );
}

function describeHandSyncNote(hands: CloudHandState, loggedUid: string, needsPlugin: boolean, zh: boolean): string {
  const active = hands.activeGame ?? null;
  const plat = active?.platformId ? platformText(active.platformId, zh) : '';
  const activeUid = active?.playerId ? String(active.playerId) : '';
  if (hands.status === 'forwarded') {
    return zh
      ? `正在同步队友手牌${plat ? `（${plat}` : ''}${activeUid ? `${plat ? ' · ' : '（'}UID ${activeUid}` : ''}${plat || activeUid ? '）' : ''}。`
      : `Syncing teammate hands now${plat ? ` (${plat}` : ''}${activeUid ? `${plat ? ' · ' : ' ('}UID ${activeUid}` : ''}${plat || activeUid ? ')' : ''}.`;
  }
  if (hands.status === 'busy') {
    return zh
      ? '已检测到合作对局，云端观战席位满载排队中，空出后将自动同步队友手牌。'
      : 'Co-op match detected. The cloud spectator pool is full and will sync automatically once a slot opens.';
  }
  if (hands.status === 'waiting_snapshot') {
    return zh
      ? '已检测到合作对局，正在连接云端观战并等待队友手牌刷新…'
      : 'Co-op match detected. Connecting cloud spectator and waiting for teammate hands…';
  }
  if (hands.status === 'identity_mismatch' || hands.accountMismatch) {
    return zh
      ? `当前运行的游戏账号${activeUid ? `（UID ${activeUid}）` : ''}与这里登录的游戏账号（UID ${loggedUid}）不一致，请退出并切换为同一账号登录。`
      : `The running game${activeUid ? ` (UID ${activeUid})` : ''} does not match the signed-in account (UID ${loggedUid}). Sign out and sign in with the same account.`;
  }
  if (hands.status === 'unavailable') {
    return zh
      ? '云端手牌服务暂时连接波动，正在自动重试。'
      : 'Cloud hand sync is temporarily unreachable and will retry automatically.';
  }
  if (!hands.enabled) {
    return zh ? '当前已关闭。' : 'Currently off.';
  }
  if (needsPlugin) {
    return zh
      ? '已开启，在游戏中安装星枢插件后才会生效。进入允许观战的合作对局后，队友的手牌会自动同步。'
      : 'On once the XingShu plugin is installed in the game. Teammates’ hands sync automatically in co-op matches that allow spectating.';
  }
  if ((hands.connectedGames ?? 0) > 0 && (hands.identifiedGames ?? 0) === 0) {
    return zh
      ? `已检测到运行中的${plat ? ` ${plat} ` : ''}游戏，正在等待进入大厅识别账号（如已在局内仍未识别，请更新星枢核心或重启游戏）。`
      : `Detected a running${plat ? ` ${plat}` : ''} game, waiting to recognise its account in the lobby (if already in a match, update the XingShu core or restart the game).`;
  }
  if ((hands.connectedGames ?? 0) > 0) {
    return zh
      ? `已连接${plat ? ` ${plat} ` : ''}游戏${activeUid ? `（UID ${activeUid}）` : ''}。进入允许观战的合作对局后，队友的手牌会自动同步。`
      : `Connected to${plat ? ` ${plat}` : ''} game${activeUid ? ` (UID ${activeUid})` : ''}. Teammates’ hands sync automatically in spectatable co-op matches.`;
  }
  return zh
    ? '已开启（当前未检测到连接星枢的游戏）。保持星枢运行，进入允许观战的合作对局后，队友的手牌会自动同步。'
    : 'On (no connected game detected yet). Keep XingShu running and enter a spectatable co-op match to sync teammates’ hands.';
}

function SignIn({ cloud, preferred, note, qqProblem, onAsk, zh }: { cloud: CloudLogin; preferred: string | null; note: ReactNode; qqProblem: string; onAsk: (spot: Spot) => void; zh: boolean }) {
  const { account, channels } = cloud;
  const needsPlugin = useNeedsPlugin();
  const [asked, setAsked] = useAsked(cloud.busy);
  const off = cloud.busy || cloud.polling;

  const first = channels.find((item) => item.platform === preferred) ?? channels[0];
  const canSet = Boolean(account) || (cloud.canStart && !cloud.unreadable);
  const others = !account && canSet ? channels.filter((channel) => channel !== first) : [];

  // 读不出登录时，要做的事都在标题下面，这里没有可设的就整节不出现。
  if (cloud.loaded && !canSet && channels.length === 0) return null;

  return (
    <section aria-labelledby="xs-acct-signin">
      <div className="xs-look-section-head">
        <h2 className="xs-h-section" id="xs-acct-signin">
          {account ? (zh ? '已登录的游戏账号' : 'Signed-in game account') : zh ? '登录设置' : 'Sign-in settings'}
        </h2>
        {cloud.loaded && !cloud.unreadable && (
          <TaskButton
            look="xs-btn--quiet xs-btn--sm"
            words={zh ? ['刷新', '正在刷新…'] : ['Check again', 'Checking…']}
            off={off}
            working={asked === 'check'}
            onClick={() => {
              setAsked('check');
              onAsk('rows');
              cloud.recheck();
            }}
          />
        )}
      </div>

      {!cloud.loaded && <BlankRows rows={3} label={zh ? '正在读取登录状态…' : 'Reading the sign-in…'} />}
      <div className="xs-rows">
        {account && (
          <>
            <ItemRow art={initialOf(account.nick || account.uid)} name={<RichGameName text={account.nick} fallback={account.uid} />} line={`UID ${account.uid}`}>
              <button
                type="button"
                className="xs-btn xs-btn--outline xs-btn--sm"
                aria-disabled={off || undefined}
                onClick={() => {
                  if (off) return;
                  onAsk('head');
                  void cloud.logout();
                }}
              >
                {zh ? '退出此游戏账号' : 'Sign this account out'}
              </button>
            </ItemRow>
            <SettingRow
              title={zh ? '队友手牌同步' : 'Teammate hand sync'}
              note={describeHandSyncNote(cloud.cloudHands, account.uid, needsPlugin, zh)}
            />
          </>
        )}

        {others.map((channel) => {
          const key = cloud.channelKey(channel);
          const name = channelText(channel, zh);
          return (
            <SettingRow
              key={key}
              title={zh ? `使用这台电脑上的 ${name} 登录` : `Sign in with ${name} on this PC`}
              note={zh ? '首次验证可能会使正在使用此账号的游戏掉线，重启游戏即可。' : 'First verification may disconnect a running game on this account. Restart the game to reconnect.'}
            >
              <TaskButton
                words={zh ? [`使用 ${name} 登录`, '正在登录…'] : [`Use ${name}`, 'Signing in…']}
                off={cloud.locked}
                working={asked === key || cloud.waitingFor === key}
                onClick={() => {
                  onAsk('head');
                  setAsked(key);
                  void cloud.startChannel(channel);
                }}
              />
            </SettingRow>
          );
        })}

        {!account && cloud.replaceLogin && cloud.hasToken && (
          <SettingRow
            title={
              <>
                {zh ? '这台电脑上保存的登录' : 'The sign-in saved on this PC'} <span className="xs-tag">{zh ? '已过期' : 'Expired'}</span>
              </>
            }
            note={zh ? '重新登录会替换它；如不需要，也可以直接清除。' : 'Signing in again replaces it, or clear it now.'}
          >
            <TaskButton
              words={zh ? ['清除此登录', '正在清除…'] : ['Clear this sign-in', 'Clearing…']}
              off={off}
              working={asked === 'clear'}
              onClick={() => {
                onAsk('rows');
                setAsked('clear');
                void cloud.logout();
              }}
            />
          </SettingRow>
        )}

        {canSet && (
          <SwitchRow
            title={zh ? '在这台电脑上记住登录' : 'Remember the sign-in on this PC'}
            note={
              cloud.rememberLogin
                ? zh
                  ? '下次打开星枢时会自动恢复。与他人共用的电脑请关闭此项。'
                  : 'Restored automatically next time. Turn it off on a shared PC.'
                : zh
                  ? '仅在本次打开星枢期间有效，退出星枢后失效。'
                  : 'Lasts only until XingShu quits.'
            }
            checked={cloud.rememberLogin}
            disabled={cloud.locked}
            onChange={(next) => {
              onAsk('rows');
              void cloud.changeRemember(next);
            }}
          />
        )}
        {channels.length > 0 && <QqPairing cloud={cloud} problem={qqProblem} onAsk={() => onAsk('qq')} zh={zh} />}
      </div>
      {account && cloud.unreadable && (
        <p className="xs-acct-notice" data-tone="error" role="alert">
          {zh ? '未能读取这台电脑上的登录设置，暂时无法更改“在这台电脑上记住登录”。' : 'The sign-in settings on this PC could not be read, so “Remember the sign-in on this PC” cannot be changed yet.'}{' '}
          <ReadAgain cloud={cloud} look="xs-look-foot-link xs-acct-inline" zh={zh} />
        </p>
      )}
      {note}
    </section>
  );
}

function RoleForm({
  role,
  otherPlatformId,
  initialPlatformId,
  onSave,
  onCancel,
  zh,
}: {
  role: GameAccountRole;
  otherPlatformId?: string | null;
  initialPlatformId?: string | null;
  onSave: (playerId: number, platformId: string, name: string | null) => void;
  onCancel: () => void;
  zh: boolean;
}) {
  const defaultAltPlatform =
    initialPlatformId ||
    (otherPlatformId && otherPlatformId !== 'TAPTAP'
      ? 'TAPTAP'
      : PC_PLATFORMS.find((id) => id !== otherPlatformId) || 'BILIBILI');
  const [uid, setUid] = useState('');
  const [platformId, setPlatformId] = useState<string>(
    role === 'USER_SPECTATOR' ? defaultAltPlatform : (initialPlatformId || 'STEAM_CN'),
  );
  const [name, setName] = useState('');
  const [error, setError] = useState('');

  const submit = () => {
    const playerId = Number(uid.trim());
    if (!/^\d+$/.test(uid.trim()) || !Number.isSafeInteger(playerId) || playerId <= 0) {
      setError(zh ? 'UID 是游戏内显示的一串纯数字。' : 'The UID is the all-digit number shown in game.');
      return;
    }
    try {
      onSave(playerId, platformId, name.trim() || null);
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : String(reason));
    }
  };

  return (
    <InlineForm inset error={error} onSubmit={submit} onCancel={onCancel}>
      <Field label={zh ? '游戏内 UID' : 'In-game UID'} error={error} zh={zh}>
        {(control) => (
          <input
            {...control}
            className="xs-input"
            inputMode="numeric"
            autoFocus
            value={uid}
            onChange={(event) => {
              setUid(event.target.value);
              setError('');
            }}
            placeholder={zh ? '例如 10086421' : 'e.g. 10086421'}
          />
        )}
      </Field>
      <Field label={zh ? '所在渠道' : 'Platform'} zh={zh}>
        {(control) => (
          <select {...control} className="xs-select" value={platformId} onChange={(event) => setPlatformId(event.target.value)}>
            {PC_PLATFORMS.map((id) => (
              <option key={id} value={id}>
                {platformText(id, zh)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Field label={zh ? '备注（选填）' : 'Label (optional)'} zh={zh}>
        {(control) => <input {...control} className="xs-input" value={name} maxLength={24} onChange={(event) => setName(event.target.value)} placeholder={zh ? '便于自己辨认即可' : 'Anything you will recognise'} />}
      </Field>
      <div className="xs-acct-form-actions">
        <button type="submit" className="xs-btn xs-btn--primary xs-btn--sm">
          {zh ? `记为${roleText(role, true)}` : `Save as the ${roleText(role, false)}`}
        </button>
        <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={onCancel}>
          {zh ? '取消' : 'Never mind'}
        </button>
      </div>
    </InlineForm>
  );
}

/** 小号的游戏装在哪。只有不是通过 Steam 启动的平台才需要。 */
function AltGamePath({ binding, zh }: { binding: GameAccountBinding; zh: boolean }) {
  const [path, setPath] = useState(() => readGamePath(binding.platformId));
  const [note, setNote] = useState('');
  const [starting, setStarting] = useState(false);
  const [picking, setPicking] = useState(false);
  const desktop = isTauriRuntime();
  useEffect(() => {
    setPath(readGamePath(binding.platformId));
    setNote('');
  }, [binding.platformId]);

  const platform = platformText(binding.platformId, zh);
  const save = () => {
    saveGamePath(binding.platformId, path);
    setPath(readGamePath(binding.platformId));
  };
  const pickExe = async () => {
    if (!desktop || picking || starting) return;
    setPicking(true);
    try {
      const picked = await invoke<string[]>('customize_pick_files', {
        title: zh ? `选择小号的游戏主程序（${platform}）` : `Choose the alt game executable (${platform})`,
        filter: zh ? '游戏主程序 (*.exe)|*.exe|所有文件 (*.*)|*.*' : 'Game executable (*.exe)|*.exe|All files (*.*)|*.*',
        multi: false,
      });
      if (picked?.[0]) {
        setPath(picked[0]);
        saveGamePath(binding.platformId, picked[0]);
        setNote(zh ? '已选择并保存位置。' : 'Selected and saved location.');
      }
    } catch {
      // 用户取消或原生框暂不可用时保持原路径不变。
    } finally {
      setPicking(false);
    }
  };
  const start = async () => {
    save();
    setStarting(true);
    setNote('');
    try {
      const result = await api.launchGameUri(undefined, binding.platformId);
      setNote(result?.message || (zh ? `已请求启动 ${platform} 上的游戏。` : `Asked the game on ${platform} to start.`));
    } catch (reason) {
      setNote(zh ? `启动失败：${reason instanceof Error ? reason.message : String(reason)}` : `Could not start: ${reason instanceof Error ? reason.message : String(reason)}`);
    } finally {
      setStarting(false);
    }
  };

  return (
    <SettingRow
      stack
      title={zh ? `小号的游戏安装位置（${platform}）` : `Where the alt’s game is installed (${platform})`}
      note={
        note ||
        (zh
          ? '观战时星枢会按此位置启动小号的游戏。TapTap、B 站、WeGame 版需要填写“吉星派对.exe”的完整位置；Steam 版通过 Steam 启动，无需填写。'
          : 'XingShu starts the alt’s game from here when spectating. TapTap, Bilibili and WeGame versions need the full path to 吉星派对.exe; the Steam version starts through Steam and needs nothing here.')
      }
    >
      <form
        className="xs-acct-path"
        onSubmit={(event) => {
          event.preventDefault();
          save();
          setNote(zh ? '位置已保存。' : 'Location saved.');
        }}
      >
        <input
          className="xs-input"
          value={path}
          onChange={(event) => setPath(event.target.value)}
          placeholder={zh ? '游戏程序（.exe）的完整位置' : 'Full path to the game .exe'}
          aria-label={zh ? '小号的游戏程序位置' : 'Path to the alt’s game'}
        />
        {desktop && (
          <button
            type="button"
            className="xs-btn xs-btn--outline"
            aria-disabled={picking || starting || undefined}
            aria-busy={picking || undefined}
            onClick={() => void pickExe()}
          >
            {zh ? '浏览…' : 'Browse…'}
          </button>
        )}
        <button type="submit" className="xs-btn xs-btn--outline">
          {zh ? '保存位置' : 'Save location'}
        </button>
        <TaskButton look="xs-btn--outline" words={zh ? ['启动小号的游戏', '正在启动…'] : ['Start the alt’s game', 'Starting…']} off={starting} working={starting} onClick={() => void start()} />
      </form>
    </SettingRow>
  );
}

function RoleRow({
  role,
  binding,
  otherPlatformId,
  live,
  onSave,
  onForget,
  zh,
}: {
  role: GameAccountRole;
  binding: GameAccountBinding | null;
  otherPlatformId?: string | null;
  live: boolean;
  onSave: (playerId: number, platformId: string, name: string | null) => void;
  onForget: (bindingId: string) => void;
  zh: boolean;
}) {
  const [open, setOpen] = useState(false);
  const opener = useReturnFocus(open);
  const main = role === 'MAIN';
  const line = binding
    ? [`UID ${binding.playerId}`, binding.displayName, live ? '' : seenText(binding.lastSeenAt, zh)].filter(Boolean).join(zh ? '，' : ', ')
    : main
      ? zh
        ? '尚未记录。你平时玩游戏用的账号（全 PC 渠道通用）。'
        : 'Not set. The account you normally play on (any PC platform).'
      : zh
        ? '尚未记录。专门用于观战自己对局的小号，支持全部 PC 渠道（Steam 国服/国际服、TapTap、B 站、WeGame），与主账号分处不同渠道即可。'
        : 'Not set. A second account used to spectate your matches on any PC platform different from your main.';

  return (
    <div>
      <ItemRow
        art={main ? (zh ? '主' : 'M') : zh ? '小' : 'A'}
        name={main ? (zh ? '主账号' : 'Main account') : zh ? '小号' : 'Alt'}
        marks={
          <>
            {binding && <span className="xs-tag xs-tag--plain">{platformText(binding.platformId, zh)}</span>}
            {live && <span className="xs-tag xs-tag--plain">{zh ? '游戏正在运行' : 'In game now'}</span>}
          </>
        }
        line={line}
        picked={open}
      >
        {open ? null : binding ? (
          <>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" ref={opener} onClick={() => setOpen(true)}>
              {zh ? '更换账号' : 'Use another'}
            </button>
            <ConfirmButton className="xs-btn xs-btn--quiet xs-btn--sm" label={zh ? '移除记录' : 'Forget'} confirmLabel={zh ? '再次点击，移除此记录' : 'Click again to forget'} onConfirm={() => onForget(binding.bindingId)} />
          </>
        ) : (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" ref={opener} onClick={() => setOpen(true)}>
            {zh ? `填写${roleText(role, true)}的 UID` : `Enter the ${roleText(role, false)}’s UID`}
          </button>
        )}
      </ItemRow>
      {open && (
        <RoleForm
          role={role}
          otherPlatformId={otherPlatformId}
          initialPlatformId={binding?.platformId}
          zh={zh}
          onCancel={() => setOpen(false)}
          onSave={(playerId, platformId, name) => {
            onSave(playerId, platformId, name);
            setOpen(false);
          }}
        />
      )}
    </div>
  );
}

function Roles({ zh }: { zh: boolean }) {
  const roles = useLocalRoles();
  const needsPlugin = useNeedsPlugin();
  const [bindError, setBindError] = useState('');

  const quickBind = (role: GameAccountRole, playerId: number, platformId: string) => {
    setBindError('');
    try {
      roles.bind(role, playerId, platformId, null);
    } catch (reason) {
      setBindError(reason instanceof Error ? reason.message : String(reason));
    }
  };

  const row = (role: GameAccountRole, binding: GameAccountBinding | null) => (
    <RoleRow
      key={role}
      role={role}
      binding={binding}
      otherPlatformId={role === 'USER_SPECTATOR' ? roles.main?.platformId : roles.alt?.platformId}
      live={binding ? roles.running.some((game) => game.playerId === binding.playerId) : false}
      zh={zh}
      onSave={(playerId, platformId, name) => roles.bind(role, playerId, platformId, name)}
      onForget={roles.unbind}
    />
  );

  return (
    <section aria-labelledby="xs-acct-roles">
      <div className="xs-look-section-head">
        <h2 className="xs-h-section" id="xs-acct-roles">
          {zh ? '观战用的两个账号' : 'The two accounts for spectating'}
        </h2>
      </div>
      <p className="xs-row-note xs-acct-lead">
        {zh ? (
          <>
            星枢在本机记录 UID 和渠道，用于区分主账号和<Link className="xs-look-foot-link" to="/spectator">观战小号</Link>，不记录密码。使用云端观战或管理托管小号时，会向星枢发送设备标识、主账号 UID（如有）和已有的登录凭证。
          </>
        ) : (
          <>
            XingShu saves the UID and platform on this PC to distinguish your main from your <Link className="xs-look-foot-link" to="/spectator">spectator alt</Link>. No password is stored here. Cloud spectating and hosted alt management send a device ID, your main UID (if known) and available sign-in tokens to XingShu.
          </>
        )}
      </p>

      {roles.unassigned.map((game) => (
        <div className="xs-note xs-acct-found" key={game.connectionId}>
          <p>
            {zh
              ? `运行中的游戏登录的是 UID ${game.playerId}（${platformText(game.platformId, true)}），星枢尚不清楚它是你的哪个账号。`
              : `The running game is signed in as UID ${game.playerId} (${platformText(game.platformId, false)}), and XingShu does not know which of your accounts it is.`}
          </p>
          <div className="xs-acct-pairs">
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => quickBind('MAIN', game.playerId, game.platformId)}>
              {zh ? '这是我的主账号' : 'This is my main account'}
            </button>
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => quickBind('USER_SPECTATOR', game.playerId, game.platformId)}>
              {zh ? '这是我的小号' : 'This is my alt'}
            </button>
          </div>
          {bindError && (
            <p className="xs-acct-problem" role="alert">
              <span className="xs-preset-mark" aria-hidden="true" />
              {bindError}
            </p>
          )}
        </div>
      ))}

      <div className="xs-rows">
        {row('MAIN', roles.main)}
        {row('USER_SPECTATOR', roles.alt)}
        {roles.alt && <AltGamePath binding={roles.alt} zh={zh} />}
      </div>
      {roles.pendingCount > 0 && roles.unassigned.length === 0 && (
        <p className="xs-row-note xs-acct-tip">
          {zh
            ? '有游戏正在运行，但尚未识别出登录的账号。进入游戏大厅后，这里会出现“这是我的主账号”和“这是我的小号”，点击其中一个即可记录。'
            : 'A game is running but its account is not recognised yet. Once it reaches the lobby, “This is my main account” and “This is my alt” appear here; choose one to record it.'}
        </p>
      )}
      {roles.pendingCount === 0 && roles.running.length === 0 && (!roles.main || !roles.alt) && (
        <p className="xs-row-note xs-acct-tip">
          {zh
            ? `不想手动填写时，可以启动相应账号的游戏并进入大厅，这里会自动识别，点击即可记录${needsPlugin ? '（需先为那处游戏安装星枢插件）' : ''}。`
            : `To skip typing, open that account’s game to the lobby and it shows up here to pick${needsPlugin ? ' (that game needs the XingShu plugin installed)' : ''}.`}
        </p>
      )}
    </section>
  );
}

/**
 * 游戏账号：星枢认得你的哪个游戏号（登录），以及观战用的主账号和小号（只记在本机）。
 * 工坊、评论用的“星枢账号”是另一回事，在右上角头像里。
 */
export function GameAccountsPage() {
  const { zh } = useLaunch();
  const needsPlugin = useNeedsPlugin();
  const [searchParams] = useSearchParams();
  const preferred = searchParams.get('platform');
  const cloud = useCloudLogin(zh, preferred);
  const { account, desktop } = cloud;
  const [spot, setSpot] = useState<Spot>('head');
  /** 取消登录时正显示着的那句话（“正在使用……登录”，或者二维码框里说过的原因），取消以后不再留着。 */
  const [dropped, setDropped] = useState<CloudLogin['notice']>(null);
  const { closeLogin, notice: latest } = cloud;
  const cancel = useCallback(() => {
    setDropped(latest);
    closeLogin();
  }, [closeLogin, latest]);

  const headline = !desktop
    ? zh
      ? '游戏账号要在星枢启动器里管理。'
      : 'Game accounts are managed in the XingShu launcher.'
    : !cloud.loaded
      ? zh
        ? '正在看星枢认得哪个游戏账号…'
        : 'Checking which game account XingShu knows…'
      : cloud.leaving
        ? zh
          ? '正在退出此游戏账号…'
          : 'Signing out of this game account…'
        : account
          ? null
          : cloud.unreadable
            ? zh
              ? '未能读取这台电脑上的登录设置。'
              : 'The sign-in settings on this PC could not be read.'
            : cloud.replaceLogin
              ? zh
                ? '上次的登录过期了，要重新登录一次。'
                : 'The last sign-in expired. Sign in once more.'
              : cloud.hasToken
                ? zh
                  ? '这台电脑保存着一份登录，但现在无法读取账号。'
                  : 'This PC holds a sign-in, but its account cannot be read right now.'
                : zh
                  ? '星枢还不知道你的游戏账号是哪个。'
                  : 'XingShu does not know your game account yet.';

  const notice = cloud.dialogOpen || latest === dropped ? null : latest;
  // 登录途中的那句话写在按钮下面的说明里，不另起一行。
  const doing = spot === 'head' && !account && notice?.tone === 'info' && (cloud.busy || cloud.polling) ? notice.text : '';
  const at = (where: Spot) => (spot === where && !doing ? <NoteLine note={notice} /> : null);
  const ready = desktop && cloud.loaded;
  /** 没登录，也不是正在退出：标题下面说为什么要登录，或者哪里没读到。 */
  const signedOut = ready && !account && !cloud.leaving;

  return (
    <div className="xs-page xs-acct-page">
      <div className="xs-page-main xs-look-main">
        <header className="xs-look-head">
          <h1 className="xs-h-page">
            {headline ??
              (zh ? (
                <>
                  星枢认得你的游戏账号：
                  <RichGameName text={account!.nick} fallback={account!.uid} />。
                </>
              ) : (
                <>
                  XingShu knows your game account: <RichGameName text={account!.nick} fallback={account!.uid} />.
                </>
              ))}
          </h1>
          {ready && account && (
            <>
              <p className="xs-muted">{zh ? '现在可以查看自己的资料和对战记录了，QQ Bot 也使用这份登录。' : 'Your own profile and match history are ready. The QQ Bot uses this sign-in too.'}</p>
              <div className="xs-look-actions">
                <Link className="xs-btn xs-btn--primary" to="/player/matches">
                  {zh ? '前往对战记录' : 'Open Match history'}
                </Link>
                <Link className="xs-btn xs-btn--quiet" to="/player/profile">
                  {zh ? '前往玩家资料' : 'Open Player profile'}
                </Link>
              </div>
            </>
          )}
          {ready && cloud.leaving && (
            <p className="xs-muted">{zh ? '正在通知服务器撤销此次登录，约需几秒。' : 'Asking the server to revoke this sign-in. It takes a few seconds.'}</p>
          )}
          {signedOut && cloud.unreadable && (
            <p className="xs-muted">{zh ? '读取成功后才能登录。请重试；如果仍然无法读取，请重新打开星枢。' : 'Signing in needs these settings. Try again; if they still cannot be read, reopen XingShu.'}</p>
          )}
          {signedOut && !cloud.unreadable && !cloud.canStart && (
            <p className="xs-muted">
              {zh ? '请检查网络，然后重试。如果仍然无法读取，可以清除此登录，再重新登录一次。' : 'Check the network, then try again. If it still cannot be read, clear this sign-in and sign in once more.'}
            </p>
          )}
          {signedOut && !cloud.unreadable && cloud.canStart && (
            <p className="xs-muted">
              {zh
                ? `登录一次后，星枢即可读取你的资料和对战记录，并在合作对局中同步队友的手牌${needsPlugin ? '（需先在游戏中安装星枢插件）' : ''}。QQ Bot 也使用这份登录。`
                : `Sign in once and XingShu can read your own profile and match history, and teammates’ hands sync in co-op${needsPlugin ? ' (needs the XingShu plugin in the game)' : ''}. The QQ Bot uses this sign-in too.`}
            </p>
          )}
          {ready && !account && (
            <StartActions
              cloud={cloud}
              preferred={preferred}
              doing={doing}
              onAsk={() => setSpot('head')}
              onCancel={cancel}
              zh={zh}
            />
          )}
          {ready && at('head')}
        </header>

        {desktop && (
          <div className="xs-acct-cols">
            <SignIn cloud={cloud} preferred={preferred} note={at('rows')} qqProblem={spot === 'qq' && notice?.tone === 'error' ? notice.text : ''} onAsk={setSpot} zh={zh} />
            <Roles zh={zh} />
          </div>
        )}

        <p className="xs-row-note xs-acct-foot">
          {zh ? (
            <>
              发布模组、评论和收藏使用的是另一个账号，<Link className="xs-look-foot-link" to="/platform-account">星枢账号</Link>。
            </>
          ) : (
            <>
              Publishing mods, comments and bookmarks use a separate <Link className="xs-look-foot-link" to="/platform-account">XingShu account</Link>.
            </>
          )}
        </p>
      </div>
      {cloud.dialogOpen && <QrDialog cloud={cloud} onCancel={cancel} zh={zh} />}
    </div>
  );
}
