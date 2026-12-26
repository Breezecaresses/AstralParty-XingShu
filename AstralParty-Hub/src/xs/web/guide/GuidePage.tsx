import { PluginSdkGuidePage } from '../../../pages/tools/PluginSdkGuidePage';
import { Page } from '../Page';
import { useZh } from '../shell';
import './guide.css';

/** 插件开发指南。正文是网页和启动器共用的一份，这里只有外框和这套配色。 */
export function GuidePage() {
  const zh = useZh();
  return (
    <Page title={zh ? '插件开发指南' : 'Plugin guide'} className="xsw-wrap xsw-guide">
      <PluginSdkGuidePage web />
    </Page>
  );
}
