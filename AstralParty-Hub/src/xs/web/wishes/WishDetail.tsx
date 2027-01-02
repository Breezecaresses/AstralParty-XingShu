import { Link } from 'react-router-dom';
import type { ModWishItem } from '../../../shared/platformAccountClient';
import { Mark } from '../../launcher/Glyph';
import { Avatar } from '../Avatar';
import { Ago } from '../mod/Ago';
import { Once } from '../Once';
import { useZh } from '../shell';
import { TwoStep } from '../TwoStep';
import { wishCategoryName, wishPlatformName, wishStatusName } from './facts';

/** 一个愿望的全文、官方回复和能对它做的事，网页和启动器共用。 */
export function WishDetail({
  item,
  busy,
  onVote,
  onHandle,
  onDelete,
  linkedModName,
  hasModPage = true,
  onOpenMod,
}: {
  item: ModWishItem;
  busy: boolean;
  onVote: () => void;
  onHandle: () => void;
  onDelete: () => void;
  linkedModName?: string;
  hasModPage?: boolean;
  onOpenMod?: () => void;
}) {
  const zh = useZh();
  return (
    <>
      <div className="xsws-ins-head">
        <span className="xsws-ins-cat" data-type={item.category}>
          {wishCategoryName(item.category, zh)}
        </span>
        <span className="xsws-badge" data-status={item.status}>
          <i className="xsws-step" data-status={item.status} aria-hidden="true" />
          {wishStatusName(item.status, zh)}
        </span>
      </div>
      <h3 className="xs-serif">{item.title}</h3>
      <div className="xsws-ins-author">
        <span className="xsws-ins-author-who">
          <Avatar name={item.authorName} url={item.authorAvatarUrl} size={22} />
          {item.authorName}
        </span>
        <span>{wishPlatformName(item.platform, zh)}</span>
        <Ago at={item.createdAt} />
      </div>
      <p className="xsws-ins-detail">{item.detail}</p>
      {item.referenceNote && (
        <div className="xsws-ins-ref">
          <strong>{zh ? '灵感参考' : 'Reference'}</strong>
          {item.referenceNote}
        </div>
      )}
      {item.adminReply && (
        <div className="xsws-ins-reply">
          <div className="xsws-ins-reply-head">
            <span>{item.repliedBy || (zh ? '星枢官方' : 'XingShu')}</span>
            {item.repliedAt > 0 && <Ago at={item.repliedAt} />}
          </div>
          <p>{item.adminReply}</p>
        </div>
      )}
      {item.implementedModId && hasModPage && (
        <Link className="xs-btn xs-btn--primary" to={`/mod/${encodeURIComponent(item.implementedModId)}`} onClick={onOpenMod}>
          {linkedModName ? (zh ? `去装已实装模组：${linkedModName}` : `Open shipped mod: ${linkedModName}`) : zh ? '查看已实装模组' : 'Open shipped mod'}
          <Mark name="go" />
        </Link>
      )}
      <div className="xsws-ins-acts">
        <Once className="xsws-vote" aria-pressed={item.viewerVoted} aria-busy={busy || undefined} onPick={onVote}>
          <Mark name={item.viewerVoted ? 'check' : 'plus'} />
          {item.viewerVoted ? (zh ? '已想要' : 'Voted') : zh ? '我也想要' : 'Want this'}
          <b>{item.upvotes}</b>
        </Once>
        {item.canManage && (
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onHandle}>
            {zh ? '更新进度' : 'Update'}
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
