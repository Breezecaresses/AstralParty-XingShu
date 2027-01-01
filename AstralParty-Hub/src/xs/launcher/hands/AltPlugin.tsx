import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import type { LauncherDiskState } from '../../../pages/launcher/launcherModel';
import { NoteLine, TaskButton, type Note } from '../account/parts';
import { errorText, isCoreConflict } from '../errorText';
import { conflictIssue, pluginIssue } from '../pluginIssue';
import { platformText } from '../tools/spectator/words';
import { useWindowReturn } from '../useWindowReturn';

/**
 * 小号的游戏也要有星枢插件，星枢才认得出它。直接装到那个渠道的游戏里，不用先去模组页换渠道再换回来。
 * 只装插件，不启用任何模组：供牌不靠模组。装着的、还没查清的没有按钮。
 */
export function AltPlugin({ installationId, platform, words, zh }: {
  installationId: string;
  platform: string;
  /** 换成这一处自己的说明。写了就一直显示，不管要不要装。 */
  words?: { title: string; note: string };
  zh: boolean;
}) {
  const [disk, setDisk] = useState<LauncherDiskState | null>(null);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<Note | null>(null);
  const [done, setDone] = useState(false);
  const live = useRef(true);
  const where = platformText(platform, zh);

  useEffect(() => {
    live.current = true;
    return () => {
      live.current = false;
    };
  }, []);

  const check = useCallback(() => {
    void invoke<LauncherDiskState>('launcher_check', { installationId, forceRefresh: false }).then(
      (state) => live.current && setDisk(state),
      () => {},
    );
  }, [installationId]);
  useEffect(check, [check]);
  useWindowReturn(() => {
    if (!busy) check();
  });

  if (done) {
    return (
      <NoteLine
        note={{
          text: zh ? `已装好。请重新打开 ${where} 的游戏，登录小号，进到大厅。` : `Installed. Open the ${where} game again, sign in to the alt and reach the lobby.`,
          tone: 'ok',
        }}
      />
    );
  }
  const issue = pluginIssue(disk ?? undefined, { id: platform, name: where }, zh);
  if (issue) {
    return (
      <div className="xs-hands-block">
        <strong>{issue.title}</strong>
        <p>{issue.note}</p>
      </div>
    );
  }
  const missing = disk?.state === 'installable';
  if (!missing && !words) return null;

  const install = async () => {
    setBusy(true);
    setNote(null);
    try {
      await invoke<LauncherDiskState>('launcher_install', { installationId, replaceConflicts: false });
      if (live.current) setDone(true);
    } catch (reason) {
      const found = isCoreConflict(reason) ? conflictIssue(zh) : null;
      if (!live.current) return;
      setNote({
        text: found
          ? zh ? `${found.title}。请在模组页把渠道换成 ${where}，备份这些文件后再安装。` : `${found.title}. Switch the edition to ${where} on the Mods page, back them up, then install.`
          : errorText(reason, zh),
        tone: 'error',
      });
    } finally {
      if (live.current) setBusy(false);
    }
  };

  return (
    <div className="xs-hands-block">
      <strong>{words?.title ?? (zh ? `${where} 的游戏还没有星枢插件` : `The ${where} game has no XingShu plugin yet`)}</strong>
      <p>{words?.note ?? (zh ? '装上以后，星枢才能认出小号。游戏开着的话，请先退出。' : 'XingShu recognises the alt once it is installed. Quit that game first if it is open.')}</p>
      {missing && <div className="xs-hands-acts">
        <TaskButton look="xs-btn--outline" words={zh ? ['装上星枢插件', '正在安装…'] : ['Install the plugin', 'Installing…']} off={busy} working={busy} onClick={() => void install()} />
      </div>}
      <NoteLine note={note} />
    </div>
  );
}
