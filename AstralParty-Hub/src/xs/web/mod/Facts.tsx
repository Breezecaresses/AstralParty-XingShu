import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { resolveLicenseInfo } from '../../../shared/licenseCatalog';
import { Mark } from '../../launcher/Glyph';
import type { WebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { linkOf, siteOf } from './site';

/** 右边一栏：标签和不影响装不装、但总有人要查的资料。版本、平台和下载次数在最上面一屏。官方模组的标签、改动的文件和原帖都用不上，只写许可证和编号。 */
export function Facts({ mod }: { mod: WebMod }) {
  const zh = useZh();
  const { item } = mod;
  const license = resolveLicenseInfo(item.license);
  // 社区自己的两种写法、作者自己写的那段，后面的网址只是参考，不是说用的就是那一份：另写一行，说清楚指向哪里。
  const loose = license.category === 'community' || license.category === 'custom';
  const label = zh ? license.officialLabelZh : license.officialLabelEn;
  const named = !item.license?.trim() ? (zh ? '未写明' : 'Not specified') : !zh && license.category === 'community' ? license.fullNameEn : license.displayName;
  const terms = (text: string) => license.officialUrl && <a href={license.officialUrl} target="_blank" rel="noreferrer">{text}<Mark name="out" /></a>;
  const outside = linkOf(item.externalUrl);
  const rows: Array<[string, ReactNode]> = [];

  if (![mod.head, mod.title].includes(item.name.trim())) rows.push([zh ? '完整名称' : 'Full name', item.name]);
  rows.push([
    zh ? '许可证' : 'License',
    <>
      {(!loose && terms(named)) || named}
      {(zh ? license.summaryZh : license.summaryEn) && <small>{zh ? license.summaryZh : license.summaryEn}</small>}
      {loose && label && terms(label) && <small>{terms(label)}</small>}
    </>,
  ]);
  if (!mod.official && item.targetInfo?.trim()) rows.push([zh ? '会修改' : 'Changes', item.targetInfo]);
  if (!mod.official && outside) rows.push([zh ? '原帖' : 'Original post', <a key="out" href={outside} target="_blank" rel="noreferrer nofollow ugc">{siteOf(outside)}<Mark name="out" /></a>]);
  // 在启动器里搜它、向别人说是哪一个，都用得上。
  rows.push([zh ? '模组编号' : 'Mod ID', <code key="id">{mod.id}</code>]);

  return (
    <>
      {!mod.official && mod.tags.length > 0 && (
        <section className="xsd-part" aria-labelledby="xsd-tags">
          <h2 id="xsd-tags" className="xs-serif">{zh ? '标签' : 'Tags'}</h2>
          <ul className="xsd-tags">{mod.tags.map((tag) => <li key={tag}><Link to={`/dashboard?tag=${encodeURIComponent(tag)}`}>{tag}</Link></li>)}</ul>
        </section>
      )}
      <section id="facts" className="xsd-part" aria-labelledby="xsd-facts">
        <h2 id="xsd-facts" className="xs-serif">{zh ? '资料' : 'Details'}</h2>
        <dl>{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
      </section>
    </>
  );
}
