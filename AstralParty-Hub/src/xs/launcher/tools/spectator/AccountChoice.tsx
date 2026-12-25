import type { ManagedAccountInfo, UserOwnedAccountInfo } from '../../../../types/spectatorAccount';
import type { SpectatorAccountMode } from '../../../../pages/spectator/useSpectatorState';
import { Choice, SettingRow } from '../../controls';

/**
 * 用哪个号来观战：自己的小号，或者星枢托管的号。
 * 托管这一块的状态和说明来自服务本身（managedAccountInfo），这里不写死结果。只有“尚未上线”换成自己的说法：
 * 服务给的那句用的是旧名字，和这一页的选项对不上。
 */
export function AccountChoice({
  selectedMode,
  onSelectMode,
  userAccountInfo,
  managedAccountInfo,
  onStartLocalValidation,
  onAllocateSession,
  isZh = true,
}: {
  selectedMode: NonNullable<SpectatorAccountMode>;
  onSelectMode: (mode: NonNullable<SpectatorAccountMode>) => void;
  userAccountInfo?: UserOwnedAccountInfo;
  managedAccountInfo?: ManagedAccountInfo;
  onStartLocalValidation?: () => void;
  onAllocateSession?: () => void;
  isZh?: boolean;
}) {
  const zh = isZh;
  const managedActive = selectedMode === 'XINGSHU_MANAGED';
  const managedStatus = managedAccountInfo?.status ?? 'SERVICE_NOT_CONFIGURED';
  const localValidation = managedAccountInfo?.executionMode === 'LOCAL_VALIDATION';
  const notLive = !localValidation && (managedStatus === 'SERVICE_NOT_CONFIGURED' || managedStatus === 'UNCONFIGURED');
  // 服务给的说明有的不带句号，补上再接着往下写。
  const managedMessage = (managedAccountInfo?.message || (zh ? '尚未获取托管服务的状态。' : 'The managed service has not reported its status yet.')).replace(/(?<![。！？.!?])$/, zh ? '。' : '.');
  // 其余几种状态（离线、等待识别、正在分配……）说明里已经写清楚了，不把状态代号摆出来。
  const managedLabel =
    managedStatus === 'AVAILABLE'
      ? zh
        ? '可用（随时可分配）'
        : 'Available'
      : managedStatus === 'ERROR'
        ? zh
          ? '服务出错'
          : 'Service error'
        : managedStatus === 'IN_USE'
          ? zh
            ? '使用中'
            : 'In use'
          : '';

  /** 小号还没连上时，说一声上次认出来的是谁 */
  const lastSeen = userAccountInfo?.currentSessionPlayerId ? null : userAccountInfo?.lastKnownPlayerId;

  return (
    <div>
      <SettingRow
        title={zh ? '观战账号' : 'Which account spectates'}
        note={
          managedActive
            ? zh
              ? '由星枢提供一个账号代为观战。'
              : 'XingShu provides an account to spectate for you.'
            : zh
              ? `由你自己的小号跟随观战。${lastSeen ? `上次识别的小号是 UID ${lastSeen}。` : ''}`
              : `Your own alt follows your matches.${lastSeen ? ` The alt last seen was UID ${lastSeen}.` : ''}`
        }
      >
        <Choice<NonNullable<SpectatorAccountMode>>
          label={zh ? '观战账号' : 'Which account spectates'}
          value={selectedMode}
          options={[
            ['USER_OWNED', zh ? '自己的小号' : 'My own alt'],
            ['XINGSHU_MANAGED', zh ? '星枢托管的账号' : 'A XingShu-managed account'],
          ]}
          onChange={onSelectMode}
        />
      </SettingRow>

      {managedActive && (
        <div className="xs-spec-managed">
          <p>
            {notLive ? (
              zh ? (
                '托管服务尚未上线。想提前试用，可以开启本机托管验证。'
              ) : (
                'The managed service is not live yet. To try it early, turn on local validation.'
              )
            ) : (
              <>
                {managedLabel && (zh ? `托管服务的状态：${managedLabel}。` : `Managed service: ${managedLabel}. `)}
                {managedMessage}
              </>
            )}
          </p>
          <p className="xs-muted">
            {zh
              ? '本机托管验证使用你记录的小号，在这台电脑上完整试一遍申请账号、自动跟随和显示四家手牌，因此小号的游戏仍需保持运行。'
              : 'Local validation does a full run on this computer with your bound alt: requesting an account, following your match and showing all four hands. The alt’s game still has to be running.'}
          </p>
          {localValidation && managedAccountInfo?.sessionId && (
            <p>
              {zh
                ? `托管账号为 UID ${managedAccountInfo.allocatedPlayerId ?? '（尚未分配）'}，房间 #${managedAccountInfo.currentRoomId ?? '（尚未进入）'}。使用期间请保持这个页面打开。`
                : `Managed account UID ${managedAccountInfo.allocatedPlayerId ?? '(none yet)'}, room #${managedAccountInfo.currentRoomId ?? '(none yet)'}. Keep this page open while you use it.`}
            </p>
          )}
          <div className="xs-chip-row">
            {(managedStatus !== 'AVAILABLE' || !localValidation) && (
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-disabled={localValidation || undefined} onClick={() => !localValidation && onStartLocalValidation?.()}>
                {localValidation ? (zh ? '本机托管验证已开启' : 'Local validation is on') : zh ? '开启本机托管验证' : 'Turn on local validation'}
              </button>
            )}
            {managedStatus === 'AVAILABLE' && (
              <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onAllocateSession}>
                {zh ? '申请托管账号' : 'Request a managed account'}
              </button>
            )}
          </div>
        </div>
      )}
    </div>
  );
}
