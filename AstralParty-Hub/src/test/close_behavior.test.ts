import assert from 'node:assert/strict';
import {
  CLOSE_BEHAVIOR_STORAGE_KEY,
  getCloseBehavior,
  parseCloseBehavior,
  setCloseBehavior,
  type CloseBehaviorMode,
} from '../shared/closeBehavior.ts';

function runTests() {
  // 1. Parser accepts only known modes and defaults safely to 'ask'.
  assert.equal(parseCloseBehavior(undefined), 'ask');
  assert.equal(parseCloseBehavior(null), 'ask');
  assert.equal(parseCloseBehavior(''), 'ask');
  assert.equal(parseCloseBehavior('unknown'), 'ask');
  assert.equal(parseCloseBehavior('ask'), 'ask');
  assert.equal(parseCloseBehavior('minimize_to_tray'), 'minimize_to_tray');
  assert.equal(parseCloseBehavior('quit'), 'quit');

  // 2. Storage round-trip with mocked localStorage.
  const bag = new Map<string, string>();
  const prevStorage = (globalThis as Record<string, unknown>).localStorage;
  (globalThis as Record<string, unknown>).localStorage = {
    getItem: (key: string) => (bag.has(key) ? bag.get(key)! : null),
    setItem: (key: string, value: string) => { bag.set(key, String(value)); },
    removeItem: (key: string) => { bag.delete(key); },
  };

  try {
    assert.equal(getCloseBehavior(), 'ask');
    assert.equal(setCloseBehavior('minimize_to_tray'), 'minimize_to_tray');
    assert.equal(bag.get(CLOSE_BEHAVIOR_STORAGE_KEY), 'minimize_to_tray');
    assert.equal(getCloseBehavior(), 'minimize_to_tray');

    assert.equal(setCloseBehavior('quit'), 'quit');
    assert.equal(getCloseBehavior(), 'quit');

    // Corrupt storage falls back cleanly to 'ask'.
    bag.set(CLOSE_BEHAVIOR_STORAGE_KEY, 'corrupt-mode');
    assert.equal(getCloseBehavior(), 'ask');

    // Invalid runtime value passed to setCloseBehavior normalizes to 'ask'.
    assert.equal(setCloseBehavior('invalid' as CloseBehaviorMode), 'ask');
    assert.equal(bag.get(CLOSE_BEHAVIOR_STORAGE_KEY), 'ask');
  } finally {
    if (prevStorage === undefined) {
      delete (globalThis as Record<string, unknown>).localStorage;
    } else {
      (globalThis as Record<string, unknown>).localStorage = prevStorage;
    }
  }

  console.log('[PASS] close_behavior tests passed (default ask, tray/quit persistence, corrupt fallback)');
}

runTests();
