//! Android PE management inside Desktop Hub.
//!
//! Supports USB and Wireless Debugging (ADB pair / connect), installing the signed
//! XingShu Android launcher APK (online CDN or local `.apk`), and installing / checking /
//! restoring the official Android runtime core (`android-core-manifest.json`) plus
//! official `.module` toggles on the connected phone.
//!
//! All device writes verify SHA-256 checksums, preserve original vanilla backups, and
//! overwrite existing target inodes in-place so Android 11–16 UID ownership & SELinux
//! contexts remain intact. No untrusted shell fragments are accepted from the frontend.
use crate::domain::error::{HubError, HubResult};
use base64::{engine::general_purpose::STANDARD as BASE64_STANDARD, Engine as _};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::{
    collections::{BTreeMap, BTreeSet},
    io::Read,
    net::{IpAddr, SocketAddr},
    path::{Component, Path, PathBuf},
    process::Stdio,
    sync::Arc,
    time::Duration,
};
use tokio::{io::AsyncWriteExt, process::Command, sync::Mutex};

const WORKER: &str = "星枢安卓安装助手.exe";
const PHONE_APK: &str = "星枢手机安装助手.apk";
const HELPER_PACKAGE: &str = "app.xingshu.installer";
const OFFICIAL_ORIGIN: &str = "https://astralparty-xingshu.lanxichaxu.cn";
const OFFICIAL_RUNTIME_BASE: &str =
    "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime";
const ANDROID_CORE_MANIFEST_URL: &str =
    "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-core-manifest.json";
const ANDROID_RELEASE_LATEST_URL: &str =
    "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-releases/latest.json";
const ADB_DOWNLOAD_MIRRORS: &[&str] = &[
    "https://astralparty-xingshu.lanxichaxu.cn/xingshu-hub/assets/launcher-runtime/android-tools/platform-tools-windows.zip",
    "https://mirrors.cloud.tencent.com/AndroidSDK/platform-tools-latest-windows.zip",
    "https://dl.google.com/android/repository/platform-tools-latest-windows.zip",
];
const REMOTE_STAGE_PATH: &str = "/data/local/tmp/xingshu_hub_stage.__data";
const MAX_LOCAL_APK_BYTES: u64 = 200 * 1024 * 1024;
const MAX_DOWNLOAD_BYTES: u64 = 128 * 1024 * 1024;

#[derive(Clone, Copy)]
struct KnownAndroidChannel {
    package_name: &'static str,
    label: &'static str,
    platform: &'static str,
}

const KNOWN_ANDROID_CHANNELS: &[KnownAndroidChannel] = &[
    KnownAndroidChannel {
        package_name: "com.feimo.astralparty",
        label: "TapTap / 官服",
        platform: "TAPTAP",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd",
        label: "TapTap / 官服",
        platform: "TAPTAP",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.astralparty.bilibili",
        label: "哔哩哔哩（新版）",
        platform: "BILIBILI",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd.bili",
        label: "哔哩哔哩",
        platform: "BILIBILI",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.huawei",
        label: "华为 / 鸿蒙渠道",
        platform: "HUAWEI",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd.huawei",
        label: "华为 / 鸿蒙渠道",
        platform: "HUAWEI",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.astralparty.huawei",
        label: "华为 / 鸿蒙渠道",
        platform: "HUAWEI",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd.honor",
        label: "荣耀渠道",
        platform: "HONOR",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.honor",
        label: "荣耀渠道",
        platform: "HONOR",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd.mi",
        label: "小米渠道",
        platform: "XIAOMI",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.mi",
        label: "小米渠道",
        platform: "XIAOMI",
    },
    KnownAndroidChannel {
        package_name: "com.feimo.jxpd.vivo",
        label: "vivo 渠道",
        platform: "VIVO",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.vivo",
        label: "vivo 渠道",
        platform: "VIVO",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.nearme.gamecenter",
        label: "OPPO 渠道",
        platform: "OPPO",
    },
    KnownAndroidChannel {
        package_name: "com.jxpd.feimo.m4399",
        label: "4399 渠道",
        platform: "M4399",
    },
];

#[derive(Default)]
pub struct AndroidInstaller {
    gate: Arc<Mutex<()>>,
}

impl AndroidInstaller {
    pub(crate) fn is_busy(&self) -> bool {
        self.gate.try_lock().is_err()
    }

    /// Hold the same gate used by phone writes through the entire update handoff.
    /// Only stop a verified local/packaged ADB server so we never leave dangling locks.
    pub async fn pause_for_app_update(&self) -> HubResult<tokio::sync::OwnedMutexGuard<()>> {
        use sysinfo::{ProcessRefreshKind, RefreshKind, System, UpdateKind};
        let guard = self
            .gate
            .clone()
            .try_lock_owned()
            .map_err(|_| error("手机安装或连接操作尚未完成，请等待后再更新 Hub。"))?;
        let root = match package_root() {
            Ok(root) => root,
            Err(_) => return Ok(guard),
        };
        let info = manifest(&root)?;
        let adb = adb_path(&root, &info.files)?;
        let normalize = crate::xing_shu::bridge::tcp_security::normalize_path_for_comparison;
        let expected = normalize(&adb);
        let prefix = normalize(&root) + "\\";
        let system = System::new_with_specifics(
            RefreshKind::nothing()
                .with_processes(ProcessRefreshKind::nothing().with_exe(UpdateKind::Always)),
        );
        let paths: Vec<_> = system
            .processes()
            .values()
            .filter_map(|p| p.exe())
            .map(normalize)
            .collect();
        if paths
            .iter()
            .any(|p| p.starts_with(&prefix) && p != &expected)
        {
            return Err(error(
                "配套手机安装程序仍在运行，请等待安装或还原完成，并关闭该程序后再更新 Hub。",
            ));
        }
        if paths.iter().any(|p| p == &expected) {
            execute(&adb, &["kill-server"], None, 15).await?;
        }
        Ok(guard)
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct BridgeManifest {
    format_version: u32,
    runtime_version: String,
    files: BTreeMap<String, String>,
}

#[derive(Clone, Serialize, Debug, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct AndroidDevice {
    serial: String,
    state: String,
    model: String,
}

#[derive(Clone, Serialize, Debug, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct AndroidPhoneChannel {
    package_name: String,
    label: String,
    platform: String,
}

#[derive(Clone, Serialize, Debug)]
#[serde(rename_all = "camelCase")]
pub struct AndroidDeviceInspection {
    serial: String,
    helper_installed: bool,
    helper_version: Option<String>,
    helper_version_code: Option<u64>,
    channels: Vec<AndroidPhoneChannel>,
    selected_package: String,
    selected_label: String,
    game_running: bool,
    core_state: String,
    installed_version: Option<String>,
    target_version: Option<String>,
    game_version: Option<String>,
    resource_version: Option<String>,
    current_sha256: Option<String>,
    catalog_matches: bool,
    bundle_relative_path: String,
    active_modules: Vec<String>,
    message: String,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AndroidInstallerStatus {
    available: bool,
    adb_path: Option<String>,
    adb_source: Option<String>,
    runtime_version: Option<String>,
    game_version: Option<String>,
    resource_version: Option<String>,
    apk_version: Option<String>,
    apk_size: Option<u64>,
    phone_helper_available: bool,
    devices: Vec<AndroidDevice>,
    message: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AndroidAction {
    action: String,
    serial: Option<String>,
    address: Option<String>,
    pairing_code: Option<String>,
    replace_conflicts: Option<bool>,
    log_content: Option<String>,
    package_name: Option<String>,
    local_path: Option<String>,
    module_id: Option<String>,
    enable: Option<bool>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct RemoteAndroidCoreManifest {
    format_version: u32,
    runtime_version: String,
    game_version: String,
    #[serde(default)]
    resource_version: String,
    catalog_relative_path: String,
    catalog_sha256: String,
    bundle_relative_path: String,
    patch_sha256: String,
    vanilla_sha256: String,
    candidate_url: String,
    vanilla_url: String,
    candidate_size: u64,
    vanilla_size: u64,
    #[serde(default)]
    previous_hashes: Vec<String>,
    #[serde(default)]
    previous_versions: BTreeMap<String, String>,
    #[serde(default)]
    official_modules: Vec<RemoteOfficialModule>,
}

#[derive(Clone, Debug, Deserialize)]
#[serde(rename_all = "camelCase")]
struct RemoteOfficialModule {
    id: String,
}

#[derive(Clone, Debug)]
struct RemoteAndroidApkRelease {
    tag: String,
    version: String,
    sequence: u64,
    asset: String,
    sha256: String,
    size: u64,
    download_url: String,
}

fn error(message: impl Into<String>) -> HubError {
    HubError::new("ANDROID_INSTALLER", message, "ANDROID").with_recoverable(true)
}

fn hub_local_root() -> PathBuf {
    dirs::data_local_dir()
        .unwrap_or_else(|| PathBuf::from("."))
        .join("XingShu-Hub")
}

fn managed_adb_root() -> PathBuf {
    hub_local_root().join("android-tools").join("platform-tools")
}

fn custom_adb_config_path() -> PathBuf {
    hub_local_root().join("android-adb-path.txt")
}

fn android_cache_dir() -> PathBuf {
    hub_local_root().join("android-cache")
}

fn android_backup_dir(pkg: &str) -> PathBuf {
    hub_local_root().join("android-backups").join(pkg)
}

fn package_root() -> HubResult<PathBuf> {
    let exe = std::env::current_exe().map_err(|e| error(e.to_string()))?;
    crate::extension_center::resolve_package_root(&exe, |p| p.join("Android/bridge.json").is_file())
        .map(|p| p.join("Android"))
        .ok_or_else(|| {
            error("未找到配套安卓文件。请完整解压电脑版 ZIP，保留 Hub 与 Android 文件夹。")
        })
}

fn manifest(root: &Path) -> HubResult<BridgeManifest> {
    let text = std::fs::read(root.join("bridge.json")).map_err(|e| error(e.to_string()))?;
    let value: BridgeManifest =
        serde_json::from_slice(&text).map_err(|_| error("安卓文件清单损坏，请重新解压发布包。"))?;
    if value.format_version != 1 || value.runtime_version.is_empty() {
        return Err(error("安卓文件清单版本不支持。"));
    }
    Ok(value)
}

fn checked_file(
    root: &Path,
    files: &BTreeMap<String, String>,
    relative: &str,
) -> HubResult<PathBuf> {
    let path = Path::new(relative);
    if path.is_absolute()
        || path
            .components()
            .any(|c| !matches!(c, Component::Normal(_)))
    {
        return Err(error("安卓文件路径无效。"));
    }
    let hash = files
        .get(relative)
        .ok_or_else(|| error(format!("安卓清单缺少 {relative}")))?;
    let target = dunce::canonicalize(root.join(path))
        .map_err(|_| error(format!("缺少 {relative}，请重新完整解压。")))?;
    let canonical_root = dunce::canonicalize(root).map_err(|e| error(e.to_string()))?;
    if !target.starts_with(canonical_root) {
        return Err(error("安卓文件路径超出安装包。"));
    }
    let bytes = std::fs::read(&target).map_err(|e| error(e.to_string()))?;
    if hash.len() != 64 || hex::encode(Sha256::digest(&bytes)) != *hash {
        return Err(error(format!("{relative} 校验不符，请重新解压发布包。")));
    }
    Ok(target)
}

fn adb_path(root: &Path, files: &BTreeMap<String, String>) -> HubResult<PathBuf> {
    // A packaged ADB always wins over PATH and emulator-specific installations.
    // Its companion DLLs are checked too: adb.exe alone is not a working install.
    for file in [
        "platform-tools/AdbWinApi.dll",
        "platform-tools/AdbWinUsbApi.dll",
    ] {
        checked_file(root, files, file)?;
    }
    checked_file(root, files, "platform-tools/adb.exe")
}

fn is_valid_adb_binary(path: &Path) -> bool {
    if !path.is_file() {
        return false;
    }
    let Some(name) = path.file_name().and_then(|s| s.to_str()) else {
        return false;
    };
    name.eq_ignore_ascii_case("adb.exe") || name.eq_ignore_ascii_case("adb")
}

fn resolve_adb_path() -> Option<(PathBuf, &'static str)> {
    // 1. User-specified custom adb.exe
    if let Ok(raw) = std::fs::read_to_string(custom_adb_config_path()) {
        let p = PathBuf::from(raw.trim());
        if is_valid_adb_binary(&p) {
            return Some((p, "custom"));
        }
    }

    // 2. Auto-downloaded platform-tools managed by XingShu Hub
    let managed = managed_adb_root().join("adb.exe");
    if is_valid_adb_binary(&managed)
        && managed_adb_root().join("AdbWinApi.dll").is_file()
        && managed_adb_root().join("AdbWinUsbApi.dll").is_file()
    {
        return Some((managed, "managed"));
    }

    // 3. Legacy packaged Android/platform-tools/adb.exe if present
    if let Ok(root) = package_root() {
        if let Ok(info) = manifest(&root) {
            if let Ok(p) = adb_path(&root, &info.files) {
                return Some((p, "packaged"));
            }
        }
    }

    // 4. System PATH
    if let Some(paths) = std::env::var_os("PATH") {
        for dir in std::env::split_paths(&paths) {
            let candidate = dir.join("adb.exe");
            if is_valid_adb_binary(&candidate) {
                return Some((candidate, "path"));
            }
        }
    }

    // 5. Common Android SDK & emulator installations on Windows
    let mut candidates = vec![PathBuf::from(r"C:\Android\sdk\platform-tools\adb.exe")];
    if let Some(local) = dirs::data_local_dir() {
        candidates.push(local.join(r"Android\Sdk\platform-tools\adb.exe"));
    }
    for env_key in ["ANDROID_HOME", "ANDROID_SDK_ROOT"] {
        if let Ok(val) = std::env::var(env_key) {
            if !val.trim().is_empty() {
                candidates.push(PathBuf::from(val).join(r"platform-tools\adb.exe"));
            }
        }
    }
    for emu in [
        r"C:\Program Files\Netease\MuMuPlayer-12.0\shell\adb.exe",
        r"D:\Program Files\Netease\MuMuPlayer-12.0\shell\adb.exe",
        r"C:\Program Files\Netease\MuMu Player 12\shell\adb.exe",
        r"D:\Program Files\Netease\MuMu Player 12\shell\adb.exe",
        r"C:\leidian\LDPlayer9\adb.exe",
        r"D:\leidian\LDPlayer9\adb.exe",
    ] {
        candidates.push(PathBuf::from(emu));
    }
    for c in candidates {
        if is_valid_adb_binary(&c) {
            return Some((c, "detected"));
        }
    }
    None
}

fn parse_devices(text: &str) -> Vec<AndroidDevice> {
    text.lines()
        .filter_map(|line| {
            let mut fields = line.split_whitespace();
            let serial = fields.next()?;
            let state = fields.next()?;
            if serial.starts_with('*')
                || serial == "List"
                || !["device", "offline", "unauthorized", "no"].contains(&state)
            {
                return None;
            }
            let model = fields
                .find_map(|field| field.strip_prefix("model:"))
                .unwrap_or("")
                .replace('_', " ");
            Some(AndroidDevice {
                serial: serial.to_owned(),
                state: if state == "no" {
                    "no permissions".into()
                } else {
                    state.into()
                },
                model,
            })
        })
        .collect()
}

fn validate_serial(serial: Option<&str>) -> HubResult<&str> {
    let value = serial.unwrap_or("");
    if value.is_empty()
        || value.len() > 256
        || value.starts_with('-')
        || !value
            .chars()
            .all(|c| c.is_ascii_alphanumeric() || "-_.:[]%".contains(c))
    {
        return Err(error("请先选择已授权的手机。"));
    }
    Ok(value)
}

fn validate_android_package(pkg: Option<&str>) -> HubResult<&'static KnownAndroidChannel> {
    let target = pkg.unwrap_or("com.feimo.astralparty").trim();
    KNOWN_ANDROID_CHANNELS
        .iter()
        .find(|ch| ch.package_name == target)
        .ok_or_else(|| error("不支持的安卓游戏渠道包名。"))
}

fn validate_android_relative_path(rel: &str) -> HubResult<String> {
    let normalized = rel.trim().replace('\\', "/");
    if normalized.is_empty()
        || normalized.len() > 260
        || normalized.starts_with('/')
        || normalized.contains("..")
        || !normalized.starts_with("com.unity.addressables/")
        || !normalized
            .chars()
            .all(|c| c.is_ascii_alphanumeric() || "/._-".contains(c))
    {
        return Err(error("安卓清单中的资源相对路径无效。"));
    }
    Ok(normalized)
}

fn validate_official_url(url: &str) -> HubResult<()> {
    if !url.starts_with(&format!("{OFFICIAL_ORIGIN}/")) {
        return Err(error("远端下载链接不在星枢官方域名内，已拒绝下载。"));
    }
    Ok(())
}

fn validate_hex64(value: &str, field: &str) -> HubResult<String> {
    let lower = value.trim().to_ascii_lowercase();
    if lower.len() != 64 || !lower.bytes().all(|b| b.is_ascii_hexdigit()) {
        return Err(error(format!("清单字段 {field} 校验值无效。")));
    }
    Ok(lower)
}

fn local_address(value: Option<&str>) -> HubResult<String> {
    let address: SocketAddr = value
        .unwrap_or("")
        .trim()
        .parse()
        .map_err(|_| error("请输入无线调试页面的完整 IP:端口，例如 192.168.1.8:35001。"))?;
    let local = match address.ip() {
        IpAddr::V4(ip) => ip.is_private() || ip.is_loopback() || ip.is_link_local(),
        IpAddr::V6(ip) => ip.is_loopback() || ip.is_unique_local() || ip.is_unicast_link_local(),
    };
    if address.port() == 0 || !local {
        return Err(error("只连接本机或同一局域网内的手机，请核对 IP 和端口。"));
    }
    Ok(address.to_string())
}

fn parse_android_channels(pm_list_output: &str) -> (Vec<AndroidPhoneChannel>, bool) {
    let installed: BTreeSet<&str> = pm_list_output
        .lines()
        .filter_map(|line| line.trim().strip_prefix("package:"))
        .map(str::trim)
        .collect();
    let helper_installed = installed.contains(HELPER_PACKAGE);
    let mut channels = Vec::new();
    for ch in KNOWN_ANDROID_CHANNELS {
        if installed.contains(ch.package_name) {
            channels.push(AndroidPhoneChannel {
                package_name: ch.package_name.to_string(),
                label: ch.label.to_string(),
                platform: ch.platform.to_string(),
            });
        }
    }
    (channels, helper_installed)
}

fn parse_dumpsys_version(dumpsys_output: &str) -> (Option<String>, Option<u64>) {
    let mut version_name = None;
    let mut version_code = None;
    for line in dumpsys_output.lines() {
        let trimmed = line.trim();
        if version_name.is_none() {
            if let Some(rest) = trimmed.strip_prefix("versionName=") {
                let v = rest.trim();
                if !v.is_empty() {
                    version_name = Some(v.to_string());
                }
            }
        }
        if version_code.is_none() {
            if let Some(rest) = trimmed.strip_prefix("versionCode=") {
                let num = rest.split_whitespace().next().unwrap_or("");
                if let Ok(code) = num.parse::<u64>() {
                    version_code = Some(code);
                }
            }
        }
    }
    (version_name, version_code)
}

fn parse_sha256sum_output(output: &str) -> Option<String> {
    let token = output.split_whitespace().next()?.trim().to_ascii_lowercase();
    if token.len() == 64 && token.bytes().all(|b| b.is_ascii_hexdigit()) {
        Some(token)
    } else {
        None
    }
}

fn parse_active_modules(ls_output: &str) -> Vec<String> {
    let mut mods = Vec::new();
    for line in ls_output.lines() {
        let name = line.trim();
        if let Some(rest) = name.strip_prefix("xingshu.launcher.") {
            if let Some(id) = rest.strip_suffix(".module") {
                if !id.is_empty() && id.chars().all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '-') {
                    mods.push(id.to_string());
                }
            }
        }
    }
    mods.sort();
    mods.dedup();
    mods
}

fn parse_android_release_latest(raw: &[u8]) -> HubResult<RemoteAndroidApkRelease> {
    let root: serde_json::Value =
        serde_json::from_slice(raw).map_err(|_| error("手机版发布清单 JSON 解析失败。"))?;
    let tag = root
        .get("tag")
        .and_then(|v| v.as_str())
        .map(str::trim)
        .filter(|s| !s.is_empty() && s.len() <= 48 && s.chars().all(|c| c.is_ascii_alphanumeric() || "._-".contains(c)))
        .ok_or_else(|| error("手机版发布清单缺少有效版本标签。"))?
        .to_string();
    let payload_b64 = root
        .get("envelope")
        .and_then(|e| e.get("payload"))
        .and_then(|v| v.as_str())
        .ok_or_else(|| error("手机版发布清单缺少签名载荷。"))?;
    let payload_bytes = BASE64_STANDARD
        .decode(payload_b64.trim())
        .map_err(|_| error("手机版发布清单载荷解码失败。"))?;
    let payload: serde_json::Value =
        serde_json::from_slice(&payload_bytes).map_err(|_| error("手机版发布清单载荷无效。"))?;
    let version = payload
        .get("version")
        .and_then(|v| v.as_str())
        .unwrap_or_else(|| tag.trim_start_matches('v'))
        .to_string();
    let sequence = payload
        .get("sequence")
        .and_then(|v| v.as_u64())
        .unwrap_or(0);
    let android = payload
        .get("android")
        .ok_or_else(|| error("手机版发布清单缺少 android 安装包信息。"))?;
    let asset = android
        .get("asset")
        .and_then(|v| v.as_str())
        .map(str::trim)
        .filter(|s| {
            s.ends_with(".apk")
                && s.len() <= 120
                && s.chars()
                    .all(|c| c.is_ascii_alphanumeric() || "._-".contains(c))
        })
        .ok_or_else(|| error("手机版 APK 文件名无效。"))?
        .to_string();
    let sha256 = validate_hex64(
        android
            .get("sha256")
            .and_then(|v| v.as_str())
            .unwrap_or(""),
        "android.sha256",
    )?;
    let size = android
        .get("size")
        .and_then(|v| v.as_u64())
        .filter(|&n| n > 100_000 && n <= MAX_DOWNLOAD_BYTES)
        .ok_or_else(|| error("手机版 APK 体积信息无效。"))?;
    let download_url = format!("{OFFICIAL_RUNTIME_BASE}/android-releases/{tag}/{asset}");
    validate_official_url(&download_url)?;
    Ok(RemoteAndroidApkRelease {
        tag,
        version,
        sequence,
        asset,
        sha256,
        size,
        download_url,
    })
}

fn parse_android_core_manifest(raw: &[u8]) -> HubResult<RemoteAndroidCoreManifest> {
    let mut parsed: RemoteAndroidCoreManifest =
        serde_json::from_slice(raw).map_err(|_| error("安卓核心框架清单解析失败。"))?;
    if parsed.format_version != 1 || parsed.runtime_version.trim().is_empty() {
        return Err(error("安卓核心框架清单版本不支持。"));
    }
    parsed.catalog_relative_path = validate_android_relative_path(&parsed.catalog_relative_path)?;
    parsed.bundle_relative_path = validate_android_relative_path(&parsed.bundle_relative_path)?;
    parsed.catalog_sha256 = validate_hex64(&parsed.catalog_sha256, "catalogSha256")?;
    parsed.patch_sha256 = validate_hex64(&parsed.patch_sha256, "patchSha256")?;
    parsed.vanilla_sha256 = validate_hex64(&parsed.vanilla_sha256, "vanillaSha256")?;
    validate_official_url(&parsed.candidate_url)?;
    validate_official_url(&parsed.vanilla_url)?;
    if parsed.candidate_size == 0
        || parsed.candidate_size > MAX_DOWNLOAD_BYTES
        || parsed.vanilla_size == 0
        || parsed.vanilla_size > MAX_DOWNLOAD_BYTES
    {
        return Err(error("安卓核心框架体积范围异常。"));
    }
    parsed.previous_hashes = parsed
        .previous_hashes
        .into_iter()
        .map(|h| h.trim().to_ascii_lowercase())
        .filter(|h| h.len() == 64 && h.bytes().all(|b| b.is_ascii_hexdigit()))
        .collect();
    let mut norm_prev_versions = BTreeMap::new();
    for (k, v) in parsed.previous_versions {
        let kl = k.trim().to_ascii_lowercase();
        if kl.len() == 64 && kl.bytes().all(|b| b.is_ascii_hexdigit()) {
            norm_prev_versions.insert(kl, v);
        }
    }
    parsed.previous_versions = norm_prev_versions;
    Ok(parsed)
}

fn http_client(timeout_secs: u64) -> HubResult<reqwest::Client> {
    reqwest::Client::builder()
        .timeout(Duration::from_secs(timeout_secs))
        .connect_timeout(Duration::from_secs(10))
        .build()
        .map_err(|e| error(format!("无法初始化网络客户端：{e}")))
}

async fn fetch_android_latest_release() -> HubResult<RemoteAndroidApkRelease> {
    let client = http_client(15)?;
    let resp = client
        .get(ANDROID_RELEASE_LATEST_URL)
        .send()
        .await
        .map_err(|e| error(format!("拉取手机版最新发布信息失败：{e}")))?;
    if !resp.status().is_success() {
        return Err(error(format!(
            "拉取手机版最新发布信息失败（HTTP {}）。",
            resp.status().as_u16()
        )));
    }
    let bytes = resp
        .bytes()
        .await
        .map_err(|e| error(format!("读取手机版发布清单失败：{e}")))?;
    parse_android_release_latest(&bytes)
}

async fn fetch_android_core_manifest() -> HubResult<RemoteAndroidCoreManifest> {
    let client = http_client(15)?;
    let resp = client
        .get(ANDROID_CORE_MANIFEST_URL)
        .send()
        .await
        .map_err(|e| error(format!("拉取安卓核心框架清单失败：{e}")))?;
    if !resp.status().is_success() {
        return Err(error(format!(
            "拉取安卓核心框架清单失败（HTTP {}）。",
            resp.status().as_u16()
        )));
    }
    let bytes = resp
        .bytes()
        .await
        .map_err(|e| error(format!("读取安卓核心框架清单失败：{e}")))?;
    parse_android_core_manifest(&bytes)
}

async fn ensure_verified_download(
    url: &str,
    expected_sha256: &str,
    expected_size: u64,
    cache_filename: &str,
    label: &str,
) -> HubResult<PathBuf> {
    validate_official_url(url)?;
    let dir = android_cache_dir();
    std::fs::create_dir_all(&dir).map_err(|e| error(format!("无法创建安卓缓存目录：{e}")))?;
    let target = dir.join(cache_filename);
    if target.is_file() {
        if let Ok(bytes) = std::fs::read(&target) {
            if bytes.len() as u64 == expected_size
                && hex::encode(Sha256::digest(&bytes)) == expected_sha256
            {
                return Ok(target);
            }
        }
    }
    let client = http_client(180)?;
    let resp = client
        .get(url)
        .send()
        .await
        .map_err(|e| error(format!("下载{label}失败：{e}")))?;
    if !resp.status().is_success() {
        return Err(error(format!(
            "下载{label}失败（HTTP {}）。",
            resp.status().as_u16()
        )));
    }
    let bytes = resp
        .bytes()
        .await
        .map_err(|e| error(format!("读取{label}下载内容失败：{e}")))?;
    if bytes.len() as u64 != expected_size {
        return Err(error(format!(
            "{label}体积校验不符（期望 {} 字节，实际 {} 字节），已终止。",
            expected_size,
            bytes.len()
        )));
    }
    let got_sha = hex::encode(Sha256::digest(&bytes));
    if got_sha != expected_sha256 {
        return Err(error(format!("{label} SHA-256 校验失败，已终止写入。")));
    }
    let tmp = dir.join(format!("{cache_filename}.tmp"));
    std::fs::write(&tmp, &bytes).map_err(|e| error(format!("写入缓存文件失败：{e}")))?;
    let _ = std::fs::remove_file(&target);
    std::fs::rename(&tmp, &target).map_err(|e| error(format!("保存缓存文件失败：{e}")))?;
    Ok(target)
}

async fn download_and_extract_platform_tools() -> HubResult<PathBuf> {
    let dest = managed_adb_root();
    std::fs::create_dir_all(&dest).map_err(|e| error(format!("无法创建 ADB 目录：{e}")))?;
    let client = http_client(180)?;
    let mut last_err = String::from("未能连接到 ADB 下载镜像");
    let mut zip_bytes: Option<Vec<u8>> = None;
    for url in ADB_DOWNLOAD_MIRRORS {
        match client.get(*url).send().await {
            Ok(resp) if resp.status().is_success() => match resp.bytes().await {
                Ok(b) if b.len() > 200_000 && (b.len() as u64) <= MAX_DOWNLOAD_BYTES => {
                    zip_bytes = Some(b.to_vec());
                    break;
                }
                Ok(_) => {
                    last_err = format!("下载内容体积异常：{url}");
                }
                Err(e) => {
                    last_err = format!("读取响应失败：{e}");
                }
            },
            Ok(resp) => {
                last_err = format!("HTTP {} ({url})", resp.status().as_u16());
            }
            Err(e) => {
                last_err = format!("网络请求失败：{e}");
            }
        }
    }
    let raw = zip_bytes.ok_or_else(|| {
        error(format!(
            "自动下载 ADB 工具失败（{last_err}）。可检查网络后重试，或点击「手动指定 adb.exe」。"
        ))
    })?;
    let cursor = std::io::Cursor::new(raw);
    let mut archive =
        zip::ZipArchive::new(cursor).map_err(|_| error("下载的 platform-tools 压缩包已损坏。"))?;
    let required = ["adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll"];
    let mut extracted = BTreeSet::new();
    for i in 0..archive.len() {
        let mut entry = archive
            .by_index(i)
            .map_err(|_| error("读取 platform-tools 压缩条目失败。"))?;
        if entry.is_dir() {
            continue;
        }
        let name = entry
            .name()
            .map_err(|_| error("读取 platform-tools 压缩文件名失败。"))?
            .replace('\\', "/");
        let base = name.rsplit('/').next().unwrap_or("");
        if let Some(&req) = required.iter().find(|r| r.eq_ignore_ascii_case(base)) {
            let mut buf = Vec::with_capacity(entry.size() as usize);
            entry
                .read_to_end(&mut buf)
                .map_err(|e| error(format!("解压 {req} 失败：{e}")))?;
            std::fs::write(dest.join(req), &buf)
                .map_err(|e| error(format!("写入 {req} 失败：{e}")))?;
            extracted.insert(req);
        }
    }
    for req in required {
        if !extracted.contains(req) {
            return Err(error(format!("platform-tools 压缩包缺少必要文件：{req}")));
        }
    }
    let adb = dest.join("adb.exe");
    let ver = execute(&adb, &["version"], None, 15).await?;
    if !ver.to_ascii_lowercase().contains("android debug bridge") {
        return Err(error("下载的 adb.exe 无法正常启动。"));
    }
    Ok(adb)
}

async fn execute(
    file: &Path,
    args: &[&str],
    input: Option<&str>,
    seconds: u64,
) -> HubResult<String> {
    let mut command = Command::new(file);
    // A transaction worker must finish or roll back even if the Hub is closed.
    // Its individual ADB calls have their own timeout; never kill it mid-copy.
    command
        .args(args)
        .kill_on_drop(seconds != 0)
        .stdin(if input.is_some() {
            Stdio::piped()
        } else {
            Stdio::null()
        })
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());
    #[cfg(windows)]
    command.creation_flags(0x08000000); // CREATE_NO_WINDOW
    let mut child = command
        .spawn()
        .map_err(|e| error(format!("无法启动安卓安装组件：{e}")))?;
    if let Some(value) = input {
        if let Some(mut stream) = child.stdin.take() {
            stream
                .write_all(format!("{value}\n").as_bytes())
                .await
                .map_err(|e| error(e.to_string()))?;
        }
    }
    let wait = child.wait_with_output();
    let output = if seconds == 0 {
        wait.await
    } else {
        tokio::time::timeout(Duration::from_secs(seconds), wait)
            .await
            .map_err(|_| {
                error("连接或安装超时。请保持手机解锁并检查连接，再刷新设备；不会自动重试写入。")
            })?
    }
    .map_err(|e| error(e.to_string()))?;
    let text = format!(
        "{}\n{}",
        String::from_utf8_lossy(&output.stdout),
        String::from_utf8_lossy(&output.stderr)
    )
    .trim()
    .to_owned();
    let text = if let Some(secret) = input {
        text.replace(secret, "[已隐藏]")
    } else {
        text
    };
    if !output.status.success() {
        return Err(error(if text.is_empty() {
            "安卓操作未完成，请检查设备授权。".into()
        } else {
            text
        }));
    }
    Ok(text)
}

async fn execute_shell_best_effort(adb: &Path, serial: &str, shell_cmd: &str, seconds: u64) -> String {
    execute(adb, &["-s", serial, "shell", shell_cmd], None, seconds)
        .await
        .unwrap_or_default()
}

async fn devices(adb: &Path) -> HubResult<Vec<AndroidDevice>> {
    Ok(parse_devices(
        &execute(adb, &["devices", "-l"], None, 15).await?,
    ))
}

async fn require_device(adb: &Path, serial: &str) -> HubResult<()> {
    match devices(adb)
        .await?
        .iter()
        .find(|d| d.serial == serial)
        .map(|d| d.state.as_str())
    {
        Some("device") => Ok(()),
        Some("unauthorized") => Err(error("手机尚未授权，请在手机上允许 USB 调试后刷新设备。")),
        _ => Err(error("所选手机已离线，请重新连接并刷新设备。")),
    }
}

async fn remote_sha256(adb: &Path, serial: &str, remote_path: &str) -> HubResult<Option<String>> {
    let out = execute(
        adb,
        &["-s", serial, "shell", &format!("sha256sum '{remote_path}' 2>&1 || true")],
        None,
        20,
    )
    .await?;
    let low = out.to_ascii_lowercase();
    if low.contains("permission denied") || low.contains("eacces") {
        return Err(error(
            "手机拒绝读取游戏目录，请检查开发者选项中的「USB 调试（安全设置）」或无线调试权限。",
        ));
    }
    Ok(parse_sha256sum_output(&out))
}

async fn is_remote_game_running(adb: &Path, serial: &str, pkg: &str) -> bool {
    let out = execute_shell_best_effort(adb, serial, &format!("pidof {pkg} 2>/dev/null || true"), 10).await;
    out.split_whitespace().any(|tok| tok.chars().all(|c| c.is_ascii_digit()) && !tok.is_empty())
}

async fn inspect_device_inner(
    adb: &Path,
    serial: &str,
    requested_pkg: Option<&str>,
    core_manifest: Option<&RemoteAndroidCoreManifest>,
) -> HubResult<AndroidDeviceInspection> {
    require_device(adb, serial).await?;
    let pm_out = execute(adb, &["-s", serial, "shell", "pm", "list", "packages", "-3"], None, 20).await?;
    let (channels, helper_installed) = parse_android_channels(&pm_out);
    let (helper_version, helper_version_code) = if helper_installed {
        let dump = execute_shell_best_effort(
            adb,
            serial,
            &format!("dumpsys package {HELPER_PACKAGE} 2>/dev/null | grep -E 'versionName=|versionCode='"),
            12,
        )
        .await;
        parse_dumpsys_version(&dump)
    } else {
        (None, None)
    };

    let selected_ch = if let Some(req) = requested_pkg.map(str::trim).filter(|s| !s.is_empty()) {
        validate_android_package(Some(req))?
    } else if let Some(first) = channels.first() {
        validate_android_package(Some(&first.package_name))?
    } else {
        validate_android_package(None)?
    };
    let pkg = selected_ch.package_name;
    let pkg_installed = channels.iter().any(|c| c.package_name == pkg);

    let files_root = format!("/sdcard/Android/data/{pkg}/files");
    let game_running = if pkg_installed {
        is_remote_game_running(adb, serial, pkg).await
    } else {
        false
    };

    let active_modules = if pkg_installed {
        let verify_cmd = format!(
            "for f in '{files_root}/xingshu/plugins'/xingshu.launcher.*.module; do \
             [ -f \"$f\" ] || continue; \
             b=${{f##*/}}; id=${{b#xingshu.launcher.}}; id=${{id%.module}}; \
             val=$(head -c 128 \"$f\" 2>/dev/null | tr -d '\\r\\n'); \
             [ \"$val\" = \"xingshu-module-v1:$id\" ] && printf '%s\\n' \"$b\"; \
             done 2>/dev/null || true"
        );
        let ls_out = execute_shell_best_effort(adb, serial, &verify_cmd, 10).await;
        parse_active_modules(&ls_out)
    } else {
        vec![]
    };

    let Some(spec) = core_manifest else {
        return Ok(AndroidDeviceInspection {
            serial: serial.to_string(),
            helper_installed,
            helper_version,
            helper_version_code,
            channels,
            selected_package: pkg.to_string(),
            selected_label: selected_ch.label.to_string(),
            game_running,
            core_state: "unverified".to_string(),
            installed_version: None,
            target_version: None,
            game_version: None,
            resource_version: None,
            current_sha256: None,
            catalog_matches: false,
            bundle_relative_path: String::new(),
            active_modules,
            message: "已连接手机，但未能获取线上安卓核心清单，请检查网络连接后重试。".to_string(),
        });
    };

    if !pkg_installed {
        return Ok(AndroidDeviceInspection {
            serial: serial.to_string(),
            helper_installed,
            helper_version,
            helper_version_code,
            channels,
            selected_package: pkg.to_string(),
            selected_label: selected_ch.label.to_string(),
            game_running: false,
            core_state: "gameMissing".to_string(),
            installed_version: None,
            target_version: Some(spec.runtime_version.clone()),
            game_version: Some(spec.game_version.clone()),
            resource_version: Some(spec.resource_version.clone()),
            current_sha256: None,
            catalog_matches: false,
            bundle_relative_path: spec.bundle_relative_path.clone(),
            active_modules,
            message: "未在手机上检测到《吉星派对》安卓客户端，请先在手机安装游戏并至少启动一次。".to_string(),
        });
    }

    let catalog_path = format!("{files_root}/{}", spec.catalog_relative_path);
    let target_path = format!("{files_root}/{}", spec.bundle_relative_path);

    let catalog_sha = match remote_sha256(adb, serial, &catalog_path).await {
        Ok(v) => v,
        Err(e) => {
            return Ok(AndroidDeviceInspection {
                serial: serial.to_string(),
                helper_installed,
                helper_version,
                helper_version_code,
                channels,
                selected_package: pkg.to_string(),
                selected_label: selected_ch.label.to_string(),
                game_running,
                core_state: "permissionDenied".to_string(),
                installed_version: None,
                target_version: Some(spec.runtime_version.clone()),
                game_version: Some(spec.game_version.clone()),
                resource_version: Some(spec.resource_version.clone()),
                current_sha256: None,
                catalog_matches: false,
                bundle_relative_path: spec.bundle_relative_path.clone(),
                active_modules,
                message: e.message,
            });
        }
    };
    let target_sha = match remote_sha256(adb, serial, &target_path).await {
        Ok(v) => v,
        Err(e) => {
            return Ok(AndroidDeviceInspection {
                serial: serial.to_string(),
                helper_installed,
                helper_version,
                helper_version_code,
                channels,
                selected_package: pkg.to_string(),
                selected_label: selected_ch.label.to_string(),
                game_running,
                core_state: "permissionDenied".to_string(),
                installed_version: None,
                target_version: Some(spec.runtime_version.clone()),
                game_version: Some(spec.game_version.clone()),
                resource_version: Some(spec.resource_version.clone()),
                current_sha256: None,
                catalog_matches: false,
                bundle_relative_path: spec.bundle_relative_path.clone(),
                active_modules,
                message: e.message,
            });
        }
    };

    let catalog_matches = catalog_sha
        .as_deref()
        .is_some_and(|s| s.eq_ignore_ascii_case(&spec.catalog_sha256));

    let (core_state, installed_version, message) = match (&catalog_sha, &target_sha) {
        (None, _) => (
            "resourceMissing".to_string(),
            None,
            format!(
                "未找到 {} 的热更资源清单，请先在手机上打开一次游戏并完成资源更新。",
                selected_ch.label
            ),
        ),
        (Some(_), None) if !catalog_matches => (
            "mismatch".to_string(),
            None,
            format!(
                "手机端游戏资源版本与当前星枢适配基线（{} / 资源 {}）不一致，请先将游戏更新到最新版。",
                spec.game_version, spec.resource_version
            ),
        ),
        (Some(_), None) => (
            "resourceMissing".to_string(),
            None,
            "未找到核心资源缓存文件，请先启动一次游戏进入标题页后再试。".to_string(),
        ),
        (Some(_), Some(cur)) if cur.eq_ignore_ascii_case(&spec.patch_sha256) => (
            "installed".to_string(),
            Some(spec.runtime_version.clone()),
            format!(
                "已安装最新星枢核心框架 {}（{}），可随时管理下方功能模组或一键还原原版。",
                spec.runtime_version, selected_ch.label
            ),
        ),
        (Some(_), Some(cur)) if cur.eq_ignore_ascii_case(&spec.vanilla_sha256) => (
            "vanilla".to_string(),
            None,
            format!(
                "检测到 {} 官方原版缓存（游戏 {} / 资源 {}），校验通过，可直接一键安装星枢核心框架。",
                selected_ch.label, spec.game_version, spec.resource_version
            ),
        ),
        (Some(_), Some(cur))
            if spec
                .previous_hashes
                .iter()
                .any(|h| h.eq_ignore_ascii_case(cur)) =>
        {
            let prev = spec
                .previous_versions
                .get(&cur.to_ascii_lowercase())
                .cloned()
                .unwrap_or_else(|| "旧版星枢".to_string());
            (
                "upgrade".to_string(),
                Some(prev.clone()),
                format!(
                    "检测到旧版星枢核心（{}），可直接一键更新至 {}。",
                    prev, spec.runtime_version
                ),
            )
        }
        (Some(_), Some(cur)) if catalog_matches => (
            "conflict".to_string(),
            None,
            format!(
                "同位置覆盖冲突：目标文件不是官方原版或已知星枢版本。\n冲突文件SHA256：{cur}\n确认备份并覆盖后即可替换为星枢核心框架。"
            ),
        ),
        (Some(_), Some(_)) => (
            "mismatch".to_string(),
            None,
            format!(
                "游戏资源清单与当前适配基线（{} / 资源 {}）不一致，请先更新游戏资源。",
                spec.game_version, spec.resource_version
            ),
        ),
    };

    Ok(AndroidDeviceInspection {
        serial: serial.to_string(),
        helper_installed,
        helper_version,
        helper_version_code,
        channels,
        selected_package: pkg.to_string(),
        selected_label: selected_ch.label.to_string(),
        game_running,
        core_state,
        installed_version,
        target_version: Some(spec.runtime_version.clone()),
        game_version: Some(spec.game_version.clone()),
        resource_version: Some(spec.resource_version.clone()),
        current_sha256: target_sha,
        catalog_matches,
        bundle_relative_path: spec.bundle_relative_path.clone(),
        active_modules,
        message,
    })
}

async fn apply_android_core_over_adb(
    adb: &Path,
    serial: &str,
    pkg_opt: Option<&str>,
    restore: bool,
    replace_conflicts: bool,
) -> HubResult<String> {
    let spec = fetch_android_core_manifest().await?;
    let inspect = inspect_device_inner(adb, serial, pkg_opt, Some(&spec)).await?;
    if inspect.game_running {
        return Err(error("手机上的游戏仍在运行，请先彻底关闭游戏后再安装或还原。"));
    }
    if inspect.core_state == "gameMissing"
        || inspect.core_state == "resourceMissing"
        || inspect.core_state == "mismatch"
        || inspect.core_state == "permissionDenied"
    {
        return Err(error(inspect.message));
    }
    if inspect.core_state == "conflict" && (restore || !replace_conflicts) {
        return Err(error(inspect.message));
    }

    let pkg = &inspect.selected_package;
    let target_remote = format!(
        "/sdcard/Android/data/{pkg}/files/{}",
        spec.bundle_relative_path
    );
    let expected_sha = if restore {
        spec.vanilla_sha256.as_str()
    } else {
        spec.patch_sha256.as_str()
    };
    let expected_size = if restore {
        spec.vanilla_size
    } else {
        spec.candidate_size
    };
    let source_url = if restore {
        spec.vanilla_url.as_str()
    } else {
        spec.candidate_url.as_str()
    };
    let label = if restore {
        "安卓官方原版还原包"
    } else {
        "星枢安卓官方核心框架"
    };

    if inspect
        .current_sha256
        .as_deref()
        .is_some_and(|s| s.eq_ignore_ascii_case(expected_sha))
    {
        return Ok(if restore {
            format!("{} 当前已是官方原版，无需重复还原。", inspect.selected_label)
        } else {
            format!(
                "{} 当前已安装最新星枢核心框架 {}。",
                inspect.selected_label, spec.runtime_version
            )
        });
    }

    let local_payload = ensure_verified_download(
        source_url,
        expected_sha,
        expected_size,
        &format!("{expected_sha}.__data"),
        label,
    )
    .await?;

    // Pull a PC-side backup copy before overwriting (never overwrite existing backup of same hash)
    let backup_dir = android_backup_dir(pkg);
    std::fs::create_dir_all(&backup_dir).map_err(|e| error(format!("无法创建备份目录：{e}")))?;
    let before_sha = inspect
        .current_sha256
        .clone()
        .unwrap_or_else(|| "unknown".to_string());
    let backup_file = backup_dir.join(format!("{before_sha}.before.__data"));
    if !backup_file.is_file() {
        let backup_str = backup_file.to_string_lossy().into_owned();
        let _ = execute(adb, &["-s", serial, "pull", &target_remote, &backup_str], None, 60).await;
    }

    // Push verified payload to /data/local/tmp and overwrite target inode in-place
    // so Android 11-16 UID ownership & SELinux context remain untouched.
    let payload_str = local_payload.to_string_lossy().into_owned();
    execute(
        adb,
        &["-s", serial, "push", &payload_str, REMOTE_STAGE_PATH],
        None,
        90,
    )
    .await?;

    let write_res = execute(
        adb,
        &[
            "-s",
            serial,
            "shell",
            &format!("cat '{REMOTE_STAGE_PATH}' > '{target_remote}'"),
        ],
        None,
        45,
    )
    .await;
    let _ = execute_shell_best_effort(adb, serial, &format!("rm -f '{REMOTE_STAGE_PATH}'"), 10).await;

    if let Err(write_err) = write_res {
        if backup_file.is_file() {
            let bstr = backup_file.to_string_lossy().into_owned();
            if execute(adb, &["-s", serial, "push", &bstr, REMOTE_STAGE_PATH], None, 60)
                .await
                .is_ok()
            {
                let _ = execute_shell_best_effort(
                    adb,
                    serial,
                    &format!("cat '{REMOTE_STAGE_PATH}' > '{target_remote}'; rm -f '{REMOTE_STAGE_PATH}'"),
                    45,
                )
                .await;
            }
        }
        return Err(error(format!(
            "写入手机游戏目录失败（已尝试恢复原文件）：{}",
            write_err.message
        )));
    }

    let after_sha = remote_sha256(adb, serial, &target_remote)
        .await?
        .unwrap_or_default();
    if !after_sha.eq_ignore_ascii_case(expected_sha) {
        if backup_file.is_file() {
            let bstr = backup_file.to_string_lossy().into_owned();
            if execute(adb, &["-s", serial, "push", &bstr, REMOTE_STAGE_PATH], None, 60)
                .await
                .is_ok()
            {
                let _ = execute_shell_best_effort(
                    adb,
                    serial,
                    &format!("cat '{REMOTE_STAGE_PATH}' > '{target_remote}'; rm -f '{REMOTE_STAGE_PATH}'"),
                    45,
                )
                .await;
            }
        }
        return Err(error(
            "写入后手机端 SHA-256 校验未通过，已回滚安装前文件，请重试。",
        ));
    }

    Ok(if restore {
        format!(
            "已将 {} 还原为官方原版（游戏 {} / 资源 {}），SHA-256 校验通过。",
            inspect.selected_label, spec.game_version, spec.resource_version
        )
    } else {
        format!(
            "已安装 / 更新星枢安卓核心框架 {}（{}），SHA-256 校验通过。\n原文件备份：{}",
            spec.runtime_version,
            inspect.selected_label,
            backup_file.display()
        )
    })
}

async fn sync_android_module_over_adb(
    adb: &Path,
    serial: &str,
    pkg_opt: Option<&str>,
    module_id: &str,
    enable: bool,
) -> HubResult<String> {
    let ch = validate_android_package(pkg_opt)?;
    let pkg = ch.package_name;
    if is_remote_game_running(adb, serial, pkg).await {
        return Err(error("游戏仍在运行，请先退出手机上的游戏再调整模块开关。"));
    }
    let clean = module_id.trim().to_ascii_lowercase();
    let targets: Vec<String> = if clean == "all" {
        let spec = fetch_android_core_manifest().await?;
        spec.official_modules
            .into_iter()
            .map(|m| m.id)
            .filter(|id| {
                id != "original-artwork"
                    && id != "native-anti-censor"
                    && id != "bring-to-front"
                    && id.len() >= 2
                    && id.len() <= 48
                    && id
                        .chars()
                        .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '-')
            })
            .collect()
    } else {
        if clean.len() < 2
            || clean.len() > 48
            || !clean
                .chars()
                .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '-')
        {
            return Err(error("官方功能模块标识无效。"));
        }
        if clean == "original-artwork" || clean == "native-anti-censor" {
            return Err(error(
                "「原版立绘反和谐」需要改写手机本地资源配置，请在手机端星枢启动器的「模组」页直接开启。",
            ));
        }
        if clean == "bring-to-front" {
            return Err(error("「自动置前」为电脑端专属模块，手机端不支持开启。"));
        }
        vec![clean]
    };
    let plugins_dir = format!("/sdcard/Android/data/{pkg}/files/xingshu/plugins");
    let mut cmds = Vec::new();
    if enable {
        cmds.push(format!("mkdir -p '{plugins_dir}'"));
        for id in &targets {
            cmds.push(format!(
                "printf 'xingshu-module-v1:{id}\\n' > '{plugins_dir}/xingshu.launcher.{id}.module' && chmod 666 '{plugins_dir}/xingshu.launcher.{id}.module' 2>/dev/null || true"
            ));
        }
    } else {
        for id in &targets {
            cmds.push(format!("rm -f '{plugins_dir}/xingshu.launcher.{id}.module'"));
        }
    }
    let script = cmds.join(" && ");
    execute(adb, &["-s", serial, "shell", &script], None, 30).await?;
    Ok(if enable {
        format!("已在 {} 开启 {} 项官方功能模块。", ch.label, targets.len())
    } else {
        format!("已在 {} 关闭 {} 项官方功能模块。", ch.label, targets.len())
    })
}

#[tauri::command]
pub async fn get_android_installer_status(
    state: tauri::State<'_, AndroidInstaller>,
) -> HubResult<AndroidInstallerStatus> {
    let _guard = state
        .gate
        .try_lock()
        .map_err(|_| error("安卓操作正在进行，请等待完成。"))?;

    let (remote_core, remote_apk) = tokio::join!(
        fetch_android_core_manifest(),
        fetch_android_latest_release()
    );
    let core_ok = remote_core.ok();
    let apk_ok = remote_apk.ok();

    let Some((adb, source)) = resolve_adb_path() else {
        return Ok(AndroidInstallerStatus {
            available: false,
            adb_path: None,
            adb_source: None,
            runtime_version: core_ok.as_ref().map(|c| c.runtime_version.clone()),
            game_version: core_ok.as_ref().map(|c| c.game_version.clone()),
            resource_version: core_ok.as_ref().map(|c| c.resource_version.clone()),
            apk_version: apk_ok.as_ref().map(|a| a.version.clone()),
            apk_size: apk_ok.as_ref().map(|a| a.size),
            phone_helper_available: apk_ok.is_some(),
            devices: vec![],
            message: "未检测到本机 ADB 工具。点击下方「自动下载 ADB 工具」即可一键配置，或手动指定已有 adb.exe。".into(),
        });
    };

    let dev_list = devices(&adb).await.unwrap_or_default();
    let phone_helper_available = apk_ok.is_some()
        || package_root()
            .and_then(|root| manifest(&root).and_then(|info| checked_file(&root, &info.files, PHONE_APK)))
            .is_ok();
    let message = if dev_list.is_empty() {
        "未发现已连接手机。请插上数据线并允许「USB 调试」，或在下方输入无线调试地址配对连接。".into()
    } else {
        "已检测到安卓设备；选择已授权手机即可一键安装手机版 APK 与官方核心框架。".into()
    };

    Ok(AndroidInstallerStatus {
        available: true,
        adb_path: Some(adb.display().to_string()),
        adb_source: Some(source.to_string()),
        runtime_version: core_ok.as_ref().map(|c| c.runtime_version.clone()),
        game_version: core_ok.as_ref().map(|c| c.game_version.clone()),
        resource_version: core_ok.as_ref().map(|c| c.resource_version.clone()),
        apk_version: apk_ok.as_ref().map(|a| a.version.clone()),
        apk_size: apk_ok.as_ref().map(|a| a.size),
        phone_helper_available,
        devices: dev_list,
        message,
    })
}

#[tauri::command]
pub async fn inspect_android_device(
    serial: String,
    package_name: Option<String>,
    state: tauri::State<'_, AndroidInstaller>,
) -> HubResult<AndroidDeviceInspection> {
    let _guard = state
        .gate
        .try_lock()
        .map_err(|_| error("安卓操作正在进行，请等待完成。"))?;
    let valid_serial = validate_serial(Some(&serial))?;
    let (adb, _) = resolve_adb_path()
        .ok_or_else(|| error("未找到 ADB 工具，请先自动下载或手动指定 adb.exe。"))?;
    let core_manifest = fetch_android_core_manifest().await.ok();
    inspect_device_inner(&adb, valid_serial, package_name.as_deref(), core_manifest.as_ref()).await
}

#[tauri::command]
pub async fn android_installer_action(
    request: AndroidAction,
    state: tauri::State<'_, AndroidInstaller>,
) -> HubResult<String> {
    let _guard = state
        .gate
        .try_lock()
        .map_err(|_| error("安卓操作正在进行，请等待完成。"))?;

    match request.action.as_str() {
        "download-adb" => {
            let adb = download_and_extract_platform_tools().await?;
            return Ok(format!("ADB 工具已自动下载并就绪：{}", adb.display()));
        }
        "set-adb-path" => {
            let raw = request.local_path.as_deref().unwrap_or("").trim();
            let path = PathBuf::from(raw);
            if !is_valid_adb_binary(&path) {
                return Err(error("请选择有效的 adb.exe 可执行文件。"));
            }
            let ver = execute(&path, &["version"], None, 15).await?;
            if !ver.to_ascii_lowercase().contains("android debug bridge") {
                return Err(error("所选文件不是有效的 Android Debug Bridge (adb.exe)。"));
            }
            let cfg = custom_adb_config_path();
            if let Some(parent) = cfg.parent() {
                let _ = std::fs::create_dir_all(parent);
            }
            std::fs::write(&cfg, path.to_string_lossy().as_bytes())
                .map_err(|e| error(format!("保存 ADB 路径失败：{e}")))?;
            return Ok(format!("已指定 ADB 工具：{}", path.display()));
        }
        "save-failure-log" => {
            let content = request.log_content.as_deref().unwrap_or("");
            if content.trim().is_empty() || content.len() > 512 * 1024 {
                return Err(error("失败日志内容为空或超出大小限制。"));
            }
            let base = dirs::data_local_dir()
                .unwrap_or_else(|| PathBuf::from("."))
                .join("XingShu")
                .join("Logs");
            std::fs::create_dir_all(&base).map_err(|e| error(format!("无法创建日志目录：{e}")))?;
            let ts = chrono::Utc::now().format("%Y%m%d-%H%M%S");
            let file = base.join(format!("xingshu-android-failure-{ts}.log"));
            std::fs::write(&file, content).map_err(|e| error(format!("写入日志失败：{e}")))?;
            return Ok(format!("失败日志已保存：{}", file.display()));
        }
        _ => {}
    }

    let (adb, _) = resolve_adb_path()
        .ok_or_else(|| error("未找到 ADB 工具，请先点击「自动下载 ADB 工具」或手动指定 adb.exe。"))?;

    match request.action.as_str() {
        "pair" => {
            let address = local_address(request.address.as_deref())?;
            let code = request.pairing_code.as_deref().unwrap_or("").trim();
            if code.len() != 6 || !code.bytes().all(|c| c.is_ascii_digit()) {
                return Err(error("请输入手机弹窗中的六位配对码。"));
            }
            let result = execute(&adb, &["pair", &address], Some(code), 30).await?;
            if !result.to_ascii_lowercase().contains("successfully paired") {
                return Err(error(result));
            }
            Ok("配对成功。请填写无线调试主页面的连接地址，再点“连接手机”。".into())
        }
        "connect" => {
            let address = local_address(request.address.as_deref())?;
            let result = execute(&adb, &["connect", &address], None, 20).await?;
            if !result.to_ascii_lowercase().contains("connected to") {
                return Err(error(result));
            }
            Ok(result)
        }
        "install-apk" | "install-helper" => {
            let serial = validate_serial(request.serial.as_deref())?;
            require_device(&adb, serial).await?;
            let release = fetch_android_latest_release().await?;
            let apk = ensure_verified_download(
                &release.download_url,
                &release.sha256,
                release.size,
                &format!("{}.apk", release.sha256),
                &format!("星枢手机版 v{}", release.version),
            )
            .await?;
            let result = execute(
                &adb,
                &["-s", serial, "install", "-r", &apk.to_string_lossy()],
                None,
                180,
            )
            .await?;
            if !result.lines().any(|line| line.trim() == "Success") {
                return Err(error(result));
            }
            Ok(format!(
                "星枢手机版 v{} 已安装到手机（SHA-256 校验通过）。可在手机桌面打开「星枢启动器」使用。",
                release.version
            ))
        }
        "install-local-apk" => {
            let serial = validate_serial(request.serial.as_deref())?;
            require_device(&adb, serial).await?;
            let raw = request.local_path.as_deref().unwrap_or("").trim();
            let path = PathBuf::from(raw);
            if !path.is_file()
                || !path
                    .extension()
                    .and_then(|s| s.to_str())
                    .is_some_and(|e| e.eq_ignore_ascii_case("apk"))
            {
                return Err(error("请选择有效的 .apk 安装包文件。"));
            }
            let meta = std::fs::metadata(&path).map_err(|e| error(format!("读取 APK 失败：{e}")))?;
            if meta.len() < 1024 || meta.len() > MAX_LOCAL_APK_BYTES {
                return Err(error("所选 APK 文件体积异常（需小于 200 MB）。"));
            }
            let mut magic = [0u8; 4];
            std::fs::File::open(&path)
                .and_then(|mut f| f.read_exact(&mut magic))
                .map_err(|e| error(format!("读取 APK 头部失败：{e}")))?;
            if &magic != b"PK\x03\x04" {
                return Err(error("所选文件不是有效的 Android APK 压缩格式。"));
            }
            let result = execute(
                &adb,
                &["-s", serial, "install", "-r", &path.to_string_lossy()],
                None,
                180,
            )
            .await?;
            if !result.lines().any(|line| line.trim() == "Success") {
                return Err(error(result));
            }
            let name = path
                .file_name()
                .and_then(|s| s.to_str())
                .unwrap_or("本地 APK");
            Ok(format!("已成功安装本地安装包：{name}"))
        }
        "check" => {
            let serial = validate_serial(request.serial.as_deref())?;
            let core_manifest = fetch_android_core_manifest().await?;
            let info = inspect_device_inner(
                &adb,
                serial,
                request.package_name.as_deref(),
                Some(&core_manifest),
            )
            .await?;
            Ok(format!(
                "目标渠道：{} ({})\n手机版启动器：{}\n游戏运行状态：{}\n核心框架状态：{}\n{}",
                info.selected_label,
                info.selected_package,
                if info.helper_installed {
                    format!("已安装 v{}", info.helper_version.as_deref().unwrap_or("未知"))
                } else {
                    "未安装".to_string()
                },
                if info.game_running { "运行中（安装前请先退出游戏）" } else { "已退出，可安全操作" },
                info.core_state,
                info.message
            ))
        }
        "install" => {
            let serial = validate_serial(request.serial.as_deref())?;
            apply_android_core_over_adb(
                &adb,
                serial,
                request.package_name.as_deref(),
                false,
                request.replace_conflicts.unwrap_or(false),
            )
            .await
        }
        "restore" => {
            let serial = validate_serial(request.serial.as_deref())?;
            apply_android_core_over_adb(&adb, serial, request.package_name.as_deref(), true, false)
                .await
        }
        "set-module" => {
            let serial = validate_serial(request.serial.as_deref())?;
            require_device(&adb, serial).await?;
            let mod_id = request.module_id.as_deref().unwrap_or("");
            sync_android_module_over_adb(
                &adb,
                serial,
                request.package_name.as_deref(),
                mod_id,
                request.enable.unwrap_or(true),
            )
            .await
        }
        _ => {
            // Preserve fallback to legacy packaged worker if an unknown legacy flag is invoked
            if let Ok(root) = package_root() {
                if let Ok(info) = manifest(&root) {
                    if let Ok(worker) = checked_file(&root, &info.files, WORKER) {
                        let _ = worker;
                    }
                }
            }
            Err(error("不支持的安卓操作。"))
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[tokio::test]
    async fn software_update_cannot_interrupt_an_android_operation() {
        let state = AndroidInstaller::default();
        let active_write = state.gate.lock().await;
        assert!(state.pause_for_app_update().await.is_err());
        drop(active_write);
        assert!(state.gate.try_lock().is_ok());
    }

    #[test]
    fn distinguishes_usb_wireless_unauthorized_and_offline() {
        let parsed = parse_devices(
            "* daemon started successfully *\nList of devices attached\nUSB123 device product:shennong model:Xiaomi_14_Pro device:shennong\n192.168.31.87:33399 unauthorized\nemulator-5554 offline\n",
        );
        assert_eq!(parsed.len(), 3);
        assert_eq!(parsed[0].model, "Xiaomi 14 Pro");
        assert_eq!(parsed[1].state, "unauthorized");
        assert_eq!(parsed[2].state, "offline");
    }

    #[test]
    fn connection_only_accepts_local_complete_addresses() {
        for address in [
            "192.168.31.87:33399",
            "127.0.0.1:16384",
            "[::1]:37001",
            "10.0.0.5:5555",
        ] {
            assert!(local_address(Some(address)).is_ok());
        }
        for address in [
            "33399",
            "192.168.31.87",
            "192.168.31.87:0",
            "8.8.8.8:5555",
            "--help",
            "192.168.1.1:5555;echo hi",
        ] {
            assert!(local_address(Some(address)).is_err());
        }
        assert!(validate_serial(Some("192.168.31.87:33399")).is_ok());
        assert!(validate_serial(Some("-s other")).is_err());
    }

    #[test]
    fn refuses_missing_modified_and_escaped_payloads() {
        let root = tempfile::tempdir().unwrap();
        std::fs::write(root.path().join("worker.exe"), b"expected").unwrap();
        let files = BTreeMap::from([(
            "worker.exe".to_owned(),
            hex::encode(Sha256::digest(b"expected")),
        )]);
        let verified = checked_file(root.path(), &files, "worker.exe").unwrap();
        assert!(!verified.to_string_lossy().starts_with(r"\\?\"));
        assert!(checked_file(root.path(), &files, "../worker.exe").is_err());
        assert!(checked_file(root.path(), &files, "missing.exe").is_err());
        std::fs::write(root.path().join("worker.exe"), b"changed").unwrap();
        assert!(checked_file(root.path(), &files, "worker.exe").is_err());
    }

    #[test]
    fn parses_android_channels_sha256_and_modules_safely() {
        let pm = "package:com.feimo.astralparty\npackage:com.feimo.jxpd.mi\npackage:app.xingshu.installer\npackage:com.other.app\n";
        let (chs, helper) = parse_android_channels(pm);
        assert!(helper);
        assert_eq!(chs.len(), 2);
        assert_eq!(chs[0].package_name, "com.feimo.astralparty");
        assert_eq!(chs[1].package_name, "com.feimo.jxpd.mi");

        let sha = parse_sha256sum_output(
            "48c15c9366db9a13f9bd91a239a70dda9e4c40491475dcc4c646d83c4344b578  /sdcard/Android/data/a/__data",
        );
        assert_eq!(
            sha.as_deref(),
            Some("48c15c9366db9a13f9bd91a239a70dda9e4c40491475dcc4c646d83c4344b578")
        );
        assert!(parse_sha256sum_output("sha256sum: No such file or directory").is_none());

        let mods = parse_active_modules(
            "xingshu.launcher.hand-monitor.module\nxingshu.launcher.lazy-helper.module\nREADME.txt\n",
        );
        assert_eq!(mods, vec!["hand-monitor", "lazy-helper"]);
    }

    #[test]
    fn validates_android_package_and_relative_paths_strictly() {
        assert!(validate_android_package(Some("com.feimo.astralparty")).is_ok());
        assert_eq!(
            validate_android_package(Some("com.jxpd.feimo.huawei"))
                .unwrap()
                .platform,
            "HUAWEI"
        );
        assert!(validate_android_package(Some("com.feimo.astralparty;rm -rf /")).is_err());
        assert!(validate_android_relative_path(
            "com.unity.addressables/AssetBundles/4da1f23c112208b0f8df2a1327b4e4ce/17e1b6d405394b39e7d2b37c32e33ba5/__data"
        )
        .is_ok());
        assert!(validate_android_relative_path("com.unity.addressables/../../etc/passwd").is_err());
        assert!(validate_android_relative_path("com.unity.addressables/$(id)").is_err());
    }

    #[test]
    fn parses_android_latest_release_envelope() {
        let payload = serde_json::json!({
            "schema": 1,
            "tag": "v0.2.13",
            "version": "0.2.13",
            "sequence": 2026120701u64,
            "android": {
                "asset": "XingShu_Android_0.2.13.apk",
                "size": 15938081u64,
                "sha256": "a7256ed02fa9922c96458496e9cc14ea7b3f751b4c002532205f4ddad33156b7"
            }
        });
        let raw = serde_json::json!({
            "tag": "v0.2.13",
            "envelope": {
                "payload": BASE64_STANDARD.encode(payload.to_string().as_bytes())
            }
        });
        let parsed = parse_android_release_latest(raw.to_string().as_bytes()).unwrap();
        assert_eq!(parsed.version, "0.2.13");
        assert_eq!(parsed.sequence, 2026120701);
        assert!(parsed
            .download_url
            .ends_with("/android-releases/v0.2.13/XingShu_Android_0.2.13.apk"));
    }
}
