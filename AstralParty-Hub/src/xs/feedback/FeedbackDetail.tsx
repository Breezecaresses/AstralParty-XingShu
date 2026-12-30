import { Link } from 'react-router-dom';
import type { PluginFeedbackItem } from '../../shared/platformAccountClient';
import { Mark } from '../launcher/Glyph';
import { Avatar } from '../web/Avatar';
import { Ago } from '../web/mod/Ago';
import { Once } from '../web/Once';
import { useZh } from '../web/shell';
import { TwoStep } from '../web/TwoStep';
import { fbKindName, fbPlatformName, fbStatusName } from './facts';

/** 一条反馈的全文、官方回复和能对它做的事。hasModPage：清单里有这个模组，名字才能点过去。 */
export function FeedbackDetail({
  item,
  busy,
  onVote,
  onHandle,
  onDelete,
  hasModPage,
}: {
  item: PluginFeedbackItem;
  busy: boolean;
  onVote: () => void;
  onHandle: () => void;
  onDelete: () => void;
  hasModPage: boolean;
}) {
  const zh = useZh();
  return (
    <>
      <div className="xsws-ins-head">
        <span className="xsws-badge" data-status={item.status}>
          <i className="xsws-step" data-status={item.status} aria-hidden="true" />
          {fbStatusName(item.status, zh)}
        </span>
        <span className="xsws-badge">{fbKindName(item.kind, zh)}</span>
      </div>
      <h3 className="xs-serif">{item.title}</h3>
      <div className="xsws-ins-author">
        <span className="xsws-ins-author-who">
          <Avatar name={item.authorName} url={item.authorAvatarUrl} size={22} />
          {item.authorName}
          {item.canManage && item.authorUid !== null && <span>UID {item.authorUid}</span>}
        </span>
        <span>{fbPlatformName(item.platform, zh)}</span>
        {item.appVersion && <span>{item.appVersion}</span>}
        <Ago at={item.createdAt} />
      </div>
      {item.targetModName && (
        <div className="xsws-ins-ref">
          <strong>{zh ? '哪里有问题' : 'Affected'}</strong>
          {hasModPage && item.targetModId ? (
            <Link className="xs-link" to={`/mod/${encodeURIComponent(item.targetModId)}`}>
              {item.targetModName}
              <Mark name="go" />
            </Link>
          ) : (
            item.targetModName
          )}
        </div>
      )}
      <p className="xsws-ins-detail">{item.detail}</p>
      {item.adminReply ? (
        <div className="xsws-ins-reply">
          <div className="xsws-ins-reply-head">
            <span>{item.repliedBy || (zh ? '星枢官方' : 'XingShu')}</span>
            {item.repliedAt > 0 && <Ago at={item.repliedAt} />}
          </div>
          <p>{item.adminReply}</p>
        </div>
      ) : (
        <div className="xsws-ins-ref">
          {item.status === 'open'
            ? zh ? '已收到，尚未回复。' : 'Received. No reply yet.'
            : zh ? `${fbStatusName(item.status, zh)}，没有写回复。` : `${fbStatusName(item.status, zh)}. No reply was written.`}
        </div>
      )}
      {item.canManage && item.contact && (
        <div className="xsws-ins-contact">
          <strong>{zh ? '联系方式（仅管理员可见）：' : 'Contact (admins only): '}</strong>
          {item.contact}
        </div>
      )}
      <div className="xsws-ins-acts">
        <Once className="xsws-vote" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <Mark name={item.viewerVoted ? 'check' : 'plus'} />
          {zh ? '我也是' : 'Me too'}
          <b>{item.upvotes}</b>
        </Once>
        {item.canManage && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onHandle}>
            {item.adminReply ? (zh ? '修改回复' : 'Edit reply') : zh ? '处理这一条' : 'Respond'}
          </button>
        )}
        {item.canDelete && (
          <TwoStep
            className="xs-btn xs-btn--quiet xs-btn--sm"
            label={zh ? '删除' : 'Delete'}
            sure={zh ? '确定删除？' : 'Delete?'}
            busy={busy}
            onSure={onDelete}
          />
        )}
      </div>
    </>
  );
}
