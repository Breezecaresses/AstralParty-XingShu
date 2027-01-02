import React from "react";
import ReactDOM from "react-dom/client";
import { isTauriRuntime } from "./shared/runtime";

if (typeof window !== "undefined" && (isTauriRuntime() || import.meta.env.MODE === "launcher")) {
  window.addEventListener(
    "contextmenu",
    (event) => {
      const target = event.target instanceof Element ? event.target : null;
      if (target?.closest('input, textarea, [contenteditable="true"]')) return;
      if (window.getSelection()?.toString().trim()) return;
      event.preventDefault();
    },
    { capture: true },
  );
}

const isSplashWindow =
  import.meta.env.MODE === "launcher" &&
  typeof window !== "undefined" &&
  new URLSearchParams(window.location.search).get("window") === "splash";

if (isSplashWindow && typeof document !== "undefined") {
  document.documentElement.classList.add("xingshu-splash-window");
  document.documentElement.style.background = "transparent";
  document.body.classList.add("xingshu-splash-window");
  document.body.style.background = "transparent";
}

// 桌面上的悬浮球和它的小窗一直开着，只取自己用得到的，不把整个启动器读进来。
const deskWindow =
  import.meta.env.MODE === "launcher" && typeof window !== "undefined"
    ? (["desk-ball", "desk-ball-panel"] as const).find((name) => name === new URLSearchParams(window.location.search).get("window"))
    : undefined;
if (deskWindow) document.documentElement.classList.add("xingshu-desk-ball");

async function mount(root: ReactDOM.Root) {
  try {
    if (import.meta.env.MODE === "launcher" && deskWindow) {
      const { I18nProvider } = await import("./i18n");
      const View =
        deskWindow === "desk-ball"
          ? (await import("./xs/launcher/ball/DeskBall")).DeskBall
          : (await import("./xs/launcher/ball/DeskPanel")).DeskPanel;
      root.render(
        <React.StrictMode>
          <I18nProvider>
            <View />
          </I18nProvider>
        </React.StrictMode>,
      );
      return;
    }

    if (import.meta.env.MODE === "launcher" && isSplashWindow) {
      const { SplashWindow } = await import("./xs/launcher/splash/Splash");
      root.render(
        <React.StrictMode>
          <SplashWindow />
        </React.StrictMode>,
      );
      return;
    }

    const { default: App } = import.meta.env.MODE === "launcher"
      ? await import("./app/LauncherApp")
      : await import("./App");
    root.render(
      <React.StrictMode>
        <App />
      </React.StrictMode>,
    );
  } catch {
    if (isSplashWindow) {
      try {
        const { invoke } = await import("@tauri-apps/api/core");
        await invoke("finish_splash_and_show_main");
      } catch {
        // Ignore if not running in Tauri runtime.
      }
      return;
    }
    // 这两个窗口只有球那么大，放不下下面这句话。
    if (deskWindow) return;
    const zh = navigator.language.toLowerCase().startsWith("zh");
    root.render(
      <main style={{ padding: 32, fontFamily: "system-ui, sans-serif" }}>
        <p role="alert">{zh ? "星枢界面加载失败，请重试。" : "XingShu could not load. Please retry."}</p>
        <button type="button" onClick={() => window.location.reload()}>{zh ? "重新加载" : "Reload"}</button>
      </main>,
    );
  }
}

const rootEl = document.getElementById("root");
if (rootEl) void mount(ReactDOM.createRoot(rootEl));
