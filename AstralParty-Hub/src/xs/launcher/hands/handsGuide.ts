import type { AutoFollowFailureReason } from '../../../services/autoFollowStateMachine.ts';
import type { CloudHandState } from '../account/useCloudLogin.ts';
import { platformText } from '../tools/spectator/words.ts';

/**
 * “看到队友的手牌”这一页走到哪一步、每一步说什么。只算不画，也不碰后端，界面在 HandsGuidePage。
 *
 * 四步：启用手牌监视、登录游戏账号、准备观战号、开一局确认。前面的没做完，就停在那一步；
 * 已经看到牌了，前面的不管记着什么都算过。
 * 后端新加的那几项（detail、source……）旧版本不给，都要当作可能没有。
 */

export type StepId = 'mod' | 'login' | 'alt' | 'match';
export const STEPS: StepId[] = ['mod', 'login', 'alt', 'match'];

export type ModKind = 'reading' | 'global' | 'folder' | 'blocked' | 'paused' | 'old-plugin' | 'off' | 'phone' | 'done';
export type LoginKind = 'reading' | 'unreadable' | 'out' | 'expired' | 'mismatch' | 'record' | 'done';
export type AltKind = 'reading' | 'busy' | 'choose' | 'create' | 'more' | 'have' | 'found' | 'host' | 'cloud' | 'local' | 'free' | 'unread' | 'wait';
export type MatchKind =
  | 'seen' | 'phone' | 'closed' | 'unlinked' | 'main-closed' | 'lobby' | 'versus' | 'old-plugin' | 'reading-match' | 'open'
  | 'alt-playing' | 'alt-closed' | 'alt-lobby' | 'alt-other' | 'alt-elsewhere' | 'alt-refused' | 'alt-lost' | 'alt-joining'
  | 'queue' | 'queue-own' | 'joining' | 'cards' | 'unsupported' | 'retrying' | 'stopped';

export interface StepView<Kind extends string = string> {
  kind: Kind;
  title: string;
  lines: string[];
  /** 可能的原因或办法，一条一行。 */
  list?: string[];
}

export interface Guide {
  /** 停在哪一步。 */
  at: StepId;
  steps: Array<{ id: StepId; name: string; state: 'done' | 'now' | 'todo' }>;
  /** 停着的那一步还在读，先不要下结论。 */
  reading: boolean;
  mod: StepView<ModKind>;
  login: StepView<LoginKind>;
  alt: StepView<AltKind>;
  match: StepView<MatchKind>;
}

export interface Account {
  playerId: number;
  platformId: string;
}

/** 看到过牌：这一局用的是谁的号。null 是不知道（旧的后端不说）。 */
export interface Seen {
  own: boolean | null;
  source: 'cloud' | 'local' | null;
  roomId: number | null;
}

/** 在“准备观战号”这一步里点到了哪里。空的就按现在的情况来。 */
export type AltRoute = '' | 'choose' | 'create' | 'more' | 'have' | 'host' | 'wait';

export interface GuideInput {
  hands: CloudHandState | null;
  /** 玩家说只在手机上玩：电脑上不装插件也不启用模组，这里只管登录和小号。 */
  phone: boolean;
  mod: {
    ready: boolean;
    enabled: boolean;
    /** 当前的游戏版本用不了它时的说明，能用就是空的。 */
    paused: string;
    /** 装着的星枢插件太旧，还不认识它。 */
    needsUpdate: boolean;
  };
  game: {
    /** 还在找游戏、检查插件。 */
    reading: boolean;
    channel: string;
    picked: boolean;
    running: boolean;
    /** 插件装不上的原因和办法。 */
    issue: { title: string; note: string } | null;
    /** 星枢插件有新版本。 */
    updatable: boolean;
  };
  login: { state: 'reading' | 'unreadable' | 'out' | 'expired' | 'in'; uid: string; nick: string };
  main: Account | null;
  alt: Account | null;
  /** 这台电脑上连着、认出了账号的游戏。 */
  running: Account[];
  /** 连着、但还没认出账号的游戏有几个。 */
  pending: number;
  /** 选了用自己的小号在这台电脑上观战。 */
  ownAlt: boolean;
  pool: { state: 'reading' | 'failed' | 'ready'; idle: number; hosted: Array<{ uid: string; nick: string; usable: boolean }> };
  follow: { failed: boolean; reason: AutoFollowFailureReason | null };
  route: AltRoute;
  /** 玩家说了“这是我的小号”的那个号，不再猜。 */
  claimed: number | null;
  /** 玩家说了“这是主号”的那些号，不再当小号。 */
  ignored: number[];
  /** 玩家说了“先不接”的那些号。还当它是小号，只是不再问。 */
  skipped: number[];
  /** 这次打开以后已经问过“满了怎么办”。空位来来去去，选之前不换掉。 */
  full: boolean;
  seen: Seen | null;
}

const PC = ['STEAM_CN', 'TAPTAP', 'BILIBILI', 'WEGAME'];
/** 有星枢插件的几个渠道，小号可以在这里面选。 */
export const ALT_PLATFORMS = ['TAPTAP', 'STEAM_CN', 'BILIBILI', 'WEGAME'];

/** 现在看得到牌吗。旧的后端只说转发了没有。 */
export function seenHands(hands: CloudHandState | null): Seen | null {
  if (!hands) return null;
  const source = hands.source ?? null;
  if (!source && hands.status !== 'forwarded') return null;
  return {
    source,
    own: source === 'local' ? true : hands.observer ? hands.observer.own : null,
    roomId: hands.activeGame?.roomId ?? null,
  };
}

const isBusy = (hands: CloudHandState | null) => hands?.detail === 'busy' || hands?.status === 'busy';
const wrongAccount = (hands: CloudHandState | null) => hands?.detail === 'identity_mismatch' || hands?.status === 'identity_mismatch';

/** 主号。只在手机上玩时，就是登录的那个号，电脑上的记录不算。 */
export function mainOf({ phone, login, main }: GuideInput): Account | null {
  if (!phone) return main;
  const playerId = Number(login.uid);
  return login.state === 'in' && playerId > 0 ? { playerId, platformId: 'PHONE' } : null;
}

/** 牌真的看得见才算：送到了游戏里，但模组没启用，局内什么也不画。 */
function visible({ phone, seen, mod, game, hands }: GuideInput): Seen | null {
  if (phone || !seen) return null;
  const elsewhere = hands?.activeGame?.platformId && hands.activeGame.platformId !== game.channel;
  return mod.ready && !mod.enabled && !elsewhere ? null : seen;
}

function isAlt(input: GuideInput, uid: string | number | null | undefined): boolean {
  if (!uid) return false;
  return String(input.alt?.playerId ?? '') === String(uid) || input.pool.hosted.some((one) => one.uid === String(uid));
}

/**
 * 连着的游戏里，哪个是还没接上的小号。
 * 主号和小号在不同的渠道，所以和主号同渠道的另一个账号多半是换了号，不当成小号。正在打合作局的也不是。
 */
export function foundAlt(input: GuideInput, skipped: number[] = input.skipped): Account | null {
  const { claimed, login, hands } = input;
  const main = mainOf(input);
  if (claimed) return input.running.find((game) => game.playerId === claimed) ?? (input.alt?.playerId === claimed ? input.alt : null);
  if (login.state !== 'in' || !main) return null;
  const playing = hands?.inPveMatch ? hands.activeGame?.playerId : null;
  return (
    input.running.find(
      (game) =>
        game.playerId !== main.playerId &&
        String(game.playerId) !== login.uid &&
        game.platformId !== main.platformId &&
        PC.includes(game.platformId) &&
        game.playerId !== playing &&
        !input.ignored.includes(game.playerId) &&
        !skipped.includes(game.playerId) &&
        !isAlt(input, game.playerId),
    ) ?? null
  );
}

/** 游戏里登录的不是星枢登录的那个号。开着的是自己的小号，本来就不同，不算。 */
function mismatched(input: GuideInput): string {
  const { hands, login } = input;
  const other = hands?.activeGame?.playerId;
  if (input.phone || login.state !== 'in' || !other || String(other) === login.uid || !(wrongAccount(hands) || hands?.accountMismatch)) return '';
  if (isAlt(input, other) || foundAlt(input, [])?.playerId === other) return '';
  return String(other);
}

/**
 * 登录以后要记成主账号的那个号。已经记了别的号时返回 null，由玩家自己选。
 * 渠道以正在运行的游戏为准；登录时用的渠道不是电脑上的，就用别的线索。主号和小号不会在同一个渠道。
 * asked 是玩家自己点的，不再替他把关；自动记的要等后端也认出登录的是谁，才知道游戏里是不是同一个号。
 */
export function mainToRecord(input: GuideInput, guesses: Array<string | null | undefined>, asked = false): Account | null {
  const uid = Number(input.login.uid);
  if (input.phone || input.login.state !== 'in' || !Number.isSafeInteger(uid) || uid <= 0) return null;
  const live = input.running.find((game) => game.playerId === uid && PC.includes(game.platformId))?.platformId;
  if (!asked) {
    if (input.main) return input.main.playerId === uid && live && live !== input.main.platformId ? { playerId: uid, platformId: live } : null;
    if (String(input.hands?.loggedInUid ?? '') !== input.login.uid || input.pool.state === 'reading' || isAlt(input, uid) || mismatched(input)) return null;
  }
  const free = PC.filter((id) => asked || id !== input.alt?.platformId);
  return { playerId: uid, platformId: live ?? guesses.find((id): id is string => Boolean(id && free.includes(id))) ?? free[0] };
}

function modView({ hands, mod, game, phone, seen }: GuideInput, zh: boolean): StepView<ModKind> {
  if (phone) {
    return {
      kind: 'phone',
      title: zh ? '只在手机上玩，电脑上不用设置' : 'Phone only: nothing to set up on this PC',
      lines: [zh ? '“手牌监视”要在手机上的星枢里启用。这里只用来登录和接上小号。' : 'Turn on Hand Monitor in XingShu on the phone. This page is only for signing in and connecting an alt.'],
    };
  }
  const linked = (hands?.connectedGames ?? 0) > 0;
  if (game.channel === 'STEAM_GLOBAL' && !linked) {
    return {
      kind: 'global',
      title: zh ? 'Steam 国际服暂不支持' : 'Steam Global is not supported yet',
      lines: [
        zh
          ? '星枢插件暂不支持 Steam 国际服，所以看不到队友的手牌。如果选错了渠道，可以重新选择。'
          : 'The XingShu plugin does not support Steam Global yet, so teammates’ hands cannot be shown. If this is the wrong edition, pick another one.',
      ],
    };
  }
  if (!game.picked && !game.reading) {
    return {
      kind: 'folder',
      title: zh ? '先选择游戏位置' : 'Pick the game folder first',
      lines: [zh ? '星枢要知道游戏装在哪里，才能启用“手牌监视”。' : 'XingShu needs to know where the game is installed to turn on Hand Monitor.'],
    };
  }
  if (!mod.ready || (game.reading && !linked)) return { kind: 'reading', title: zh ? '正在检查…' : 'Checking…', lines: [] };
  // 游戏连得上，说明插件在起作用，不再说它装不上。
  if (game.issue && !linked) return { kind: 'blocked', title: game.issue.title, lines: [game.issue.note] };
  if (mod.paused) return { kind: 'paused', title: zh ? '“手牌监视”暂停使用' : 'Hand Monitor is on hold', lines: [mod.paused] };
  if (!mod.enabled) {
    return {
      kind: 'off',
      title: zh ? '启用“手牌监视”' : 'Turn on Hand Monitor',
      lines: [
        ...(seen ? [zh ? '队友的牌已经送到游戏里，启用这个模组后才看得到。' : 'Teammates’ cards already reach the game. This mod has to be on to show them.'] : []),
        zh ? '队友的手牌由这个模组显示。启用后，下次启动游戏时生效。' : 'This mod shows teammates’ hands. It takes effect the next time the game starts.',
        ...(game.running ? [zh ? '游戏正在运行，退出游戏后才能启用。' : 'The game is running. Quit it to turn this on.'] : []),
      ],
    };
  }
  if (mod.needsUpdate) {
    return {
      kind: 'old-plugin',
      title: zh ? '更新星枢插件' : 'Update the XingShu plugin',
      lines: [
        zh ? '装着的星枢插件版本太旧，更新后“手牌监视”才会生效。' : 'The installed plugin is too old for Hand Monitor. Update it first.',
        ...(game.running ? [zh ? '游戏正在运行，退出游戏后才能更新。' : 'The game is running. Quit it to update.'] : []),
      ],
    };
  }
  return {
    kind: 'done',
    title: zh ? '“手牌监视”已启用' : 'Hand Monitor is on',
    lines: [zh ? '进入合作局后，点击左侧玩家栏的卡背，就能展开队友的手牌。' : 'In a co-op match, click the card backs in the player column on the left to open teammates’ hands.'],
  };
}

function loginView(input: GuideInput, zh: boolean): StepView<LoginKind> {
  const { login, alt, phone } = input;
  const main = mainOf(input);
  const say = login.nick ? (zh ? `${login.nick}（UID ${login.uid}）` : `${login.nick} (UID ${login.uid})`) : `UID ${login.uid}`;
  switch (login.state) {
    case 'reading':
      return { kind: 'reading', title: zh ? '正在读取登录状态…' : 'Reading the sign-in…', lines: [] };
    case 'unreadable':
      return {
        kind: 'unreadable',
        title: zh ? '暂时读不到登录状态' : 'The sign-in cannot be read right now',
        lines: [zh ? '请检查网络后重试。如果要换一个账号，可前往“游戏账号”清除这次登录。' : 'Check your network and try again. To use another account, clear this sign-in on the Game accounts page.'],
      };
    case 'out':
      return {
        kind: 'out',
        title: zh ? '登录你的游戏账号' : 'Sign in to your game account',
        lines: [zh ? '星枢要确认是你本人的对局，才能把队友的手牌送过来。请登录平时打对局的那个号，不是右上角的星枢账号。' : 'XingShu has to confirm the match is yours before it can bring teammates’ hands over. Use the game account you play on, not the XingShu account at the top right.'],
      };
    case 'expired':
      return {
        kind: 'expired',
        title: zh ? '登录过期了' : 'The sign-in expired',
        lines: [zh ? '上次的登录已经失效，重新登录后，合作局里会再次显示队友的手牌。' : 'The last sign-in is no longer valid. Sign in again and teammates’ hands come back in co-op.'],
      };
  }
  const other = mismatched(input);
  if (other) {
    return {
      kind: 'mismatch',
      title: zh ? '登录的不是正在玩的这个号' : 'The signed-in account is not the one being played',
      lines: [
        zh
          ? `正在运行的游戏是 UID ${other}，星枢登录的是 ${say}。看队友的手牌，要登录正在打对局的那个号。`
          : `The running game is UID ${other}, but XingShu is signed in to ${say}. To see teammates’ hands, sign in to the account that plays the match.`,
      ],
    };
  }
  if (phone) {
    return {
      kind: 'done',
      title: zh ? '已登录游戏账号' : 'Signed in',
      lines: [say, zh ? '请确认这是手机上玩的那个号。不是的话，换一个账号重新登录。' : 'Make sure this is the account you play on the phone. If not, sign in to that one instead.'],
    };
  }
  if ((alt && String(alt.playerId) === login.uid) || (!main && isAlt(input, login.uid))) {
    return {
      kind: 'record',
      title: zh ? '登录的是你记录的小号' : 'This is the account recorded as your alt',
      lines: [
        zh
          ? `${say} 是你的小号。看队友的手牌，要登录打对局的主号。`
          : `${say} is your alt. To see teammates’ hands, sign in to the main account that plays the match.`,
      ],
    };
  }
  if (main && String(main.playerId) !== login.uid) {
    return {
      kind: 'record',
      title: zh ? '哪一个是你的主账号？' : 'Which one is your main account?',
      lines: [
        zh
          ? `这台电脑记录的主账号是 UID ${main.playerId}（${platformText(main.platformId, zh)}），刚登录的是 ${say}。请选择平时打对局的那个。`
          : `The main account recorded on this PC is UID ${main.playerId} (${platformText(main.platformId, zh)}), but you signed in to ${say}. Choose the one you play on.`,
      ],
    };
  }
  return {
    kind: 'done',
    title: zh ? '已登录游戏账号' : 'Signed in',
    lines: [
      say,
      ...(main ? [zh ? `已记为主账号（${platformText(main.platformId, zh)}）。接上小号时，会跟着这个号进房间。` : `Recorded as your main account (${platformText(main.platformId, zh)}). An alt follows this account into rooms.`] : []),
    ],
  };
}

/** 没有自己的小号可用，公共观战号又排不上。 */
export function poolFull(input: GuideInput): boolean {
  if (input.pool.hosted.some((one) => one.usable) || (!input.phone && input.ownAlt && input.alt)) return false;
  // 这一局已经有结果时以它为准：最后一个空位可能正好分给了自己。
  const told = input.phone ? null : input.hands?.detail;
  if (isBusy(input.hands)) return true;
  if (told && told !== 'idle') return false;
  return input.full || (input.pool.state === 'ready' && input.pool.idle <= 0);
}

function altView(input: GuideInput, zh: boolean): StepView<AltKind> {
  const { route, pool, alt } = input;
  const ownAlt = input.ownAlt && !input.phone;
  const watchOnly = zh ? '队友的牌只有观战的人看得到，所以要有一个号进房间观战。用自己的小号，就不用和别人排队。' : 'Only spectators can see teammates’ cards, so an account has to spectate the room. With your own alt you do not have to queue with others.';
  if (route === 'host') {
    return {
      kind: 'host',
      title: zh ? '交给星枢云端' : 'Hand the alt to XingShu',
      lines: [zh ? '请先看完条约，再登录小号。登录后会让你核对是哪个号，确认了才算托管。' : 'Read the agreement, then sign in to the alt. You check which account it is before anything is hosted.'],
    };
  }
  const found = foundAlt(input) ?? (route === 'have' && alt && !input.ignored.includes(alt.playerId) && !pool.hosted.some((one) => one.uid === String(alt.playerId)) && !ownAlt ? alt : null);
  // 是不是已经托管了的那个号，要先读到名单才知道。
  if (found && pool.state !== 'reading') {
    const where = platformText(found.platformId, zh);
    return {
      kind: 'found',
      title: zh ? `找到了一个 ${where} 账号` : `Found a ${where} account`,
      lines: [
        zh
          ? `请确认这是小号，不是主号，再选择怎么用它。你登录的主号是 UID ${input.login.uid}，下面这个是另一个号。`
          : `Make sure this is an alt, not your main, then choose how to use it. Your main is UID ${input.login.uid}; this is another account.`,
      ],
    };
  }
  switch (route) {
    case 'create':
      return { kind: 'create', title: zh ? '用 TapTap 建一个小号' : 'Create an alt with TapTap', lines: [] };
    case 'more':
      return { kind: 'more', title: zh ? '还有什么办法' : 'Other ways', lines: [] };
    case 'have':
      return {
        kind: 'have',
        title: zh ? '小号在哪个渠道？' : 'Which edition is the alt on?',
        lines: [zh ? '小号要和主号在不同的渠道，两个游戏才能同时开着。' : 'The alt has to be on a different edition from your main, so both games can run at once.'],
      };
  }
  const own = pool.hosted.find((one) => one.usable);
  if (own && !route) {
    return {
      kind: 'cloud',
      title: zh ? '小号已交给星枢云端' : 'Your alt is hosted by XingShu',
      lines: [
        zh ? `${own.nick || '小号'}（UID ${own.uid}）。条约写明，你的主号开局时优先用它。` : `${own.nick || 'Alt'} (UID ${own.uid}). The agreement gives your main priority on it.`,
        zh ? '请先退出小号的游戏，以后只开主号就行。刚登录过的小号，大约 30 分钟后云端才会用它。' : 'Quit the alt’s game first; from then on you only open your main. After a sign-in on the alt, the cloud waits about 30 minutes before using it.',
        zh ? '自己要登录这个小号之前，先在“星枢观战”里让云端退让，也可以随时撤回托管。' : 'Before signing in to it yourself, ask the cloud to step aside on the Spectate page. You can also withdraw it at any time.',
      ],
    };
  }
  if (ownAlt && alt && !route) {
    return {
      kind: 'local',
      title: zh ? '用这台电脑上的小号观战' : 'Your alt on this PC does the spectating',
      lines: [
        zh ? `小号 UID ${alt.playerId}（${platformText(alt.platformId, zh)}）。每次都要把小号的游戏一起开着，停在大厅里，它会自己进你的房间。` : `Alt UID ${alt.playerId} (${platformText(alt.platformId, zh)}). Keep its game open in the lobby each time, and it joins your room by itself.`,
        ...(alt.platformId === 'TAPTAP' ? [zh ? 'TapTap 版要从 TapTap 里打开。' : 'Open the TapTap edition from inside TapTap.'] : []),
      ],
    };
  }
  if (route === 'choose') return { kind: 'choose', title: zh ? '准备自己的小号' : 'Get your own alt ready', lines: [watchOnly] };
  if (route === 'wait') {
    return {
      kind: 'wait',
      title: zh ? '继续用公共观战号' : 'Using the shared spectator accounts',
      lines: [zh ? '有空位时会自动显示，不用反复登录。想改用自己的小号，随时可以回到这一步。' : 'Hands show up once one is free; no need to sign in again. You can come back here to use your own alt at any time.'],
    };
  }
  if (poolFull(input)) {
    const down = pool.hosted.length > 0;
    return {
      kind: 'busy',
      title: zh ? '公共观战号都有人在用' : 'Every shared spectator account is in use',
      lines: [watchOnly, ...(down ? [zh ? '你托管的小号现在用不了，可前往“星枢观战”查看它的状态。' : 'Your hosted alt cannot be used right now. See its status on the Spectate page.'] : [])],
    };
  }
  if (pool.state === 'reading') return { kind: 'reading', title: zh ? '正在查看有没有空的观战号…' : 'Looking for a free spectator account…', lines: [] };
  if (pool.state === 'failed') {
    return {
      kind: 'unread',
      title: zh ? '暂时没查到公共观战号有没有空位' : 'Could not check for a free spectator account',
      lines: [zh ? '不影响使用，可以直接开一局试试。想以后不排队，可以接上自己的小号。' : 'You can still start a match and try. To skip the queue later on, connect your own alt.'],
    };
  }
  return {
    kind: 'free',
    title: zh ? '公共观战号有空位，不用准备' : 'A shared spectator account is free',
    lines: [zh ? '队友的牌由公共观战号进房间看。人多的时候可能要排队，想以后不排队，可以接上自己的小号。' : 'A shared account spectates your room to see teammates’ cards. There may be a queue at busy times. To skip it later on, connect your own alt.'],
  };
}

function matchView(input: GuideInput, zh: boolean): StepView<MatchKind> {
  const { hands, game, alt } = input;
  const seen = visible(input);
  if (input.phone) {
    const own = input.pool.hosted.some((one) => one.usable);
    return {
      kind: 'phone',
      title: zh ? '回到手机，开一局合作模式' : 'Back to the phone: start a co-op match',
      lines: [
        zh ? '进入对局后等几秒，点一下队友头像旁边的卡背，牌就会展开。' : 'Wait a few seconds after the match starts, then tap the card backs beside a teammate’s portrait.',
        ...(own ? [zh ? '小号已经交给星枢云端，电脑可以关掉。' : 'XingShu hosts your alt, so this PC can be turned off.'] : []),
      ],
    };
  }
  if (seen) {
    const who = seen.own
      ? zh ? '这一局用的是你自己的小号。' : 'Your own alt was used for this match.'
      : seen.own === false
        ? zh ? '这一局用的是公共观战号。' : 'A shared spectator account was used for this match.'
        : '';
    return {
      kind: 'seen',
      title: zh ? '队友的牌都送到了' : 'Teammates’ cards are in',
      lines: [
        zh ? '回到游戏，点一下队友头像旁边的卡背，牌就会展开。' : 'Back in the game, click the card backs beside a teammate’s portrait to open them.',
        `${who}${zh ? '以后开合作局会自动送来，不用再来这一页。' : `${who ? ' ' : ''}They arrive by themselves in co-op from now on. You do not need this page again.`}`,
        zh ? '想每局自动展开，可以在游戏里的星枢设置中打开“手牌监视”的“开局自动展开一次”。' : 'To open them without clicking, turn on automatic opening for Hand Monitor in the in-game XingShu settings.',
        ...(seen.own === false ? [zh ? '人多的时候可能要排队。想以后不排队，可以接上自己的小号。' : 'There may be a queue at busy times. To skip it, connect your own alt.'] : []),
        ...(seen.source === 'local' ? [zh ? '每次都要把小号的游戏一起开着。' : 'Keep the alt’s game open each time.'] : []),
      ],
    };
  }
  const ownAlt = input.ownAlt && alt !== null;
  const beside = hands?.localAlt ?? null;
  const altName = alt ? platformText(alt.platformId, zh) : '';
  const roomRule = zh ? '如果等了一两分钟还没有，可以先打完这一局，下一局再看。' : 'If nothing shows after a minute or two, finish this match and check again in the next one.';
  const update = input.game.updatable
    ? [zh ? '星枢插件有新版本。如果一直没有显示，请退出游戏，更新后再试。' : 'The XingShu plugin has an update. If nothing shows up, quit the game, update it and try again.']
    : [];
  const inMatch = Boolean(hands?.inPveMatch || hands?.detail);
  const altClosed: StepView<MatchKind> = {
    kind: 'alt-closed',
    title: zh ? '小号的游戏还没有打开' : 'The alt’s game is not open',
    lines: [
      alt?.platformId === 'TAPTAP'
        ? zh ? '请从 TapTap 里打开《吉星派对》，登录小号，停在大厅里。它会自己进你的房间。' : 'Open Astral Party from inside TapTap, sign in to the alt and leave it in the lobby. It joins your room by itself.'
        : zh ? `请打开 ${altName} 的游戏，登录小号，停在大厅里。它会自己进你的房间。` : `Open the ${altName} game, sign in to the alt and leave it in the lobby. It joins your room by itself.`,
      zh ? '已经开着却没有认出来时，请确认这个渠道也装了星枢插件。' : 'If it is open but not recognised, check that this edition has the XingShu plugin too.',
    ],
  };
  /** 小号的游戏开着，只是还没进大厅，或者登的是另一个号。 */
  const stranger = alt && input.running.find((one) => one.platformId === alt.platformId && one.playerId !== alt.playerId && String(one.playerId) !== input.login.uid);
  const altAway: StepView<MatchKind> | null = stranger
    ? {
        kind: 'alt-other',
        title: zh ? '小号的游戏里登的是另一个号' : 'Another account is signed in on the alt’s game',
        lines: [
          zh
            ? `现在登录的是 UID ${stranger.playerId}，记录的小号是 UID ${alt.playerId}。请在那边的游戏里换成小号。`
            : `It is UID ${stranger.playerId}, but the recorded alt is UID ${alt.playerId}. Switch to the alt in that game.`,
        ],
      }
    : input.pending
      ? {
          kind: 'alt-lobby',
          title: zh ? '小号还没有进到大厅' : 'The alt is not in the lobby yet',
          lines: [zh ? '请在小号的游戏里完成登录，进到大厅。星枢认出后，它会自己进你的房间。' : 'Finish signing in on the alt and reach the lobby. Once recognised, it joins your room by itself.'],
        }
      : null;

  const player = hands?.activeGame?.playerId;
  const altPlays = Boolean(player && isAlt(input, player) && String(player) !== input.login.uid);
  const mine = `UID ${input.login.uid}${input.main && String(input.main.playerId) === input.login.uid ? (zh ? `（${platformText(input.main.platformId, zh)}）` : ` (${platformText(input.main.platformId, zh)})`) : ''}`;
  const theirs = `UID ${player}${hands?.activeGame?.platformId ? (zh ? `（${platformText(hands.activeGame.platformId, zh)}）` : ` (${platformText(hands.activeGame.platformId, zh)})`) : ''}`;
  if (inMatch && altPlays) {
    return {
      kind: 'alt-playing',
      title: zh ? '正在打对局的是你记录的小号' : 'The account playing is recorded as your alt',
      lines: [
        zh ? `正在玩的是 ${theirs}，星枢登录的是 ${mine}。要两边是同一个号，才看得到队友的手牌。` : `You are playing on ${theirs}, but XingShu is signed in to ${mine}. Teammates’ hands only show when both are the same account.`,
      ],
    };
  }

  if (!inMatch) {
    if (!hands || !(hands.connectedGames ?? 0)) {
      return game.running
        ? {
            kind: 'unlinked',
            title: zh ? '游戏开着，还没有连上星枢' : 'The game is open but not connected',
            lines: [zh ? '刚启动时要等一会儿。一直连不上时，请退出游戏，再从星枢启动一次，让星枢插件载入。' : 'Give it a moment after starting. If it never connects, quit the game and launch it from XingShu so the plugin loads.'],
          }
        : {
            kind: 'closed',
            title: zh ? '启动游戏，开一局合作模式' : 'Start the game and play a co-op match',
            lines: [...(alt && input.login.uid ? [zh ? `请用主号 ${mine} 来打。` : `Play on your main, ${mine}.`] : []), zh ? '进入对局后，这里会自动检查。启动器要开着，可以收进托盘。' : 'This page checks by itself once you are in a match. Keep XingShu open; the tray is fine.'],
          };
    }
    if (altPlays && !input.pending) {
      return {
        kind: 'main-closed',
        title: zh ? '主号的游戏还没有打开' : 'Your main’s game is not open',
        lines: [zh ? `现在开着的是小号 ${theirs}。请打开主号 ${mine} 的游戏，开一局合作模式。` : `Only the alt ${theirs} is open. Open the game on your main, ${mine}, and start a co-op match.`],
      };
    }
    if (altPlays || !(hands.identifiedGames ?? 0)) {
      return {
        kind: 'lobby',
        title: zh ? '请进入游戏大厅' : 'Go to the game lobby',
        lines: [zh ? '游戏已经连上星枢，进到大厅后才能认出是哪个账号。' : 'The game is connected. XingShu recognises the account once you reach the lobby.'],
      };
    }
    if (hands.activeGame?.inMatch && hands.activeGame.matchKind && hands.activeGame.matchKind !== 'PVE') {
      return {
        kind: 'versus',
        title: zh ? '这一局不是合作局' : 'This is not a co-op match',
        lines: [zh ? '只有合作局会显示队友的手牌。打完这一局，再开一局合作模式。' : 'Teammates’ hands only show in co-op. Finish this match, then start a co-op one.'],
      };
    }
    if (hands.activeGame?.inMatch && hands.activeGame.matchKind === 'PVE') {
      // 后端只认新一些的插件：在合作局里却说不在，多半是插件太旧。
      return game.updatable
        ? {
            kind: 'old-plugin',
            title: zh ? '星枢插件太旧，看不到队友的手牌' : 'The XingShu plugin is too old',
            lines: [zh ? '请退出游戏，更新星枢插件，再开一局合作模式。' : 'Quit the game, update the XingShu plugin, then start another co-op match.'],
          }
        : {
            kind: 'reading-match',
            title: zh ? '刚进对局，正在读取' : 'Just in, reading the match',
            lines: [zh ? '通常几秒就好，不用操作。' : 'This usually takes a few seconds. Nothing to do.'],
          };
    }
    if (ownAlt && beside && !beside.connected) return altAway ?? altClosed;
    return {
      kind: 'open',
      title: zh ? '开一局合作模式' : 'Start a co-op match',
      lines: [
        zh ? '准备好了。进入对局后等几秒，这里会告诉你有没有看到牌。' : 'All set. Wait a few seconds after the match starts, and this page tells you whether the cards came through.',
        zh ? '启动器要开着，可以收进托盘。' : 'Keep XingShu open; the tray is fine.',
      ],
    };
  }

  if (ownAlt && beside) {
    if (!beside.connected) return altAway ?? altClosed;
    const mine = hands?.activeGame?.roomId ?? null;
    if (beside.roomId && mine && beside.roomId !== mine) {
      return {
        kind: 'alt-elsewhere',
        title: zh ? '小号正在别的房间里' : 'The alt is in another room',
        lines: [zh ? '请先让小号退出房间，回到大厅，它会自己进你的房间。' : 'Take the alt out of that room and back to the lobby. It then joins your room by itself.'],
      };
    }
    if (input.follow.failed) {
      if (input.follow.reason === 'DISCONNECTED_DURING_JOIN' || input.follow.reason === 'SPECTATOR_DISCONNECTED') {
        return {
          kind: 'alt-lost',
          title: zh ? '小号掉线了' : 'The alt was disconnected',
          lines: [zh ? '请看一下小号的游戏是不是还开着。回到大厅后，它会自己再进你的房间。' : 'Check that the alt’s game is still open. Once it is back in the lobby, it joins your room again.'],
        };
      }
      return {
        kind: 'alt-refused',
        title: zh ? '小号没能进入你的房间' : 'The alt could not join your room',
        lines: [zh ? '可能是下面几种情况，处理后再试一次：' : 'It may be one of these. Sort it out, then try again:'],
        list: zh
          ? ['房间里观战的人已经满了，或者这一局快结束了：等下一局再看。', '小号还在别的房间里，或者正在匹配：先让它退出来，回到大厅。', '小号正在处罚时间内：结束之前进不了房间。']
          : ['The room has no spectator slots left, or the match is about to end: check again next match.', 'The alt is still in another room or in a queue: take it back to the lobby.', 'The alt is under a penalty: it cannot join until that ends.'],
      };
    }
    return {
      kind: 'alt-joining',
      title: zh ? '小号正在进你的房间' : 'The alt is joining your room',
      lines: [zh ? '进去以后，还要等队友的牌刷新一次，通常几秒就好。' : 'Once it is in, teammates’ cards have to refresh once. This usually takes a few seconds.', roomRule],
    };
  }

  if (isBusy(hands)) {
    const own = input.pool.hosted.length > 0;
    return {
      kind: own ? 'queue-own' : 'queue',
      title: own
        ? zh ? '这一局还没有用上你的小号，正在排队' : 'Your alt is not in this match yet, so you are in the queue'
        : zh ? '公共观战号都有人在用，正在排队' : 'Every shared account is in use, and you are in the queue',
      lines: [
        zh ? '有空位时会自动显示，不用反复登录。' : 'Hands show up once one is free; no need to sign in again.',
        ...(own ? [zh ? '小号正登录着游戏、在别的房间里，或者暂停了托管时，都用不了。刚在这台电脑上登录过的，大约要等 30 分钟。可前往“星枢观战”查看它的状态。' : 'An alt cannot be used while it is signed in to the game, in another room, or paused. After a sign-in on this PC it takes about 30 minutes. See its status on the Spectate page.'] : []),
      ],
    };
  }
  const detail = hands?.detail ?? (hands?.status === 'waiting_snapshot' ? 'connecting' : hands?.status === 'unavailable' ? 'unavailable' : 'idle');
  switch (detail) {
    case 'unsupported':
      return {
        kind: 'unsupported',
        title: zh ? '这一局看不到队友的手牌' : 'This match cannot show teammates’ hands',
        lines: [zh ? '这一局的模式不支持。请换一种合作模式再试。' : 'This mode is not supported. Try another co-op mode.'],
      };
    case 'unavailable':
      return {
        kind: 'retrying',
        title: zh ? '暂时连不上，正在重试' : 'Cannot connect right now, retrying',
        lines: [zh ? '星枢会自动重试，不用重新登录。一直连不上时，请检查网络。' : 'XingShu retries by itself; no need to sign in again. If it never connects, check your network.'],
      };
    case 'ready':
    case 'waiting_cards':
      return {
        kind: 'cards',
        title: zh ? '观战号已经进来，正在等队友的牌' : 'A spectator account is in, waiting for the cards',
        lines: [zh ? '队友的牌刷新一次就会显示，通常几秒就好。' : 'They show up the next time teammates’ cards refresh, usually within seconds.', ...update],
      };
    default:
      if (hands && !hands.enabled) {
        return {
          kind: 'stopped',
          title: zh ? '手牌同步没有在运行' : 'Hand sync is not running',
          lines: [zh ? '请重新打开星枢，再回到这一页。' : 'Reopen XingShu and come back to this page.'],
        };
      }
      return {
        kind: 'joining',
        title: zh ? '正在安排观战号进房间' : 'Getting a spectator account into your room',
        lines: [zh ? '通常几秒到十几秒就好，不用操作。' : 'This usually takes a few seconds. Nothing to do.', roomRule, ...update],
      };
  }
}

const DONE: Record<StepId, string[]> = {
  mod: ['done', 'phone'],
  login: ['done'],
  alt: ['cloud', 'local', 'free', 'unread', 'wait'],
  match: ['seen'],
};

export function handsGuide(input: GuideInput, zh: boolean): Guide {
  const views = { mod: modView(input, zh), login: loginView(input, zh), alt: altView(input, zh), match: matchView(input, zh) };
  const names: Record<StepId, string> = zh
    ? { mod: '启用手牌监视', login: '登录游戏账号', alt: '准备观战号', match: '开一局确认' }
    : { mod: 'Turn on Hand Monitor', login: 'Sign in', alt: 'Spectator account', match: 'Check in a match' };
  // 点进了接小号的那几步，看到牌也不打断。
  const setting = input.route !== '' && input.route !== 'wait';
  // 要接小号，就得先知道哪个是主号，不能把主号交出去。
  const past = visible(input) !== null;
  const passed = (id: StepId) => DONE[id].includes(views[id].kind) || (past && !(setting && (id === 'alt' || (id === 'login' && views.login.kind === 'record'))));
  const at = STEPS.find((id) => !passed(id)) ?? 'match';
  return {
    at,
    steps: STEPS.map((id) => ({ id, name: names[id], state: STEPS.indexOf(id) < STEPS.indexOf(at) || (id === at && passed(id)) ? 'done' : id === at ? 'now' : 'todo' })),
    reading: views[at].kind === 'reading',
    ...views,
  };
}

/** 模组卡片上的一句现状，和去这一页的按钮。已经看得到牌时没有按钮。todo 是还差一步，要人去做。 */
export function handsLine(hands: CloudHandState, { on, altUid }: { on: boolean; altUid?: number }, zh: boolean): { text: string; action: string; todo: boolean } {
  const guide = zh ? '一步步设置' : 'Step by step';
  if (!on) return { text: zh ? '启用后，合作局里会显示队友的手牌。' : 'Turn it on to see teammates’ hands in co-op.', action: guide, todo: false };
  if (seenHands(hands)) return { text: zh ? '队友的牌已经送到，点一下队友头像旁边的卡背就能展开。' : 'Teammates’ cards are in. Click the card backs beside a portrait to open them.', action: '', todo: false };
  if (hands.expired) return { text: zh ? '登录过期了，重新登录后才能看到队友的手牌。' : 'The sign-in expired. Sign in again to see teammates’ hands.', action: zh ? '重新登录' : 'Sign in again', todo: true };
  if (hands.status === 'signed_out') return { text: zh ? '还差一步：登录游戏账号，才能看到队友的手牌。' : 'One step left: sign in to your game account to see teammates’ hands.', action: zh ? '前往登录' : 'Sign in', todo: true };
  const playing = hands.activeGame?.playerId;
  if ((wrongAccount(hands) || hands.accountMismatch) && playing !== altUid) {
    return { text: zh ? '登录的不是正在玩的这个号，看不到队友的手牌。' : 'The signed-in account is not the one being played, so teammates’ hands stay hidden.', action: zh ? '前往更换' : 'Switch', todo: true };
  }
  // 小号停在大厅里等着是对的，正在用它打合作局才要说。
  if (hands.inPveMatch && (wrongAccount(hands) || hands.accountMismatch)) {
    return { text: zh ? '正在玩的是你记录的小号，看不到队友的手牌。' : 'You are playing on the account recorded as your alt, so teammates’ hands stay hidden.', action: zh ? '前往更换' : 'Switch', todo: true };
  }
  if (isBusy(hands)) return { text: zh ? '公共观战号都有人在用，正在排队。' : 'Every shared spectator account is in use, and you are in the queue.', action: zh ? '用自己的小号' : 'Use my own alt', todo: true };
  if (hands.inPveMatch || hands.detail) return { text: zh ? '正在合作局里，还没有看到队友的手牌。' : 'You are in a co-op match, but teammates’ hands are not showing yet.', action: zh ? '查看原因' : 'See why', todo: true };
  return { text: zh ? '游戏账号已登录。进入合作局后，点一下队友头像旁边的卡背就能看到牌。' : 'Signed in. In co-op, click the card backs beside a teammate’s portrait to see their cards.', action: guide, todo: false };
}
