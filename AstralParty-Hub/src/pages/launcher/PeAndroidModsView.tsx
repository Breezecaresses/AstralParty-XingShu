import React, { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import {
  CheckCircle2,
  Download,
  FileText,
  FolderOpen,
  Info,
  Puzzle,
  RefreshCw,
  RotateCcw,
  ShieldCheck,
  Smartphone,
  Upload,
  Wifi,
  X,
} from 'lucide-react';
import officialModules from '../../shared/launcherModules.json';
import { formatModBytes } from '../../shared/workshopClient';
import { isTauriRuntime } from '../../shared/runtime';

interface AndroidDevice {
  serial: string;
  state: string;
  model: string;
}

interface AndroidInstallerStatus {
  available: boolean;
  adbPath: string | null;
  adbSource: string | null;
  runtimeVersion: string | null;
  gameVersion: string | null;
  resourceVersion: string | null;
  apkVersion: string | null;
  apkSize: number | null;
  phoneHelperAvailable: boolean;
  devices: AndroidDevice[];
  message: string;
}

interface AndroidPhoneChannel {
  packageName: string;
  label: string;
  platform: string;
}

interface AndroidDeviceInspection {
  serial: string;
  helperInstalled: boolean;
  helperVersion: string | null;
  helperVersionCode: number | null;
  channels: AndroidPhoneChannel[];
  selectedPackage: string;
  selectedLabel: string;
  gameRunning: boolean;
  coreState: string;
  installedVersion: string | null;
  targetVersion: string | null;
  gameVersion: string | null;
  resourceVersion: string | null;
  currentSha256: string | null;
  catalogMatches: boolean;
  bundleRelativePath: string;
  activeModules: string[];
  message: string;
}

const errorText = (error: unknown) =>
  error && typeof error === 'object' && 'message' in error
    ? String((error as { message: unknown }).message)
    : String(error);

const stateName = (state: string, zh: boolean) =>
  ({
    device: zh ? '已连接' : 'Connected',
    unauthorized: zh ? '等待手机授权' : 'Unauthorized',
    offline: zh ? '已离线' : 'Offline',
    'no permissions': zh ? '无设备访问权限' : 'No permissions',
  })[state] || state;

const shortCoreVersion = (v?: string | null) =>
  (v || '').replace(/^1\.0\.0-android-/, '');

export const PeAndroidModsView: React.FC<{ zh: boolean }> = ({ zh }) => {
  const [status, setStatus] = useState<AndroidInstallerStatus | null>(null);
  const [serial, setSerial] = useState('');
  const [selectedPkg, setSelectedPkg] = useState('');
  const [inspection, setInspection] = useState<AndroidDeviceInspection | null>(null);
  const [inspecting, setInspecting] = useState(false);

  const [busy, setBusy] = useState('');
  const [notice, setNotice] = useState<{ kind: 'success' | 'info'; text: string } | null>(null);
  const [error, setError] = useState('');
  const [lastAction, setLastAction] = useState('');
  const [conflictPrompt, setConflictPrompt] = useState('');

  const [wirelessOpen, setWirelessOpen] = useState(false);
  const [pairAddress, setPairAddress] = useState('');
  const [pairingCode, setPairingCode] = useState('');
  const [connectAddress, setConnectAddress] = useState('');

  const lock = useRef(false);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const inspectSelectedDevice = useCallback(
    async (targetSerial: string, pkg?: string) => {
      if (!targetSerial || !isTauriRuntime()) {
        setInspection(null);
        return;
      }
      setInspecting(true);
      try {
        const res = await invoke<AndroidDeviceInspection>('inspect_android_device', {
          serial: targetSerial,
          packageName: pkg || null,
        });
        if (!mounted.current) return;
        setInspection(res);
        if (res.selectedPackage) {
          setSelectedPkg(res.selectedPackage);
        }
      } catch (e) {
        if (mounted.current) {
          setInspection(null);
          setError(errorText(e));
        }
      } finally {
        if (mounted.current) setInspecting(false);
      }
    },
    [],
  );

  const refreshStatus = useCallback(
    async (preferredSerial?: string, pkgOverride?: string) => {
      if (!isTauriRuntime()) return;
      const value = await invoke<AndroidInstallerStatus>('get_android_installer_status');
      if (!mounted.current) return;
      setStatus(value);
      let nextSerial = '';
      setSerial((current) => {
        const wanted = preferredSerial || current;
        if (wanted && value.devices.some((d) => d.serial === wanted && d.state === 'device')) {
          nextSerial = wanted;
          return wanted;
        }
        const firstReady = value.devices.find((d) => d.state === 'device');
        nextSerial = firstReady ? firstReady.serial : '';
        return nextSerial;
      });
      if (nextSerial) {
        await inspectSelectedDevice(nextSerial, pkgOverride ?? selectedPkg);
      } else {
        setInspection(null);
      }
    },
    [inspectSelectedDevice, selectedPkg],
  );

  const handleRefresh = useCallback(async () => {
    if (lock.current) return;
    lock.current = true;
    setBusy(zh ? '正在检测手机设备…' : 'Scanning devices…');
    setError('');
    setConflictPrompt('');
    try {
      await refreshStatus();
    } catch (e) {
      if (mounted.current) setError(errorText(e));
    } finally {
      lock.current = false;
      if (mounted.current) setBusy('');
    }
  }, [refreshStatus, zh]);

  useEffect(() => {
    void handleRefresh();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const runAction = async (
    action: string,
    label: string,
    extra: Record<string, unknown> = {},
  ) => {
    if (lock.current) return;
    lock.current = true;
    setBusy(label);
    setError('');
    setNotice(null);
    setConflictPrompt('');
    setLastAction(label);
    try {
      const text = await invoke<string>('android_installer_action', {
        request: {
          action,
          serial: serial || null,
          packageName: selectedPkg || inspection?.selectedPackage || null,
          ...extra,
        },
      });
      if (!mounted.current) return;
      if (action === 'pair') setPairingCode('');
      setNotice({ kind: 'success', text });
      const preferred = action === 'connect' ? String(extra.address || '').trim() : serial;
      await refreshStatus(preferred);
    } catch (e) {
      if (!mounted.current) return;
      const text = errorText(e);
      if (action === 'install' && text.includes('冲突文件SHA256')) {
        setConflictPrompt(text);
      } else {
        setError(text);
      }
    } finally {
      lock.current = false;
      if (mounted.current) setBusy('');
    }
  };

  const handlePickLocalApk = async () => {
    if (lock.current) return;
    try {
      const picked = await invoke<string[]>('customize_pick_files', {
        title: zh ? '选择星枢手机版 APK 安装包' : 'Select Android APK',
        filter: 'Android 安装包 (*.apk)|*.apk',
        multi: false,
      });
      if (!picked || !picked.length) return;
      await runAction('install-local-apk', zh ? '正在安装本地 APK…' : 'Installing local APK…', {
        localPath: picked[0],
      });
    } catch (e) {
      setError(errorText(e));
    }
  };

  const handlePickAdbExe = async () => {
    if (lock.current) return;
    try {
      const picked = await invoke<string[]>('customize_pick_files', {
        title: zh ? '手动选择 adb.exe' : 'Select adb.exe',
        filter: 'ADB 工具 (adb.exe)|adb.exe',
        multi: false,
      });
      if (!picked || !picked.length) return;
      await runAction('set-adb-path', zh ? '正在验证并保存 ADB 路径…' : 'Verifying ADB…', {
        localPath: picked[0],
      });
    } catch (e) {
      setError(errorText(e));
    }
  };

  const handleSaveFailureLog = async () => {
    const content = [
      '=== 星枢桌面端 · PE 安卓直连诊断日志 ===',
      `时间: ${new Date().toISOString()}`,
      `操作: ${lastAction || '未知'}`,
      `ADB: ${status?.adbPath || '未就绪'} (${status?.adbSource || 'none'})`,
      `设备: ${serial || '未选择'}`,
      `渠道: ${selectedPkg || inspection?.selectedPackage || '未选择'}`,
      `核心目标: ${status?.runtimeVersion || '未知'} / APK 最新: ${status?.apkVersion || '未知'}`,
      '--- 详情 ---',
      error || conflictPrompt || notice?.text || '',
    ].join('\n');
    try {
      const saved = await invoke<string>('android_installer_action', {
        request: { action: 'save-failure-log', logContent: content },
      });
      setNotice({ kind: 'info', text: saved });
    } catch (e) {
      setError(errorText(e));
    }
  };

  const selectedDevice = status?.devices.find((d) => d.serial === serial && d.state === 'device');
  const deviceReady = Boolean(status?.available && selectedDevice);
  const coreModules = officialModules.filter((m) => m.id !== 'original-artwork' && m.id !== 'native-anti-censor');
  const activeSet = new Set(inspection?.activeModules || []);
  const apkHasUpdate =
    Boolean(inspection?.helperInstalled && status?.apkVersion && inspection.helperVersion) &&
    inspection!.helperVersion !== status!.apkVersion;

  return (
    <div className="pcl-mods-stack">
      {notice && (
        <div className={`pcl-mods-notice is-${notice.kind}`} role="status">
          <div className="pcl-mods-notice-top">
            <Info size={15} />
            <span style={{ whiteSpace: 'pre-line' }}>{notice.text}</span>
            <button type="button" onClick={() => setNotice(null)} aria-label={zh ? '关闭提示' : 'Dismiss'}>
              <X size={14} />
            </button>
          </div>
        </div>
      )}

      {error && (
        <div className="pcl-error-banner" role="alert">
          <span style={{ whiteSpace: 'pre-line' }}>{error}</span>
          <div className="pcl-error-banner-actions">
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => void handleSaveFailureLog()}>
              <FileText size={13} />
              <span>{zh ? '保存诊断日志' : 'Save Log'}</span>
            </button>
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => setError('')}>
              {zh ? '关闭' : 'Dismiss'}
            </button>
          </div>
        </div>
      )}

      {conflictPrompt && (
        <section className="pcl-card pcl-pe-conflict-card" role="alert">
          <div className="pcl-pe-card-head">
            <strong>{zh ? '检测到同位置覆盖冲突' : 'Conflict Detected'}</strong>
          </div>
          <p className="pcl-pe-preline">{conflictPrompt}</p>
          <div className="pcl-pe-btn-row">
            <button
              type="button"
              className="btn btn-primary btn-sm"
              disabled={Boolean(busy)}
              onClick={() =>
                void runAction('install', zh ? '正在备份冲突文件并安装安卓核心框架…' : 'Replacing conflict…', {
                  replaceConflicts: true,
                })
              }
            >
              <ShieldCheck size={14} />
              <span>{zh ? '确认备份并覆盖安装' : 'Backup & Install'}</span>
            </button>
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => setConflictPrompt('')}>
              {zh ? '取消' : 'Cancel'}
            </button>
          </div>
        </section>
      )}

      {/* Card 1: Phone USB / Wireless ADB Connection */}
      <section className="pcl-card pcl-core-plugin-card">
        <div className="pcl-core-plugin-head">
          <div className="pcl-core-plugin-title">
            <span className="pcl-card-icon">
              <Smartphone size={16} />
            </span>
            <div>
              <div className="pcl-core-plugin-name-row">
                <strong>{zh ? 'PE 安卓版 · 手机直连（USB / 无线调试）' : 'Android PE · Phone Link (USB / Wireless)'}</strong>
                <span className={`pcl-core-plugin-badge ${deviceReady ? 'is-installed' : status?.available ? 'is-optional' : 'is-warn'}`}>
                  {busy
                    ? busy
                    : deviceReady
                      ? zh
                        ? `已连接 · ${selectedDevice?.model || selectedDevice?.serial}`
                        : `Connected · ${selectedDevice?.serial}`
                      : status?.available
                        ? zh ? '等待连接手机' : 'Waiting for phone'
                        : zh ? '待配置 ADB 工具' : 'ADB Required'}
                </span>
              </div>
              <p>
                {status?.message ||
                  (zh
                    ? '通过数据线连接手机并允许「USB 调试」，或使用局域网无线调试直连，即可在电脑端一键安装手机版 APK 与官方核心框架。'
                    : 'Connect via USB or Wireless Debugging to install the Android APK and official core runtime directly from PC.')}
              </p>
            </div>
          </div>
          <div className="pcl-core-plugin-actions">
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={Boolean(busy) || inspecting}
              onClick={() => void handleRefresh()}
            >
              <RefreshCw size={13} className={Boolean(busy) || inspecting ? 'pcl-spin' : ''} />
              <span>{zh ? '刷新设备' : 'Refresh'}</span>
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={Boolean(busy)}
              onClick={() => setWirelessOpen((v) => !v)}
            >
              <Wifi size={13} />
              <span>{wirelessOpen ? (zh ? '收起无线连接' : 'Hide Wireless') : zh ? '无线调试连接' : 'Wireless ADB'}</span>
            </button>
          </div>
        </div>

        {!status?.available && (
          <div className="pcl-pe-subbox">
            <div className="pcl-pe-btn-row">
              <button
                type="button"
                className="btn btn-primary btn-sm"
                disabled={Boolean(busy)}
                onClick={() => void runAction('download-adb', zh ? '正在自动下载 ADB 工具包…' : 'Downloading ADB…')}
              >
                <Download size={14} />
                <span>{zh ? '自动下载 ADB 工具' : 'Download ADB Tools'}</span>
              </button>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                disabled={Boolean(busy)}
                onClick={() => void handlePickAdbExe()}
              >
                <FolderOpen size={14} />
                <span>{zh ? '手动指定 adb.exe' : 'Select adb.exe'}</span>
              </button>
            </div>
          </div>
        )}

        {status?.available && (
          <div className="pcl-pe-device-bar">
            <label className="pcl-pe-inline-field">
              <span>{zh ? '目标手机' : 'Device'}</span>
              <select
                value={serial}
                disabled={Boolean(busy) || !status.devices.length}
                onChange={(e) => {
                  const next = e.target.value;
                  setSerial(next);
                  void inspectSelectedDevice(next);
                }}
              >
                {!status.devices.length && <option value="">{zh ? '未检测到手机（请插线或用下方无线调试连接）' : 'No devices detected'}</option>}
                {status.devices.map((d) => (
                  <option key={d.serial} value={d.serial} disabled={d.state !== 'device'}>
                    {d.model ? `${d.model} (${d.serial})` : d.serial} · {stateName(d.state, zh)}
                  </option>
                ))}
              </select>
            </label>
            <span className="pcl-pe-adb-tag" title={status.adbPath || ''}>
              ADB: {status.adbSource === 'managed' ? 'Hub 内置' : status.adbSource === 'custom' ? '自定义' : '已就绪'}
            </span>
          </div>
        )}

        {wirelessOpen && (
          <div className="pcl-pe-wireless-grid">
            <div className="pcl-pe-wireless-box">
              <strong>{zh ? '1. 首次配对（手机无线调试 → 使用配对码配对）' : '1. Pair New Phone'}</strong>
              <div className="pcl-pe-wireless-row">
                <input
                  value={pairAddress}
                  onChange={(e) => setPairAddress(e.target.value)}
                  placeholder={zh ? '配对 IP:端口（如 192.168.1.8:37123）' : 'Pair IP:Port'}
                  disabled={Boolean(busy)}
                />
                <input
                  value={pairingCode}
                  onChange={(e) => setPairingCode(e.target.value)}
                  placeholder={zh ? '6 位配对码' : '6-digit code'}
                  inputMode="numeric"
                  maxLength={6}
                  style={{ maxWidth: 118 }}
                  disabled={Boolean(busy)}
                />
                <button
                  type="button"
                  className="btn btn-secondary btn-sm"
                  disabled={Boolean(busy) || !status?.available}
                  onClick={() =>
                    void runAction('pair', zh ? '正在无线配对手机…' : 'Pairing…', {
                      address: pairAddress.trim(),
                      pairingCode: pairingCode.trim(),
                    })
                  }
                >
                  {zh ? '配对' : 'Pair'}
                </button>
              </div>
            </div>

            <div className="pcl-pe-wireless-box">
              <strong>{zh ? '2. 连接无线调试（或本机模拟器如 127.0.0.1:7555）' : '2. Connect Wireless / Emulator'}</strong>
              <div className="pcl-pe-wireless-row">
                <input
                  value={connectAddress}
                  onChange={(e) => setConnectAddress(e.target.value)}
                  placeholder={zh ? '连接 IP:端口（如 192.168.1.8:35001）' : 'Connect IP:Port'}
                  disabled={Boolean(busy)}
                />
                <button
                  type="button"
                  className="btn btn-primary btn-sm"
                  disabled={Boolean(busy) || !status?.available}
                  onClick={() =>
                    void runAction('connect', zh ? '正在连接手机…' : 'Connecting…', {
                      address: connectAddress.trim(),
                    })
                  }
                >
                  {zh ? '连接手机' : 'Connect'}
                </button>
              </div>
            </div>
          </div>
        )}
      </section>

      {/* Card 2: Android Launcher APK Installation */}
      <section className="pcl-card pcl-core-plugin-card">
        <div className="pcl-core-plugin-head">
          <div className="pcl-core-plugin-title">
            <span className="pcl-card-icon">
              <Download size={16} />
            </span>
            <div>
              <div className="pcl-core-plugin-name-row">
                <strong>{zh ? '星枢手机版（星枢安卓启动器 APK）' : 'XingShu Android Launcher (APK)'}</strong>
                <span
                  className={`pcl-core-plugin-badge ${
                    !deviceReady
                      ? 'is-optional'
                      : apkHasUpdate
                        ? 'is-update'
                        : inspection?.helperInstalled
                          ? 'is-installed'
                          : 'is-optional'
                  }`}
                >
                  {!deviceReady
                    ? status?.apkVersion
                      ? zh ? `线上最新 v${status.apkVersion}` : `Latest v${status.apkVersion}`
                      : zh ? '待连接手机' : 'Connect phone'
                    : inspection?.helperInstalled
                      ? apkHasUpdate
                        ? zh
                          ? `已装 v${inspection.helperVersion} · 可更新至 v${status?.apkVersion}`
                          : `v${inspection.helperVersion} -> v${status?.apkVersion}`
                        : zh
                          ? `已安装 v${inspection.helperVersion || status?.apkVersion || ''}`
                          : 'Installed'
                      : zh ? '手机尚未安装' : 'Not installed'}
                </span>
              </div>
              <p>
                {zh
                  ? `一键将官方签名手机版 APK${status?.apkVersion ? `（v${status.apkVersion}${status.apkSize ? ` · ${formatModBytes(status.apkSize)}` : ''}）` : ''}安装到手机；安装后也可直接在手机上免电脑管理核心插件、工坊 Mod 与自定义背景。`
                  : 'Install the signed XingShu Android Launcher APK directly onto the connected phone, or pick a local .apk file.'}
              </p>
            </div>
          </div>

          <div className="pcl-core-plugin-actions">
            <button
              type="button"
              className="btn btn-primary btn-sm"
              disabled={!deviceReady || Boolean(busy) || !status?.phoneHelperAvailable}
              onClick={() =>
                void runAction(
                  'install-apk',
                  zh ? '正在下载并安装星枢手机版 APK…' : 'Installing Android APK…',
                )
              }
            >
              <Download size={13} />
              <span>
                {inspection?.helperInstalled
                  ? apkHasUpdate
                    ? zh ? `更新手机版至 v${status?.apkVersion}` : 'Update APK'
                    : zh ? '重新安装手机版 APK' : 'Reinstall APK'
                  : zh ? '安装星枢手机版 APK' : 'Install Android APK'}
              </span>
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={!deviceReady || Boolean(busy)}
              onClick={() => void handlePickLocalApk()}
            >
              <Upload size={13} />
              <span>{zh ? '选择本地 APK' : 'Local APK'}</span>
            </button>
          </div>
        </div>
      </section>

      {/* Card 3: PE Official Core Framework Installation */}
      <section className="pcl-card pcl-core-plugin-card">
        <div className="pcl-core-plugin-head">
          <div className="pcl-core-plugin-title">
            <span className="pcl-card-icon">
              <ShieldCheck size={16} />
            </span>
            <div>
              <div className="pcl-core-plugin-name-row">
                <strong>{zh ? '星枢官方插件 Mod（PE 安卓核心框架）' : 'XingShu Official Plugin Mod (Android Core)'}</strong>
                <span
                  className={`pcl-core-plugin-badge ${
                    !deviceReady || !inspection
                      ? 'is-optional'
                      : inspection.coreState === 'installed'
                        ? 'is-installed'
                        : inspection.coreState === 'upgrade'
                          ? 'is-update'
                          : inspection.coreState === 'conflict' ||
                              inspection.coreState === 'mismatch' ||
                              inspection.coreState === 'permissionDenied' ||
                              inspection.coreState === 'gameMissing'
                            ? 'is-warn'
                            : 'is-optional'
                  }`}
                >
                  {!deviceReady
                    ? status?.runtimeVersion
                      ? zh ? `最新 ${shortCoreVersion(status.runtimeVersion)}` : shortCoreVersion(status.runtimeVersion)
                      : zh ? '待连接手机' : 'Connect phone'
                    : !inspection
                      ? zh ? '状态检测中' : 'Inspecting'
                      : inspection.coreState === 'installed'
                        ? zh ? `已安装 ${shortCoreVersion(inspection.installedVersion)}` : 'Installed'
                        : inspection.coreState === 'upgrade'
                          ? zh
                            ? `可更新至 ${shortCoreVersion(inspection.targetVersion)}`
                            : 'Update Available'
                          : inspection.coreState === 'vanilla'
                            ? zh ? '纯净原版 · 可安装' : 'Vanilla'
                            : inspection.coreState === 'conflict'
                              ? zh ? '检测到覆盖冲突' : 'Conflict'
                              : inspection.coreState === 'gameMissing'
                                ? zh ? '未检测到游戏' : 'Game Missing'
                                : inspection.coreState === 'resourceMissing'
                                  ? zh ? '需先启动一次游戏' : 'Launch Game First'
                                  : inspection.coreState === 'permissionDenied'
                                    ? zh ? '目录权限受限' : 'Permission Denied'
                                    : zh ? '资源版本待核对' : 'Version Mismatch'}
                </span>
              </div>
              <p>
                {inspection?.message ||
                  (zh
                    ? `适配安卓多渠道（TapTap 官服 / B站 / 小米 / vivo / OPPO / 4399），安装前自动在电脑本地保留原版备份，随时可一键无损还原官方原版。`
                    : 'Supports all CN Android game channels with automatic vanilla backup and one-click lossless restore.')}
              </p>
            </div>
          </div>

          <div className="pcl-core-plugin-actions">
            <button
              type="button"
              className="btn btn-primary btn-sm"
              disabled={
                !deviceReady ||
                Boolean(busy) ||
                !inspection ||
                inspection.gameRunning ||
                inspection.coreState === 'gameMissing' ||
                inspection.coreState === 'resourceMissing' ||
                inspection.coreState === 'mismatch' ||
                inspection.coreState === 'permissionDenied'
              }
              onClick={() =>
                void runAction(
                  'install',
                  zh ? '正在下载并安装安卓官方核心框架…' : 'Installing Android core…',
                  { replaceConflicts: false },
                )
              }
            >
              <Download size={13} />
              <span>
                {inspection?.coreState === 'upgrade'
                  ? zh ? `更新核心至 ${shortCoreVersion(inspection.targetVersion)}` : 'Update Core'
                  : inspection?.coreState === 'installed'
                    ? zh ? '重新校验核心框架' : 'Reverify Core'
                    : zh ? '安装安卓核心框架' : 'Install Core'}
              </span>
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={!deviceReady || Boolean(busy) || Boolean(inspection?.gameRunning)}
              onClick={() =>
                void runAction('restore', zh ? '正在无损还原安卓官方原版…' : 'Restoring vanilla…')
              }
            >
              <RotateCcw size={13} />
              <span>{zh ? '卸载并还原原版' : 'Restore Vanilla'}</span>
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={!deviceReady || Boolean(busy)}
              onClick={() =>
                void runAction('check', zh ? '正在检查手机游戏资源与状态…' : 'Checking phone…')
              }
            >
              <CheckCircle2 size={13} />
              <span>{zh ? '检查状态' : 'Check'}</span>
            </button>
          </div>
        </div>

        {deviceReady && inspection && (
          <div className="pcl-pe-device-bar">
            <label className="pcl-pe-inline-field">
              <span>{zh ? '手机游戏渠道' : 'Game Channel'}</span>
              <select
                value={selectedPkg || inspection.selectedPackage}
                disabled={Boolean(busy) || !inspection.channels.length}
                onChange={(e) => {
                  const nextPkg = e.target.value;
                  setSelectedPkg(nextPkg);
                  void inspectSelectedDevice(serial, nextPkg);
                }}
              >
                {!inspection.channels.length && (
                  <option value={inspection.selectedPackage}>{zh ? '未检测到已安装渠道' : 'No game installed'}</option>
                )}
                {inspection.channels.map((ch) => (
                  <option key={ch.packageName} value={ch.packageName}>
                    {ch.label} ({ch.packageName})
                  </option>
                ))}
              </select>
            </label>
            <span className={`pcl-pe-adb-tag ${inspection.gameRunning ? 'is-warn' : ''}`}>
              {inspection.gameRunning
                ? zh ? '游戏运行中（请先退出）' : 'Game Running'
                : zh
                  ? `基线 ${inspection.gameVersion || '3.3.0'} · 资源 ${inspection.resourceVersion || '-'}`
                  : `Game ${inspection.gameVersion || '3.3.0'}`}
            </span>
          </div>
        )}
      </section>

      {/* Card 4: Official PE Functional Modules Quick Control */}
      <section className="pcl-card pcl-core-plugin-card">
        <div className="pcl-core-plugin-head">
          <div className="pcl-core-plugin-title">
            <span className="pcl-card-icon">
              <Puzzle size={16} />
            </span>
            <div>
              <div className="pcl-core-plugin-name-row">
                <strong>
                  {zh
                    ? `手机端官方功能模组（${coreModules.length} 项核心功能）`
                    : `Android Official Modules (${coreModules.length})`}
                </strong>
                <span className="pcl-core-plugin-badge is-optional">
                  {deviceReady && inspection
                    ? zh ? `已开启 ${inspection.activeModules.length} / ${coreModules.length} 项` : `${inspection.activeModules.length}/${coreModules.length} on`
                    : zh ? '连接手机后同步' : 'Connect to sync'}
                </span>
              </div>
              <p>
                {zh
                  ? '电脑端可直接为已连接手机一键开启或关闭全部核心功能模块；「原版立绘反和谐」请在手机安装启动器后于手机「模组」页开启。'
                  : 'Toggle official modules directly on the connected phone via ADB.'}
              </p>
            </div>
          </div>

          <div className="pcl-core-plugin-actions">
            <button
              type="button"
              className="btn btn-primary btn-sm"
              disabled={!deviceReady || Boolean(busy) || Boolean(inspection?.gameRunning)}
              onClick={() =>
                void runAction('set-module', zh ? '正在一键开启全部手机端官方模块…' : 'Enabling all…', {
                  moduleId: 'all',
                  enable: true,
                })
              }
            >
              <Download size={13} />
              <span>{zh ? `一键开启全部 (${coreModules.length} 项)` : 'Enable All'}</span>
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={!deviceReady || Boolean(busy) || Boolean(inspection?.gameRunning)}
              onClick={() =>
                void runAction('set-module', zh ? '正在关闭全部手机端官方模块…' : 'Disabling all…', {
                  moduleId: 'all',
                  enable: false,
                })
              }
            >
              <RotateCcw size={13} />
              <span>{zh ? '全部关闭' : 'Disable All'}</span>
            </button>
          </div>
        </div>

        <div className="pcl-pe-modules-grid">
          {coreModules.map((mod) => {
            const enabled = activeSet.has(mod.id);
            return (
              <div key={mod.id} className={`pcl-pe-mod-chip ${enabled ? 'is-on' : ''}`}>
                <div className="pcl-pe-mod-chip-text">
                  <strong>{mod.name}</strong>
                  <span>{mod.id}</span>
                </div>
                <button
                  type="button"
                  className={`btn btn-sm ${enabled ? 'btn-primary' : 'btn-secondary'}`}
                  disabled={!deviceReady || Boolean(busy) || Boolean(inspection?.gameRunning)}
                  onClick={() =>
                    void runAction(
                      'set-module',
                      zh ? `正在${enabled ? '关闭' : '开启'}「${mod.name}」…` : `Updating ${mod.id}…`,
                      { moduleId: mod.id, enable: !enabled },
                    )
                  }
                >
                  {enabled ? (zh ? '已开启' : 'On') : zh ? '开启' : 'Off'}
                </button>
              </div>
            );
          })}
        </div>
      </section>
    </div>
  );
};
