import { useState, type ReactNode } from 'react';
import { openUrl } from '@tauri-apps/plugin-opener';
import { Link } from 'react-router-dom';
import type { HostedObserverAgreement } from '../../../services/cloudManagedAccountProvider';
import { Choice } from '../controls';
import { Mark } from '../Glyph';
import { platformText } from '../tools/spectator/words';
import { ALT_PLATFORMS, type Account, type AltKind, type AltRoute } from './handsGuide';
import { AltPlugin } from './AltPlugin';
import { HostAlt } from './HostAlt';
import { Option } from './Option';

/** 一行一件事，前面的方块和左边的步骤一样：做完打勾，正在做的是粉的。 */
function Rows({ at, rows }: { at: number; rows: Array<{ title: string; note?: ReactNode }> }) {
  return (
    <ol className="xs-hands-rows">
      {rows.map(({ title, note }, index) => (
        <li key={title} data-state={index < at ? 'done' : index === at ? 'now' : 'todo'} aria-current={index === at ? 'step' : undefined}>
          <span className="xs-hands-sq" aria-hidden="true">
            {index < at ? <Mark name="check" /> : index + 1}
          </span>
          <div>
            <strong>{title}</strong>
            {note && <small>{note}</small>}
          </div>
        </li>
      ))}
    </ol>
  );
}

/** 星枢机器人在的群，和工坊的 Bot 说明（botGuideData.ts）写的是同一个。 */
const QQ_GROUP = '1080908767';

function CopyWords({ zh }: { zh: boolean }) {
  const [said, setSaid] = useState('');
  const copy = (text: string) =>
    void Promise.resolve()
      .then(() => navigator.clipboard.writeText(text))
      .then(
        () => setSaid(zh ? '已复制。' : 'Copied.'),
        () => setSaid(zh ? `未能复制，请手动输入“${text}”。` : `Could not copy. Type ${text} yourself.`),
      );
  return (
    <div className="xs-hands-acts">
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => copy(QQ_GROUP)}>
        {zh ? '复制群号' : 'Copy the group number'}
      </button>
      <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => copy('趴手牌')}>
        {zh ? '复制“趴手牌”' : 'Copy 趴手牌'}
      </button>
      <span className="xs-hands-tell" role="status">
        {said}
      </span>
    </div>
  );
}

export function AltStep({
  kind,
  found,
  nick,
  main,
  phone,
  owner,
  installs,
  tapRunning,
  full,
  agreement,
  hosting,
  go,
  onHost,
  onLocal,
  onMain,
  onSkip,
  onHosted,
  zh,
}: {
  kind: AltKind;
  found: Account | null;
  nick: string | null;
  main: Account | null;
  /** 只在手机上玩：小号只能交给云端，和主号同渠道也不碍事。 */
  phone: boolean;
  /** 星枢登录着的那个号，绝不能当成小号交出去。 */
  owner: string;
  /** 这台电脑上找得到的游戏：渠道对应的位置编号。 */
  installs: ReadonlyMap<string, string>;
  /** TapTap 版的游戏正连着星枢。 */
  tapRunning: boolean;
  full: boolean;
  agreement: HostedObserverAgreement;
  /** 正要托管的小号在哪个渠道，空的是手机上的渠道。 */
  hosting: string;
  go: (route: AltRoute) => void;
  onHost: (platform: string, alt?: Account | null) => void;
  onLocal: (alt: Account) => void;
  onMain: (alt: Account) => void;
  onSkip: (alt: Account) => void;
  onHosted: (uid: string | null) => Promise<void>;
  zh: boolean;
}) {
  const [use, setUse] = useState<'cloud' | 'local'>('cloud');
  const [webFailed, setWebFailed] = useState(false);
  const places = ALT_PLATFORMS.filter((id) => id !== main?.platformId);
  const [picked, setPicked] = useState('');
  const place = places.includes(picked) ? picked : places[0];
  const plugin = (platform: string, words?: { title: string; note: string }) => {
    const id = installs.get(platform);
    if (id) return <AltPlugin key={id} installationId={id} platform={platform} words={words} zh={zh} />;
    return words ? (
      <div className="xs-hands-block">
        <strong>{words.title}</strong>
        <p>{words.note}</p>
      </div>
    ) : null;
  };

  switch (kind) {
    case 'busy':
    case 'choose':
      return (
        <div className="xs-hands-ops">
          <Option
            main
            title={zh ? '没有小号，带我建一个' : 'I have no alt; help me make one'}
            note={
              main?.platformId === 'TAPTAP'
                ? zh ? '主号在 TapTap，小号要建在别的渠道。选好渠道，在那边登录一个新账号。' : 'Your main is on TapTap, so the alt goes on another edition. Choose one, then sign in to a new account there.'
                : zh ? '用你自己的 TapTap 账号。正在对局的话，先打完这一局。' : 'With your own TapTap account. If you are in a match, finish it first.'
            }
            onClick={() => go(main?.platformId === 'TAPTAP' ? 'have' : 'create')}
          />
          <Option title={zh ? '我有小号' : 'I have an alt'} note={zh ? '选它在哪个渠道，星枢来接上。' : 'Choose its edition and XingShu connects it.'} onClick={() => go('have')} />
          <Option
            title={full ? (zh ? '先不建，继续排队' : 'Not now, stay in the queue') : zh ? '先不建，用公共观战号' : 'Not now, use a shared account'}
            note={full ? (zh ? '有空位时会自动显示，不用反复登录。' : 'Hands show up once one is free; no need to sign in again.') : zh ? '人多的时候可能要排队。' : 'There may be a queue at busy times.'}
            onClick={() => go('wait')}
          />
        </div>
      );
    case 'create':
      return (
        <>
          <Rows
            at={installs.has('TAPTAP') ? (tapRunning ? 3 : 2) : 0}
            rows={[
              {
                title: zh ? '装好 TapTap 电脑版，登录你自己的账号' : 'Install TapTap for PC and sign in to your own account',
                note: (
                  <>
                    {zh ? '没有账号就注册一个，它和游戏账号是两回事。' : 'No account yet? Register one; it is separate from your game account. '}
                    <button
                      type="button"
                      className="xs-link xs-inline-link"
                      onClick={() => {
                        setWebFailed(false);
                        void openUrl('https://www.taptap.cn/').catch(() => setWebFailed(true));
                      }}
                    >
                      {zh ? '打开 TapTap 官网' : 'Open the TapTap site'}
                    </button>
                    {webFailed && (zh ? '。未能打开浏览器，请自行搜索 TapTap 官网。' : ' The browser did not open. Search for the TapTap site yourself.')}
                  </>
                ),
              },
              { title: zh ? '在 TapTap 里安装并打开《吉星派对》' : 'Install and open Astral Party inside TapTap' },
              {
                title: zh ? '登录时选“TapTap 登录”' : 'Choose “TapTap” on the sign-in screen',
                note: zh ? '不要选手机号或 Feimo 通行证，那样可能进到你的主号。' : 'Not the phone number or Feimo Pass, which may open your main.',
              },
              {
                title: zh ? '走完新手引导，进到大厅' : 'Finish the tutorial and reach the lobby',
                note: zh ? '要求实名认证时，请填写你本人的信息，填写后不能更改。到这里小号就建好了。' : 'If real-name details are asked for, enter your own; they cannot be changed later. The alt is ready after this.',
              },
            ]}
          />
          <div className="xs-hands-ops">
            <Option
              main
              title={zh ? '小号建好了，下一步' : 'The alt is ready; next'}
              note={zh ? '先退出小号的游戏，再在这里登录一次，交给星枢云端。会先给你看条约。' : 'Quit the alt’s game first. Then sign in to it once here and let XingShu host it. You read the agreement first.'}
              onClick={() => onHost('TAPTAP', null)}
            />
          </div>
          <div className="xs-note xs-hands-stuck">
            <strong>{zh ? '卡住了？' : 'Stuck?'}</strong>
            <p>{zh ? '进去是原来的角色：退出，换成“TapTap 登录”再进。' : 'You see your old character: sign out and choose “TapTap” instead.'}</p>
            <p>
              {zh ? '提示手机号已被使用，或者要求绑定手机号却绑不上：' : 'The phone number is already in use, or it asks for a phone number and refuses yours: '}
              <button type="button" className="xs-link xs-inline-link" onClick={() => go('more')}>
                {zh ? '看看还有什么办法' : 'see other ways'}
              </button>
            </p>
          </div>
          {!phone &&
            plugin('TAPTAP', {
              title: zh ? '不想交给云端，只在这台电脑上用' : 'Rather keep it on this PC only',
              note: zh
                ? '小号的游戏也要装星枢插件，装之前请先退出它。装好后重新打开，进到大厅，这里会自动进入下一步。'
                : 'The alt’s game needs the XingShu plugin too. Quit it, install the plugin, open it again and reach the lobby; this page moves on by itself.',
            })}
        </>
      );
    case 'more':
      return (
        <>
          <div className="xs-hands-ops">
            <Option
              title={zh ? '用自己的另一个手机号' : 'Use another phone number of your own'}
              note={zh ? '如果你本人还有一个没用过的手机号，可以用它来建小号。' : 'If you have a number of your own that is not used yet, create the alt with it.'}
              onClick={() => go('create')}
            />
            <Option title={zh ? '继续排队' : 'Stay in the queue'} note={zh ? '公共观战号有空位时会自动显示，不用反复登录。' : 'Hands show up once a shared account is free; no need to sign in again.'} onClick={() => go('wait')} />
            <Option title={zh ? '换用已有的小号' : 'Use an alt I already have'} note={zh ? '别的渠道的小号也可以，只要和主号不在同一个渠道。' : 'Another edition works too, as long as it is not the one your main is on.'} onClick={() => go('have')} />
          </div>
          <div className="xs-hands-block">
            <strong>{zh ? '在 QQ 里看文字版' : 'Read them in QQ'}</strong>
            <p>{zh
                ? `在星枢的 QQ 群（${QQ_GROUP}）里发“趴手牌”，机器人会用文字回复队友的手牌。第一次用，先发“uid”加上你的游戏 UID${main ? `，也就是“uid${main.playerId}”` : ''}。忙的时候也可能要等。`
                : `Send 趴手牌 in the XingShu QQ group (${QQ_GROUP}) and the bot replies with teammates’ hands as text. The first time, send “uid” followed by your game UID${main ? `: uid${main.playerId}` : ''}. There may be a wait at busy times.`}</p>
            <CopyWords zh={zh} />
          </div>
        </>
      );
    case 'have':
      return (
        <>
          <Choice
            label={zh ? '小号所在的渠道' : 'The alt’s edition'}
            value={place}
            options={places.map((id): [string, string] => [id, platformText(id, zh)])}
            onChange={setPicked}
          />
          {!phone && (
            <>
              <div className="xs-hands-block">
                <strong>{zh ? `打开 ${platformText(place, zh)} 的游戏，登录小号，进到大厅` : `Open the ${platformText(place, zh)} game, sign in to the alt and reach the lobby`}</strong>
                <p>
                  {place === 'TAPTAP' && (zh ? '要从 TapTap 里打开。' : 'Open it from inside TapTap. ')}
                  {zh ? '星枢认出小号后会自动进入下一步。' : 'XingShu moves on by itself once it recognises the alt.'}
                  {!installs.has(place) && (zh ? '那边的游戏也要装星枢插件才认得出来。' : ' That game needs the XingShu plugin too.')}
                </p>
              </div>
              {plugin(place)}
            </>
          )}
          <div className="xs-hands-ops">
            <Option
              title={zh ? '不开游戏，直接登录小号' : 'Sign in to the alt without opening the game'}
              note={zh ? '登录一次，交给星枢云端。点进去先看条约，不会马上登录。' : 'Sign in once and let XingShu host it. You read the agreement first; nothing is signed in yet.'}
              onClick={() => onHost(place, null)}
            />
            <Option title={zh ? '小号在手机渠道' : 'The alt is on a phone edition'} note={zh ? '用手机扫码登录，交给星枢云端。' : 'Scan with your phone to sign in and let XingShu host it.'} onClick={() => onHost('', null)} />
          </div>
        </>
      );
    case 'found': {
      if (!found) return null;
      const same = found.platformId === main?.platformId;
      const way = same || phone ? 'cloud' : use;
      const ways = [
        {
          id: 'cloud' as const,
          title: zh ? '交给星枢云端' : 'Let XingShu host it',
          note: zh
            ? '以后只开主号就行。小号的登录凭证会加密存在星枢服务器，你不用的时候，它也会替别人观战。随时可以撤回。'
            : 'From then on you only open your main. The alt’s sign-in is stored encrypted on the XingShu server, and it also spectates for others while you are not using it. Withdraw at any time.',
          off: false,
        },
        {
          id: 'local' as const,
          title: zh ? '只在这台电脑上用' : 'Use it on this PC only',
          note: phone
            ? zh ? '你只在手机上玩，用不了这一种。' : 'Not possible when you only play on the phone.'
            : same
            ? zh ? '主号和小号在同一个渠道，两个游戏不能同时开着，用不了这一种。' : 'Your main is on the same edition, so both games cannot run at once.'
            : zh
              ? `凭证不交出去，也不给别人用。每次都要把小号的游戏一起开着${found.platformId === 'TAPTAP' ? '，TapTap 版要从 TapTap 里打开' : ''}。`
              : `The sign-in stays with you and nobody else uses it. Keep the alt’s game open each time${found.platformId === 'TAPTAP' ? ', started from inside TapTap' : ''}.`,
          off: same || phone,
        },
      ];
      return (
        <>
          <dl className="xs-hands-who">
            {nick && (
              <div>
                <dt>{zh ? '昵称' : 'Nickname'}</dt>
                <dd>{nick}</dd>
              </div>
            )}
            <div>
              <dt>UID</dt>
              <dd>{found.playerId}</dd>
            </div>
            <div>
              <dt>{zh ? '渠道' : 'Edition'}</dt>
              <dd>{platformText(found.platformId, zh)}</dd>
            </div>
          </dl>
          <fieldset className="xs-hands-ops xs-hands-ways">
            <legend className="xs-sr">{zh ? '怎么用这个小号' : 'How to use this alt'}</legend>
            {ways.map((one) => (
              <label className="xs-hands-op" key={one.id} data-off={one.off || undefined}>
                <input type="radio" name="xs-hands-way" checked={way === one.id} disabled={one.off} onChange={() => setUse(one.id)} />
                <span>
                  <strong>{one.title}</strong>
                  <small>{one.note}</small>
                </span>
              </label>
            ))}
          </fieldset>
          <p className="xs-hands-tell">{zh ? '同一个小号只选一种用法。两种都用时，它在这台电脑上一登录，云端就会停用它一段时间。' : 'Pick one way for each alt. With both, signing in to it here makes the cloud stop using it for a while.'}</p>
          <div className="xs-hands-acts">
            <button type="button" className="xs-btn xs-btn--primary" onClick={() => (way === 'cloud' ? onHost(found.platformId, found) : onLocal(found))}>
              {zh ? '是小号，接上' : 'It is my alt, connect it'}
            </button>
            <button type="button" className="xs-btn xs-btn--quiet" onClick={() => onMain(found)}>
              {zh ? '这是主号，换一个' : 'This is my main; use another'}
            </button>
            <button type="button" className="xs-btn xs-btn--quiet" onClick={() => onSkip(found)}>
              {zh ? '先不接' : 'Not now'}
            </button>
          </div>
        </>
      );
    }
    case 'host':
      return <HostAlt agreement={agreement} main={main} owner={owner} alt={found} platform={hosting} onDone={onHosted} zh={zh} />;
    case 'cloud':
    case 'local':
      return (
        <div className="xs-hands-acts">
          <Link className="xs-btn xs-btn--outline" to="/spectator">
            {zh ? '在星枢观战中管理' : 'Manage on the Spectate page'}
          </Link>
          {kind === 'local' && (
            <button type="button" className="xs-btn xs-btn--quiet" onClick={() => go('choose')}>
              {zh ? '换一个小号' : 'Use another alt'}
            </button>
          )}
        </div>
      );
    case 'free':
    case 'unread':
    case 'wait':
      return (
        <div className="xs-hands-acts">
          <button type="button" className="xs-btn xs-btn--outline" onClick={() => go('choose')}>
            {zh ? '接上自己的小号' : 'Connect my own alt'}
          </button>
        </div>
      );
    default:
      return null;
  }
}
