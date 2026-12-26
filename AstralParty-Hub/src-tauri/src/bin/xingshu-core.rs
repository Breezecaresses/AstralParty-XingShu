//! Private JSON-lines RPC over inherited standard handles. No listening UI port.
use astralparty_hub_lib::{application::*, commands::{self, StartupLocale, StartupRoute},
    desktop_host::{AppHandle, State}, extension_center::{self, ExtensionCenter}, game_library::{self, GameLibraryStore},
    providers::{imported_data::ImportedDataProvider, orchestrator::ProviderOrchestrator, registry::ProviderRegistry, xing_shu_spectator::XingShuSpectatorProvider},
    storage::database::Database, xing_shu::{bridge::server::BridgeServer, local_watcher::LocalWatcher,
    package_manager::service::XingShuPackageManager, spectator::service::SpectatorService}};
use serde::{de::DeserializeOwned, Deserialize, Serialize};
use serde_json::{json, Value};
use std::{io::{self, BufRead, Read, Write}, path::PathBuf, sync::Arc};

struct Core {
    catalog_service: CatalogService, diagnostic_service: DiagnosticService,
    extension_service: ExtensionService, game_service: GameService, install_service: InstallService,
    player_service: PlayerService, orchestrator: ProviderOrchestrator, center: ExtensionCenter,
    store: GameLibraryStore, watcher: LocalWatcher, bridge_server: Arc<BridgeServer>,
    spectator_service: Arc<SpectatorService>, package_mgr: Arc<XingShuPackageManager>,
    locale_state: StartupLocale, route_state: StartupRoute,
}
fn value<T: Serialize>(v: T) -> Result<Value, String> { serde_json::to_value(v).map_err(|e|e.to_string()) }
fn arg<T: DeserializeOwned>(args: &Value, key: &str) -> Result<T, String> {
    serde_json::from_value(args.get(key).cloned().unwrap_or(Value::Null))
        .map_err(|e|format!("参数 {} 无效: {}", key, e))
}
include!("../native_dispatch.generated.rs");

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request { id: u64, command: String, #[serde(default)] args: Value }
fn output(message: Value) {
    let stdout = io::stdout();
    let mut out = stdout.lock();
    if serde_json::to_writer(&mut out, &message).is_ok() { let _=out.write_all(b"\n"); let _=out.flush(); }
}
fn config_arg(key: &str) -> Option<String> {
    let args: Vec<_> = std::env::args().collect();
    args.windows(2).find(|a|a[0]==key).map(|a|a[1].clone())
}
#[tokio::main]
async fn main() -> Result<(), Box<dyn std::error::Error>> {
    if !std::env::args().any(|a|a=="--stdio") { eprintln!("此核心由星枢原生客户端启动。"); return Ok(()); }
    // Logs must never corrupt the framed protocol.
    tracing_subscriber::fmt().with_writer(io::stderr).with_ansi(false).with_max_level(tracing::Level::WARN).init();
    let data = config_arg("--data-dir").map(PathBuf::from).unwrap_or_else(||
        dirs::data_dir().unwrap_or_default().join("com.xingshu.hub"));
    std::fs::create_dir_all(data.join("backups"))?;
    let db_path=data.join("xingshu_hub.db");
    let legacy=data.join("astral_party_hub.db");
    if !db_path.exists() && legacy.exists() { std::fs::copy(legacy,&db_path)?; }
    let db=Database::init(&db_path)?;
    let store=GameLibraryStore::new(db.clone())?;
    let bridge=Arc::new(BridgeServer::new());
    // Native accounts are explicitly bound; never reuse historical developer IDs.
    bridge.configure_runtime_bindings(Vec::new())?;
    bridge.set_game_library_store(store.clone());
    let no_bridge=std::env::args().any(|a|a=="--no-bridge");
    let bridge_error=if no_bridge { Some("当前为离线检查模式，未启动游戏通信。".to_string()) }
        else { bridge.start().err().map(|e|format!("游戏通信未启动，可能已有 Hub 运行。关闭旧 Hub 后重开原生版即可。{}",e)) };
    let handle=AppHandle::new(|name,payload|output(json!({"event":name,"payload":payload})));
    bridge.set_app_handle(handle.clone());
    let spectator=Arc::new(SpectatorService::new(bridge.clone()));
    spectator.set_app_handle(handle); spectator.start_snapshot_listener();
    let mut registry=ProviderRegistry::new();
    registry.register(Arc::new(ImportedDataProvider::new()));
    registry.register(Arc::new(XingShuSpectatorProvider::new(spectator.clone())));
    let core=Core {
        catalog_service:CatalogService::new(db.clone()), diagnostic_service:DiagnosticService::new(db.clone()),
        extension_service:ExtensionService::new(db.clone()),game_service:GameService::new(db.clone()),
        install_service:InstallService::new(db.clone(),data.join("backups")),player_service:PlayerService::new(db.clone()),
        orchestrator:ProviderOrchestrator::new(db.clone(),registry),center:ExtensionCenter{db},store,
        watcher:LocalWatcher::default(),bridge_server:bridge,spectator_service:spectator,
        package_mgr:Arc::new(XingShuPackageManager::new()),
        locale_state:StartupLocale::new(Some("zh-CN".into())),route_state:StartupRoute::default(),
    };
    let status=json!({"version":"0.2.0-native1","ui":"WPF","transport":"stdio","webview":false,
        "bridgeError":bridge_error,"dataDirectory":data,"commands":COMMANDS});
    output(json!({"event":"core://ready","payload":status}));
    let stdin=io::stdin(); let mut reader=stdin.lock(); let mut line=String::new();
    loop {
        line.clear();
        // Bound input before parsing; the only client is the inherited pipe owner.
        let count=reader.by_ref().take(1_048_577).read_line(&mut line)?;
        if count==0 { break; }
        if count>1_048_576 { output(json!({"id":0,"ok":false,"error":"请求超过大小限制"})); break; }
        let request=match serde_json::from_str::<Request>(&line) { Ok(r)=>r, Err(e)=>{
            output(json!({"id":0,"ok":false,"error":format!("无效请求: {}",e)})); continue; } };
        if request.command=="shutdown" { output(json!({"id":request.id,"ok":true,"result":null})); break; }
        let result=if request.command=="native_status" { Ok(status.clone()) }
            else if matches!(request.command.as_str(), "login_spectator" | "start_spectating" | "send_bridge_test_event") {
                Err("原生版已禁用旧演示入口。请绑定真实观战账号，通过 send_watch_target 加入游戏对局。".into())
            }
            else { core.dispatch(&request.command,request.args).await };
        match result {
            Ok(result)=>output(json!({"id":request.id,"ok":true,"result":result})),
            Err(error)=>output(json!({"id":request.id,"ok":false,"error":error})),
        }
    }
    // EOF belongs to this app only; other Hub/game processes are never touched.
    std::process::exit(0);
}
