import { useSyncExternalStore } from 'react';
import { Channel, invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from './runtime.ts';
import {
  AppUpdateController,
  type AppUpdateCheckResult,
  type AppUpdatePhase,
  type AppUpdatePreferences,
  type AppUpdateRelease,
  type AppUpdateState,
} from './appUpdateCore.ts';

export type {
  AppUpdateCheckResult,
  AppUpdatePhase,
  AppUpdatePreferences,
  AppUpdateRelease,
  AppUpdateState,
};

function safeLocalStorage(): Storage | null {
  try {
    return typeof window !== 'undefined' ? window.localStorage : null;
  } catch {
    return null;
  }
}

let lastInteraction = 0;
if (typeof window !== 'undefined') {
  const interacted = (event: Event) => {
    if (event.target instanceof Element && event.target.closest('.xingshu-update-modal-backdrop')) return;
    lastInteraction = Date.now();
  };
  for (const event of ['pointerdown', 'keydown', 'input', 'wheel', 'focus', 'blur']) {
    window.addEventListener(event, interacted, true);
  }
  document.addEventListener('visibilitychange', interacted);
  // Editors embedded in the desktop workshop may retain a draft after losing focus.
  document.addEventListener('input', event => {
    if (!(event.target instanceof Element)) return;
    const editor = event.target.closest<HTMLElement>('form.mr-editor-card, [contenteditable="true"]');
    if (editor) editor.dataset.updateDraft = 'true';
  });
  document.addEventListener('reset', event => {
    if (event.target instanceof HTMLFormElement) delete event.target.dataset.updateDraft;
  });
}

function canInterrupt(onExit: boolean): boolean {
  if (document.querySelector('[data-update-draft], [data-update-busy="true"], [aria-busy="true"], dialog[open], [role="dialog"]:not(.xingshu-update-modal-backdrop)')) return false;
  if (onExit) return true;
  return !document.hidden && document.hasFocus() && Date.now() - lastInteraction >= 15000
    && !document.activeElement?.matches('input, textarea, select, [contenteditable="true"]');
}

export const appUpdateStore = new AppUpdateController({
  invoke: (command, args) =>
    isTauriRuntime() ? invoke(command, args) : Promise.reject(new Error('Desktop-only update command')),
  isDesktopRuntime: () => isTauriRuntime(),
  storage: safeLocalStorage(),
  progressChannel: receive => new Channel(receive),
  canInterrupt,
});

export function useAppUpdateState(): AppUpdateState {
  return useSyncExternalStore(
    appUpdateStore.subscribe,
    appUpdateStore.getSnapshot,
    appUpdateStore.getSnapshot,
  );
}
