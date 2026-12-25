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
  type UpdateMoment,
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

// The launcher marks the backdrop of its update dialog with this attribute.
const UPDATE_DIALOG = '[data-update-dialog]';
const inUpdateDialog = (target: EventTarget | null | undefined) =>
  target instanceof Element && target.closest(UPDATE_DIALOG) !== null;

let lastInteraction = 0;
if (typeof window !== 'undefined' && isTauriRuntime()) {
  const interacted = (event: Event) => {
    // relatedTarget: focus moving into or out of the dialog when it opens or closes is not the user either.
    if (inUpdateDialog(event.target) || inUpdateDialog((event as FocusEvent).relatedTarget)) return;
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
  const clearFormDraft = (event: Event) => {
    if (!(event.target instanceof HTMLFormElement)) return;
    delete event.target.dataset.updateDraft;
    event.target.querySelectorAll<HTMLElement>('[data-update-draft]').forEach(el => {
      delete el.dataset.updateDraft;
    });
  };
  document.addEventListener('reset', clearFormDraft, true);
  document.addEventListener('submit', clearFormDraft, true);
}

// A web editor with unsaved text (the launcher has none), or files being written.
const UNFINISHED = '[data-update-draft], [data-update-busy="true"]';
// Or anything else in progress, a form opened in the page, or a dialog other than the update dialog itself.
const OCCUPIED = `${UNFINISHED}, form[data-update-form], [aria-busy="true"]:not(${UPDATE_DIALOG} *), dialog[open], :is([role="dialog"], [role="alertdialog"]):not(${UPDATE_DIALOG} *)`;

function canInterrupt(moment: UpdateMoment): boolean {
  // The user has already chosen to quit. That closes an open dialog and drops a read in progress, with or without an update.
  if (moment === 'exit') return !document.querySelector(UNFINISHED);
  if (document.querySelector(OCCUPIED)) return false;
  const quiet = Date.now() - lastInteraction >= 15000;
  const typing = document.activeElement?.matches('input, textarea, select, [contenteditable="true"]');
  if (moment === 'prompt') return quiet || !typing;
  return quiet && !typing && !document.hidden && document.hasFocus();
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
