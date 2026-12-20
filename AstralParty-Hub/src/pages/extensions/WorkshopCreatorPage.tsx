import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useTranslation } from '../../i18n';
import {
  ArrowLeft,
  CheckCircle2,
  Clock,
  Image as ImageIcon,
  Paintbrush,
  RefreshCw,
  ShieldCheck,
  Upload,
  XCircle,
} from 'lucide-react';
import {
  fetchMyWorkshopProjects,
  isPlatformAdmin,
  openPlatformAuthModal,
  usePlatformAccount,
} from '../../shared/platformAccountClient';
import {
  WORKSHOP_UPLOAD_CHANNEL_PRESETS,
  formatModBytes,
  formatWorkshopChannelName,
  installKindLabel,
  modPlatformSummaryBadge,
  submitWorkshopMod,
  type WorkshopCategory,
  type WorkshopModItem,
  type WorkshopSubmitResponse,
} from '../../shared/workshopClient';
import { SDK_CHANNELS, pluginIdForUpload, sdkSubmissionError, sdkSubmissionFailure, sdkTargets, sdkWorkshopNotice, submissionDefaults, toggleSdkChannel } from './sdkSubmission';
import './extensions.css';

function creatorReviewStatusText(status: string | undefined, zh: boolean): { label: string; color: string; bg: string } {
  switch ((status || 'approved').toLowerCase()) {
    case 'pending':
      return { label: zh ? '审核中（待审核）' : 'Pending', color: '#fbbf24', bg: 'rgba(245, 158, 11, 0.14)' };
    case 'rejected':
      return { label: zh ? '已驳回' : 'Rejected', color: '#f87171', bg: 'rgba(239, 68, 68, 0.14)' };
    case 'unpublished':
      return { label: zh ? '已下架' : 'Unpublished', color: '#94a3b8', bg: 'rgba(148, 163, 184, 0.14)' };
    default:
      return { label: zh ? '已通过' : 'Approved', color: '#34d399', bg: 'rgba(16, 185, 129, 0.14)' };
  }
}

export function WorkshopCreatorPage() {
  const { search } = useLocation();
  return <CreatorForm key={search} search={search} />;
}

function CreatorForm({ search }: { search: string }) {
  const zh = useTranslation().locale === 'zh-CN';
  const platform = usePlatformAccount();
  const isAdmin = isPlatformAdmin(platform.user);

  // Submission form state
  const [subName, setSubName] = useState('');
  const [subAuthor, setSubAuthor] = useState('');
  const [details, setDetails] = useState(() => submissionDefaults(search));
  const { sdk, category, platforms, tags, pluginId, gameVersion } = details;
  const targetInfo = sdk ? sdkTargets(pluginId) : details.targetInfo;
  const [subDescription, setSubDescription] = useState('');
  const [subExternalUrl, setSubExternalUrl] = useState('');
  const [subArchive, setSubArchive] = useState<File | null>(null);
  const [subPreview, setSubPreview] = useState<File | null>(null);
  const [subSubmitting, setSubSubmitting] = useState(false);
  const [subError, setSubError] = useState('');
  const [subResult, setSubResult] = useState<WorkshopSubmitResponse | null>(null);

  // Creator review status list
  const [myProjects, setMyProjects] = useState<WorkshopModItem[]>([]);
  const [myLoading, setMyLoading] = useState(false);
  const [myError, setMyError] = useState('');

  const loadMyProjects = useCallback(async () => {
    if (!platform.user) {
      setMyProjects([]);
      return;
    }
    setMyLoading(true);
    setMyError('');
    try {
      const items = await fetchMyWorkshopProjects();
      setMyProjects(items);
    } catch (err) {
      setMyError(err instanceof Error ? err.message : String(err));
    } finally {
      setMyLoading(false);
    }
  }, [platform.user]);

  useEffect(() => {
    if (platform.user && !subAuthor) {
      setSubAuthor(platform.user.displayName || platform.user.username);
    }
  }, [platform.user, subAuthor]);

  useEffect(() => {
    void loadMyProjects();
  }, [loadMyProjects]);


  const resetSubmissionForm = () => {
    setSubName('');
    setSubAuthor(platform.user?.displayName || platform.user?.username || '');
    setDetails(submissionDefaults(search, true));
    setSubDescription('');
    setSubExternalUrl('');
    setSubArchive(null);
    setSubPreview(null);
    setSubError('');
  };

  const handleSubmitMod = async (e: FormEvent) => {
    e.preventDefault();
    const sdkError = sdkSubmissionError(details, subArchive?.name ?? '', zh);
    if (sdkError) {
      setSubError(sdkError);
      return;
    }
    setSubError('');
    setSubResult(null);
    setSubSubmitting(true);
    try {
      const res = await submitWorkshopMod({
        name: subName,
        author: subAuthor,
        category,
        platforms,
        tags,
        targetInfo,
        gameVersion: sdk ? gameVersion : undefined,
        description: subDescription,
        externalUrl: subExternalUrl,
        archiveFile: subArchive,
        previewFile: subPreview,
        token: platform.token,
      });
      setSubResult(res);
      resetSubmissionForm();
      void loadMyProjects();
    } catch (err) {
      setSubError(err instanceof Error ? err.message : String(err));
    } finally {
      setSubSubmitting(false);
    }
  };

  return (
    <div className="workshop-web-page workshop-creator-page">
      <header className="panel workshop-hero">
        <div className="workshop-hero-copy">
          <div className="workshop-eyebrow"><Paintbrush size={15} /><span>{sdk ? 'XingShu SDK' : zh ? 'CREATOR · 创作与投稿' : 'CREATOR'}</span></div>
          <h1>{sdk ? (zh ? '提交社区插件' : 'Submit a community plugin') : (zh ? '创作者入口' : 'Creator Studio')}</h1>
          <p>{sdk
            ? (zh ? '用 preflight 的结果核对插件身份、实测渠道和发行 ZIP。' : 'Check your plugin ID, tested channels and release ZIP against the preflight summary.')
            : (zh ? '在这里提交你的 Mod、卡牌替换、角色皮肤和语音特效作品，审核通过后展示在模组工坊。' : 'Submit mods, card replacements, character skins or audio and visual effects for review.')}</p>
        </div>
        <Link to={sdk ? '/extensions/plugin-guide' : '/extensions/mods'} className="btn btn-secondary">
          <ArrowLeft size={14} />{sdk ? (zh ? '插件指南' : 'SDK guide') : (zh ? '返回工坊' : 'Back to Workshop')}
        </Link>
      </header>

      <div className="workshop-creator-grid">
        <section className="panel workshop-creator-editor" aria-labelledby="creator-submit-title">
          <header className="workshop-creator-heading">
            <h2 id="creator-submit-title">{zh ? '投稿作品' : 'Project details'}</h2>
            {sdk
              ? <p className="workshop-sdk-notice" role="note">{sdkWorkshopNotice(zh)}</p>
              : <p>{zh ? '填写作品信息，上传文件或提供发布链接。' : 'Provide project details and a file or release link.'}</p>}
          </header>
          <form onSubmit={handleSubmitMod} className="workshop-form workshop-creator-form">
            {subResult ? (
              <div className="workshop-submit-success">
                <CheckCircle2 size={22} />
                <div>
                  <strong>{subResult.message}</strong>
                  <p>{zh ? '投稿编号' : 'Submission'} {subResult.id} · {zh ? installKindLabel(subResult.installKind) : subResult.installKind}</p>
                  {subResult.sha256 && <p>SHA-256：<code>{subResult.sha256}</code></p>}
                </div>
              </div>
            ) : (
              <>
                <div className="workshop-form-row">
                  <label>
                    <span>{zh ? '模组名称 *' : 'Project name *'}</span>
                    <input
                      type="text"
                      required
                      minLength={2}
                      maxLength={80}
                      value={subName}
                      onChange={(e) => setSubName(e.target.value)}
                      placeholder={sdk ? (zh ? '插件展示名称' : 'Your plugin name') : (zh ? '例如：芙兰卡高冷立绘替换 / 优化特效卡面' : 'e.g. Custom card art')}
                    />
                  </label>
                  <label>
                    <span>{zh ? '作者署名 *' : 'Author *'}</span>
                    <input
                      type="text"
                      required
                      minLength={1}
                      maxLength={40}
                      value={subAuthor}
                      onChange={(e) => setSubAuthor(e.target.value)}
                      placeholder={zh ? '你的昵称或署名' : 'Your name or alias'}
                    />
                  </label>
                </div>

                {sdk && (
                  <section className="sdk-submission">
                    <div className="workshop-form-row">
                      <label>
                        <span>{zh ? '插件 ID · 对照 plugin.json *' : 'Plugin ID from plugin.json *'}</span>
                        <input type="text" required maxLength={64} value={pluginId} placeholder="org.yourname.mapnote"
                          onChange={e => setDetails({ ...details, pluginId: e.target.value.trim() })} />
                      </label>
                      <label>
                        <span>{zh ? '实测游戏版本 *' : 'Tested game version *'}</span>
                        <input type="text" required maxLength={24} value={gameVersion} placeholder={zh ? '例如 3.3.0' : 'e.g. 3.3.0'}
                          onChange={e => setDetails({ ...details, gameVersion: e.target.value })} />
                      </label>
                    </div>
                    <p>{zh
                      ? '发布前请替换示例 ID com.example.hello 和默认署名 Community。同 ID 会共用目录和配置，更新同一作品时请沿用原 ID。'
                      : 'Replace the sample ID com.example.hello and default author Community. Identical IDs share files and preferences. Keep the same ID when updating your own plugin.'}</p>
                    <fieldset>
                      <legend>{zh ? '只勾选已实测的渠道 *' : 'Select only the channels you tested *'}</legend>
                      {SDK_CHANNELS.map(channel => (
                        <label key={channel}>
                          <input type="checkbox" value={channel} checked={platforms.split(',').includes(channel)}
                            onChange={() => setDetails(current => ({ ...current, platforms: toggleSdkChannel(current.platforms, channel) }))} />
                          {channel === 'ANDROID_CN' ? (zh ? '安卓国服' : 'Android CN') : formatWorkshopChannelName(channel, zh)}
                        </label>
                      ))}
                    </fieldset>
                  </section>
                )}

                <div className="workshop-form-row">
                  <label>
                    <span>{zh ? '模组分类 *' : 'Category *'}</span>
                    <select
                      value={category}
                      disabled={sdk}
                      onChange={e => setDetails({ ...details, category: e.target.value as Exclude<WorkshopCategory, 'all'> })}
                    >
                      <option value="optimization">{zh ? '优化 Mod' : 'Optimization mod'}</option>
                      <option value="card">{zh ? '卡牌替换' : 'Card replacements'}</option>
                      <option value="skin">{zh ? '角色皮肤' : 'Character skins'}</option>
                      <option value="voice_vfx">{zh ? '语音·特效' : 'Voice & effects'}</option>
                    </select>
                  </label>
                  {sdk ? (
                    <label>
                      <span>{zh ? '插件安装目录' : 'Plugin folder'}</span>
                      <input type="text" readOnly value={targetInfo} placeholder="xingshu/plugins/<id>/" />
                    </label>
                  ) : (
                    <label>
                      <span>{zh ? '适用渠道 *' : 'Channels *'}</span>
                      <select value={platforms} onChange={e => setDetails({ ...details, platforms: e.target.value })}>
                        {WORKSHOP_UPLOAD_CHANNEL_PRESETS.map(opt => (
                          <option key={opt.value} value={opt.value}>{zh ? opt.labelZh : opt.labelEn}</option>
                        ))}
                      </select>
                    </label>
                  )}
                </div>

                <div className={sdk ? '' : 'workshop-form-row'}>
                  <label>
                    <span>{zh ? '标签（逗号分隔，最多 8 个）' : 'Tags (up to 8, comma-separated)'}</span>
                    <input type="text" value={tags} onChange={e => setDetails({ ...details, tags: e.target.value })}
                      placeholder={sdk ? (zh ? '星枢插件, 地图提醒' : 'Plugin, map reminder') : (zh ? '角色皮肤, 莉莉, 轻量化' : 'Skins, Lily, lightweight')} />
                  </label>
                  {!sdk && (
                    <label>
                      <span>{zh ? '替换目标说明（角色、卡牌或 Bundle 名）' : 'Target character, card or bundle'}</span>
                      <input type="text" maxLength={160} value={targetInfo}
                        onChange={e => setDetails({ ...details, targetInfo: e.target.value })}
                        placeholder={zh ? '例如：UT_Hero_Bust_103 / 治疗卡卡面优化' : 'e.g. UT_Hero_Bust_103'} />
                    </label>
                  )}
                </div>

                <label>
                  <span>{zh ? '模组说明 *' : 'Description *'}</span>
                  <textarea
                    rows={3}
                    required
                    minLength={4}
                    maxLength={600}
                    value={subDescription}
                    onChange={(e) => setSubDescription(e.target.value)}
                    placeholder={zh ? '说明具体修改内容、适配版本和注意事项…' : 'Describe the changes, supported versions and limitations…'}
                  />
                </label>

                <div className="workshop-form-row">
                  <label className="workshop-file-input">
                    <span>{zh ? '上传模组压缩包' : 'Upload archive'} ({sdk ? '.zip' : '.zip / .xspkg'}, ≤ 32 MiB)</span>
                    <div className="workshop-file-picker">
                      <Upload size={15} />
                      <span>{subArchive ? `${subArchive.name} (${formatModBytes(subArchive.size)})` : (zh ? '选择本地文件' : 'Choose file')}</span>
                      <input
                        type="file"
                        accept={sdk ? '.zip' : '.zip,.xspkg'}
                        onChange={e => {
                          const file = e.target.files?.[0] ?? null;
                          if (sdk) {
                            setDetails({ ...details, pluginId: pluginIdForUpload(pluginId, subArchive?.name ?? '', file?.name ?? '') });
                          }
                          setSubArchive(file);
                        }}
                      />
                    </div>
                  </label>
                  <label className="workshop-file-input">
                    <span>{zh ? '可选预览图' : 'Optional preview'} (PNG / JPG / WebP, ≤ 2 MiB)</span>
                    <div className="workshop-file-picker">
                      <ImageIcon size={15} />
                      <span>{subPreview ? `${subPreview.name} (${formatModBytes(subPreview.size)})` : (zh ? '选择效果截图' : 'Choose screenshot')}</span>
                      <input
                        type="file"
                        accept="image/png,image/jpeg,image/webp"
                        onChange={(e) => setSubPreview(e.target.files?.[0] || null)}
                      />
                    </div>
                  </label>
                </div>

                <label>
                  <span>{sdk
                    ? (zh ? 'HTTPS 发布链接（仅在工坊明确允许该投稿方式时填写）' : 'HTTPS release link (only if explicitly allowed by the Workshop)')
                    : (zh ? '或填写 HTTPS 外部下载链接（GitHub Release / 网盘外链）' : 'Or provide an HTTPS download link (GitHub Release or file host)')}</span>
                  <input
                    type="url"
                    value={subExternalUrl}
                    onChange={(e) => setSubExternalUrl(e.target.value)}
                    placeholder="https://..."
                  />
                </label>

                <p className="workshop-detail-note">
                  {sdk
                    ? (zh ? '文件名仅用于预填 ID，请对照 plugin.json 确认。上传是否通过、是否支持一键安装，以工坊实际识别和审核为准。' : 'The filename only suggests an ID. Verify it against plugin.json. Acceptance and one-click installation depend on Workshop detection and review.')
                    : (zh ? '工坊支持资源包和托管 C# 插件。上传时会检查托管程序集头、保留文件名和可执行脚本，并记录 SHA-256。代码插件须经人工审核。' : 'The Workshop accepts asset packs and managed C# plugins. It checks managed assembly headers, reserved filenames and executable scripts, and records the SHA-256 digest. Code plugins require manual review.')}
                </p>
              </>
            )}

            {subError && <p role="alert" className="extension-error">{sdk ? sdkSubmissionFailure(subError, zh) : subError}</p>}

            <footer className="workshop-modal-footer">
              <Link
                to="/extensions/mods"
                className="btn btn-secondary"
                aria-disabled={subSubmitting}
                onClick={(event) => { if (subSubmitting) event.preventDefault(); }}
              >
                {zh ? '返回工坊' : 'Back to Workshop'}
              </Link>
              {subResult ? (
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => setSubResult(null)}
                >
                  {zh ? '继续投稿' : 'Submit another project'}
                </button>
              ) : (
                <button type="submit" className="btn btn-primary" disabled={subSubmitting}>
                  <Upload size={14} />
                  {subSubmitting ? (zh ? '正在校验并上传…' : 'Uploading…') : (zh ? '提交投稿' : 'Submit for review')}
                </button>
              )}
            </footer>
          </form>
        </section>

        <aside className="panel workshop-creator-guide" aria-label={zh ? '创作者投稿指南' : 'Submission guide'}>
          <h2>{zh ? '投稿指南' : 'Submission guide'}</h2>
          <ol>
            <li>
              <strong>{zh ? '准备作品' : 'Prepare your project'}</strong>
              <p>{sdk
                ? (zh ? '采用 pack 生成的发行包，根目录只放一个插件 ID 文件夹。请勿上传 SDK 源码包或 dev 测试包。' : 'Use the release archive from pack. Its root contains just one plugin ID folder. Keep the SDK source archive and dev builds local.')
                : (zh ? '请写清适配的游戏版本、渠道和替换目标。托管 C# 插件请选择“优化 Mod”。' : 'List the tested game version, channels and replacement targets. Choose Optimization for managed C# plugins.')}</p>
            </li>
            <li><strong>{zh ? '准备附件' : 'Prepare attachments'}</strong><p>{sdk
              ? (zh ? '发行 ZIP 最大 32 MiB，预览图最大 2 MiB。请勿添加 .xspkg 清单。' : 'Release ZIPs can be up to 32 MiB and previews up to 2 MiB. Omit the .xspkg manifest.')
              : (zh ? '压缩包最大 32 MiB，预览图最大 2 MiB。C# 插件请使用普通 .zip，不要添加 .xspkg 清单。' : 'Archives can be up to 32 MiB and previews up to 2 MiB. Use a standard .zip without an .xspkg manifest for C# plugins.')}</p></li>
            <li><strong>{zh ? '提交审核' : 'Request review'}</strong><p>{zh ? '请保存投稿编号。建议为代码插件附上源码仓库链接，方便管理员审核。通过后作品会在工坊展示。' : 'Keep your submission ID. A source repository link helps admins review code plugins. Approved projects appear in the Workshop.'}</p></li>
          </ol>
          <div className="workshop-creator-credit">
            <h3>{zh ? '创作与署名' : 'Credits'}</h3>
            <p>{zh ? '请使用原创或已获授权的内容，填写作者署名，并在作品说明中注明引用素材的来源和授权要求。' : 'Use original or licensed content. Credit the author and document any third-party sources and terms.'}</p>
            <p>{zh ? '作品与游戏素材遵循各自的许可，星枢项目自身的代码授权条款不替代作品本身的授权。' : 'Project and game assets retain their own licenses, separate from the XingShu code license.'}</p>
          </div>
        </aside>
      </div>

      <section
        className="panel"
        aria-label={zh ? '我的投稿与审核状态' : 'My submissions'}
        style={{ marginTop: 18, padding: 20, display: 'flex', flexDirection: 'column', gap: 14 }}
      >
        <div
          style={{
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
            flexWrap: 'wrap',
            gap: 10,
          }}
        >
          <div>
            <h2 style={{ margin: 0, fontSize: 17 }}>{zh ? '我的投稿与审核状态' : 'My submissions'}</h2>
            <p style={{ margin: '4px 0 0', fontSize: 13, color: 'var(--text-secondary)' }}>
              {isAdmin
                ? (zh ? '你是官方管理员账号，可前往管理后台审阅社区投稿或查看统计数据。' : 'Review submissions or view statistics in the admin panel.')
                : (zh ? '新项目和新版本进入审核后，仅你本人和管理员可见。通过审核后作品将公开。' : 'While under review, new projects and releases are only visible to the creator and admins.')}
            </p>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            {isAdmin && (
              <Link to="/admin" className="btn btn-primary btn-sm">
                <ShieldCheck size={14} />
                {zh ? '进入管理员后台' : 'Open admin panel'}
              </Link>
            )}
            {platform.user ? (
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                disabled={myLoading}
                onClick={() => void loadMyProjects()}
              >
                <RefreshCw size={14} />
                {myLoading ? (zh ? '刷新中…' : 'Refreshing…') : (zh ? '刷新进度' : 'Refresh')}
              </button>
            ) : (
              <button
                type="button"
                className="btn btn-primary btn-sm"
                onClick={() => openPlatformAuthModal('login')}
              >
                {zh ? '登录查看审核进度' : 'Sign in to track reviews'}
              </button>
            )}
          </div>
        </div>

        {myError && <p className="extension-error" style={{ margin: 0 }}>{myError}</p>}

        {platform.user && !myLoading && myProjects.length === 0 && (
          <div style={{ fontSize: 13.5, color: 'var(--text-muted)', padding: '8px 0' }}>
            {zh ? '当前账号还没有关联项目。投稿后可在这里跟踪审核进展。' : 'No projects on this account yet. Track your submitted projects here.'}
          </div>
        )}

        {platform.user && myProjects.length > 0 && (
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(290px, 1fr))', gap: 12 }}>
            {myProjects.map((proj) => {
              const st = creatorReviewStatusText(proj.status, zh);
              const badge = modPlatformSummaryBadge(proj, zh);
              const pendingVers = Number(proj.pendingVersionCount || 0);
              return (
                <article
                  key={proj.id}
                  style={{
                    padding: 14,
                    borderRadius: 12,
                    border: '1px solid var(--border-color)',
                    background: 'var(--bg-secondary)',
                    display: 'flex',
                    flexDirection: 'column',
                    gap: 8,
                  }}
                >
                  <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                    <Link
                      to={`/mod/${encodeURIComponent(proj.slug || proj.id)}`}
                      style={{ fontWeight: 700, fontSize: 14.5, color: 'var(--text-primary)', textDecoration: 'none' }}
                    >
                      {proj.name}
                    </Link>
                    <span
                      style={{
                        display: 'inline-flex',
                        alignItems: 'center',
                        gap: 4,
                        fontSize: 11.5,
                        fontWeight: 700,
                        padding: '2px 8px',
                        borderRadius: 999,
                        color: st.color,
                        background: st.bg,
                        whiteSpace: 'nowrap',
                      }}
                    >
                      {proj.status === 'rejected' ? (
                        <XCircle size={12} />
                      ) : proj.status === 'pending' ? (
                        <Clock size={12} />
                      ) : (
                        <CheckCircle2 size={12} />
                      )}
                      {st.label}
                    </span>
                  </div>

                  <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', fontSize: 12, color: 'var(--text-secondary)' }}>
                    <span>{proj.categoryLabel}</span>
                    <span>· v{proj.version}</span>
                    {badge && <span>· {badge}</span>}
                    {pendingVers > 0 && (
                      <span style={{ color: '#fbbf24', fontWeight: 600 }}>
                        · {zh ? `另有 ${pendingVers} 个版本待审核` : `Pending versions (${pendingVers})`}
                      </span>
                    )}
                  </div>

                  {proj.reviewNote && (
                    <div
                      style={{
                        fontSize: 12,
                        padding: '6px 9px',
                        borderRadius: 8,
                        background: 'rgba(15, 23, 42, 0.35)',
                        color: 'var(--text-secondary)',
                      }}
                    >
                      {zh ? '审核意见' : 'Review'} · {proj.reviewNote}
                    </div>
                  )}

                  <div style={{ display: 'flex', gap: 8, marginTop: 'auto', paddingTop: 4 }}>
                    <Link to={`/mod/${encodeURIComponent(proj.slug || proj.id)}`} className="btn btn-secondary btn-sm">
                      {zh ? '查看详情与版本' : 'View project and versions'}
                    </Link>
                  </div>
                </article>
              );
            })}
          </div>
        )}
      </section>
    </div>
  );
}
