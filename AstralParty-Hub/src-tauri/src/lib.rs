pub mod application;
pub mod commands;
pub mod diagnostics;
pub mod domain;
pub mod game;
mod game_front;
pub mod game_library;
pub mod game_replay;
pub mod room_auto_enter;
pub mod extension_center;
pub mod install;
pub mod packages;
pub mod platform;
pub mod providers;
mod runtime_record;
pub mod security;
pub mod storage;
pub mod xing_shu;

pub mod desktop_host;
#[cfg(feature = "web-ui")]
pub mod android_installer;
#[cfg(feature = "web-ui")]
pub mod external_mods;
#[cfg(feature = "web-ui")]
mod other_loaders;
#[cfg(feature = "web-ui")]
pub mod dropped_mods;
#[cfg(feature = "web-ui")]
pub mod mod_inspector;
#[cfg(feature = "web-ui")]
mod game_art;
#[cfg(feature = "web-ui")]
mod game_speed;
#[cfg(feature = "web-ui")]
mod system_clock;
#[cfg(feature = "web-ui")]
pub mod workshop;
#[cfg(feature = "web-ui")]
pub mod app_update;
#[cfg(feature = "web-ui")]
pub mod cache_cleanup;
#[cfg(feature = "web-ui")]
pub mod account_login;
#[cfg(feature = "web-ui")]
mod credit_proxy;
#[cfg(feature = "web-ui")]
pub mod deep_link;
#[cfg(feature = "web-ui")]
mod single_instance;
#[cfg(feature = "web-ui")]
pub mod launcher;
#[cfg(feature = "web-ui")]
pub mod launcher_notice;
#[cfg(feature = "web-ui")]
mod runtime_adapt;
#[cfg(feature = "web-ui")]
mod runtime_prefetch;
#[cfg(feature = "web-ui")]
pub mod setting_fui_patcher;
#[cfg(feature = "web-ui")]
pub mod native_anti_censor;
#[cfg(feature = "web-ui")]
pub mod in_game_room;
#[cfg(feature = "web-ui")]
pub mod customize;
#[cfg(feature = "web-ui")]
mod remote_content;
#[cfg(feature = "web-ui")]
mod mod_resources;
#[cfg(feature = "web-ui")]
mod desk_ball;

#[cfg(feature = "web-ui")]
mod web_host {
use super::*;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::Arc;
use std::time::Duration;
use tauri::menu::{CheckMenuItem, CheckMenuItemBuilder, MenuBuilder};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::{Emitter, Manager, WebviewUrl, WebviewWindowBuilder};
use tracing::{info, warn};

const MAIN_TRAY_ID: &str = "main-tray";
static TRAY_QUIT_ACKED: AtomicBool = AtomicBool::new(false);

pub(crate) fn hide_main_tray(app: &tauri::AppHandle) {
    if let Some(tray) = app.tray_by_id(MAIN_TRAY_ID) {
        let _ = tray.set_visible(false);
    }
}

pub(crate) fn show_main_window(app: &tauri::AppHandle) {
    if let Some(state) = app.try_state::<SplashState>() {
        if state.active.load(Ordering::SeqCst) {
            reveal_main_and_close_splash(app);
            return;
        }
    }
    if let Some(main_win) = app.get_webview_window("main") {
        let _ = main_win.unminimize();
        let _ = main_win.show();
        let _ = main_win.set_focus();
    }
}

fn perform_clean_exit(app: &tauri::AppHandle) {
    app_update::note_main_close();
    desk_ball::shut(app);
    hide_main_tray(app);
    // The window is gone at once. Only a held cloud spectator seat keeps the process, for a moment.
    if let Some(release) = account_login::cloud_hand_sync::release_on_exit(app) {
        if let Some(main_win) = app.get_webview_window("main") {
            let _ = main_win.hide();
        }
        let handle = app.clone();
        tauri::async_runtime::spawn(async move {
            release.await;
            handle.exit(0);
        });
        return;
    }
    app.exit(0);
}

fn request_quit_from_tray(app: &tauri::AppHandle) {
    if app.get_webview_window("main").is_none() {
        perform_clean_exit(app);
        return;
    }
    TRAY_QUIT_ACKED.store(false, Ordering::SeqCst);
    let _ = app.emit_to("main", "xingshu:tray-quit-requested", ());
    let handle = app.clone();
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(Duration::from_millis(1200)).await;
        if !TRAY_QUIT_ACKED.load(Ordering::SeqCst) {
            perform_clean_exit(&handle);
        }
    });
}

/// The line in the tray menu that brings a hidden ball back.
struct TrayBall(CheckMenuItem<tauri::Wry>);

/// The ball was shown or hidden somewhere else.
pub(crate) fn tray_ball(app: &tauri::AppHandle, shown: bool) {
    let handle = app.clone();
    let _ = app.run_on_main_thread(move || {
        if let Some(item) = handle.try_state::<TrayBall>() {
            let _ = item.0.set_checked(shown);
        }
    });
}

fn setup_system_tray(app: &tauri::AppHandle) -> tauri::Result<()> {
    let ball = CheckMenuItemBuilder::with_id("tray_ball", "在桌面上显示悬浮球")
        .checked(desk_ball::is_shown(app))
        .build(app)?;
    let menu = MenuBuilder::new(app)
        .text("tray_show", "显示主窗口")
        .item(&ball)
        .separator()
        .text("tray_quit", "退出星枢")
        .build()?;
    let mut builder = TrayIconBuilder::with_id(MAIN_TRAY_ID)
        .menu(&menu)
        .tooltip("星枢启动器 (XingShu Hub)")
        .show_menu_on_left_click(false)
        .on_menu_event(|app, event| match event.id().as_ref() {
            "tray_show" => show_main_window(app),
            // The line has changed its own mark by now.
            "tray_ball" => {
                if let Some(shown) = app.try_state::<TrayBall>().and_then(|item| item.0.is_checked().ok()) {
                    desk_ball::show(app, shown);
                }
            }
            "tray_quit" => request_quit_from_tray(app),
            _ => {}
        })
        .on_tray_icon_event(|tray, event| match event {
            TrayIconEvent::Click {
                button: MouseButton::Left,
                button_state: MouseButtonState::Up,
                ..
            }
            | TrayIconEvent::DoubleClick {
                button: MouseButton::Left,
                ..
            } => {
                show_main_window(tray.app_handle());
            }
            _ => {}
        });
    app.manage(TrayBall(ball));
    // The icon of the window keeps some room around it, which would make this one too small.
    builder = builder.icon(tauri::include_image!("icons/tray.png"));
    let _ = builder.build(app)?;
    Ok(())
}

#[tauri::command]
fn hide_main_to_tray(app: tauri::AppHandle) {
    if let Some(main_win) = app.get_webview_window("main") {
        let _ = main_win.hide();
    }
}

#[tauri::command]
fn ack_tray_quit() {
    TRAY_QUIT_ACKED.store(true, Ordering::SeqCst);
}

#[tauri::command]
fn quit_hub_app(app: tauri::AppHandle) {
    TRAY_QUIT_ACKED.store(true, Ordering::SeqCst);
    perform_clean_exit(&app);
}

use application::{
    CatalogService, DiagnosticService, ExtensionService, GameService, InstallService, PlayerService,
};
use commands::*;
use diagnostics::logger::HubLogger;
use providers::imported_data::ImportedDataProvider;
use providers::orchestrator::ProviderOrchestrator;
use providers::registry::ProviderRegistry;
use providers::xing_shu_spectator::XingShuSpectatorProvider;
use storage::database::Database;
use xing_shu::bridge::server::BridgeServer;
use xing_shu::package_manager::service::XingShuPackageManager;
use xing_shu::spectator::service::SpectatorService;

struct SplashState {
    active: Arc<AtomicBool>,
    generation: Arc<AtomicU64>,
}

fn reveal_main_and_close_splash(app: &tauri::AppHandle) {
    if let Some(state) = app.try_state::<SplashState>() {
        state.active.store(false, Ordering::SeqCst);
    }
    if app_update::close_after_probe() { return; }
    if let Some(main_win) = app.get_webview_window("main") {
        let _ = main_win.show();
        let _ = main_win.unminimize();
        let _ = main_win.set_focus();
        let _ = main_win.emit("xingshu:splash-finished", ());
    }
    if let Some(splash_win) = app.get_webview_window("splash") {
        let _ = splash_win.close();
    }
    desk_ball::begin(app);
}

fn spawn_splash_watchdog(
    app: tauri::AppHandle,
    active: Arc<AtomicBool>,
    generation: Arc<AtomicU64>,
    expected_gen: u64,
) {
    tauri::async_runtime::spawn(async move {
        tokio::time::sleep(Duration::from_millis(5500)).await;
        if active.load(Ordering::SeqCst) && generation.load(Ordering::SeqCst) == expected_gen {
            reveal_main_and_close_splash(&app);
        }
    });
}

#[tauri::command]
async fn finish_splash_and_show_main(app: tauri::AppHandle) {
    reveal_main_and_close_splash(&app);
}

#[tauri::command]
fn get_startup_splash_active(state: tauri::State<'_, SplashState>) -> bool {
    state.active.load(Ordering::SeqCst)
}

#[tauri::command]
async fn replay_startup_splash(app: tauri::AppHandle, state: tauri::State<'_, SplashState>) -> Result<(), String> {
    if let Some(existing) = app.get_webview_window("splash") {
        if state.active.load(Ordering::SeqCst) {
            let _ = existing.show();
            let _ = existing.set_focus();
            return Ok(());
        }
        let _ = existing.close();
        for _ in 0..20 {
            if app.get_webview_window("splash").is_none() {
                break;
            }
            tokio::time::sleep(Duration::from_millis(25)).await;
        }
    }

    let splash_win = WebviewWindowBuilder::new(
        &app,
        "splash",
        WebviewUrl::App("index.html?window=splash&replay=1".into()),
    )
    .title("星枢启动器")
    .inner_size(260.0, 260.0)
    .center()
    .decorations(false)
    .transparent(true)
    .shadow(false)
    .resizable(false)
    .always_on_top(true)
    .skip_taskbar(true)
    .visible(false)
    .build()
    .map_err(|e| e.to_string())?;

    let next_gen = state.generation.fetch_add(1, Ordering::SeqCst) + 1;
    state.active.store(true, Ordering::SeqCst);

    if let Err(err) = splash_win.show() {
        state.active.store(false, Ordering::SeqCst);
        let _ = splash_win.close();
        return Err(err.to_string());
    }
    let _ = splash_win.set_focus();

    if let Some(main_win) = app.get_webview_window("main") {
        let _ = main_win.hide();
    }

    spawn_splash_watchdog(app.clone(), state.active.clone(), state.generation.clone(), next_gen);
    Ok(())
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    HubLogger::init();
    info!("Starting XingShu Hub Core Backend...");

    match app_update::allow_startup() {
        Ok(true) => {}
        Ok(false) => {
            info!("Update or recovery in progress. Skipping duplicate startup.");
            return;
        }
        Err(e) => {
            tracing::error!("Cannot safely start Hub during update recovery: {}", e);
            return;
        }
    }

    let cli_deep_link = deep_link::extract_deep_link_from_args(std::env::args());

    let allow_multi = std::env::args().any(|arg| arg == "--offline-replay" || arg == "--allow-multi-instance")
        || (cfg!(debug_assertions) && std::env::var("XINGSHU_OFFLINE_REPLAY").is_ok());
    let _instance_lock = if allow_multi {
        None
    } else {
        match single_instance::acquire_or_forward_existing(cli_deep_link.as_deref()) {
            Some(lock) => Some(lock),
            None => {
                info!("Another XingShu Hub instance is already running; forwarded activation and exiting.");
                return;
            }
        }
    };
    let owns_primary_instance = _instance_lock.is_some();

    let mut context = tauri::generate_context!();
    if app_update::close_after_probe() {
        // Install-on-exit validates the actual main WebView without reopening the UI.
        context.config_mut().app.windows.retain(|window| window.label != "splash");
    }
    tauri::Builder::default()
        .plugin(tauri_plugin_opener::init())
        .manage(game_art::GameArt::default())
        .register_asynchronous_uri_scheme_protocol("game-art", game_art::respond)
        .register_asynchronous_uri_scheme_protocol("lobby-media", customize::respond_lobby_media)
        .on_window_event(|window, event| {
            if window.label() == "main" && matches!(event, tauri::WindowEvent::Destroyed) {
                app_update::note_main_close();
                desk_ball::shut(window.app_handle());
                hide_main_tray(window.app_handle());
            }
            if window.label() == "splash" && matches!(event, tauri::WindowEvent::Destroyed) {
                if let Some(state) = window.app_handle().try_state::<SplashState>() {
                    if state.active.load(Ordering::SeqCst) {
                        reveal_main_and_close_splash(window.app_handle());
                    }
                }
            }
        })
        .setup(move |app| {
            let app_handle = app.handle();
            let is_update_probe = app_update::close_after_probe();
            if is_update_probe {
                let handle = app_handle.clone();
                tauri::async_runtime::spawn(async move {
                    tokio::time::sleep(Duration::from_secs(75)).await;
                    handle.exit(1);
                });
            }
            let app_data_dir = app_handle
                .path()
                .app_data_dir()
                .unwrap_or_else(|_| dirs::data_dir().unwrap_or_default().join("xingshu-hub"));

            std::fs::create_dir_all(&app_data_dir).ok();

            // Seamless migration from legacy astral_party_hub.db if present
            let legacy_db = app_data_dir.join("astral_party_hub.db");
            let db_path = app_data_dir.join("xingshu_hub.db");
            if !db_path.exists() && legacy_db.exists() {
                info!("Migrating legacy database from {} to {}", legacy_db.display(), db_path.display());
                let _ = std::fs::copy(&legacy_db, &db_path);
            }

            let backup_dir = app_data_dir.join("backups");
            std::fs::create_dir_all(&backup_dir).ok();

            info!("Database file location: {}", db_path.display());
            info!("Backup storage location: {}", backup_dir.display());

            let db = Database::init(&db_path).expect("Failed to initialize XingShu Hub SQLite database");
            let game_library_store = game_library::GameLibraryStore::new(db.clone())?;
            let game_replay_store = game_replay::GameReplayStore::default();
            let room_auto_enter_store = room_auto_enter::RoomAutoEnterStore::default();
            let in_game_room_store = in_game_room::InGameRoomStore::default();

            let game_service = GameService::new(db.clone());
            let player_service = PlayerService::new(db.clone());
            let catalog_service = CatalogService::new(db.clone());
            let extension_service = ExtensionService::new(db.clone());
            let install_service = InstallService::new(db.clone(), backup_dir);
            let diagnostic_service = DiagnosticService::new(db.clone());

            // Startup Crash Recovery (skip during headless install-on-exit probe)
            if !is_update_probe {
                if let Ok(recovered) = install_service.recover_crashes() {
                    if !recovered.is_empty() {
                        info!("Startup recovery: resolved {} interrupted transactions: {:?}", recovered.len(), recovered);
                    }
                }
            }

            // XingShu Core Subsystems: Bridge, Spectator, Package Manager
            let offline_replay = cfg!(debug_assertions) && (std::env::var("XINGSHU_OFFLINE_REPLAY").is_ok()
                || std::env::args().any(|arg| arg == "--offline-replay"));
            let bridge_server = if offline_replay {
                info!("XingShu Hub starting in OFFLINE REPLAY mode (test security policy enabled)");
                Arc::new(BridgeServer::new_test())
            } else {
                Arc::new(BridgeServer::new())
            };
            bridge_server.set_game_library_store(game_library_store.clone());
            bridge_server.set_game_replay_store(game_replay_store.clone());
            bridge_server.set_room_auto_enter_store(room_auto_enter_store.clone());
            bridge_server.set_in_game_room_store(in_game_room_store.clone());
            if !offline_replay && !is_update_probe {
                let desk = desk_ball::Desk::new(&app_data_dir);
                bridge_server.set_desk_ball(desk.clone());
                app.manage(desk);
            }
            app.manage(game_replay_store);
            app.manage(room_auto_enter_store);
            bridge_server.set_app_handle(app_handle.clone());
            if !is_update_probe {
                if let Err(error) = bridge_server.start() {
                    tracing::warn!(%error, "Local bridge unavailable at startup; background auto-rebind watchdog will keep retrying");
                }
                // Self-healing bridge watchdog: if port 127.0.0.1:25890 was transiently busy during an
                // upgrade/restart (or if the listener ever stops unexpectedly), automatically rebind it
                // as soon as the port becomes available so teammate hand sync never silently stays dead.
                if !offline_replay {
                    let bridge_watchdog = bridge_server.clone();
                    tauri::async_runtime::spawn(async move {
                        loop {
                            let interval = if bridge_watchdog.is_tcp_started() {
                                Duration::from_secs(10)
                            } else {
                                Duration::from_millis(2500)
                            };
                            tokio::time::sleep(interval).await;
                            if !bridge_watchdog.is_tcp_started() {
                                match bridge_watchdog.start() {
                                    Ok(()) => {
                                        info!("XingShu Bridge watchdog self-healed and bound 127.0.0.1:25890");
                                    }
                                    Err(err) => {
                                        tracing::debug!(%err, "XingShu Bridge watchdog retry deferred (port still busy)");
                                    }
                                }
                            }
                        }
                    });
                }
                credit_proxy::start_credit_proxy(app_handle.clone());
                if let Err(err) = deep_link::register_windows_url_protocol() {
                    warn!(%err, "Unable to auto-register xingshu:// URL protocol");
                }
                if owns_primary_instance {
                    single_instance::start_instance_ipc_listener(app_handle.clone(), |handle, raw_uri| {
                        show_main_window(&handle);
                        if let Some(uri) = raw_uri {
                            if let Some(payload) = deep_link::build_payload(&uri) {
                                info!(route = %payload.route, "Forwarded xingshu:// deep link to primary Hub instance");
                                if let Some(state) = handle.try_state::<deep_link::PendingDeepLink>() {
                                    state.set(payload.clone());
                                }
                                let _ = handle.emit_to("main", "xingshu:deep-link", payload);
                            }
                        }
                    });
                }
            }
            let spectator_service = Arc::new(SpectatorService::new(bridge_server.clone()));
            spectator_service.set_app_handle(app_handle.clone());
            if !is_update_probe {
                spectator_service.start_snapshot_listener();
            }
            let package_manager = Arc::new(XingShuPackageManager::new());

            // Register default provider(s)
            let mut registry = ProviderRegistry::new();
            let imported_provider = Arc::new(ImportedDataProvider::new());
            let spectator_provider = Arc::new(XingShuSpectatorProvider::new(spectator_service.clone()));
            registry.register(imported_provider);
            registry.register(spectator_provider);

            let orchestrator = ProviderOrchestrator::new(db.clone(), registry);

            // Manage services in Tauri state
            app.manage(game_service);
            app.manage(extension_center::ExtensionCenter { db: db.clone() });
            app.manage(in_game_room_store);
            app.manage(android_installer::AndroidInstaller::default());
            app.manage(app_update::AppUpdater::default());
            app.manage(account_login::AccountLogin::default());
            app.manage(game_library_store);
            app.manage(player_service);
            app.manage(catalog_service);
            app.manage(extension_service);
            app.manage(install_service);
            app.manage(diagnostic_service);
            app.manage(orchestrator);
            app.manage(bridge_server);
            app.manage(spectator_service);
            app.manage(package_manager);
            app.manage(xing_shu::local_watcher::LocalWatcher::default());

            if !offline_replay && !is_update_probe {
                let handle = app_handle.clone();
                tauri::async_runtime::spawn(async move {
                    if let Err(err) = account_login::cloud_hand_sync::restore_on_startup(handle).await {
                        tracing::warn!(code = %err.code, "Unable to restore cloud hands on startup");
                    }
                });
            }

            // Parse optional startup CLI arguments e.g. --locale zh-CN or --locale=en-US
            let startup_locale = parse_locale_from_args(std::env::args());
            if let Some(ref loc) = startup_locale {
                info!("XingShu Hub received CLI startup locale override: {}", loc);
            }

            let initial_deep_link = cli_deep_link.as_deref().and_then(deep_link::build_payload);
            let mut startup_route = parse_route_from_args(std::env::args());
            if startup_route.is_none() {
                if let Some(ref payload) = initial_deep_link {
                    startup_route = Some(payload.route.clone());
                }
            }
            if let Some(ref rt) = startup_route {
                info!("XingShu Hub received CLI startup route: {}", rt);
            }
            app.manage(deep_link::PendingDeepLink::new(initial_deep_link));

            let startup_eval = cfg!(debug_assertions).then(|| parse_eval_from_args(std::env::args())).flatten();

            if let Some(main_win) = app.get_webview_window("main") {
                let title = match startup_locale.as_deref() {
                    Some("en-US") => "XingShu Launcher",
                    _ => "星枢启动器",
                };
                let _ = main_win.set_title(title);
                if offline_replay {
                    let _ = main_win.eval("window.__OFFLINE_REPLAY__ = true;");
                }
                if let Some(ref script) = startup_eval {
                    let _ = main_win.eval("sessionStorage.setItem('xingshu.launcher.splashPlayed', '1');");
                    let _ = main_win.eval(script);
                }
            }

            app.manage(StartupLocale::new(startup_locale));
            app.manage(StartupRoute::new(startup_route));

            let splash_active = Arc::new(AtomicBool::new(true));
            let splash_gen = Arc::new(AtomicU64::new(1));
            app.manage(SplashState {
                active: splash_active.clone(),
                generation: splash_gen.clone(),
            });

            if offline_replay || startup_eval.is_some() || app.get_webview_window("splash").is_none() {
                reveal_main_and_close_splash(&app_handle);
            } else {
                spawn_splash_watchdog(app_handle.clone(), splash_active, splash_gen, 1);
            }

            if !is_update_probe {
                if let Err(err) = setup_system_tray(app_handle) {
                    warn!("Failed to initialize system tray icon: {}", err);
                }
            }

            info!("XingShu Hub state and services successfully registered.");
            Ok(())
        })
        .invoke_handler({
        let handler: fn(tauri::ipc::Invoke<tauri::Wry>) -> bool = tauri::generate_handler![
            account_login::platform_login::get_platform_login_state,
            account_login::platform_login::set_platform_login_state,
            account_login::get_cloud_account,
            account_login::get_cloud_login_preference,
            account_login::set_cloud_login_remembered,
            account_login::get_cloud_game_library,
            account_login::get_profile_public_player,
            account_login::sync_cloud_game_library,
            account_login::get_cloud_match_detail,
            account_login::bind_verified_platform_game_account,
            account_login::start_cloud_login,
            account_login::cancel_cloud_login,
            account_login::poll_cloud_login,
            account_login::detect_local_channel_tokens,
            account_login::start_channel_cloud_login,
            account_login::complete_qq_channel_login,
            account_login::logout_cloud_account,
            account_login::account_room_catalog,
            account_login::account_room_current,
            account_login::account_room_create,
            account_login::account_room_update,
            account_login::account_room_kick,
            account_login::account_room_exit,
            account_login::account_room_lobby,
            account_login::account_room_search,
            account_login::cloud_hand_sync::cloud_hand_sync_status,
            account_login::cloud_hand_sync::set_cloud_hand_sync,
            account_login::hosted_spectator::cloud_spectator_status,
            account_login::hosted_spectator::cloud_spectator_watch,
            account_login::hosted_spectator::hosted_observers_list,
            account_login::hosted_spectator::hosted_observer_has_history,
            account_login::hosted_spectator::hosted_observer_start_auth,
            account_login::hosted_spectator::hosted_observer_start_native_auth,
            account_login::hosted_spectator::hosted_observer_cancel_auth,
            account_login::hosted_spectator::hosted_observer_poll_auth,
            account_login::hosted_spectator::hosted_observer_confirm,
            account_login::hosted_spectator::hosted_observer_set_paused,
            account_login::hosted_spectator::hosted_observer_yield,
            account_login::hosted_spectator::hosted_observer_remove,
            game_library::get_game_library,
            game_library::get_profile_history_page,
            game_library::sync_game_library,
            game_replay::request_game_replay,
            game_replay::get_game_replay_status,
            room_auto_enter::arm_room_auto_enter,
            room_auto_enter::clear_room_auto_enter,
            room_auto_enter::get_room_auto_enter_status,
            game_library::get_game_match_detail,
            game_library::request_game_match_detail,
            // Game commands
            detect_game,
            set_manual_game_path,
            get_primary_game,
            extension_center::list_extension_targets,
            extension_center::register_extension_target,
            extension_center::get_extension_inventory,
            extension_center::get_extension_runtime_state,
            extension_center::open_group_installer,
            android_installer::get_android_installer_status,
            android_installer::inspect_android_device,
            android_installer::android_installer_action,
            external_mods::get_external_mod_report,
            external_mods::external_mod_action,
            external_mods::archive_external_mod_report,
            other_loaders::launcher_other_loaders,
            other_loaders::launcher_move_loaders,
            dropped_mods::inspect_dropped_mod,
            dropped_mods::install_dropped_mod,
            dropped_mods::export_dropped_mod_android_pack,
            dropped_mods::restore_dropped_mod,
            dropped_mods::toggle_dropped_mod,
            dropped_mods::list_dropped_mods,
            dropped_mods::stage_dropped_mod_bytes,
            dropped_mods::stage_dropped_mod_raw,
            workshop::workshop_list_local_state,
            workshop::workshop_active_install_progress,
            workshop::workshop_download_and_install,
            workshop::workshop_restore_mod,
            workshop::workshop_toggle_mod,
            mod_inspector::get_encyclopedia_mod_overrides,
            mod_inspector::get_mod_texture_preview,
            app_update::get_app_build,
            app_update::get_app_update_history,
            app_update::mark_app_ui_mounted,
            app_update::confirm_app_update_startup,
            app_update::check_app_update,
            app_update::prepare_app_update,
            app_update::app_update_idle,
            app_update::apply_app_update,
            cache_cleanup::get_hub_cache_summary,
            cache_cleanup::clear_hub_caches,
            // Player commands
            get_player_profile,
            list_character_progress,
            list_card_inventory,
            // Catalog commands
            list_characters,
            list_cards,
            // Extension commands
            list_plugins,
            list_mods,
            inspect_package_archive,
            uninstall_extension,
            // Install commands
            install_package,
            rollback_transaction,
            list_install_transactions,
            list_backups,
            // Diagnostic commands
            get_diagnostic_report,
            diagnostic_bundle_parts,
            export_diagnostic_bundle,
            list_providers,
            probe_providers,
            sync_provider_data,
            // XingShu Core commands
            get_bridge_status,
            get_runtime_sessions,
            configure_runtime_bindings,
            send_bridge_test_event,
            send_watch_target,
            managed_local_status,
            managed_local_allocate,
            managed_local_release,
            clear_bridge_logs,
            get_spectator_session,
            get_spectator_snapshot,
            get_spectator_hand_payload,
            login_spectator,
            start_spectating,
            stop_spectating,
            inspect_xspkg,
            verify_xspkg,
            get_startup_locale,
            get_startup_route,
            deep_link::take_pending_deep_link,
            deep_link::ensure_protocol_registered,
            finish_splash_and_show_main,
            get_startup_splash_active,
            replay_startup_splash,
            hide_main_to_tray,
            ack_tray_quit,
            quit_hub_app,
            check_game_process_status,
            launch_game_uri,
            launcher::launcher_check,
            launcher_notice::launcher_notice,
            launcher::launcher_session,
            launcher::launcher_install,
            launcher::launcher_inspect_conflicts,
            launcher::launcher_reveal_conflict_item,
            launcher::launcher_restore,
            launcher::launcher_start,
            launcher::launcher_mods,
            launcher::launcher_change_mod,
            launcher::launcher_toggle_mod,
            launcher::launcher_install_all_official_mods,
            launcher::launcher_uninstall_all_official_mods,
            launcher::launcher_open_mods_dir,
            game_speed::launcher_get_game_speed,
            game_speed::launcher_save_game_speed,
            system_clock::launcher_get_speed_component,
            system_clock::launcher_change_speed_component,
            native_anti_censor::launcher_get_native_anti_censor,
            native_anti_censor::launcher_set_native_anti_censor,
            in_game_room::in_game_room_state,
            in_game_room::in_game_room_create,
            in_game_room::in_game_room_modify,
            in_game_room::in_game_room_start,
            in_game_room::in_game_room_kick,
            in_game_room::in_game_room_exit,
            desk_ball::desk_ball_state,
            desk_ball::desk_ball_grab,
            desk_ball::desk_ball_edge,
            desk_ball::desk_ball_flip,
            desk_ball::desk_ball_look,
            desk_ball::desk_ball_figure,
            desk_ball::desk_ball_back,
            desk_ball::desk_ball_open_hub,
            desk_ball::desk_ball_hide,
            desk_ball::desk_ball_ask,
            desk_ball::desk_ball_panel,
            desk_ball::desk_ball_settings,
            desk_ball::desk_ball_report,
            customize::customize_pick_files,
            customize::customize_get_lobby_bg_state,
            customize::customize_save_lobby_bg_config,
            customize::customize_import_lobby_bg_media,
            customize::customize_delete_lobby_bg_media,
            customize::customize_open_lobby_bg_dir,
            customize::customize_get_card_art_state,
            customize::customize_save_card_art_config,
            customize::customize_import_card_art_images,
            customize::customize_delete_card_art_image,
            customize::customize_open_card_art_dir,
            customize::customize_list_system_fonts,
            customize::customize_get_tuning_state,
            customize::customize_save_tuning_state,
            customize::customize_get_launcher_bg,
            customize::customize_save_launcher_bg,
            customize::customize_clear_launcher_bg,
        ];
        move |invoke| {
            let (label, command) = (invoke.message.webview_ref().label(), invoke.message.command());
            if desk_ball::allows(label, command) || (label == "splash" && command == "finish_splash_and_show_main") {
                handler(invoke)
            } else {
                invoke.resolver.reject("该窗口无权执行此操作。");
                true
            }
        }
        })
        .run(context)
        .expect("error while running XingShu Hub application");
}

}
#[cfg(feature = "web-ui")]
pub(crate) use web_host::{hide_main_tray, show_main_window, tray_ball};
#[cfg(feature = "web-ui")]
pub use web_host::run;
