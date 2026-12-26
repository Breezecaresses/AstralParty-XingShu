import { lazy, Suspense, useMemo, useState } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { isPlatformAdmin, openPlatformAuthModal, usePlatformAccount } from '../../../shared/platformAccountClient';
import type { WorkshopModItem } from '../../../shared/workshopClient';
import { toWebMod } from '../mods/webMod';
import { Page } from '../Page';
import { useZh } from '../shell';
import { Notice } from '../states';
import { Look } from './Look';
import { Strip } from './Strip';
import { useModDetail } from './useModDetail';
import { canManage } from './manage/rules';
import type { Who } from './manage/useManage';
import './mod.css';
import './strip.css';
import './page.css';

// 作者管理自己的模组。玩家用不到，不跟着这一页一起下载。
const ManagePage = lazy(async () => ({ default: (await import('./manage/ManagePage')).ManagePage }));

function Reading({ title }: { title?: string }) {
  const zh = useZh();
  return <Page title={title}><p className="xsw-first-load" role="status">{zh ? '正在读取…' : 'Loading…'}</p></Page>;
}

function Failed({ reload }: { reload: () => void }) {
  const zh = useZh();
  return (
    <Page title={zh ? '没有读到这个模组' : 'Mod did not load'}>
      <Notice title={zh ? '这个模组没有读到。' : 'This mod did not load.'} text={zh ? '请检查网络连接，然后重新读取。' : 'Check your connection and try again.'}>
        <button type="button" className="xs-btn xs-btn--primary" onClick={reload}>{zh ? '重新读取' : 'Try again'}</button>
        <Link className="xs-btn xs-btn--outline" to="/dashboard">{zh ? '查看其他模组' : 'See other mods'}</Link>
      </Notice>
    </Page>
  );
}

/** 点“管理这个模组”时，那一屏的代码可能还在路上。这一页先留着，载入好了再换，不闪一下“正在读取”。 */
export function ModPage() {
  return <Suspense fallback={<Reading />}><Screen /></Suspense>;
}

/** 看地址和身份，决定画哪一屏：管理界面、玩家看的那一页，或者一句说明。 */
function Screen() {
  const zh = useZh();
  const { modId = '' } = useParams();
  const { search } = useLocation();
  const { user, token, loaded } = usePlatformAccount();
  const detail = useModDetail(modId);
  const { item, full, asked, current, problem, reload, remember } = detail;
  const mod = useMemo(() => item && toWebMod(item, zh), [item, zh]);
  /** 管理界面里有没保存的内容时，它正在改的那一份。登录过期了、换成了别人的账号，靠它把那一屏留住。 */
  const [held, setHeld] = useState<WorkshopModItem | null>(null);

  const settings = new URLSearchParams(search).get('tab') === 'settings';
  // 管理员也能管理别人的模组。
  const may = Boolean(item && canManage(item, user, isPlatformAdmin(user)));
  // 登录状态没有读回来、没有按现在的账号读过之前，看不出是不是作者。
  const sure = Boolean(item?.viewerState?.isOwner) || (loaded && (!token || asked));
  const mine = full && may && sure;
  // 读的时候断了网、还没有读完的，先不说“不是作者”。
  const other = asked && problem !== 'failed' && !(user && held?.ownerUserId === user.id);
  const who: Who = mine ? 'author' : token ? (other ? 'other' : 'unsure') : loaded ? 'out' : 'unsure';
  // 填了一半的一直留着，不管现在登录的是谁：换回原来的账号就能接着保存。
  const editing = settings ? (mine ? item : held && [held.id, held.slug].includes(modId) ? held : null) : null;
  const signIn = <button type="button" className="xs-btn xs-btn--primary" onClick={() => openPlatformAuthModal('login')}>{zh ? '登录' : 'Sign in'}</button>;

  if (editing) return <ManagePage key={editing.id} item={editing} who={who} remember={remember} reload={reload} hold={setHeld} />;
  // 要管理，但还不知道是不是作者：先等着，不闪一下玩家看的那一页，也不急着说找不到。
  if (settings && !sure && !(asked && problem)) return <Reading title={mod?.title} />;
  if (!mod || !item) {
    if (problem === 'missing') {
      // 没有上架的模组，作者自己不登录也看不到。
      const mine = settings && !token;
      return (
        <Page title={zh ? '找不到这个模组' : 'Mod not found'}>
          <Notice
            title={zh ? '没有找到这个模组。' : 'This mod is not here.'}
            text={mine
              ? (zh ? '地址可能写错了。如果它还没有上架，登录作者账号后才能看到和管理。' : 'The address may be wrong. If the mod is not public yet, sign in with the author’s account to see and manage it.')
              : zh ? '地址可能写错了，也可能是作者把它下架了，或者还没有通过审核。' : 'The address may be wrong, or the mod was taken down or is still under review.'}
          >
            {mine && signIn}
            <Link className={`xs-btn ${mine ? 'xs-btn--outline' : 'xs-btn--primary'}`} to="/dashboard">{zh ? '查看其他模组' : 'See other mods'}</Link>
          </Notice>
        </Page>
      );
    }
    if (problem) return <Failed reload={reload} />;
    return (
      <Page className="xsd">
        <Strip mod={null} />
        <p className="xsw-wrap xsd-first" role="status">{zh ? '正在读取…' : 'Loading…'}</p>
      </Page>
    );
  }
  // 登录了，按这个账号却没有读到完整的内容：看不出是不是作者，也没有东西可以改。
  if (settings && token && !current) return problem ? <Failed reload={reload} /> : <Reading title={mod.title} />;

  return (
    <Page title={mod.title} className="xsd">
      <Strip mod={mod} />
      <Look key={item.id} item={item} mod={mod} detail={detail}>
        {settings && (
          <div className="xsw-wrap">
            <section className="xs-note xsd-review">
              <p>{zh ? '登录作者账号后可以管理这个模组。' : 'Sign in with the author’s account to manage this mod.'}</p>
              {!token && <div className="xsw-acts">{signIn}</div>}
            </section>
          </div>
        )}
      </Look>
    </Page>
  );
}
