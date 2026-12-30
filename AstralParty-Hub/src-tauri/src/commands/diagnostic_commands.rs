use crate::desktop_host::State;
use crate::application::DiagnosticService;
use crate::diagnostics::report::DiagnosticReport;
use crate::domain::error::{HubError, HubResult};
use crate::providers::orchestrator::ProviderOrchestrator;
use crate::providers::provider::{ProbeResult, ProviderContext, ProviderMetadata};
#[cfg(feature = "web-ui")]
use crate::diagnostics::bundle::{self, BundlePart, DiagnosticBundle};
#[cfg(feature = "web-ui")]
use crate::extension_center::ExtensionCenter;

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn get_diagnostic_report(
    diagnostic_service: State<'_, DiagnosticService>,
) -> HubResult<DiagnosticReport> {
    let svc = diagnostic_service.inner().clone();
    tokio::task::spawn_blocking(move || svc.generate_report())
        .await
        .map_err(|e| HubError::new("DIAGNOSTIC_FAILED", e.to_string(), "DIAGNOSTIC"))?
}

/// 诊断包里各类记录找到了多少。只读。
#[cfg(feature = "web-ui")]
#[tauri::command]
pub async fn diagnostic_bundle_parts(
    installation_id: Option<String>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<std::collections::BTreeMap<&'static str, BundlePart>> {
    let db = center.db.clone();
    tokio::task::spawn_blocking(move || bundle::parts(&db, installation_id.as_deref()))
        .await
        .map_err(|_| HubError::new("DIAGNOSTIC_FAILED", "没有数完这台电脑上的记录，请重试。", "DIAGNOSTIC").with_recoverable(true))
}

/// 把选中的几类记录遮掉身份后存到“下载”文件夹。
#[cfg(feature = "web-ui")]
#[tauri::command]
pub async fn export_diagnostic_bundle(
    installation_id: Option<String>,
    parts: Vec<String>,
    center: State<'_, ExtensionCenter>,
) -> HubResult<DiagnosticBundle> {
    let db = center.db.clone();
    tokio::task::spawn_blocking(move || bundle::export(&db, installation_id.as_deref(), &parts))
        .await
        .map_err(|_| HubError::new("DIAGNOSTIC_FAILED", "诊断包没有做完，请重试。", "DIAGNOSTIC").with_recoverable(true))?
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn list_providers(
    orchestrator: State<'_, ProviderOrchestrator>,
) -> HubResult<Vec<ProviderMetadata>> {
    Ok(orchestrator.list_providers())
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn probe_providers(
    orchestrator: State<'_, ProviderOrchestrator>,
) -> HubResult<Vec<(ProviderMetadata, ProbeResult)>> {
    let ctx = ProviderContext {
        game_root: None,
        profile_id: None,
    };
    Ok(orchestrator.probe_all(&ctx).await)
}

#[cfg_attr(feature = "web-ui", tauri::command)]
pub async fn sync_provider_data(
    provider_id: String,
    orchestrator: State<'_, ProviderOrchestrator>,
) -> HubResult<usize> {
    let ctx = ProviderContext {
        game_root: None,
        profile_id: None,
    };
    orchestrator.sync_provider(&provider_id, &ctx).await
}
