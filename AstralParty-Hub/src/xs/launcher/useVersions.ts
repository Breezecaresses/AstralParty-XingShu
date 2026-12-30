import { useEffect, useState } from 'react';
import { getVersion } from '@tauri-apps/api/app';
import { useAppUpdateState } from '../../shared/appUpdateStore';
import { isTauriRuntime } from '../../shared/runtime';
import type { Versions } from './help';
import { useLaunch } from './launchController';

/** 启动器自己的版本。问过一次就记着。 */
let known = '';

/** 只要启动器的版本。外壳出错时别的都读不到，这一个还在。 */
export function useLauncherVersion(): string {
  const [launcher, setLauncher] = useState(known);
  useEffect(() => {
    if (known || !isTauriRuntime()) return;
    let gone = false;
    getVersion().then((version) => {
      known = version;
      if (!gone) setLauncher(version);
    }, () => {});
    return () => { gone = true; };
  }, []);
  return launcher;
}

/** 这台电脑上装的是哪些版本。查更新时也会答复版本，问不到时用它。 */
export function useVersions(): Versions {
  const launch = useLaunch();
  const checked = useAppUpdateState().result?.currentVersion ?? '';
  const launcher = useLauncherVersion();
  const { disk } = launch;
  const there = disk?.state === 'installed' || disk?.state === 'updateAvailable';
  // 只有查明了还没装，才说没装。没查完、查不出来的是 null。
  const absent = disk?.state === 'installable' ? undefined : null;
  return {
    launcher: launcher || checked || '?',
    plugin: there ? launch.installedComponentVersion ?? null : absent,
    game: disk?.gameVersion ?? undefined,
    channel: launch.channelShort,
  };
}
