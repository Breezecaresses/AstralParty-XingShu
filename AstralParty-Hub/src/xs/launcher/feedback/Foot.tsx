import { useState, type ReactNode } from 'react';
import { openExternalUrl } from '../../../shared/runtime';
import { Mark } from '../Glyph';
import { Groups } from '../HelpBlock';
import { WEB_BASE_URL } from '../useHomeStats';

/** 面板最下面一行：等不及的去群里问。右边平时是网页上的同一份，写反馈时换成“提交”。 */
export function Foot({ zh, page = '', children }: { zh: boolean; page?: string; children?: ReactNode }) {
  const [groups, setGroups] = useState(false);
  return (
    <footer className="xs-fb-foot">
      {groups && <Groups zh={zh} />}
      <div className="xs-fb-foot-line">
        <button type="button" className="xs-link" aria-expanded={groups} onClick={() => setGroups(!groups)}>
          {zh ? '急着解决，可以加 QQ 群问' : 'In a hurry? Ask in the QQ groups'}
          <Mark name="down" />
        </button>
        {children ?? (
          <button type="button" className="xs-link" onClick={() => void openExternalUrl(`${WEB_BASE_URL}${page}`)}>
            {zh ? '在网页上打开' : 'Open on the web'}
            <Mark name="out" />
          </button>
        )}
      </div>
    </footer>
  );
}
