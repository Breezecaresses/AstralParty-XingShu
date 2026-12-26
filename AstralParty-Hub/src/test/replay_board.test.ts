import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { gameCatalog, isPreviewCharacter } from '../shared/gameLibrary.ts';
import { boardGeometry, boardOccupancy, boardOccupants, boardPortrait, boardSeats, boardTokenLayout } from '../pages/player/replay/replayBoard.ts';
import monsterCatalog from '../pages/player/replay/replayMonsterPortraits.generated.json' with { type: 'json' };
import { foeImage } from '../xs/replay/foes.ts';
import monsterRows from '../xs/replay/monsters.generated.json' with { type: 'json' };
import type { ReplayAnalysisReport, ReplayStep } from '../shared/webCloudClient.ts';

// Keep the on-board sprite independent of the emote picked for a hand panel.
for (const hero of gameCatalog.characters) {
  const sprite = boardPortrait(hero.id);
  if (isPreviewCharacter(hero) || !hero.image) {
    assert.equal(sprite, undefined);
  } else {
    assert.equal(sprite, gameCatalog.assets[hero.image]);
    assert.ok(sprite && existsSync(new URL('../../public' + sprite, import.meta.url)), hero.name);
  }
}
assert.equal(boardPortrait(-1), undefined);

// A replay's "id" changes with every spawn. Monster art must use heroId
// and only fall back to a known localized name for legacy snapshots.
const ids = new Set<number>();
// A deployment may ship without the monster sprites. Then the page falls back to text.
const drawn = Object.keys(monsterRows).length > 0;
for (const { id, name, image } of monsterCatalog) {
  assert.ok(!ids.has(id));
  ids.add(id);
  assert.match(image, /^UT_AccountHeadShot_(?:(?:Monster|Boss)_\d{2}|\d+)$/);
  assert.equal(foeImage({ heroId: id, name: '' }), image, name);
  assert.ok(foeImage({ heroId: 0, name: ' ' + name + ' ' }), name);
  if (drawn) assert.ok(image in monsterRows || gameCatalog.assets[image], name + ': run tools/export_web_figures.py --monsters');
}
const warden = { id: 1023, heroId: 1067, name: '典狱长' };
assert.match(foeImage(warden)!, /Boss_14$/);
assert.match(foeImage({ heroId: '1067', name: '' })!, /Boss_14$/);
assert.match(foeImage({ ...warden, heroId: 1023 })!, /Monster_11$/);
assert.match(foeImage({ heroId: 1069, name: '罪恶茶壶' })!, /Monster_47$/);
assert.equal(foeImage({ heroId: 9999, name: '../../unexpected' }), undefined);
assert.equal(foeImage({ heroId: 1067.5, name: 'UT_AccountHeadShot_Boss_14' }), undefined);

const replay = {
  players: [305, 308, 305].map((heroId, index) => ({
    id: 'seat-' + index, label: 'P' + (index + 1), slot: index + 1, heroId, heroName: '别名',
  })),
  steps: [{ players: [{ pid: 'missing' }] }],
} as unknown as Pick<ReplayAnalysisReport, 'players' | 'steps'>;
const seats = boardSeats(replay);
assert.match(seats.get('seat-0')!.portrait!, /UT_AccountHeadShot_709305/);
assert.equal(seats.get('seat-2')!.portrait, seats.get('seat-0')!.portrait);
assert.notEqual(seats.get('seat-2')!.color, seats.get('seat-0')!.color);
assert.equal(seats.get('seat-2')!.name, '远野汉娜（3 号位）');
assert.equal(seats.get('missing')!.portrait, undefined);
assert.equal(seats.get('missing')!.label, '临1');

const stacked = {
  players: ['missing', 'seat-2', 'seat-0'].map(pid => ({ pid, node: 7 })),
  monsters: [{ node: 7, id: 8, isBoss: false }, { node: 7, id: 9, isBoss: true }, { node: 7, id: 1, isBoss: false }],
} as ReplayStep;
const grouped = boardOccupants(stacked, seats);
assert.deepEqual(grouped.playersByNode.get(7)!.map(p => p.pid), ['seat-0', 'seat-2', 'missing']);
assert.deepEqual(grouped.monstersByNode.get(7)!.map(m => m.id), [9, 1, 8]);
assert.deepEqual(boardOccupants({ players: [...stacked.players].reverse(), monsters: [...stacked.monsters].reverse() }, seats), grouped);
assert.equal(stacked.players[0].pid, 'missing');
assert.equal(stacked.monsters[0].id, 8);

const nodes = [
  { id: 0, gx: -2.5, gy: -1, x: -5, y: 0 },
  { id: 1, gx: 1.5, gy: 2, x: 1000, y: 760 },
] as ReplayAnalysisReport['board']['nodes'];
for (const layoutMode of ['official_grid', 'legacy']) {
  const { coords, vbW, vbH, tileSize } = boardGeometry({ nodes, layoutMode });
  const radius = Math.max(48, tileSize) / 2;
  for (const { cx, cy } of coords.values()) {
    assert.ok(cx >= radius && cy >= radius && cx + radius <= vbW && cy + radius <= vbH);
  }
  assert.equal(coords.get(1)!.cx - coords.get(0)!.cx, layoutMode === 'official_grid' ? 4 * 82 : 1005);
}
assert.equal(boardGeometry({ nodes: [] }).vbH, 760);
assert.equal(boardGeometry({ nodes: nodes.map(n => ({ ...n, gx: undefined })), layoutMode: 'official_grid' }).isOfficialGrid, false);

// Include the arrow, resting badge and outline in each token's footprint.
for (const size of [36, 55.76, 70.8, 73.8]) {
  const span = Math.max(48, size);
  for (const showIds of [false, true]) {
    for (const monsters of [0, 1, 2, 4]) {
      for (const count of [0, 1, 2, 3, 4, 5, 6, 8, 64]) {
        const layout = boardOccupancy(size, showIds, monsters, count);
        const top = -span / 2 + (showIds ? 18 : 0);
        const boundary = span / 2 - layout.playerHeight;
        if (monsters) {
          assert.ok(layout.scale > 0 && layout.scale * 72 <= span + 1e-8);
          const icon = layout.scale * layout.portraitScale;
          assert.ok(icon * 36 <= layout.pitch + 1e-8);
          assert.ok(layout.scale * 26 <= layout.pitch + 1e-8);
          const radius = Math.max(17 * icon, 12 * layout.scale);
          assert.ok(layout.firstY - radius >= top - 1e-8);
          assert.ok(layout.firstY + (monsters - 1) * layout.pitch + radius <= boundary + 1e-8);
        }
        checkPlayers(count, monsters, showIds, size, boundary);
      }
    }
  }
}

function checkPlayers(count: number, monsters: number, showIds: boolean, size: number, boundary: number) {
  const span = Math.max(48, size);
  const boxes = Array.from({ length: count }, (_, i) => {
    const { x, y, size: side } = boardTokenLayout(size, count, i, showIds, monsters);
    assert.ok(side > 0);
    const box = { left: x - side * 0.55, right: x + side * 0.55, top: y - 29 * side / 40, bottom: y + side * 0.55 };
    assert.ok(box.left >= -span / 2 && box.right <= span / 2 + 1e-8);
    assert.ok(box.top >= boundary - 1e-8);
    assert.ok(box.bottom <= span / 2 + 1e-8);
    return box;
  });
  boxes.forEach((a, i) => {
    for (const b of boxes.slice(i + 1)) {
      assert.ok(a.right <= b.left || a.bottom <= b.top, 'no overlapping tokens');
    }
  });
}
console.log('PASS replay board: pixel portraits, monster identities, HP badges, temporary seats and crowded tiles');
