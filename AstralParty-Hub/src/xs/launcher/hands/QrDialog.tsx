import { useEffect, useRef, useState } from 'react';
import { openUrl } from '@tauri-apps/plugin-opener';
import { NoteLine, TaskButton } from '../account/parts';
import type { CloudLogin } from '../account/useCloudLogin';
import { modalLayer, useModalKeys } from '../modal';
import '../account/account.css';

/** 扫码登录的弹框：二维码、在浏览器里打开、先收起来。引导页和“游戏账号”页共用。 */
export function QrDialog({ cloud, onCancel, zh }: { cloud: CloudLogin; onCancel: () => void; zh: boolean }) {
  const closeButton = useRef<HTMLButtonElement>(null);
  const [openFailed, setOpenFailed] = useState(false);
  const { grant, stage } = cloud;
  const scanning = !!grant && stage === 'pending';

  useEffect(() => closeButton.current?.focus(), []);

  useModalKeys(true, (event) => {
    if (event.key === 'Escape') onCancel();
  });

  return (
    <div
      className="xs-dialog-backdrop xs-dialog-backdrop--top"
      ref={modalLayer}
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) onCancel();
      }}
    >
      <div className="xs-card xs-dialog xs-dialog--narrow xs-acct-dialog" role="dialog" aria-modal="true" aria-labelledby="xs-hands-qr-title">
        <div className="xs-dialog-text">
          <h2 className="xs-h-page" id="xs-hands-qr-title">
            {scanning ? (zh ? '用手机扫这个码登录。' : 'Scan this code with your phone.') : grant ? (zh ? '在打开的页面里完成登录。' : 'Finish signing in on the page that opened.') : zh ? '这次登录没有成功。' : 'This sign-in did not finish.'}
          </h2>
          {scanning && (
            <p className="xs-muted">
              {zh
                ? '请登录平时打对局的那个号。首次验证可能会使它掉线，重启游戏即可。也可以在浏览器中使用手机号、Steam、B 站、TapTap、WeGame、小米或 4399 登录。手机号和验证码只用于本次登录，不会写入日志。'
                : 'Sign in to the account you play on. First verification may disconnect it; restart the game to reconnect. Browser options include phone, Steam, Bilibili, TapTap, WeGame, Xiaomi and 4399. We never log your number or code or use them beyond sign-in.'}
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
                working={cloud.busy}
                onClick={() => void cloud.start()}
              />
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
