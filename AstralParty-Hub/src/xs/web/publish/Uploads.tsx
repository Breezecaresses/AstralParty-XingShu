import { useMemo } from 'react';
import { Link } from 'react-router-dom';
import { isPlatformAdmin, openPlatformAuthModal, usePlatformAccount, type PlatformUser } from '../../../shared/platformAccountClient';
import { Missed } from '../account/Missed';
import { isOwn } from '../account/rules';
import { useMine } from '../account/useMine';
import { Reread } from '../account/Wait';
import { MINE } from '../mod/manage/rules';
import { ModFace } from '../mods/Face';
import { paintOf } from '../mods/types';
import { tellApart, toWebMod } from '../mods/webMod';
import { useZh } from '../shell';
import { useOnce } from '../useOnce';
import { isBad, isRefused, lineOf, stageOf } from './rules';
import { Steps } from './Steps';

/** 自己的投稿里要留意的：没有通过的、被下架的、正在审核的。已经上架的在“我的模组”里，这里不重复列。 */
function List({ user }: { user: PlatformUser }) {
  const zh = useZh();
  const { items, busy, trouble, round, again } = useMine(user.id);
  const retry = useOnce(again);
  const own = useMemo(() => tellApart((items ?? []).filter((item) => isOwn(item, user)).map((item) => toWebMod(item, zh))), [items, user, zh]);
  const rows = useMemo(() => {
    const some = own.flatMap((mod) => {
      const stage = stageOf(mod.item);
      return stage ? [{ mod, stage }] : [];
    });
    return [...some.filter(({ stage }) => isBad(stage)), ...some.filter(({ stage }) => !isBad(stage))];
  }, [own]);

  if (!items) {
    return (
      <div className="xsp-none">
        <p role="status">{trouble ? `${zh ? '没有读到你的投稿。' : 'Your mods did not load. '}${trouble}` : zh ? '正在读取你的投稿…' : 'Loading your mods…'}</p>
        {trouble && <button type="button" className="xs-btn xs-btn--outline" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '重新读取' : 'Try again'}</button>}
      </div>
    );
  }
  return (
    <>
      {rows.length > 0 ? (
        <ul className="xsp-rows">
          {rows.map(({ mod, stage }) => (
            <li key={mod.id}>
              <Link to={`${mod.to}?tab=settings${isRefused(stage) ? '#xsm-version' : ''}`} data-type={paintOf(mod.kind)}>
                <span className="xsp-tile" aria-hidden="true"><ModFace mod={mod} /></span>
                <span className="xsp-what">
                  <strong>{mod.title}</strong>
                  <small>{lineOf(mod.item, stage, zh)}</small>
                </span>
                <Steps stage={stage} />
                <span className="xsp-go">{isRefused(stage) ? (zh ? '上传新版本' : 'Upload a new version') : zh ? '管理' : 'Manage'}</span>
              </Link>
            </li>
          ))}
        </ul>
      ) : (
        <div className="xsp-none">
          <p>{own.length ? (zh ? '没有正在审核的投稿。' : 'Nothing is in review.') : zh ? '还没有投过稿。投稿以后，在这里查看审核进度。' : 'Nothing sent yet. Once you publish a mod, its review shows up here.'}</p>
        </div>
      )}
      {trouble && <p className="xsw-error" role="status">{zh ? '没有读到最新的进度，上面是上次读到的。' : 'The latest state did not load. This is the last one that did.'}</p>}
      <p className="xsp-all">
        {own.length > 0 && <Link className="xs-link" to={MINE}>{zh ? `查看全部 ${own.length} 个模组` : `See all ${own.length} of your mods`}</Link>}
        {isPlatformAdmin(user) && <Link className="xs-link" to="/admin">{zh ? '前往管理后台' : 'Go to the admin page'}</Link>}
        {own.length > 0 && <button type="button" className="xs-link" aria-busy={busy || undefined} {...retry}>{busy ? (zh ? '正在读取…' : 'Loading…') : zh ? '刷新进度' : 'Refresh'}</button>}
        <span role="status">{round > 0 && !busy && !trouble && (zh ? '已是最新的进度。' : 'Up to date.')}</span>
      </p>
    </>
  );
}

export function Uploads() {
  const zh = useZh();
  const { user, token, loaded, recoveryPending } = usePlatformAccount();
  const waiting = !recoveryPending && (Boolean(token) || !loaded);
  return (
    <section className="xsp-part">
      <h2 className="xs-serif">{zh ? '你的投稿' : 'Your mods'}</h2>
      {user ? <><Missed user={user.id} /><List key={user.id} user={user} /></> : (
        <div className="xsp-none">
          <p>{recoveryPending ? (zh ? '登录没能恢复，因此没有读到你的投稿。' : 'Your sign-in was not restored, so your mods did not load.') : waiting ? (zh ? '正在读取你的投稿…' : 'Loading your mods…') : zh ? '登录以后，在这里查看审核进度。' : 'Sign in to follow the review of your mods here.'}</p>
          {recoveryPending ? <Reread /> : !waiting && <button type="button" className="xs-btn xs-btn--outline" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录' : 'Sign in'}</button>}
        </div>
      )}
    </section>
  );
}
