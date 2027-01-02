import type { ComponentType } from 'react';
import { createBrowserRouter, redirect, type LoaderFunctionArgs, type RouteObject } from 'react-router-dom';
import { routerBasename } from '../shared/runtime';
import { NotFound, PageFailure, PageLoading } from '../xs/web/states';
import { ensureCatalog } from '../xs/web/mods/catalogStore';
import { botFeedbackRedirectOf } from '../xs/web/bot/facts';
import { WebShell } from '../xs/web/WebShell';
import { Reopen } from './missed';
import { movedTo, OLD_ADDRESSES } from './oldAddresses';

/**
 * 网页的地址。启动器有自己的一份，在 LauncherApp.tsx。
 * 每一页的代码到要去的时候才载入；载入完再换页，中间旧页面还在，不会闪一下空白。
 */

type Load<K extends string> = () => Promise<Record<K, ComponentType>>;

/**
 * 有一份代码或样式没有取到。样式只取一次，没取到的以后不会再取，也不报错，进那一页就是一堆没有排版的字。
 * 所以从这时起，去还没有载入过的页面都要整页重新载入，全部重新取：照常换过去，由 PageFailure 重新载入，地址和历史都不会错。
 */
let broken = false;
window.addEventListener('vite:preloadError', () => {
  broken = true;
});

function whole() {
  if (broken) throw new Reopen('有一份代码没有取到，要整页重新载入');
}

const page = <K extends string>(load: Load<K>, name: K) => async () => {
  whole();
  return { Component: (await load())[name] };
};

/** 直接打开旧地址的，# 后面那一段也带过去（#cmd-login 指着某一条指令）：loader 拿到的地址里没有它。 */
const moved = ([from, to]: readonly [string, string]): RouteObject => ({
  path: from,
  loader: ({ request, params }) => redirect(movedTo(to, request.url, params) + (new URL(request.url).pathname === window.location.pathname ? window.location.hash : '')),
});

// 只在确实进入页面时取数据。悬停链接只运行 lazy，页内改筛选由原组件防抖。
function homeLoader() {
  ensureCatalog();
  return null;
}

function statsLoader({ request }: LoaderFunctionArgs) {
  void import('../xs/web/stats/prefetch').then(({ preloadStats }) => {
    if (!request.signal.aborted) preloadStats(new URL(request.url).searchParams, request.signal);
  }).catch(() => { /* 预读失败由页面按正常路径加载。 */ });
  return null;
}

/** 旧链接 /bot?section=feedback（含 /bot-guide?section=feedback）统一转到许愿反馈下的 Bot 反馈页。 */
function botLoader({ request }: LoaderFunctionArgs) {
  const target = botFeedbackRedirectOf(new URL(request.url).search);
  return target ? redirect(target) : null;
}

const routes: RouteObject[] = [
  {
    element: <WebShell />,
    errorElement: <PageFailure />,
    children: [
      {
        errorElement: <PageFailure />,
        hydrateFallbackElement: <PageLoading />,
        children: [
          { path: 'dashboard', lazy: page(() => import('../xs/web/home/HomePage'), 'HomePage'), loader: homeLoader, shouldRevalidate: () => false },
          { path: 'extensions/mods', lazy: page(() => import('../xs/web/home/HomePage'), 'HomePage'), loader: homeLoader, shouldRevalidate: () => false },
          { path: 'mod/:modId', lazy: page(() => import('../xs/web/mod/ModPage'), 'ModPage') },
          { path: 'author/:authorKey', lazy: page(() => import('../xs/web/author/AuthorPage'), 'AuthorPage') },
          { path: 'account', lazy: page(() => import('../xs/web/account/AccountPage'), 'AccountPage') },
          { path: 'platform-account', lazy: page(() => import('../xs/web/account/AccountPage'), 'AccountPage') },
          { path: 'player/card', lazy: page(() => import('../xs/web/account/record/CardPage'), 'CardPage') },
          { path: 'stats', lazy: page(() => import('../xs/web/stats/StatsPage'), 'StatsPage'), loader: statsLoader, shouldRevalidate: () => false },
          { path: 'stats/me', lazy: page(() => import('../xs/web/stats/me/MePage'), 'MePage') },
          { path: 'wishes', lazy: page(() => import('../xs/web/wishes/WishesPage'), 'WishesPage') },
          { path: 'feedback', lazy: page(() => import('../xs/web/wishes/WishesPage'), 'WishesPage') },
          { path: 'bot-feedback', lazy: page(() => import('../xs/web/wishes/WishesPage'), 'WishesPage') },
          { path: 'bot', lazy: page(() => import('../xs/web/bot/BotPage'), 'BotPage'), loader: botLoader },
          { path: 'player/replay', lazy: page(() => import('../xs/web/replay/ReplayPage'), 'ReplayPage') },
          { path: 'extensions/creator', lazy: page(() => import('../xs/web/publish/PublishPage'), 'PublishPage') },
          { path: 'admin', lazy: page(() => import('../xs/web/admin/AdminPage'), 'AdminPage') },
          { path: 'extensions/plugin-guide', lazy: page(() => import('../xs/web/guide/GuidePage'), 'GuidePage') },

          { index: true, loader: ({ request }) => redirect(movedTo('/dashboard', request.url)) },
          ...OLD_ADDRESSES.map(moved),
          { path: '*', element: <NotFound /> },
        ],
      },
    ],
  },
];

export const router = createBrowserRouter(routes, { basename: routerBasename() });
