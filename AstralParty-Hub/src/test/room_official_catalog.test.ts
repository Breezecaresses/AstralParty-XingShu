import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import {
  DIFFICULTY_OPTIONS,
  OFFICIAL_MAPS,
  OFFICIAL_MODES,
  applyModeSelection,
  buildCreateRoomPayload,
  buildInviteCopyText,
  clampDifficulty,
  createDefaultOfficialDraft,
  getMapsForMode,
  hasExtreme,
  inExtremeSeason,
} from '../pages/room/roomTemplateData.ts';

// 1. Strictly expose the 6 game-supported official modes (4, 1, 3, 7, 11, 12).
assert.deepEqual(
  OFFICIAL_MODES.map((m) => m.id),
  [4, 1, 3, 7, 11, 12],
  'Official room modes must strictly match the 6 in-game modes',
);
assert.deepEqual(
  OFFICIAL_MODES.filter((m) => m.seasonal).map((m) => m.id),
  [3, 7, 11, 12],
  'Seasonal official modes must mark 3, 7, 11, 12',
);
assert.deepEqual(
  OFFICIAL_MODES.filter((m) => !m.seasonal).map((m) => m.id),
  [4, 1],
  'Permanent official modes must be 4 and 1',
);
assert.deepEqual(
  DIFFICULTY_OPTIONS.map((d) => d.id),
  [0, 1, 2, 3, 4],
  'Co-op difficulties are the four permanent tiers and Extreme (4)',
);

// Extreme is only offered where the game reports it open, or where the room already is one.
const lobbyNow = { inRoom: false, mapId: 0, difficulty: 0, extremeMaps: [82012] };
assert.equal(hasExtreme(82012, lobbyNow), true);
assert.equal(hasExtreme(82017, lobbyNow), false);
assert.equal(hasExtreme(82012, null), false, 'nothing is known before the game connects');
assert.equal(hasExtreme(82012, { inRoom: false, mapId: 0, difficulty: 0 }), false, 'an older plugin does not report it');
assert.equal(hasExtreme(82007, { inRoom: true, mapId: 82007, difficulty: 4, extremeMaps: [] }), true);
assert.equal(hasExtreme(82008, { inRoom: true, mapId: 82007, difficulty: 4, extremeMaps: [] }), false);
assert.deepEqual(['2026-12-30T19:00:00Z', '2026-12-31T00:00:00Z', '2027-01-27T15:00:00Z', '2027-01-27T17:00:00Z'].map((at) => inExtremeSeason(82012, Date.parse(at))), [false, true, true, false]);
assert.equal(inExtremeSeason(82017, Date.parse('2026-12-31T00:00:00Z')), false);
assert.deepEqual([-1, 2, 4, 9].map((level) => clampDifficulty(level)), [0, 2, 4, 4]);
assert.deepEqual([-1, 2, 4, 9].map((level) => clampDifficulty(level, false)), [0, 2, 3, 3]);

// 2. Mode 4 Co-op Challenge includes all 9 official maps including 82017 森秋幻境.
const coopMaps = getMapsForMode(4);
assert.equal(coopMaps.length, 9);
assert.ok(
  coopMaps.some((m) => m.id === 82017 && m.name === '森秋幻境'),
  'Co-op map catalog must include 82017 森秋幻境',
);
assert.equal(OFFICIAL_MAPS.length, 24);

// 3. Switching modes updates default map & removes incompatible story flags.
const baseDraft = { ...createDefaultOfficialDraft(), skipStory: true, roomLabel: 3 };
const pvpDraft = applyModeSelection(baseDraft, 1);
assert.equal(pvpDraft.modeId, 1);
assert.equal(pvpDraft.mapId, 81003);
assert.equal(pvpDraft.roomLabel, 0);
assert.equal(pvpDraft.skipStory, false);

// 4. Create payload builds official fields without retired/mock properties.
const coopPayload = buildCreateRoomPayload(
  { ...createDefaultOfficialDraft(), modeId: 4, mapId: 82015, skipStory: true, password: ' 2580 ', difficulty: 3 },
  true,
);
assert.deepEqual(coopPayload, {
  mode: 4,
  mapId: 82015,
  difficulty: 3,
  timePlan: 2,
  speedType: 2,
  roomLabel: 0,
  skipStory: true,
  pwd: '2580',
  confirm_session_switch: true,
});

// 5. Invite copy string prints real #roomId and never mock/0-yield copy.
const invite = buildInviteCopyText(
  {
    roomId: '9123456',
    name: '测试房',
    mode: 4,
    modeName: '合作挑战',
    mapId: 82017,
    mapName: '森秋幻境',
    difficulty: 2,
    difficultyName: '噩梦',
    timePlan: 2,
    timePlanName: '中',
    speedType: 2,
    speedName: '快速',
    upgradePlan: 4,
    upgradeName: '',
    roomLabel: 2,
    roomLabelName: '快速通关',
    skipStory: false,
    hasPwd: true,
    pwd: '2580',
    masterId: '1556514',
    playerCount: 1,
    maxPlayers: 4,
    status: 'hosting',
    handedOff: false,
    message: '官方房间已开启',
    ttlSecondsRemaining: 1200,
    canUpdate: true,
    canKick: true,
    players: [],
  },
  true,
);
assert.ok(invite.includes('#9123456'));
assert.ok(invite.includes('森秋幻境'));
assert.ok(!invite.includes('0收益'));

// 6. Verify the room page (xs/launcher/tools) contains no leftover mock/preview placeholders and still drives the real in-game room commands.
const roomPageSrc = ['RoomPage.tsx', 'useRoom.ts'].map((file) => fs.readFileSync(path.resolve('src/xs/launcher/tools', file), 'utf8')).join('\n');
assert.ok(!roomPageSrc.includes('模板预览'), 'RoomLobbyPage must not show preview mock banner');
assert.ok(!roomPageSrc.includes('0收益'), 'RoomLobbyPage must not show self-hosted 0-yield copy');
assert.ok(!roomPageSrc.includes('模拟占位'), 'RoomLobbyPage must not show mock join buttons');
assert.ok(roomPageSrc.includes('in_game_room_create'), 'RoomLobbyPage must invoke real in_game_room_create');
assert.ok(roomPageSrc.includes('in_game_room_modify'), 'RoomLobbyPage must invoke real in_game_room_modify');
assert.ok(roomPageSrc.includes('in_game_room_start'), 'RoomLobbyPage must invoke real in_game_room_start');

const toolsSrc = fs.readFileSync(path.resolve('src/xs/launcher/IndexPages.tsx'), 'utf8');
assert.ok(toolsSrc.includes("to: '/customize'"), 'Tools page must link to /customize');
assert.ok(toolsSrc.includes("to: '/room'"), 'Tools page must link to /room');

console.log('room_official_catalog tests passed.');
