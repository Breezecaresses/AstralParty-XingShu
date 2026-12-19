// Convert each visible countdown to its next whole-second boundary. A
// collapsed panel only needs to wake when the command or grant expires.
export function nextPanelWake(now: number, expiries: number[], countdowns: number[]) {
  let next = Infinity;
  for (const end of expiries) if (end > now && end < next) next = end;
  for (const end of countdowns) {
    if (Number.isFinite(end) && end > now) next = Math.min(next, end - (Math.ceil((end - now) / 1000) - 1) * 1000);
  }
  return next;
}

type TimerHost = {
  setTimeout: (callback: () => void, delay: number) => number;
  clearTimeout: (id: number) => void;
};

// Re-arm independently of renders. After one maximum-length timeout the
// absolute deadline is unchanged, so a React effect alone won't run again.
export function armPanelWake(at: number, wake: () => void, host: TimerHost = window) {
  let timer: number | undefined;
  function schedule() {
    const delay = at - Date.now();
    if (delay <= 0) wake();
    else timer = host.setTimeout(schedule, Math.min(2_147_483_647, delay));
  }
  if (Number.isFinite(at)) schedule();
  return () => { if (timer != null) host.clearTimeout(timer); };
}

export function linkCheckFeedback(accepted: boolean, hasCommand: boolean, denied: boolean) {
  if (!accepted) return hasCommand ? 'pending' : 'notLinked';
  return denied ? 'retryProfile' : 'linked';
}

export function cancellationFailure(status?: number) {
  if (status === 404 || status === 410) return 'expired';
  if (status === 409 || status === 501) return 'uncertain';
  return 'cancelFailed';
}

export type PanelAction = 'start' | 'check' | 'cancel' | 'unlink';
export function limitGroup(action: PanelAction) {
  return action === 'cancel' || action === 'unlink' ? action : 'query';
}
