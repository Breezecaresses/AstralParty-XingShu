import { Link } from 'react-router-dom';
import { SDK_LINKS } from '../../../pages/tools/pluginSdkGuideData';
import { assetUrl } from '../../../shared/runtime';
import { Mark } from '../../launcher/Glyph';
import { useZh } from '../shell';
import { Shape, SHAPES } from '../shapes';

declare const __COMMUNITY_SDK_ARCHIVE__: string;
/** 正式打包时带着的 SDK。开发预览里没有，改为去看源代码。 */
const archive = typeof __COMMUNITY_SDK_ARCHIVE__ === 'string' ? __COMMUNITY_SDK_ARCHIVE__ : '';

/** 写插件要用的三样：教程、SDK、接口文档。 */
export function Learn() {
  const zh = useZh();
  const away = zh ? '在 GitHub 上打开。' : 'Opens on GitHub.';
  return (
    <section className="xsp-part">
      <h2 className="xs-serif">{zh ? '想写一个插件？' : 'Want to write a plugin?'}</h2>
      <ul className="xsp-learn">
        <li>
          <Link to="/extensions/plugin-guide">
            <span className="xsp-tile"><Shape paths={SHAPES.book} /></span>
            <span className="xsp-what"><strong>{zh ? '开发你的第一个插件' : 'Make your first plugin'}</strong><small>{zh ? '从准备环境、试跑示例，到打包投稿。' : 'From setting up and running the example to packing and sending it.'}</small></span>
          </Link>
        </li>
        <li>
          <a {...(archive ? { href: assetUrl(archive), download: 'XingShu-SDK.zip' } : { href: SDK_LINKS.source, target: '_blank', rel: 'noreferrer' })}>
            <span className="xsp-tile"><Shape paths={SHAPES.download} /></span>
            <span className="xsp-what"><strong>{zh ? '下载 SDK' : 'Download the SDK'}</strong><small>{archive ? (zh ? '可视化工具和示例项目都在里面。' : 'It includes the visual designer and an example project.') : away}</small></span>
          </a>
        </li>
        <li>
          <a href={SDK_LINKS.docs} target="_blank" rel="noreferrer">
            <span className="xsp-tile"><Mark name="out" /></span>
            <span className="xsp-what"><strong>{zh ? '接口文档' : 'API reference'}</strong><small>{away}</small></span>
          </a>
        </li>
      </ul>
    </section>
  );
}
