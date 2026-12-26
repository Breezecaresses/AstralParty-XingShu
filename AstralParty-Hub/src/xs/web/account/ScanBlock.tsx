import { useEffect, useRef, useState, type RefObject } from 'react';
import { bindingChannel, GAME_BIND_PLATFORMS, type PlatformGameBinding } from '../../../shared/platformAccountClient';
import type { ProfileCloudStatus } from '../../../shared/profileHistoryLoader';
import { plainRichGameName } from '../../../shared/richGameName';
import { logoutWebCloud, retryWebCloudPersistence, setWebCloudRememberLogin } from '../../../shared/webCloudClient';
import { PAGE_GLYPHS } from '../../launcher/glyphPaths';
import { initialOf } from '../Avatar';
import { handFocus, useHandOver } from '../focus';
import { Field, Result } from '../form/parts';
import { useSaving, type Said } from '../form/useSaving';
import { platformName } from '../mods/platforms';
import { Flip } from '../mods/Rows';
import { Shape, SHAPES } from '../shapes';
import { useZh } from '../shell';
import { notYet } from '../twice';
import { FINGER, useMedia } from '../useMedia';
import { useOnce } from '../useOnce';
import { Told } from '../whyNot';
import { clock } from './rules';
import type { Cloud } from './useCloud';
import { useLeft } from './useLeft';
import type { Scan } from './useScan';
import { Wait } from './Wait';

/** 大方块现在是哪一面：正在查、还没登录、二维码、在手机上登录、登录好的账号、出了问题。 */
type Face = 'wait' | 'out' | 'code' | 'phone' | 'who' | 'bad';

/** 查不到登录的是谁，为什么、怎么办。 */
const BAD: Partial<Record<ProfileCloudStatus, { zh: readonly [string, string]; en: readonly [string, string] }>> = {
  network: { zh: ['暂时无法查看登录的游戏账号。', '请检查网络连接，然后重新检测。'], en: ['Your game account could not be checked.', 'Check your connection, then try again.'] },
  limit: { zh: ['查询过于频繁。', '请稍后重新检测。'], en: ['Too many requests.', 'Wait a moment, then try again.'] },
  forbidden: { zh: ['登录的游戏账号暂时无权读取资料。', '可以退出，再换一个游戏账号登录。'], en: ['This game account has no access right now.', 'You can sign out and use another one.'] },
  storage: { zh: ['无法读取这个浏览器保存的登录。', '请检查浏览器是否允许本站保存数据，然后重新检测。'], en: ['The saved sign-in could not be read.', 'Check that the browser lets this site store data, then try again.'] },
  mismatch: { zh: ['登录的游戏账号和资料不一致。', '请退出，然后重新登录。'], en: ['The signed-in game account does not match.', 'Sign out, then sign in again.'] },
};

const ISSUES = {
  read: { zh: '无法读取这个浏览器保存的登录。请检查浏览器是否允许本站保存数据。', en: 'The saved sign-in could not be read. Check that the browser lets this site store data.' },
  write: { zh: '登录未能保存，关闭网页后可能需要重新登录。', en: 'The sign-in could not be saved. You may need to sign in again next time.' },
  clear: { zh: '未能确认已清除这个浏览器里的登录，请重试或清除网站数据。', en: 'Could not confirm the sign-in was removed. Try again or clear the site’s data.' },
} as const;

/** 右边（窄的时候在清单下面）：大方块翻到哪一面，下面就写哪一面的话和按钮。 */
export function ScanBlock({ cloud, scan, bindings, lost, doing, busy, said, wanted, box, title, onGiveUp, onBind, onVerify }: {
  cloud: Cloud;
  scan: Scan;
  bindings: readonly PlatformGameBinding[];
  /** 绑定正在重新核对，清单先是空的：这时不知道绑了没有。 */
  lost: boolean;
  /** 正在从这里绑定、核验。 */
  doing: boolean;
  /** 哪里正在改绑定，这里就先不能点。 */
  busy: boolean;
  said: Said | null;
  /** 等着核验的那个绑定。 */
  wanted: PlatformGameBinding | null;
  box: RefObject<HTMLDivElement | null>;
  title: RefObject<HTMLHeadingElement | null>;
  onGiveUp: () => void;
  onBind: (channel: NonNullable<ReturnType<typeof bindingChannel>>) => void;
  onVerify: (binding: PlatformGameBinding) => void;
}) {
  const zh = useZh();
  const phone = useMedia(FINGER);
  const { status, shown, active, saved } = cloud;
  const { grant, stop } = scan;
  const own = useSaving();
  /** 登录没有存上、没有清掉时的“重试”。 */
  const redo = useSaving();
  const hand = useHandOver();
  /** 给哪个账号选了哪个渠道。换一个账号登录，就要重新选。 */
  const [picked, setPicked] = useState({ uid: '', id: '' });
  /** 哪个账号没选渠道就点了绑定。 */
  const [asked, setAsked] = useState('');
  const choice = useRef<HTMLSelectElement>(null);

  const out = status === 'signed-out' || status === 'expired';
  const face: Face = grant ? (scan.opened ? 'phone' : 'code') : shown ? 'who' : out ? 'out' : BAD[status] ? 'bad' : 'wait';
  /** 人是不是正在这一块里操作：最后一次点的、焦点停过的在不在这里面。 */
  const here = useRef(false);
  useEffect(() => {
    const look = ({ target }: Event) => {
      here.current = target instanceof Node && Boolean(box.current?.contains(target));
    };
    document.addEventListener('focusin', look);
    document.addEventListener('pointerdown', look);
    return () => {
      document.removeEventListener('focusin', look);
      document.removeEventListener('pointerdown', look);
    };
  }, [box]);
  // 翻了一面，刚按的按钮没有了，焦点交给这一面的标题。自己翻过去的（比如刚打开这一页）不动人的焦点。
  const last = useRef(face);
  /** 什么时候翻的。双击的第二下会落在新的一面上，那一下不算。 */
  const turned = useRef(-Infinity);
  useEffect(() => {
    if (last.current === face) return;
    last.current = face;
    turned.current = performance.now();
    if (here.current) handFocus(title.current);
    // 登录好了（也可能是在别的标签页里登录的）：上一次扫码没有成功的原因不再留着。
    if (face === 'who') stop();
  }, [face, title, stop]);

  const editable = saved.hasToken && status !== 'expired';
  /** 现在要的是存下来，还是清掉。 */
  const kept = saved.hasToken && saved.rememberLogin;
  const remember = editable ? saved.rememberLogin : scan.keep;
  const pause = useLeft(scan.until);
  const start = useOnce(() => void scan.start(remember));
  const again = useOnce(cloud.recheck);
  const saving = own.busy || redo.busy;
  const leave = useOnce(() => {
    if (saving) return;
    scan.stop();
    redo.setSaid(null);
    void own.run(logoutWebCloud, '');
  });
  const flip = (on: boolean) => {
    if (!editable) {
      scan.setKeep(on);
      return;
    }
    redo.setSaid(null);
    void own.run(() => setWebCloudRememberLogin(on), '');
  };
  const retry = useOnce(() => {
    if (saving) return;
    own.setSaid(null);
    void redo.run(() => retryWebCloudPersistence().catch(() => {
      throw new Told(zh ? '重试后仍未成功。' : 'Still did not work.');
    }), kept ? (zh ? '登录已保存。' : 'Your sign-in is saved.') : zh ? '保存的登录已清除。' : 'The saved sign-in was removed.').then((done) => {
      // 成功以后那条说明连同按钮一起没有了。
      if (done !== false) hand(() => title.current);
    });
  });
  const wait = useLeft(cloud.until);

  const name = shown ? plainRichGameName(shown.nick, shown.uid) : '';
  const bound = shown ? bindings.find((binding) => binding.gameUid === shown.uid) : undefined;
  const mine = shown && picked.uid === shown.uid ? picked.id : '';
  const channel = cloud.channel ?? bindingChannel(mine);
  const bind = useOnce(() => {
    if (busy || !active) return;
    if (bound) onVerify(bound);
    else if (channel) onBind(channel);
    else {
      setAsked(active.uid);
      choice.current?.focus();
    }
  });

  const other = wanted && shown && wanted.gameUid !== shown.uid;
  const who = wanted ? plainRichGameName(wanted.gameNick, wanted.gameUid) : '';
  const bad = BAD[status]?.[zh ? 'zh' : 'en'];
  /** 等着核验谁。没登录时写在说明里，正在扫码、在手机上登录时另写一行。 */
  const ask = wanted && (zh ? `使用“${who}”登录后，会自动核验。` : `“${who}” will be verified once you sign in with it.`);
  const words: Readonly<Record<Face, readonly [string, string]>> = zh
    ? {
      wait: ['正在查看登录的游戏账号…', ''],
      out: ['登录游戏账号', ask ? ask
        : status === 'expired' ? '上次的登录已经失效，请重新登录。'
          : `${phone ? '可以在浏览器里登录，也可以用另一台设备扫码。登录' : '扫码登录'}以后，可以绑定并核验这个账号，查看已经同步的战绩。`],
      code: phone ? ['在浏览器里登录', '登录完成后回到这一页，会自动继续。也可以用另一台设备扫这个码。'] : ['用手机扫这个码', '不方便扫码时，也可以在浏览器里使用手机号、Steam、B 站、TapTap、WeGame、小米或 4399 登录。'],
      phone: ['请在打开的页面里完成登录', '登录完成后，这里会自动继续。'],
      who: [name, other ? `要核验的是“${who}”。请先退出，再用它登录。` : bound ? (bound.verified ? '已经绑定，并核验为你的账号。' : '已经绑定，尚未核验。') : lost ? '' : '尚未绑定到你的星枢账号。'],
      bad: bad ?? ['', ''],
    }
    : {
      wait: ['Checking the signed-in game account…', ''],
      out: ['Sign in to your game', ask ? ask
        : status === 'expired' ? 'The last sign-in has expired. Please sign in again.'
          : `${phone ? 'Sign in with your browser, or scan a code with another device,' : 'Scan to sign in,'} then link and verify this account and see its synced matches.`],
      code: phone ? ['Sign in with your browser', 'Come back here afterwards; this page continues on its own. You can also scan the code with another device.'] : ['Scan this with your phone', 'You can also sign in with your browser using a phone number, Steam, Bilibili, TapTap, WeGame, Xiaomi or 4399.'],
      phone: ['Finish signing in on the page you opened', 'This page continues on its own afterwards.'],
      who: [name, other ? `The one to verify is “${who}”. Sign out first, then sign in with that account.` : bound ? (bound.verified ? 'Linked and verified as yours.' : 'Linked, but not verified yet.') : lost ? '' : 'Not linked to your XingShu account yet.'],
      bad: bad ?? ['', ''],
    };
  const [head, text] = words[face];
  /** 认不出是哪个渠道的，要请人自己选。 */
  const choose = face === 'who' && active && !bound && !other && !lost && !cloud.channel;
  const issue = saved.persistenceIssue && ISSUES[saved.persistenceIssue][zh ? 'zh' : 'en'];

  return (
    <div ref={box} className="xsa-scan" data-face={face} data-choose={choose ? '' : undefined} onClickCapture={(event) => notYet(event, turned.current)}>
      <Flip id={face} onClick={face === 'out' ? start.onClick : undefined}>
        {grant && face === 'code' ? <img src={`data:image/png;base64,${grant.qrPng}`} alt="" />
          : face === 'who' ? <span className="xs-glyph-char">{initialOf(name)}</span>
            : <Shape paths={face === 'phone' ? PAGE_GLYPHS.phone : face === 'out' ? SHAPES.scan : PAGE_GLYPHS.accounts} />}
      </Flip>
      <div className="xsa-scan-told">
        <div role="status">
          <h3 ref={title} tabIndex={-1} className="xs-serif" aria-level={2}>{head}</h3>
          {face === 'who' && shown && (
            <div className="xsl-by">{cloud.channel && <span>{platformName(cloud.channel, zh)}</span>}<span>UID {shown.uid}</span></div>
          )}
          {text && <p>{text}</p>}
          {grant && ask && <p>{ask}</p>}
        </div>
        {grant && <Left until={grant.expiresAt} code={face === 'code' && !phone} />}

        {choose && (
          <div className="xsa-channel">
            <Field label={zh ? '所在渠道' : 'Platform'} trouble={asked === active.uid && !mine ? (zh ? '请先选择所在渠道。' : 'Choose a platform first.') : ''}>
              {(control) => (
                <select {...control} ref={choice} className="xs-select" value={mine} onChange={(event) => setPicked({ uid: active.uid, id: event.target.value })}>
                  <option value="">{zh ? '请先选择' : 'Choose one'}</option>
                  {GAME_BIND_PLATFORMS.map((one) => <option key={one.id} value={one.id}>{platformName(one, zh)}</option>)}
                </select>
              )}
            </Field>
          </div>
        )}

        {(face === 'out' || (face === 'who' && editable)) && (
          <label className="xsw-check xsa-keep">
            <input
              type="checkbox"
              checked={remember}
              disabled={saving || scan.busy}
              onChange={({ target: { checked } }) => flip(checked)}
            />
            <span>
              {zh ? '在这个浏览器里记住登录' : 'Stay signed in on this browser'}
              <small>{editable && issue
                ? kept ? (zh ? '保存成功后，下次打开时自动恢复。' : 'Once it is saved, it is restored next time.') : zh ? '清除成功后，关闭这个标签页以后需要重新登录。' : 'Once it is removed, closing this tab signs you out.'
                : remember ? zh ? '下次打开时自动恢复。与他人共用的设备请勿勾选。' : 'Restored next time. Leave it off on a shared device.'
                : zh ? '关闭这个标签页以后，需要重新登录。' : 'You will need to sign in again after closing this tab.'}</small>
            </span>
          </label>
        )}

        <div key={face} className="xsw-acts">
          {face === 'out' && (
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={scan.busy || pause > 0 || undefined} aria-busy={scan.busy || undefined} {...start}>
              {scan.busy ? (zh ? '正在连接…' : 'Connecting…') : <>{phone ? (zh ? '登录' : 'Sign in') : zh ? '扫码登录' : 'Get a QR code'}<Wait seconds={pause} /></>}
            </button>
          )}
          {grant && face === 'code' && (
            <a className={`xs-btn ${phone ? 'xs-btn--primary' : 'xs-btn--outline'}`} href={grant.loginUrl} target="_blank" rel="noopener noreferrer">{zh ? '在浏览器里登录' : 'Sign in with your browser'}</a>
          )}
          {grant && <button type="button" className="xs-btn xs-btn--quiet" onClick={() => scan.stop()}>{zh ? '取消' : 'Cancel'}</button>}
          {face === 'who' && !other && !bound?.verified && !(lost && !bound) && (
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={busy || !active || undefined} aria-busy={doing || undefined} {...bind}>
              {doing ? (bound ? (zh ? '正在核验…' : 'Verifying…') : zh ? '正在绑定…' : 'Linking…')
                : bound ? (zh ? '核验为本人' : 'Verify as mine') : zh ? '绑定这个账号' : 'Link this account'}
            </button>
          )}
          {face === 'bad' && status !== 'mismatch' && (
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={wait > 0 || undefined} {...again} onClick={(event) => !wait && again.onClick(event)}>
              {zh ? '重新检测' : 'Check again'}<Wait seconds={wait} />
            </button>
          )}
          {(face === 'who' || (face === 'bad' && saved.hasToken)) && (
            <button type="button" className={`xs-btn ${bound?.verified || other ? 'xs-btn--outline' : 'xs-btn--quiet'}`} aria-disabled={saving || undefined} {...leave}>{zh ? '退出游戏账号' : 'Sign out of this game account'}</button>
          )}
          {wanted && (face === 'out' || other) && <button type="button" className="xs-btn xs-btn--quiet" onClick={onGiveUp}>{zh ? '取消核验' : 'Cancel verification'}</button>}
        </div>

        {scan.trouble && (face === 'out' || grant) && <p className="xsw-error" role="alert">{scan.trouble}</p>}
        <Result said={said} />
        {issue && (
          <div className="xs-note xsa-issue" role="alert">
            <p>{issue}</p>
            <button type="button" className="xs-btn xs-btn--outline" aria-disabled={saving || undefined} aria-busy={redo.busy || undefined} {...retry}>{redo.busy ? (zh ? '正在重试…' : 'Trying again…') : zh ? '重试' : 'Try again'}</button>
          </div>
        )}
        {/* 为什么没存上，由上面那一条来写；这里写重试的结果。没有那一条时，写退出、拨“记住登录”没有成功的原因。 */}
        <Result said={issue ? redo.said : own.said ?? redo.said} />
      </div>
    </div>
  );
}

/** 还剩多久。code：正对着二维码，说的是它；在手机上、已经打开了登录页的，说的是这一次登录。 */
function Left({ until, code }: { until: number; code: boolean }) {
  const zh = useZh();
  const left = clock(useLeft(until));
  return <p className="xsa-left">{code ? (zh ? `二维码 ${left} 后失效。` : `This code expires in ${left}.`) : zh ? `此次登录 ${left} 后失效。` : `This sign-in expires in ${left}.`}</p>;
}
