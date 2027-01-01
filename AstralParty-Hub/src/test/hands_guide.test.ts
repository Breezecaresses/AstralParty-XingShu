/**
 * “看到队友的手牌”那一页停在哪一步、每一步说什么。每一种情况都过一遍，中英文都看。
 */
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { foundAlt, handsGuide, handsLine, mainToRecord, poolFull, seenHands, STEPS, type GuideInput } from '../xs/launcher/hands/handsGuide.ts';
import type { CloudHandState } from '../xs/launcher/account/useCloudLogin.ts';

const MAIN = { playerId: 3001, platformId: 'STEAM_CN' };
const ALT = { playerId: 3002, platformId: 'TAPTAP' };

const lobby = (more: Partial<CloudHandState> = {}): CloudHandState => ({
  enabled: true, status: 'waiting_match', loggedInUid: '3001', connectedGames: 1, identifiedGames: 1, inPveMatch: false, accountMismatch: false,
  activeGame: { platformId: 'STEAM_CN', playerId: 3001, roomId: null, inMatch: false }, ...more,
});
const coop = (detail: string | null, more: Partial<CloudHandState> = {}): CloudHandState => lobby({
  status: 'waiting_snapshot', inPveMatch: true, detail, activeGame: { platformId: 'STEAM_CN', playerId: 3001, roomId: 77, inMatch: true, matchKind: 'PVE' }, ...more,
});
const beside = (more: object = {}) => ({ connected: true, playerId: '3002', platformId: 'TAPTAP', roomId: null, feeding: false, ...more });

/** 三步都好了，游戏停在大厅里。 */
const base: GuideInput = {
  hands: lobby(),
  phone: false,
  mod: { ready: true, enabled: true, paused: '', needsUpdate: false },
  game: { reading: false, channel: 'STEAM_CN', picked: true, running: true, issue: null, updatable: false },
  login: { state: 'in', uid: '3001', nick: '主号' },
  main: MAIN,
  alt: null,
  running: [MAIN],
  pending: 0,
  ownAlt: false,
  pool: { state: 'ready', idle: 3, hosted: [] },
  follow: { failed: false, reason: null },
  route: '',
  claimed: null,
  ignored: [],
  skipped: [],
  full: false,
  seen: null,
};
const make = (more: Partial<GuideInput> = {}): GuideInput => ({ ...base, ...more });

const said = new Set<string>();
/** 停在哪一步、那一步是哪种情况。顺带把中英文都算一遍，核对不变的几条规矩。 */
function at(more: Partial<GuideInput>): string {
  const input = make(more);
  const zh = handsGuide(input, true);
  const en = handsGuide(input, false);
  assert.equal(zh.at, en.at);
  for (const id of STEPS) {
    assert.equal(zh[id].kind, en[id].kind);
    assert.equal(zh[id].lines.length, en[id].lines.length, `${id}/${zh[id].kind}`);
    said.add(`${id}/${zh[id].kind}`);
    const texts = [zh[id].title, ...zh[id].lines, ...(zh[id].list ?? [])];
    assert.ok(texts.every((text) => text.trim()), `${id}/${zh[id].kind} 有空的一行`);
    // 不写内部的叫法，也不写没证实的保证。
    assert.doesNotMatch(texts.join(''), /桥接|快照|租约|观战池|共享池|一定|保证|允许观战|不会封号|官方允许|无需小号|买号|借号|接码/);
    // 插件的问题、暂停的说明和昵称是传进来的，不算没翻译。
    if (id !== 'mod' && id !== 'login') assert.doesNotMatch([en[id].title, ...en[id].lines, ...(en[id].list ?? [])].join(''), /[一-鿿]/, `${id}/${en[id].kind} 英文里有中文`);
  }
  const index = STEPS.indexOf(zh.at);
  zh.steps.forEach(({ id, state }, order) => {
    if (order < index) assert.equal(state, 'done', id);
    if (order > index) assert.equal(state, 'todo', id);
  });
  return `${zh.at}/${zh[zh.at].kind}`;
}

// 1. 启用手牌监视
const off = { ...base.mod, enabled: false };
const quiet = { hands: lobby({ connectedGames: 0, identifiedGames: 0, activeGame: null }), running: [] };
assert.equal(at({ mod: { ...base.mod, ready: false } }), 'mod/reading');
assert.equal(handsGuide(make({ mod: { ...base.mod, ready: false } }), true).reading, true);
assert.equal(at({ ...quiet, game: { ...base.game, reading: true } }), 'mod/reading');
assert.equal(at({ mod: off }), 'mod/off');
assert.ok(handsGuide(make({ mod: off }), true).mod.lines.some((line) => line.includes('退出游戏后才能启用')));
assert.equal(handsGuide(make({ mod: off, game: { ...base.game, running: false } }), true).mod.lines.length, 1);
assert.equal(at({ ...quiet, game: { ...base.game, picked: false } }), 'mod/folder');
assert.equal(at({ ...quiet, game: { ...base.game, channel: 'STEAM_GLOBAL', picked: false } }), 'mod/global', '国际服先说不支持，不叫人去选位置');
const issue = { title: '星枢插件暂不支持当前的游戏版本', note: '请先更新游戏。' };
assert.equal(at({ ...quiet, game: { ...base.game, issue } }), 'mod/blocked');
assert.equal(handsGuide(make({ ...quiet, game: { ...base.game, issue } }), true).mod.title, issue.title);
assert.equal(at({ game: { ...base.game, issue } }), 'match/open', '游戏连得上，插件就在起作用');
assert.equal(at({ mod: { ...base.mod, paused: '等待插件更新。' } }), 'mod/paused');
assert.equal(at({ mod: { ...base.mod, needsUpdate: true } }), 'mod/old-plugin');

// 2. 登录游戏账号
const login = (state: GuideInput['login']['state'], uid = '') => ({ login: { state, uid, nick: '' }, main: null });
assert.equal(at(login('reading')), 'login/reading');
assert.equal(at(login('unreadable')), 'login/unreadable');
assert.equal(at(login('out')), 'login/out');
assert.equal(at(login('expired')), 'login/expired');
const other = { platformId: 'STEAM_CN', playerId: 4004, roomId: null, inMatch: false };
const switched = lobby({ accountMismatch: true, activeGame: other });
assert.equal(at({ hands: switched, running: [other] }), 'login/mismatch');
{
  const text = handsGuide(make({ hands: switched, running: [other] }), true).login.lines.join('');
  assert.ok(text.includes('4004') && text.includes('3001') && text.includes('主号'), '要写清游戏里是谁、登录的是谁');
}
assert.equal(at({ hands: coop('identity_mismatch', { activeGame: { ...other, roomId: 9, inMatch: true, matchKind: 'PVE' } }), running: [other] }), 'login/mismatch');
// 只开着小号的游戏，和登录的主号本来就不同。记录的、托管的都算。
const altOnly = lobby({ accountMismatch: true, activeGame: { platformId: 'TAPTAP', playerId: 3002, roomId: null, inMatch: false } });
assert.equal(at({ hands: altOnly, running: [ALT], alt: ALT, ownAlt: true }), 'match/main-closed');
assert.equal(at({ hands: altOnly, running: [ALT], pool: { state: 'ready', idle: 3, hosted: [{ uid: '3002', nick: '', usable: true }] } }), 'match/main-closed');
// 别的主账号记录、登录成了小号：都要玩家自己选。
assert.equal(at({ main: { playerId: 5005, platformId: 'BILIBILI' } }), 'login/record');
assert.equal(at({ main: null, alt: { playerId: 3001, platformId: 'TAPTAP' } }), 'login/record');
assert.ok(handsGuide(make(), true).login.lines.join('').includes('已记为主账号（Steam 国服）'));

// 记主账号：以正在运行的游戏为准，有了别的记录就不动。
assert.deepEqual(mainToRecord(make({ main: null }), ['TAPTAP']), MAIN);
assert.deepEqual(mainToRecord(make({ main: null, running: [] }), ['PHONE_CN', null, 'WEGAME']), { playerId: 3001, platformId: 'WEGAME' });
assert.deepEqual(mainToRecord(make({ main: null, running: [], alt: ALT }), ['TAPTAP']), { playerId: 3001, platformId: 'STEAM_CN' }, '主号和小号不在同一个渠道');
assert.equal(mainToRecord(make(), []), null);
assert.equal(mainToRecord(make({ main: { playerId: 5005, platformId: 'STEAM_CN' } }), []), null, '别的主账号记录不能悄悄换掉');
assert.equal(mainToRecord(make({ main: null, alt: { playerId: 3001, platformId: 'STEAM_CN' } }), []), null);
assert.equal(mainToRecord(make({ main: null, hands: switched, running: [other] }), ['STEAM_CN']), null, '游戏里不是这个号，先问清楚');
assert.equal(mainToRecord(make({ ...login('out') }), ['STEAM_CN']), null);
assert.deepEqual(mainToRecord(make({ main: { ...MAIN, platformId: 'WEGAME' } }), []), MAIN, '同一个号，渠道跟着实际的游戏改正');
assert.equal(mainToRecord(make({ main: null, hands: lobby({ loggedInUid: null }) }), ['STEAM_CN']), null, '后端还没认出登录的是谁，先不记');
assert.equal(mainToRecord(make({ main: null, running: [], pool: { state: 'ready', idle: 1, hosted: [{ uid: '3001', nick: '', usable: true }] } }), ['STEAM_CN']), null, '登录的是自己托管的小号');
assert.equal(at({ main: null, pool: { state: 'ready', idle: 1, hosted: [{ uid: '3001', nick: '', usable: true }] } }), 'login/record');
// 玩家自己点了“用刚登录的”，只开着小号的游戏也要记得下来。
const moved = make({ main: { playerId: 5005, platformId: 'BILIBILI' }, alt: ALT, hands: altOnly, running: [ALT] });
assert.equal(handsGuide(moved, true).login.kind, 'record');
assert.equal(mainToRecord(moved, ['STEAM_CN']), null);
assert.deepEqual(mainToRecord(moved, ['STEAM_CN'], true), MAIN);

// 3. 准备观战号
const full = { state: 'ready' as const, idle: 0, hosted: [] };
assert.equal(at({ pool: { state: 'reading', idle: 0, hosted: [] } }), 'alt/reading');
assert.equal(handsGuide(make(), true).alt.kind, 'free');
assert.equal(at({}), 'match/open', '有空位时这一步直接算过');
assert.equal(at({ pool: { state: 'failed', idle: 0, hosted: [] } }), 'match/open', '没问到不能拦着人');
assert.equal(handsGuide(make({ pool: { state: 'failed', idle: 0, hosted: [] } }), true).alt.kind, 'unread');
assert.equal(at({ pool: full }), 'alt/busy');
assert.equal(at({ hands: coop('busy', { status: 'busy' }) }), 'alt/busy');
assert.equal(at({ hands: coop(null, { status: 'busy' }) }), 'alt/busy', '旧的后端只有 status');
assert.equal(at({ full: true }), 'alt/busy', '问了以后空出来一个，也不把三条路收走');
for (const route of ['create', 'more', 'have', 'choose', 'host'] as const) {
  assert.equal(at({ route }), `alt/${route}`, '自己点进来的，有空位也不打断');
  assert.equal(at({ route, pool: full }), `alt/${route}`);
}
assert.equal(at({ route: 'wait', pool: full }), 'match/open');
assert.equal(handsGuide(make({ route: 'wait', pool: full }), true).alt.kind, 'wait');

// 发现了一个不是主号的账号，自动进到“接上小号”。
const both = { running: [MAIN, ALT] };
assert.deepEqual(foundAlt(make(both)), ALT);
assert.equal(at(both), 'alt/found');
assert.equal(at({ ...both, pool: full, route: 'create' }), 'alt/found');
assert.equal(at({ running: [ALT], hands: altOnly }), 'alt/found', '只开着它，也不说成登录错了');
assert.equal(at({ ...both, pool: { state: 'reading', idle: 0, hosted: [] } }), 'alt/reading', '先看是不是已经托管了的那个');
assert.equal(foundAlt(make({ running: [MAIN, { playerId: 4004, platformId: 'STEAM_CN' }] })), null, '和主号同一个渠道，是换了号');
assert.equal(foundAlt(make({ running: [{ playerId: 4004, platformId: 'STEAM_GLOBAL' }] })), null);
assert.equal(foundAlt(make({ ...both, alt: ALT })), null);
assert.equal(foundAlt(make({ ...both, pool: { ...base.pool, hosted: [{ uid: '3002', nick: '', usable: false }] } })), null);
assert.equal(foundAlt(make({ ...both, main: null })), null);
assert.equal(foundAlt(make({ ...both, ...login('out') })), null);
assert.equal(foundAlt(make({ running: [ALT], hands: coop('identity_mismatch', { activeGame: { ...ALT, roomId: 5, inMatch: true, matchKind: 'PVE' } }) })), null, '正在用它打合作局，不当小号');
// 说了“这是主号”，就按登录错了处理；说了“先不接”，还是小号，只是不再问。
assert.equal(at({ running: [ALT], hands: altOnly, ignored: [3002] }), 'login/mismatch');
assert.equal(at({ running: [ALT], hands: altOnly, skipped: [3002] }), 'match/open');
// 猜错了，玩家自己说“它是我的小号”。
assert.equal(at({ hands: switched, running: [other], claimed: 4004 }), 'alt/found');
assert.deepEqual(mainToRecord(make({ main: null, hands: switched, running: [other], claimed: 4004 }), ['STEAM_CN']), MAIN);
// 记录过、还没选用法的小号。
assert.equal(at({ alt: ALT, route: 'have', pool: full }), 'alt/found');

// 接好了的两种用法。
const hosted = { state: 'ready' as const, idle: 0, hosted: [{ uid: '3002', nick: 'Moon', usable: true }] };
assert.equal(handsGuide(make({ pool: hosted }), true).alt.kind, 'cloud');
assert.equal(at({ pool: hosted }), 'match/open');
assert.match(handsGuide(make({ pool: hosted }), true).alt.lines.join(''), /条约写明/, '优先使用只能说是条约写的');
assert.equal(handsGuide(make({ alt: ALT, ownAlt: true, pool: full }), true).alt.kind, 'local');
assert.ok(handsGuide(make({ alt: ALT, ownAlt: true }), true).alt.lines.some((line) => line.includes('从 TapTap 里打开')));
assert.equal(at({ alt: ALT, ownAlt: false, pool: full }), 'alt/busy', '记了小号却没选用它，不算接好');
const down = { ...hosted, hosted: [{ uid: '3002', nick: '', usable: false }] };
assert.equal(at({ pool: down }), 'alt/busy');
assert.ok(handsGuide(make({ pool: down }), true).alt.lines.some((line) => line.includes('你托管的小号现在用不了')));
assert.equal(poolFull(make({ hands: coop('busy'), pool: hosted })), false);
assert.equal(poolFull(make({ hands: coop('busy'), alt: ALT, ownAlt: true })), false);
// 最后一个空位正好分给了自己，不能再说没有空位。
for (const [detail, kind] of [['waiting_cards', 'cards'], ['connecting', 'joining'], ['unsupported', 'unsupported'], ['unavailable', 'retrying']]) {
  assert.equal(at({ hands: coop(detail), pool: full }), `match/${kind}`);
}
assert.equal(at({ hands: coop('idle'), pool: full }), 'alt/busy');

// 4. 开一局确认
assert.equal(at({ ...quiet, game: { ...base.game, running: false } }), 'match/closed');
assert.equal(at({ ...quiet }), 'match/unlinked');
assert.equal(at({ hands: lobby({ identifiedGames: 0, activeGame: { platformId: 'STEAM_CN', playerId: null } }), running: [] }), 'match/lobby');
assert.equal(at({ hands: lobby({ activeGame: { platformId: 'STEAM_CN', playerId: 3001, roomId: 8, inMatch: true, matchKind: 'PVP' } }) }), 'match/versus');
assert.equal(at({ hands: coop('connecting') }), 'match/joining');
assert.equal(at({ hands: coop('idle') }), 'match/joining');
assert.equal(at({ hands: coop(null) }), 'match/joining');
assert.ok(handsGuide(make({ hands: coop('connecting') }), true).match.lines.some((line) => line.includes('下一局再看')));
assert.equal(at({ hands: coop('waiting_cards') }), 'match/cards');
// 自己用小号在打：小号不会来，也没有观战号在路上。
const altPlays = { hands: coop('identity_mismatch', { activeGame: { ...ALT, roomId: 5, inMatch: true, matchKind: 'PVE' } }), running: [ALT], alt: ALT };
assert.equal(at({ ...altPlays, ownAlt: true }), 'match/alt-playing');
assert.equal(at({ ...altPlays, alt: null, pool: { state: 'ready', idle: 3, hosted: [{ uid: '3002', nick: '', usable: true }] } }), 'match/alt-playing');
// 说清楚是哪两个号；开局前也写明该用哪个号打。
const wrongOne = handsGuide(make(altPlays), true).match.lines.join('');
assert.ok(wrongOne.includes('UID 3002（TapTap') && wrongOne.includes('UID 3001（'), wrongOne);
assert.ok(handsGuide(make({ ...quiet, alt: ALT, game: { ...base.game, running: false } }), true).match.lines[0].includes('UID 3001'));
// 说了“平时就玩这个号”：它变成主账号、不再是小号，当场停到登录那一步；打完这一局也还在那一步。登录以后就过了。
const swapped = { running: [ALT], main: ALT, alt: null, ignored: [3002] };
assert.equal(at({ ...altPlays, ...swapped }), 'login/mismatch');
assert.equal(at({ ...swapped, hands: lobby({ activeGame: { ...ALT, roomId: null, inMatch: false } }) }), 'login/record');
assert.equal(at({ ...swapped, login: { state: 'in', uid: '3002', nick: '' }, hands: coop('connecting', { loggedInUid: '3002', activeGame: { ...ALT, roomId: 5, inMatch: true, matchKind: 'PVE' } }) }), 'match/joining');
// 在合作局里，后端却不认：插件太旧，或者刚进来。
const unseen = lobby({ activeGame: { platformId: 'STEAM_CN', playerId: 3001, roomId: 8, inMatch: true, matchKind: 'PVE' } });
assert.equal(at({ hands: unseen, game: { ...base.game, updatable: true } }), 'match/old-plugin');
assert.equal(at({ hands: unseen }), 'match/reading-match');
assert.equal(at({ hands: coop('ready') }), 'match/cards', '云端说好了、牌还没到游戏里');
assert.equal(at({ hands: coop('unsupported', { status: 'waiting_match' }) }), 'match/unsupported');
assert.equal(at({ hands: coop('unavailable', { status: 'unavailable' }) }), 'match/retrying');
assert.equal(at({ hands: coop(null, { status: 'unavailable' }) }), 'match/retrying');
assert.equal(at({ hands: coop(null, { status: 'disabled', enabled: false }) }), 'match/stopped');
assert.ok(handsGuide(make({ hands: coop('waiting_cards'), game: { ...base.game, updatable: true } }), true).match.lines.some((line) => line.includes('星枢插件有新版本')));
assert.equal(at({ hands: coop('busy', { status: 'busy' }), route: 'wait' }), 'match/queue');
assert.equal(at({ hands: coop('busy', { status: 'busy' }), pool: hosted }), 'match/queue-own');

// 只在这台电脑上用的小号，各种不顺。
const own = { alt: ALT, ownAlt: true, pool: full, running: [MAIN, ALT] };
assert.equal(at({ ...own, hands: lobby({ localAlt: beside({ connected: false, playerId: null }) }) }), 'match/alt-closed');
assert.equal(at({ ...own, hands: coop('busy', { localAlt: beside({ connected: false, playerId: null }) }) }), 'match/alt-closed');
// 后端只认得出登录好的小号。开着、但没进大厅或者登了别的号，靠正在运行的游戏分清。
const away = { hands: coop('busy', { localAlt: beside({ connected: false }) }) };
assert.equal(at({ ...own, ...away, running: [MAIN] }), 'match/alt-closed');
assert.equal(at({ ...own, ...away, running: [MAIN], pending: 1 }), 'match/alt-lobby');
const stranger = { playerId: 4004, platformId: 'TAPTAP' };
assert.equal(at({ ...own, ...away, running: [MAIN, stranger] }), 'alt/found', '先问是不是换了小号');
assert.equal(at({ ...own, ...away, running: [MAIN, stranger], skipped: [4004] }), 'match/alt-other');
assert.equal(at({ ...own, hands: lobby({ localAlt: beside({ connected: false }) }), running: [MAIN], pending: 1 }), 'match/alt-lobby');
assert.equal(at({ ...own, hands: coop('busy', { localAlt: beside({ roomId: 12 }) }) }), 'match/alt-elsewhere');
assert.equal(at({ ...own, hands: coop('busy', { localAlt: beside({ roomId: 77 }) }) }), 'match/alt-joining');
const refused = { ...own, hands: coop('busy', { localAlt: beside() }), follow: { failed: true, reason: 'WATCH_JOIN_REJECTED' as const } };
assert.equal(at(refused), 'match/alt-refused');
assert.match(handsGuide(make(refused), true).match.list!.join(''), /已经满了.*别的房间.*处罚时间/);
assert.equal(at({ ...refused, follow: { failed: true, reason: 'SPECTATOR_DISCONNECTED' } }), 'match/alt-lost');
assert.equal(at({ ...own, hands: coop('connecting') }), 'match/joining', '旧的后端不说小号怎样，就照云端的说');

// 看到了：前面记着什么都算过，写清用的是谁的号。
const got = (more: Partial<CloudHandState>) => seenHands(coop('ready', { status: 'forwarded', ...more }));
assert.deepEqual(got({ source: 'cloud', observer: { uid: '9', own: false } }), { source: 'cloud', own: false, roomId: 77 });
assert.deepEqual(got({ source: 'cloud', observer: { uid: '9', own: true } }), { source: 'cloud', own: true, roomId: 77 });
assert.deepEqual(got({ source: 'local' }), { source: 'local', own: true, roomId: 77 });
assert.deepEqual(got({}), { source: null, own: null, roomId: 77 }, '旧的后端只说送到了');
assert.equal(seenHands(coop('waiting_cards')), null);
assert.equal(seenHands(null), null);
assert.equal(at({ mod: off, seen: got({ source: 'cloud' }) }), 'mod/off', '牌送到了，模组没启用还是看不见');
assert.ok(handsGuide(make({ mod: off, seen: got({}) }), true).mod.lines[0].includes('启用这个模组后才看得到'));
assert.equal(at({ mod: { ...base.mod, needsUpdate: true }, seen: got({ source: 'cloud' }) }), 'match/seen');
assert.match(handsGuide(make({ seen: got({}) }), true).match.lines[0], /点一下队友头像旁边的卡背/);
assert.ok(handsGuide(make({ seen: got({}) }), true).steps.every((step) => step.state === 'done'));
assert.ok(handsGuide(make({ seen: got({ source: 'local' }) }), true).match.lines[1].startsWith('这一局用的是你自己的小号。'));
assert.ok(handsGuide(make({ seen: got({ source: 'cloud', observer: { uid: '9', own: false } }) }), true).match.lines[1].startsWith('这一局用的是公共观战号。'));
assert.ok(handsGuide(make({ seen: got({}) }), true).match.lines[1].startsWith('以后开合作局'), '不知道是谁的号就不写');
assert.equal(at({ route: 'host', seen: got({}) }), 'alt/host', '正在接小号，看到牌也不打断');
assert.equal(at({ route: 'host', seen: got({}), main: { playerId: 5005, platformId: 'BILIBILI' } }), 'login/record', '要交出去一个号，先问清哪个是主号');

// 只在手机上玩：电脑上装没装游戏、记着谁都不管，也从不说“看到了”。
const phone = { ...quiet, phone: true, mod: { ...base.mod, ready: false }, game: { ...base.game, picked: false, running: false }, main: null };
assert.equal(at({ ...phone, ...login('out') }), 'login/out');
assert.equal(at({ ...phone, pool: full }), 'alt/busy');
assert.equal(at({ ...phone, pool: hosted }), 'match/phone');
assert.ok(handsGuide(make({ ...phone, pool: hosted }), true).match.lines.some((line) => line.includes('电脑可以关掉')));
assert.equal(at({ ...phone, main: { playerId: 5005, platformId: 'BILIBILI' } }), 'match/phone', '电脑上的记录不相干');
assert.equal(at({ ...phone, running: [ALT] }), 'alt/found', '电脑上开着的是小号，照样能接');
assert.equal(at({ ...phone, pool: full, alt: ALT, ownAlt: true }), 'alt/busy', '只在电脑上用的小号，手机用不上');
assert.equal(at({ ...phone, seen: got({}) }), 'match/phone');
assert.equal(mainToRecord(make({ ...phone, running: [] }), ['STEAM_CN']), null);

// 每一种情况都走到了。加了新的情况，这里要跟着加。
const guide = readFileSync(new URL('../xs/launcher/hands/handsGuide.ts', import.meta.url), 'utf8');
for (const [type, id] of [['ModKind', 'mod'], ['LoginKind', 'login'], ['AltKind', 'alt'], ['MatchKind', 'match']] as const) {
  const body = guide.slice(guide.indexOf(`export type ${type} =`)).split(';')[0];
  for (const [, kind] of body.matchAll(/'([a-z-]+)'/g)) assert.ok(said.has(`${id}/${kind}`), `没有测到 ${id}/${kind}`);
}

// 5. 模组卡片上的那一句
const line = (hands: CloudHandState, on = true, altUid?: number) => {
  const zh = handsLine(hands, { on, altUid }, true);
  const en = handsLine(hands, { on, altUid }, false);
  assert.equal(Boolean(zh.action), Boolean(en.action));
  assert.equal(zh.todo, en.todo);
  assert.doesNotMatch(en.text + en.action, /[一-鿿]/);
  return zh;
};
assert.deepEqual(line(coop('ready', { status: 'forwarded', source: 'cloud' })), { text: '队友的牌已经送到，点一下队友头像旁边的卡背就能展开。', action: '', todo: false });
assert.match(line(coop('busy', { source: 'local' }), false).text, /启用后/, '牌送到了，模组没启用也看不见');
assert.match(line(lobby({ status: 'signed_out', expired: true })).text, /过期/);
assert.match(line(lobby({ status: 'signed_out' })).text, /登录游戏账号/);
assert.equal(line(lobby({ status: 'signed_out' })).todo, true);
assert.match(line(switched).text, /不是正在玩的这个号/);
assert.match(line(altOnly, true, 3002).text, /已登录/, '开着的是自己的小号，不说登录错了');
assert.match(line(altPlays.hands, true, 3002).text, /记录的小号/);
assert.match(line(coop('busy', { status: 'busy' })).text, /正在排队/);
assert.match(line(coop('connecting')).action, /查看原因/);
assert.equal(line(lobby()).todo, false);
assert.match(line(lobby(), false).text, /启用后/);

console.log('hands guide: PASS');
