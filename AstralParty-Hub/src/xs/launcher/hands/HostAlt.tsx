import { useEffect, useRef, useState } from 'react';
import { openUrl } from '@tauri-apps/plugin-opener';
import type { HostedObserverAgreement } from '../../../services/cloudManagedAccountProvider';
import { NoteLine, TaskButton } from '../account/parts';
import { platformText } from '../tools/spectator/words';
import type { Account } from './handsGuide';
import { useHostedAuth, type HostedNotice } from './useHostedAuth';

/**
 * 把小号交给星枢云端：条约、勾选、登录小号、核对、确认。
 * 每一道检查都在 useHostedAuth 里，和观战页的托管面板是同一份。
 */
export function HostAlt({
  agreement,
  main,
  owner,
  alt,
  platform,
  onDone,
  zh,
}: {
  agreement: HostedObserverAgreement;
  main: Account | null;
  /** 星枢登录着的那个号。记录的主账号可能是旧的，两个都要拦。 */
  owner: string;
  /** 刚才在这台电脑上认出来的小号，登录的应该就是它。 */
  alt: Account | null;
  /** 小号在哪个渠道。空的就是手机上的渠道，只能扫码。 */
  platform: string;
  onDone: (uid: string | null) => Promise<void>;
  zh: boolean;
}) {
  const [notice, setNotice] = useState<HostedNotice>(null);
  const title = useRef<HTMLHeadingElement>(null);
  const auth = useHostedAuth({
    zh,
    open: true,
    agreement,
    ownerMainUid: owner || (main ? String(main.playerId) : undefined),
    boundId: main?.playerId,
    held: false,
    setNotice,
    onEnrolled: onDone,
  });
  const { agreed, preview, qrGrant, waitingLabel, confirming, attemptRef } = auth;
  const channel = auth.localChannels.find((one) => one.platform === platform);
  const where = platformText(platform, zh);
  const waiting = Boolean(waitingLabel && !qrGrant);

  useEffect(() => {
    if (preview) title.current?.focus();
  }, [preview]);

  if (preview) {
    const other = alt && preview.uid && preview.uid !== String(alt.playerId);
    return (
      <section className="xs-hands-host">
        <h3 className="xs-h-section" ref={title} tabIndex={-1}>
          {preview.uid
            ? zh ? `即将托管 ${preview.nick || '小号'}（UID ${preview.uid}）` : `Host ${preview.nick || 'alt'} (UID ${preview.uid})?`
            : zh ? '没有得到这个小号的 UID' : 'The alt’s UID was not returned'}
        </h3>
        {other && (
          <NoteLine
            note={{
              text: zh ? `登录的不是刚才找到的 UID ${alt.playerId}。请核对清楚，不对就取消，换成小号重新登录。` : `This is not UID ${alt.playerId}, the one found earlier. If it is wrong, cancel and sign in to the alt again.`,
              tone: 'error',
            }}
          />
        )}
        {!preview.uid && (
          <>
            <p>
              {zh
                ? '服务器没有返回 UID，无法自动排除主账号。请核对刚登录的小号并填写它的 UID，无法确认时请取消。'
                : 'No UID was returned, so your main cannot be ruled out. Check the signed-in alt and enter its UID, or cancel if unsure.'}
            </p>
            <input
              className="xs-input"
              inputMode="numeric"
              maxLength={20}
              value={auth.manualUid}
              aria-label={zh ? '小号 UID' : 'Alt UID'}
              placeholder={zh ? '输入小号 UID' : 'Enter alt UID'}
              readOnly={confirming}
              onChange={(event) => auth.typeUid(event.target.value)}
            />
          </>
        )}
        {auth.requireAck && (
          <label className="xs-check">
            <input type="checkbox" checked={auth.checked} disabled={confirming || !auth.approvalUid || auth.isMain} onChange={(event) => auth.setChecked(event.target.checked)} />
            {zh ? '我已核对，刚登录的是这个专用小号。' : 'I checked that I signed in to this dedicated alt.'}
          </label>
        )}
        {auth.isMain ? (
          <NoteLine note={{ text: zh ? `UID ${auth.approvalUid} 是主账号，不能托管。` : `UID ${auth.approvalUid} is your main and cannot be hosted.`, tone: 'error' }} />
        ) : (
          <p>{zh ? '确认后，星枢可以在这个小号离线时用它观战。随时可以在“星枢观战”里暂停或撤回。' : 'After this, XingShu can spectate with the alt while it is offline. Pause or withdraw at any time on the Spectate page.'}</p>
        )}
        <div className="xs-hands-acts">
          <TaskButton look="xs-btn--primary" words={zh ? ['是小号，确认托管', '正在托管…'] : ['It is my alt, host it', 'Hosting…']} off={!auth.allowConfirm} working={confirming} onClick={() => void auth.confirm()} />
          <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={confirming || undefined} onClick={() => !confirming && auth.clearAuthAttempt()}>
            {zh ? '取消授权' : 'Cancel'}
          </button>
        </div>
      </section>
    );
  }

  return (
    <section className="xs-hands-host">
      <div className="xs-hands-treaty">
        <p>
          <strong>{zh ? `《${agreement.title}》` : 'XingShu Cloud Spectator Hosting Agreement'}</strong>
          <span className="xs-muted">v{agreement.version}</span>
        </p>
        <ol>
          {agreement.clauses.map((clause) => (
            <li key={clause}>{clause}</li>
          ))}
        </ol>
      </div>
      <p className="xs-hands-tell">
        {zh
          ? '小号的登录凭证会加密存在星枢服务器。你不用的时候，它也会替别人观战。'
          : 'The alt’s sign-in is stored encrypted on the XingShu server. While you are not using it, it also spectates for other players.'}
      </p>
      <label className="xs-check">
        <input
          type="checkbox"
          checked={agreed}
          onChange={(event) => {
            auth.agree(event.target.checked);
            if (event.target.checked && notice?.tone === 'error') setNotice(null);
          }}
        />
        <span>
          {zh
            ? '我已阅读并同意上述条约，确认登录的是专用小号（不是主号），允许星枢在我离线时用它只读观战。首次验证可能会让这个号掉线，请先退出它的游戏。'
            : 'I agree to the terms and allow read-only spectating on this dedicated alt while I am offline. Exit its game first. Verification may disconnect the alt.'}
        </span>
      </label>
      <p>
        <strong>{zh ? '请先退出小号的游戏，再登录。' : 'Quit the alt’s game first, then sign in.'}</strong>
      </p>
      <div className="xs-hands-acts">
        {channel && (
          <TaskButton
            look="xs-btn--primary"
            words={zh ? [`使用 ${where} 登录小号`, '正在验证…'] : [`Sign in with ${where}`, 'Checking…']}
            off={!agreed || Boolean(waitingLabel)}
            working={waiting}
            onClick={() => void auth.startLogin(channel)}
          />
        )}
        <TaskButton
          look={channel ? 'xs-btn--outline' : 'xs-btn--primary'}
          words={zh ? [qrGrant ? '重新获取二维码' : '扫码登录小号', '正在连接…'] : [qrGrant ? 'Get a new code' : 'Scan to sign in', 'Connecting…']}
          off={!agreed || waiting}
          working={waiting && !channel}
          onClick={() => void auth.startLogin()}
        />
        {auth.activeAttemptId && (
          <button type="button" className="xs-btn xs-btn--quiet" onClick={auth.clearAuthAttempt}>
            {zh ? '取消登录' : 'Cancel sign-in'}
          </button>
        )}
      </div>
      {channel && (
        <p className="xs-hands-tell">
          {zh ? `“使用 ${where} 登录”用的是这台电脑上 ${where} 最近登录的号，请先确认它是小号。` : `“Sign in with ${where}” uses the account last signed in to ${where} on this PC. Make sure that is the alt.`}
        </p>
      )}
      {waitingLabel && (
        <p className="xs-hands-tell" role="status">
          {waitingLabel}
        </p>
      )}
      {qrGrant && (
        <div className="xs-hands-qr">
          <img src={`data:image/png;base64,${qrGrant.qrPng}`} width={176} height={176} alt={zh ? '小号登录二维码' : 'Alt sign-in QR code'} />
          <div>
            <p>{zh ? '用手机扫码，或在浏览器中登录小号。回到这里核对昵称和 UID，确认后才会托管。' : 'Scan with your phone or sign in with a browser. Return here to check the nickname and UID before confirming.'}</p>
            <button
              type="button"
              className="xs-btn xs-btn--outline xs-btn--sm"
              onClick={() => {
                const failed = () => {
                  if (qrGrant.attemptId === attemptRef.current) setNotice({ text: zh ? '未能打开浏览器，请扫码登录。' : 'Could not open the browser. Scan the code instead.', tone: 'error' });
                };
                if (/^https:\/\//i.test(qrGrant.loginUrl)) void openUrl(qrGrant.loginUrl).catch(failed);
                else failed();
              }}
            >
              {zh ? '在浏览器中登录' : 'Use the browser'}
            </button>
          </div>
        </div>
      )}
      <NoteLine note={notice} />
    </section>
  );
}
