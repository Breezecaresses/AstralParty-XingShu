import { useEffect, useRef, useState } from 'react';
import { QQ_GROUPS } from '../../shared/contact';
import { copyText } from '../web/copyText';
import { BundleDialog } from './BundleDialog';
import { SettingRow, Swap } from './controls';
import { feedbackDesk } from './feedback/feedbackDesk';
import { versionLine } from './help';
import { useVersions } from './useVersions';
import './help.css';

/** 点了就复制的按钮：字换成“已复制”，两秒后换回来。没复制上照实说。 */
export function CopyButton({ text, words, className, zh }: { text: string; words: string; className: string; zh: boolean }) {
  const [said, setSaid] = useState('');
  const timer = useRef(0);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const all = zh ? [words, '已复制', '没有复制上'] : [words, 'Copied', 'Not copied'];
  return (
    <button
      type="button"
      className={className}
      onClick={async () => {
        const ok = await copyText(text);
        setSaid(all[ok ? 1 : 2]);
        window.clearTimeout(timer.current);
        timer.current = window.setTimeout(() => setSaid(''), 2000);
      }}
    >
      <Swap words={all} now={said || words} />
      <span className="xs-sr" role="status">{said}</span>
    </button>
  );
}

/** 三个群号，点了就复制。 */
export function Groups({ zh }: { zh: boolean }) {
  return (
    <div className="xs-help-groups">
      {QQ_GROUPS.map((group) => (
        <CopyButton key={group.value} zh={zh} className="xs-btn xs-btn--outline xs-btn--sm" text={group.value} words={`${zh ? group.zh : group.en} ${group.value}`} />
      ))}
    </div>
  );
}

/** “检查问题”下面的求助：自己查不出来的，从这里交给作者。 */
export function HelpBlock({ zh, installationId }: { zh: boolean; installationId?: string }) {
  const versions = useVersions();
  const [packing, setPacking] = useState(false);
  const line = versionLine(versions, zh);
  return (
    <section className="xs-help" aria-labelledby="xs-help">
      <h2 className="xs-h-section xs-page-section" id="xs-help">
        {zh ? '还没有解决？' : 'Still not solved?'}
      </h2>
      <div className="xs-rows">
        <SettingRow
          title={zh ? '写一条反馈' : 'Report it'}
          note={zh ? '不用登录，版本和渠道会自动填好。和网页上的问题反馈是同一份，处理进度两边都能看。' : 'No sign-in needed, and your versions are filled in. It is the same board as on the website.'}
        >
          <button type="button" className="xs-btn xs-btn--primary xs-btn--sm" onClick={() => feedbackDesk.open({ platform: 'pc' })}>
            {zh ? '写反馈' : 'Write'}
          </button>
        </SettingRow>
        <SettingRow
          title={zh ? '导出诊断包' : 'Export a diagnostic bundle'}
          note={zh ? '把运行记录打成一个压缩包，账号、昵称和电脑用户名会先遮掉。发到群里，作者就能查原因。' : 'Packs the logs into one file, with accounts, names and your Windows user name removed. Send it to the group.'}
        >
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={() => setPacking(true)}>
            {zh ? '导出' : 'Export'}
          </button>
        </SettingRow>
        <SettingRow title={zh ? '版本信息' : 'Versions'} note={line}>
          <CopyButton zh={zh} className="xs-btn xs-btn--outline xs-btn--sm" text={line} words={zh ? '复制' : 'Copy'} />
        </SettingRow>
        <SettingRow stack title={zh ? 'QQ 群' : 'QQ groups'} note={zh ? '急着解决时在群里问最快。点击群号即可复制。' : 'The fastest way to get an answer. Click a number to copy it.'}>
          <Groups zh={zh} />
        </SettingRow>
      </div>
      {packing && <BundleDialog zh={zh} installationId={installationId} onClose={() => setPacking(false)} />}
    </section>
  );
}
