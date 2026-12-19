import { isTauriRuntime } from '../../shared/runtime';
import { WebCloudLoginCard } from '../../components/WebCloudLoginCard';
import { CloudLoginCard } from './CloudLoginCard';
import type { CloudPanel } from './CloudLoginControls';

export function GameCloudAccess({ isZh, ...panel }: CloudPanel & { isZh: boolean }) {
  return isTauriRuntime()
    ? <CloudLoginCard isZh={isZh} panel={panel} />
    : <WebCloudLoginCard isZh={isZh} panel={panel} />;
}
