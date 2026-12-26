import type { ReactNode } from 'react';
import { MAX_WORKSHOP_UPLOAD_BYTES } from '../../../shared/workshopClient';
import { Mark } from '../../launcher/Glyph';
import { PickArea, PickButton } from '../form/parts';
import { sizeOf } from '../mod/when';
import { useZh } from '../shell';
import { acceptOf, filledWords, insideWords, tooBig, type Draft, type Hand, type Sdk, type Way } from './rules';

/** 表上面的一条：放进来的是哪个文件，里面有什么；没有文件的，说清楚文件从哪里来。 */
export function Strip({ draft, hand, sdk, wrong, onPick, onWay }: { draft: Draft; hand: Hand; sdk: Sdk; wrong: string; onPick: (files: File[]) => void; onWay: (way: Way) => void }) {
  const zh = useZh();
  const { way, file, inside } = draft;
  const accept = acceptOf(sdk);
  const big = tooBig(file);
  const most = sizeOf(MAX_WORKSHOP_UPLOAD_BYTES);
  const bad = wrong && <small id="xsp-wrong" className="xsf-bad" role="alert">{wrong}</small>;
  const pick = (text: string) => <PickButton accept={accept} trouble={wrong ? 'xsp-wrong' : undefined} onPick={onPick}>{text}</PickButton>;

  const row = (sign: 'check' | 'out' | 'plus', title: string, text: ReactNode, acts: ReactNode) => (
    <div className="xsp-strip" data-spot="file">
      <Mark name={sign} />
      <div>
        <strong>{title}</strong>
        {text && <p>{text}</p>}
        {bad}
      </div>
      <div className="xsw-acts">{acts}</div>
    </div>
  );

  if (way === 'later') {
    return row(
      'plus',
      zh ? '先建页面，以后再传文件' : 'The page first, the file later',
      zh ? '建好以后，在这个模组的管理页里上传第一个版本。' : 'Once it exists, upload the first version from its manage page.',
      pick(zh ? '现在就上传' : 'Upload it now'),
    );
  }
  if (way === 'link') {
    return row(
      'out',
      zh ? '从别处下载' : 'Hosted elsewhere',
      file
        ? zh ? `${file.name} 不会上传，只用来查看里面有什么。${filledWords(draft, hand, sdk, zh)}` : `${file.name} is not uploaded; it is only used to see what is inside. ${filledWords(draft, hand, sdk, zh)}`
        : zh ? '把文件放到 GitHub 或网盘，玩家从你填写的地址下载。' : 'Put the file on GitHub or a file host. Players download it from the address you enter.',
      pick(zh ? '改为上传文件' : 'Upload it instead'),
    );
  }
  if (!file) {
    return (
      <div className="xsp-strip" data-spot="file" data-empty>
        <PickArea accept={accept} trouble={wrong ? 'xsp-wrong' : undefined} onPick={onPick}>
          <Mark name="plus" />
          <strong>{zh ? '选择模组文件' : 'Choose the mod file'}<span className="xsf-drag">{zh ? '，或者拖到这里' : ' or drop it here'}</span></strong>
          <small>{sdk.on ? (zh ? `.zip，最大 ${most}` : `.zip, up to ${most}`) : zh ? `.zip、.xspkg 或 .apmm，最大 ${most}` : `.zip, .xspkg or .apmm, up to ${most}`}</small>
        </PickArea>
        {bad}
        <p className="xsp-ways">
          <button type="button" className="xs-link" onClick={() => onWay('link')}>{zh ? `文件超过 ${most}，填写下载地址` : `Larger than ${most}: enter a download address`}</button>
          {!sdk.on && <button type="button" className="xs-link" onClick={() => onWay('later')}>{zh ? '先建页面，以后再传文件' : 'Create the page first'}</button>}
        </p>
      </div>
    );
  }
  const filled = filledWords(draft, hand, sdk, zh);
  const said = big
    ? zh ? '超过 32 MB，不能直接上传。请放到 GitHub 或网盘，再填写下载地址。' : 'Too large to upload here. Put it on GitHub or a file host, then enter its address.'
    : insideWords(inside, zh);
  return row(
    big ? 'out' : 'check',
    file.name,
    <>{sizeOf(file.size)}{zh ? '，' : '. '}{said}{filled && <><br />{filled}</>}</>,
    <>
      {big && <button type="button" className="xs-btn xs-btn--primary" onClick={() => onWay('link')}>{zh ? '填写下载地址' : 'Enter the address'}</button>}
      {pick(zh ? '重新选择' : 'Choose another')}
    </>,
  );
}
