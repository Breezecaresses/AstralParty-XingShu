import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { QqBotAccessPanel } from '../../../pages/account/QqBotAccessPanel';
import {
  bindingChannel,
  bindPlatformGameAccount,
  bindVerifiedPlatformGameAccount,
  GAME_BIND_PLATFORMS,
  setPrimaryPlatformGameBinding,
  unbindPlatformGameAccount,
  usePlatformAccount,
  type PlatformGameBinding,
} from '../../../shared/platformAccountClient';
import { supportsCnLookup } from '../../../shared/playerProfile';
import { eligibleForQq, qqBotAccess } from '../../../shared/qqBotProtocol';
import { plainRichGameName } from '../../../shared/richGameName';
import { initialOf } from '../Avatar';
import { mainSpot, useHandOver } from '../focus';
import { Field, Result } from '../form/parts';
import { useSaving, type Said } from '../form/useSaving';
import { platformName } from '../mods/platforms';
import { WIDE } from '../mods/Rows';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { useMedia } from '../useMedia';
import { useOnce } from '../useOnce';
import { Head } from './Head';
import { LostBindings, useLostBindings } from './Lost';
import { uidTrouble } from './rules';
import { ScanBlock } from './ScanBlock';
import { toRecord } from './tabs';
import { useCloud } from './useCloud';
import { useScan } from './useScan';

type Channel = NonNullable<ReturnType<typeof bindingChannel>>;

/** 渠道的名字。认不出来的，照服务器给的写。 */
export const channelOf = (binding: Pick<PlatformGameBinding, 'platform' | 'platformLabel'>, zh: boolean) => {
  const channel = bindingChannel(binding.platform);
  return channel ? platformName(channel, zh) : (zh && binding.platformLabel) || binding.platform;
};

/** 结果写在哪儿：清单上面，手动添加的表里，右边的方块下面（带着登录的是哪个账号），或者某个绑定（写它的 id）下面。 */
type Spot = 'top' | 'add' | (string & {});
type Doing = 'bind' | 'verify' | 'primary' | 'unbind';

/** 清单里的一行。 */
const rowOf = (id: string) => document.querySelector<HTMLElement>(`[data-binding="${CSS.escape(id)}"]`);

/** 绑定了哪些游戏账号。右边的大方块用来登录游戏账号：扫码、等手机、登录好了，都在原处翻面。 */
export function Games() {
  const zh = useZh();
  const wide = useMedia(WIDE);
  const [params] = useSearchParams();
  const { gameBindings: bindings } = usePlatformAccount();
  const lost = useLostBindings();
  const cloud = useCloud();
  const scan = useScan();
  const task = useSaving();
  /** 最后一次改的是哪一处、改什么。 */
  const [last, setLast] = useState<{ at: Spot; doing: Doing }>({ at: 'top', doing: 'bind' });
  /** 点了“核验为本人”，等着用哪个账号登录。只记编号：等的时候它可能被解绑、在别处核验好了。 */
  const [wantedId, setWantedId] = useState('');
  const wanted = bindings.find(({ id, verified }) => id === wantedId && !verified) ?? null;
  const [adding, setAdding] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const hand = useHandOver();
  const title = useRef<HTMLHeadingElement>(null);
  const block = useRef<HTMLDivElement>(null);

  /** 同时只能改一处绑定。做成了返回 true。 */
  const act = async (at: Spot, doing: Doing, job: () => Promise<unknown>, done: string) => {
    if (task.busy) return false;
    setLast({ at, doing });
    return (await task.run(job, done)) !== false;
  };
  const said = (at: Spot) => (last.at === at ? task.said : null);
  const doingAt = (at: Spot) => (task.busy && last.at === at ? last.doing : undefined);

  /** 登录着的这个账号是本人的：没绑定的绑上，绑过的核验。 */
  const verify = async (at: Spot, channel?: Channel, old?: PlatformGameBinding) => {
    const { active, still } = cloud;
    if (!active || !still(active) || (old ? old.gameUid !== active.uid : !channel)) return false;
    const { uid } = active;
    return act(at, old ? 'verify' : 'bind', () => bindVerifiedPlatformGameAccount(old
      ? { gameUid: old.gameUid, gameNick: old.gameNick || active.nick || '', platform: old.platform, setPrimary: old.isPrimary }
      : { gameUid: uid, gameNick: active.nick || '', platform: (channel as Channel).id }),
    old ? (zh ? `UID ${uid} 已核验。` : `UID ${uid} verified.`) : zh ? `UID ${uid} 已绑定，并已核验为你的账号。` : `UID ${uid} linked and verified as yours.`);
  };
  /** 做完以后刚按的按钮没有了，焦点留在原来那一处。 */
  const toRow = (id: string) => (done: boolean) => {
    if (done) hand(() => rowOf(id) ?? mainSpot());
  };
  const toTitle = (done: boolean) => {
    if (done) hand(() => title.current);
  };

  // 等着核验的那个账号登录好了，接着核验，不用再点一次。登录的是别的账号，由右边的方块说明。
  useEffect(() => {
    if (!wanted || cloud.active?.uid !== wanted.gameUid || task.busy) return;
    setWantedId('');
    void verify(wanted.id, undefined, wanted);
    // 只看登录的是谁、等的是哪一个、手上有没有别的事。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cloud.active, wanted, task.busy]);

  const prove = (binding: PlatformGameBinding) => {
    if (cloud.active?.uid === binding.gameUid) {
      // 改了主意，原来等着的那个就不等了。
      setWantedId('');
      void verify(binding.id, undefined, binding).then(toRow(binding.id));
      return;
    }
    setWantedId(binding.id);
    block.current?.scrollIntoView({ block: 'nearest' });
    title.current?.focus({ preventScroll: true });
  };

  /** 右边写的结果只说登录着的这个账号，退出、换一个登录以后就不再写。 */
  const here = `scan:${cloud.shown?.uid ?? ''}`;
  const side = (
    <ScanBlock
      cloud={cloud}
      scan={scan}
      bindings={bindings}
      lost={lost}
      doing={Boolean(doingAt(here))}
      busy={task.busy}
      said={said(here)}
      wanted={wanted}
      box={block}
      title={title}
      onGiveUp={() => {
        setWantedId('');
        hand(() => title.current);
      }}
      onBind={(channel) => void verify(here, channel).then(toTitle)}
      onVerify={(binding) => void verify(here, undefined, binding).then(toTitle)}
    />
  );
  return (
    <>
      <div className="xsl-main">
        {lost ? <LostBindings /> : (
          <Head lines={[bindings.length ? (zh ? `绑定了 ${bindings.length} 个游戏账号。` : `${bindings.length} game account${bindings.length === 1 ? '' : 's'} linked.`) : zh ? '还没有绑定游戏账号。' : 'No game account linked yet.']}>
            {!bindings.length && (
              <p className="xsa-lead">{zh ? '绑定以后，可以在“战绩”里查看胜率、常用角色和每天的对局。' : 'Once linked, your win rate, favorite characters and daily matches show up under “Record”.'}</p>
            )}
          </Head>
        )}
        <div className="xsa-told"><Result said={said('top')} /></div>
        {bindings.length > 0 && (
          <ul className="xsa-games">
            {bindings.map((binding) => {
              const { id } = binding;
              const bot = cloud.active?.uid === binding.gameUid && (cloud.channel
                ? cloud.channel.id === bindingChannel(binding.platform)?.id
                : !cloud.active.platform || cloud.active.platform === 'PHONE_CN') ? cloud.active : null;
              return (<Game
                key={id}
                binding={binding}
                to={toRecord(params, id)}
                busy={task.busy}
                doing={doingAt(id)}
                said={said(id)}
                onPrimary={() => void act(id, 'primary', () => setPrimaryPlatformGameBinding(id), zh ? '已设为主账号。' : 'This is now your main account.').then(toRow(id))}
                onProve={supportsCnLookup(binding.platform) || cloud.active?.uid === binding.gameUid ? () => prove(binding) : undefined}
                onUnbind={() => void act(id, 'unbind', () => unbindPlatformGameAccount(id), zh ? `UID ${binding.gameUid} 已解绑。` : `UID ${binding.gameUid} unlinked.`).then((done) => {
                  if (!done) return;
                  // 这一行没有了，结果写到最上面。
                  setLast({ at: 'top', doing: 'unbind' });
                  hand(mainSpot);
                })}
              >
                {/* 服务器还没有开放关联、也没有授权可看的，不放一条“暂未开放”在这里。 */}
                {eligibleForQq(binding) && (qqBotAccess(binding) || binding.qqUnlinkPending || typeof bot?.qqAuthorized === 'boolean') && (
                  <QqBotAccessPanel key={JSON.stringify([id, binding.gameUid, binding.platform])} binding={binding} isZh={zh} botAccount={bot} />
                )}
              </Game>);
            })}
          </ul>
        )}
        {!wide && side}
        {adding ? (
          <AddByUid
            busy={task.busy}
            doing={Boolean(doingAt('add'))}
            said={said('add')}
            onAdd={(job, done) => act('add', 'bind', job, done)}
            onDone={() => {
              setAdding(false);
              hand(() => opener.current);
            }}
            onCancel={() => {
              setAdding(false);
              if (!task.busy) task.setSaid(null);
              hand(() => opener.current);
            }}
          />
        ) : (
          <button
            ref={opener}
            type="button"
            className="xs-btn xs-btn--outline xsa-add"
            onClick={() => {
              if (last.at === 'add' && !task.busy) task.setSaid(null);
              setAdding(true);
            }}
          >
            {zh ? '用 UID 手动添加' : 'Add by UID'}
          </button>
        )}
        {/* 加好以后表就收起来了，结果写在按钮下面。 */}
        <div className="xsa-told"><Result said={adding ? null : said('add')} /></div>
      </div>
      {wide && <aside className="xsl-side" aria-label={zh ? '登录游戏账号' : 'Game account sign-in'}>{side}</aside>}
    </>
  );
}

/** 一个绑定。整行点进它的战绩，下面是能对它做的事。 */
function Game({ binding, to, busy, doing, said, onPrimary, onProve, onUnbind, children }: {
  binding: PlatformGameBinding;
  to: string;
  /** 哪里正在改绑定，这里就先不能点。 */
  busy: boolean;
  /** 正在改的是这一个，改什么。 */
  doing?: Doing;
  said: Said | null;
  onPrimary: () => void;
  onProve?: () => void;
  onUnbind: () => void;
  children: ReactNode;
}) {
  const zh = useZh();
  const id = useId();
  const { gameUid, isPrimary, verified } = binding;
  const name = plainRichGameName(binding.gameNick, gameUid);
  const primary = useOnce(onPrimary);
  const prove = useOnce(() => onProve?.());
  /** 三个按钮在每一行都一样，说清楚是哪一个账号的。 */
  const shared = { type: 'button' as const, className: 'xs-btn xs-btn--quiet', 'aria-disabled': busy || undefined, 'aria-describedby': id };
  return (
    <li>
      <Link className="xsa-game" data-binding={binding.id} to={{ search: to }}>
        <span className="xsa-face xs-serif" aria-hidden="true">{initialOf(name)}</span>
        <strong id={id} title={name}>{name}</strong>
        <small><span>{channelOf(binding, zh)}</span> <span>UID {gameUid}</span></small>
        <span className="xsa-tags">
          {isPrimary && <em className="xs-tag xs-tag--plain">{zh ? '主账号' : 'Main'}</em>}
          {verified ? <em className="xs-tag xs-tag--plain">{zh ? '已核验' : 'Verified'}</em>
            : supportsCnLookup(binding.platform) ? <em className="xs-tag">{zh ? '未核验' : 'Not verified'}</em>
              : <em className="xs-tag xs-tag--plain">{zh ? '暂不支持查询' : 'Not supported yet'}</em>}
        </span>
        <span className="xsa-go">{zh ? '查看战绩' : 'View record'}</span>
      </Link>
      <div className="xsw-acts">
        {!isPrimary && <button {...shared} aria-busy={doing === 'primary' || undefined} {...primary}>{doing === 'primary' ? (zh ? '正在设为主账号…' : 'Setting as main…') : zh ? '设为主账号' : 'Set as main'}</button>}
        {!verified && onProve && <button {...shared} aria-busy={doing === 'verify' || undefined} {...prove}>{doing === 'verify' ? (zh ? '正在核验…' : 'Verifying…') : zh ? '核验为本人' : 'Verify'}</button>}
        <TwoStep className={shared.className} label={doing === 'unbind' ? (zh ? '正在解绑…' : 'Unlinking…') : zh ? '解绑' : 'Unlink'} sure={zh ? '确定解绑？' : 'Unlink it?'} busy={busy} describedby={id} onSure={onUnbind} />
      </div>
      <div className="xsa-told"><Result said={said} /></div>
      {children}
    </li>
  );
}

/** 不方便扫码的，只填 UID。没有核验过，只能看公开的那几局。 */
function AddByUid({ busy, doing, said, onAdd, onDone, onCancel }: {
  busy: boolean;
  doing: boolean;
  said: Said | null;
  onAdd: (job: () => Promise<unknown>, done: string) => Promise<boolean>;
  onDone: () => void;
  onCancel: () => void;
}) {
  const zh = useZh();
  const [platform, setPlatform] = useState<string>(GAME_BIND_PLATFORMS[0].id);
  const [uid, setUid] = useState('');
  const [nick, setNick] = useState('');
  const [tried, setTried] = useState(false);
  const first = useRef<HTMLSelectElement>(null);
  const box = useRef<HTMLInputElement>(null);
  useEffect(() => first.current?.focus(), []);
  const trouble = tried ? uidTrouble(uid, zh) : '';
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    setTried(true);
    if (uidTrouble(uid, zh)) {
      box.current?.focus();
      return;
    }
    const gameUid = uid.trim();
    if (await onAdd(() => bindPlatformGameAccount({ gameUid, gameNick: nick.trim(), platform }), zh ? `UID ${gameUid} 已绑定。` : `UID ${gameUid} linked.`)) onDone();
  };
  return (
    <section className="xsa-part">
      <h2 className="xs-serif">{zh ? '用 UID 手动添加' : 'Add by UID'}</h2>
      <p className="xsf-fine">{zh ? '手动添加的账号没有核验过，只能查看近期的公开战绩。' : 'An account added this way is not verified, so only recent public matches are available.'}</p>
      <form className="xsf-form" noValidate onSubmit={(event) => void submit(event)}>
        <div className="xsw-pair">
          <Field label={zh ? '所在渠道' : 'Platform'} hint={supportsCnLookup(platform) ? undefined : zh ? '这个渠道暂不支持查询战绩。' : 'Match records are not available for this platform yet.'}>
            {(control) => (
              <select {...control} ref={first} className="xs-select" value={platform} onChange={(event) => setPlatform(event.target.value)}>
                {GAME_BIND_PLATFORMS.map((one) => <option key={one.id} value={one.id}>{platformName(one, zh)}</option>)}
              </select>
            )}
          </Field>
          <Field label={zh ? '游戏内 UID' : 'In-game UID'} trouble={trouble} hint={zh ? '游戏内显示的一串纯数字，例如 10086421。' : 'The digits shown in the game, such as 10086421.'}>
            {(control) => <input {...control} ref={box} className="xs-input" inputMode="numeric" autoComplete="off" value={uid} onChange={(event) => setUid(event.target.value)} />}
          </Field>
        </div>
        <Field label={zh ? '备注（选填）' : 'Note (optional)'} hint={zh ? '便于自己辨认即可。留空时自动查询游戏昵称。' : 'Anything that helps you recognize it. Leave it empty to look up the in-game name.'}>
          {(control) => <input {...control} className="xs-input" maxLength={40} autoComplete="off" value={nick} onChange={(event) => setNick(event.target.value)} />}
        </Field>
        <div className="xsf-save">
          <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} aria-busy={doing || undefined}>
            {doing ? (zh ? '正在绑定…' : 'Linking…') : zh ? '绑定这个账号' : 'Link this account'}
          </button>
          <button type="button" className="xs-btn xs-btn--quiet" onClick={onCancel}>{zh ? '取消' : 'Cancel'}</button>
          <Result said={said} />
        </div>
      </form>
    </section>
  );
}
