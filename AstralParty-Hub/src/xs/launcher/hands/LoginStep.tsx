import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { NoteLine, TaskButton } from '../account/parts';
import { channelText, type CloudLogin } from '../account/useCloudLogin';
import { platformText } from '../tools/spectator/words';
import type { Account, LoginKind } from './handsGuide';
import { Option } from './Option';

/** 用这台电脑上开过的游戏登录，或者扫码。preferred 是最该用的那个渠道，排在最前面。 */
function SignIn({ cloud, preferred, again, phone, onStart, zh }: { cloud: CloudLogin; preferred: string | null; again: boolean; phone: boolean; onStart: (platformId: string | null) => void; zh: boolean }) {
  const [asked, setAsked] = useState('');
  useEffect(() => {
    if (!cloud.busy && !cloud.polling) setAsked('');
  }, [cloud.busy, cloud.polling]);

  // 手机上玩的号不在这台电脑的登录记录里，只扫码。
  const channels = phone ? [] : [...cloud.channels].sort((a, b) => Number(b.platform === preferred) - Number(a.platform === preferred));
  const scan = (
    <TaskButton
      look={channels.length ? 'xs-btn--quiet' : 'xs-btn--primary'}
      words={zh ? ['扫码登录', '正在连接…'] : ['Scan to sign in', 'Connecting…']}
      off={cloud.locked}
      working={asked === 'scan'}
      onClick={() => {
        setAsked('scan');
        onStart(null);
        void cloud.start();
      }}
    />
  );
  return (
    <>
      {/* 凭证发到哪里、会不会掉线，写在按钮前面。 */}
      <p className="xs-hands-tell">
        {phone
          ? zh
            ? '请用手机扫码，或在打开的页面里登录手机上玩的那个号。登录凭证会发送给星枢服务器，这个号正在游戏中时可能会掉线一次，请在开局前登录。'
            : 'Scan with your phone or use the page that opens, and sign in to the account you play on the phone. The sign-in goes to the XingShu server; the account may disconnect once, so do this before a match.'
          : channels.length
          ? zh
            ? `点击后，会把这台电脑上这个渠道的游戏登录凭证发送给星枢服务器，用来${again ? '重新' : ''}登录。如果这个号正在游戏中，可能会掉线一次，请在开局前登录。`
            : 'This sends the game sign-in for that edition on this PC to the XingShu server to sign you in. If the account is in the game, it may disconnect once, so do this before a match.'
          : zh
            ? '这台电脑上没有找到游戏的登录记录。可以先启动游戏进入大厅再回来，也可以直接扫码。登录凭证会发送给星枢服务器，这个号正在游戏中时可能会掉线一次。'
            : 'No game sign-in was found on this PC. Start the game, reach the lobby and come back, or scan a code. The sign-in goes to the XingShu server, and the account may disconnect once if it is in the game.'}
      </p>
      <div className="xs-hands-acts">
        {cloud.polling && cloud.grant ? (
          <button type="button" className="xs-btn xs-btn--primary" onClick={cloud.showDialog}>
            {zh ? '返回二维码' : 'Back to the code'}
          </button>
        ) : (
          channels.map((channel, index) => (
            <TaskButton
              key={cloud.channelKey(channel)}
              look={index ? 'xs-btn--outline' : 'xs-btn--primary'}
              words={zh ? [`使用 ${channelText(channel, zh)} 登录`, '正在登录…'] : [`Use ${channelText(channel, zh)}`, 'Signing in…']}
              off={cloud.locked}
              working={asked === cloud.channelKey(channel) || cloud.waitingFor === cloud.channelKey(channel)}
              onClick={() => {
                setAsked(cloud.channelKey(channel));
                onStart(channel.platform);
                void cloud.startChannel(channel);
              }}
            />
          ))
        )}
        {cloud.polling ? (
          <button type="button" className="xs-btn xs-btn--quiet" onClick={cloud.closeLogin}>
            {zh ? '取消登录' : 'Cancel sign-in'}
          </button>
        ) : (
          scan
        )}
      </div>
      {cloud.notice && !cloud.dialogOpen && cloud.notice.tone !== 'ok' && <NoteLine note={cloud.notice} />}
    </>
  );
}

export function LoginStep({
  kind,
  cloud,
  main,
  phone,
  playing,
  channel,
  onStart,
  onMain,
  onAlt,
  zh,
}: {
  kind: LoginKind;
  cloud: CloudLogin;
  main: Account | null;
  phone: boolean;
  /** 正在运行的那个游戏。 */
  playing: { platformId: string; playerId: number } | null;
  channel: string;
  onStart: (platformId: string | null) => void;
  /** 把刚登录的号记为主账号。 */
  onMain: () => void;
  /** 正在运行的那个是小号。 */
  onAlt: (playerId: number) => void;
  zh: boolean;
}) {
  const [back, setBack] = useState(false);
  const uid = cloud.account?.uid ?? '';
  const signIn = (preferred: string | null, again = false) => <SignIn cloud={cloud} preferred={preferred} again={again} phone={phone} onStart={onStart} zh={zh} />;

  switch (kind) {
    case 'out':
      return signIn(channel);
    case 'expired':
      return signIn(main?.platformId ?? channel, true);
    case 'mismatch':
      return (
        <>
          {signIn(playing?.platformId ?? channel)}
          {playing && (
            <p className="xs-hands-aside">
              {zh ? `UID ${playing.playerId} 是用来观战的小号？` : `Is UID ${playing.playerId} an alt for spectating?`}
              <button type="button" className="xs-link xs-hands-link" onClick={() => onAlt(playing.playerId)}>
                {zh ? '它是我的小号' : 'It is my alt'}
              </button>
            </p>
          )}
        </>
      );
    case 'record': {
      const wasAlt = !main || String(main.playerId) === uid;
      return (
        <>
          <div className="xs-hands-ops">
            <Option
              title={zh ? `用刚登录的 UID ${uid}` : `Use UID ${uid}, just signed in`}
              note={zh ? '把它记为主账号，替换原来的记录。' : 'Record it as the main account in place of the old record.'}
              onClick={onMain}
            />
            <Option
              title={wasAlt ? (zh ? '换成主号登录' : 'Sign in to my main instead') : zh ? `还是用 UID ${main.playerId}` : `Keep UID ${main.playerId}`}
              note={
                wasAlt
                  ? zh ? '小号的记录不变。' : 'The alt record stays as it is.'
                  : zh ? `记录不变，重新登录 ${platformText(main.platformId, zh)} 的这个号。` : `Keep the record and sign in to that ${platformText(main.platformId, zh)} account.`
              }
              open={back}
              onClick={() => setBack((value) => !value)}
            />
          </div>
          {back && signIn(main?.platformId ?? channel, true)}
        </>
      );
    }
    case 'unreadable':
      return (
        <div className="xs-hands-acts">
          <TaskButton look="xs-btn--primary" words={zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…']} off={cloud.busy} working={cloud.busy} onClick={cloud.recheck} />
          <Link className="xs-btn xs-btn--quiet" to="/player/accounts">
            {zh ? '前往游戏账号' : 'Game accounts'}
          </Link>
        </div>
      );
    case 'done':
      return (
        <div className="xs-hands-acts">
          <Link className="xs-btn xs-btn--outline" to="/player/accounts">
            {zh ? '换一个账号' : 'Use another account'}
          </Link>
        </div>
      );
    default:
      return null;
  }
}
