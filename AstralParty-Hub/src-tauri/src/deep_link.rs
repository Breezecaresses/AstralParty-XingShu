//! Custom `xingshu://` URL protocol registration and strict deep-link parser
//! for XingShu Desktop Hub.
//!
//! Supported URIs:
//! - `xingshu://mod/<slug-or-id>`
//! - `xingshu://mod/<slug-or-id>?version=<ver>`
//! - `xingshu://open/mod/<slug-or-id>`
//! - `xingshu://open`
//! - `xingshu://feedback`
//! - `xingshu://hands`
//!
//! Security boundary: deep links NEVER trigger silent downloads or installs.
//! They only bring the main Hub window to the foreground and open the target
//! mod's detail modal so the user can review and explicitly confirm installation.
//! `feedback` only opens the form; nothing is filled in from the address or sent.
//! `hands` only opens the guide to teammate hands.

use serde::{Deserialize, Serialize};
use std::sync::Mutex;

pub const PROTOCOL_SCHEME: &str = "xingshu";
const PROTOCOL_FRIENDLY_NAME: &str = "URL:XingShu Launcher Protocol";
const MAX_DEEP_LINK_LEN: usize = 512;

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(tag = "kind", rename_all = "camelCase")]
pub enum DeepLinkTarget {
    Open,
    Feedback,
    Hands,
    Mod {
        id: String,
        version: Option<String>,
    },
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct DeepLinkPayload {
    pub uri: String,
    pub route: String,
    pub mod_id: Option<String>,
    pub version: Option<String>,
}

#[derive(Default)]
pub struct PendingDeepLink(Mutex<Option<DeepLinkPayload>>);

impl PendingDeepLink {
    pub fn new(initial: Option<DeepLinkPayload>) -> Self {
        Self(Mutex::new(initial))
    }

    pub fn set(&self, payload: DeepLinkPayload) {
        if let Ok(mut guard) = self.0.lock() {
            *guard = Some(payload);
        }
    }

    pub fn take(&self) -> Option<DeepLinkPayload> {
        self.0.lock().ok().and_then(|mut guard| guard.take())
    }
}

fn is_safe_mod_ref(raw: &str) -> bool {
    let s = raw.trim();
    if s.is_empty() || s.len() > 120 {
        return false;
    }
    if s == "." || s.contains("..") || s.starts_with('-') {
        return false;
    }
    s.bytes()
        .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'_' | b'-'))
}

fn normalize_safe_version(raw: &str) -> Option<String> {
    let stripped = raw.trim().trim_start_matches(['v', 'V']).trim();
    if stripped.is_empty() || stripped.len() > 64 || stripped.contains("..") {
        return None;
    }
    if stripped
        .bytes()
        .all(|b| b.is_ascii_alphanumeric() || matches!(b, b'.' | b'_' | b'+' | b'-'))
    {
        Some(stripped.to_string())
    } else {
        None
    }
}

fn percent_decode_ascii(input: &str) -> Option<String> {
    let bytes = input.as_bytes();
    let mut out = Vec::with_capacity(bytes.len());
    let mut i = 0;
    while i < bytes.len() {
        if bytes[i] == b'%' {
            if i + 2 >= bytes.len() {
                return None;
            }
            let hex = std::str::from_utf8(&bytes[i + 1..i + 3]).ok()?;
            let val = u8::from_str_radix(hex, 16).ok()?;
            if val <= 0x20 || val >= 0x7f {
                return None;
            }
            out.push(val);
            i += 3;
        } else {
            let b = bytes[i];
            if b <= 0x20 || b >= 0x7f {
                return None;
            }
            out.push(b);
            i += 1;
        }
    }
    String::from_utf8(out).ok()
}

/// Strictly parses and validates a `xingshu://` URL.
pub fn parse_deep_link_url(raw: &str) -> Option<DeepLinkTarget> {
    let trimmed = raw.trim().trim_matches('"');
    if trimmed.is_empty() || trimmed.len() > MAX_DEEP_LINK_LEN {
        return None;
    }
    if trimmed.bytes().any(|b| b <= 0x20 || b == 0x7f) {
        return None;
    }

    let scheme_end = trimmed.find("://")?;
    if !trimmed[..scheme_end].eq_ignore_ascii_case(PROTOCOL_SCHEME) {
        return None;
    }
    let remainder = &trimmed[scheme_end + 3..];
    // Strip optional fragment
    let without_frag = remainder.split('#').next().unwrap_or("");
    let (authority_and_path, query) = match without_frag.split_once('?') {
        Some((p, q)) => (p, Some(q)),
        None => (without_frag, None),
    };

    let mut parts = authority_and_path.split('/').filter(|s| !s.is_empty());
    let host = parts.next()?.to_ascii_lowercase();
    let rest: Vec<&str> = parts.collect();

    let mut version: Option<String> = None;
    if let Some(q) = query {
        for pair in q.split('&') {
            if let Some((k, v)) = pair.split_once('=') {
                if k.eq_ignore_ascii_case("version") || k.eq_ignore_ascii_case("ver") {
                    if let Some(decoded) = percent_decode_ascii(v) {
                        version = normalize_safe_version(&decoded);
                    }
                }
            }
        }
    }

    match host.as_str() {
        "open" => {
            if rest.is_empty() {
                Some(DeepLinkTarget::Open)
            } else if rest.len() >= 2 && rest[0].eq_ignore_ascii_case("mod") {
                let decoded = percent_decode_ascii(rest[1])?;
                if !is_safe_mod_ref(&decoded) {
                    return None;
                }
                Some(DeepLinkTarget::Mod {
                    id: decoded,
                    version,
                })
            } else {
                None
            }
        }
        "feedback" if rest.is_empty() => Some(DeepLinkTarget::Feedback),
        "hands" if rest.is_empty() => Some(DeepLinkTarget::Hands),
        "mod" => {
            let raw_id = *rest.first()?;
            let decoded = percent_decode_ascii(raw_id)?;
            if !is_safe_mod_ref(&decoded) {
                return None;
            }
            Some(DeepLinkTarget::Mod {
                id: decoded,
                version,
            })
        }
        _ => None,
    }
}

fn percent_encode_query_component(raw: &str) -> String {
    let mut out = String::with_capacity(raw.len());
    for byte in raw.bytes() {
        if byte.is_ascii_alphanumeric() || matches!(byte, b'-' | b'_' | b'.' | b'~') {
            out.push(byte as char);
        } else {
            out.push_str(&format!("%{:02X}", byte));
        }
    }
    out
}

pub fn build_payload(raw_uri: &str) -> Option<DeepLinkPayload> {
    let target = parse_deep_link_url(raw_uri)?;
    match target {
        DeepLinkTarget::Open => Some(DeepLinkPayload {
            uri: raw_uri.trim().to_string(),
            route: "/extensions/launcher".to_string(),
            mod_id: None,
            version: None,
        }),
        DeepLinkTarget::Feedback => Some(DeepLinkPayload {
            uri: raw_uri.trim().to_string(),
            route: "/feedback".to_string(),
            mod_id: None,
            version: None,
        }),
        DeepLinkTarget::Hands => Some(DeepLinkPayload {
            uri: raw_uri.trim().to_string(),
            route: "/hands".to_string(),
            mod_id: None,
            version: None,
        }),
        DeepLinkTarget::Mod { id, version } => {
            let enc_id = percent_encode_query_component(&id);
            let route = match version.as_deref() {
                Some(ver) => format!(
                    "/extensions/launcher?openMod={}&openVer={}",
                    enc_id,
                    percent_encode_query_component(ver)
                ),
                None => format!("/extensions/launcher?openMod={}", enc_id),
            };
            Some(DeepLinkPayload {
                uri: raw_uri.trim().to_string(),
                route,
                mod_id: Some(id),
                version,
            })
        }
    }
}

/// Scans process arguments (skipping argv[0]) for a valid `xingshu://` deep link.
pub fn extract_deep_link_from_args<I, S>(args: I) -> Option<String>
where
    I: IntoIterator<Item = S>,
    S: AsRef<str>,
{
    for arg in args.into_iter().skip(1) {
        let candidate = arg.as_ref().trim().trim_matches('"');
        if candidate.len() >= 10
            && candidate[..10].eq_ignore_ascii_case("xingshu://")
            && parse_deep_link_url(candidate).is_some()
        {
            return Some(candidate.to_string());
        }
    }
    None
}

/// Registers `xingshu://` under `HKCU\Software\Classes\xingshu` pointing to the
/// currently executing `xingshu-hub.exe`. Requires no administrator privilege and
/// works identically for both NSIS-installed and portable ZIP distributions.
pub fn register_windows_url_protocol() -> Result<String, String> {
    #[cfg(windows)]
    {
        use winreg::enums::HKEY_CURRENT_USER;
        use winreg::RegKey;

        let exe = std::env::current_exe()
            .map_err(|e| format!("无法获取当前程序路径: {}", e))?;
        let exe_clean = dunce::simplified(&exe);
        let exe_str = exe_clean.to_string_lossy().to_string();
        if exe_str.is_empty() {
            return Err("当前程序路径为空".to_string());
        }

        let hkcu = RegKey::predef(HKEY_CURRENT_USER);
        let base_path = format!("Software\\Classes\\{}", PROTOCOL_SCHEME);
        let (scheme_key, _) = hkcu
            .create_subkey(&base_path)
            .map_err(|e| format!("无法写入协议注册表项: {}", e))?;
        scheme_key
            .set_value("", &PROTOCOL_FRIENDLY_NAME)
            .map_err(|e| format!("无法设置协议名称: {}", e))?;
        scheme_key
            .set_value("URL Protocol", &"")
            .map_err(|e| format!("无法设置 URL Protocol 标记: {}", e))?;

        let (icon_key, _) = scheme_key
            .create_subkey("DefaultIcon")
            .map_err(|e| format!("无法写入图标注册表项: {}", e))?;
        icon_key
            .set_value("", &format!("\"{}\",0", exe_str))
            .map_err(|e| format!("无法设置协议图标: {}", e))?;

        let (cmd_key, _) = scheme_key
            .create_subkey("shell\\open\\command")
            .map_err(|e| format!("无法写入协议启动命令项: {}", e))?;
        let command_line = format!("\"{}\" \"%1\"", exe_str);
        cmd_key
            .set_value("", &command_line)
            .map_err(|e| format!("无法设置协议启动命令: {}", e))?;

        Ok(command_line)
    }
    #[cfg(not(windows))]
    {
        Ok(String::new())
    }
}

#[tauri::command]
pub fn take_pending_deep_link(
    state: tauri::State<'_, PendingDeepLink>,
) -> Option<DeepLinkPayload> {
    state.take()
}

#[tauri::command]
pub fn ensure_protocol_registered() -> Result<String, String> {
    register_windows_url_protocol()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_valid_mod_and_open_deep_links() {
        assert_eq!(
            parse_deep_link_url("xingshu://mod/hand-monitor"),
            Some(DeepLinkTarget::Mod {
                id: "hand-monitor".to_string(),
                version: None,
            })
        );
        assert_eq!(
            parse_deep_link_url("XINGSHU://MOD/xingshu.launcher.shop-tracker?version=v1.2.0"),
            Some(DeepLinkTarget::Mod {
                id: "xingshu.launcher.shop-tracker".to_string(),
                version: Some("1.2.0".to_string()),
            })
        );
        assert_eq!(
            parse_deep_link_url("xingshu://open/mod/nunnan-pack?ver=1.5.1"),
            Some(DeepLinkTarget::Mod {
                id: "nunnan-pack".to_string(),
                version: Some("1.5.1".to_string()),
            })
        );
        assert_eq!(
            parse_deep_link_url("xingshu://open"),
            Some(DeepLinkTarget::Open)
        );
    }

    #[test]
    fn builds_expected_frontend_routes() {
        let p = build_payload("xingshu://mod/hand-monitor?version=1.1.0").unwrap();
        assert_eq!(p.route, "/extensions/launcher?openMod=hand-monitor&openVer=1.1.0");
        assert_eq!(p.mod_id.as_deref(), Some("hand-monitor"));
        assert_eq!(p.version.as_deref(), Some("1.1.0"));

        let open_p = build_payload("xingshu://open").unwrap();
        assert_eq!(open_p.route, "/extensions/launcher");
        assert_eq!(open_p.mod_id, None);
        assert_eq!(build_payload("xingshu://feedback").unwrap().route, "/feedback");
        assert_eq!(build_payload("xingshu://feedback/x"), None);
        let hands = build_payload("XINGSHU://HANDS/").unwrap();
        assert_eq!((hands.route.as_str(), hands.mod_id, hands.version), ("/hands", None, None));
        assert_eq!(build_payload("xingshu://hands/x"), None);
        assert_eq!(extract_deep_link_from_args(["xingshu-hub.exe", "xingshu://hands"]).as_deref(), Some("xingshu://hands"));
    }

    #[test]
    fn rejects_traversal_injection_and_unknown_schemes() {
        assert_eq!(parse_deep_link_url("http://mod/hand-monitor"), None);
        assert_eq!(parse_deep_link_url("file:///C:/Windows/win.ini"), None);
        assert_eq!(parse_deep_link_url("xingshu://mod/../evil"), None);
        assert_eq!(parse_deep_link_url("xingshu://mod/%2e%2e"), None);
        assert_eq!(parse_deep_link_url("xingshu://mod/-flag"), None);
        assert_eq!(parse_deep_link_url("xingshu://mod/foo&calc.exe"), None);
        assert_eq!(parse_deep_link_url("xingshu://mod/foo bar"), None);
        assert_eq!(parse_deep_link_url("xingshu://exec/calc"), None);
        let huge = format!("xingshu://mod/{}", "a".repeat(600));
        assert_eq!(parse_deep_link_url(&huge), None);
    }

    #[test]
    fn extracts_valid_deep_link_from_cli_args() {
        let args = vec![
            "xingshu-hub.exe".to_string(),
            "--locale=zh-CN".to_string(),
            "xingshu://mod/landing-threat-count".to_string(),
        ];
        assert_eq!(
            extract_deep_link_from_args(args),
            Some("xingshu://mod/landing-threat-count".to_string())
        );

        let bad_args = vec![
            "xingshu-hub.exe".to_string(),
            "xingshu://mod/../escape".to_string(),
        ];
        assert_eq!(extract_deep_link_from_args(bad_args), None);
    }
}
