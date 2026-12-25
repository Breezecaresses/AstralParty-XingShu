import { useCallback, useEffect, useRef, useState } from 'react';
import { invoke } from '@tauri-apps/api/core';
import { isTauriRuntime } from '../../../shared/runtime';

export interface PhoneDevice {
  serial: string;
  state: string;
  model: string;
}

export interface PhoneToolStatus {
  available: boolean;
  adbPath: string | null;
  adbSource: string | null;
  runtimeVersion: string | null;
  gameVersion: string | null;
  resourceVersion: string | null;
  apkVersion: string | null;
  apkSize: number | null;
  phoneHelperAvailable: boolean;
  devices: PhoneDevice[];
  message: string;
}

export interface PhoneChannel {
  packageName: string;
  label: string;
  platform: string;
}

export interface PhoneInspection {
  serial: string;
  helperInstalled: boolean;
  helperVersion: string | null;
  helperVersionCode: number | null;
  channels: PhoneChannel[];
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

const errorText = (error: unknown) => (error && typeof error === 'object' && 'message' in error ? String((error as { message: unknown }).message) : String(error));

/**
 * 连手机、给手机上的游戏装星枢、开关功能。
 * 后端命令和旧面板 PeAndroidModsView 用的是同一套（get_android_installer_status、inspect_android_device、android_installer_action）。
 */
export function usePhone(zh: boolean) {
  const desktop = isTauriRuntime();
  const [status, setStatus] = useState<PhoneToolStatus | null>(null);
  const [serial, setSerial] = useState('');
  const [pkg, setPkg] = useState('');
  const [inspection, setInspection] = useState<PhoneInspection | null>(null);
  const [inspecting, setInspecting] = useState(false);
  const [busy, setBusy] = useState('');
  const [result, setResult] = useState('');
  const [error, setError] = useState('');
  const [conflict, setConflict] = useState('');

  const lock = useRef(false);
  const mounted = useRef(true);
  const serialRef = useRef('');
  const pkgRef = useRef('');
  const lastAction = useRef('');
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);

  const inspect = useCallback(
    async (targetSerial: string, packageName?: string) => {
      if (!targetSerial || !desktop) {
        setInspection(null);
        return;
      }
      setInspecting(true);
      try {
        const look = (name?: string) => invoke<PhoneInspection>('inspect_android_device', { serial: targetSerial, packageName: name || null });
        let found = await look(packageName);
        // 记着的渠道这台手机上没有，装的是别的：换了一台手机，或者先来检查、后装的游戏。改看装着的那个。
        if (packageName && found.channels.length > 0 && !found.channels.some((item) => item.packageName === packageName)) found = await look();
        if (!mounted.current) return;
        setInspection(found);
        if (found.selectedPackage) {
          pkgRef.current = found.selectedPackage;
          setPkg(found.selectedPackage);
        }
      } catch (reason) {
        if (mounted.current) {
          setInspection(null);
          setError(errorText(reason));
        }
      } finally {
        if (mounted.current) setInspecting(false);
      }
    },
    [desktop],
  );

  const readStatus = useCallback(
    async (preferredSerial?: string) => {
      if (!desktop) return;
      const value = await invoke<PhoneToolStatus>('get_android_installer_status');
      if (!mounted.current) return;
      setStatus(value);
      const usable = (wanted: string) => Boolean(wanted) && value.devices.some((device) => device.serial === wanted && device.state === 'device');
      const wanted = preferredSerial || serialRef.current;
      const next = usable(wanted) ? wanted : (value.devices.find((device) => device.state === 'device')?.serial ?? '');
      serialRef.current = next;
      setSerial(next);
      if (next) await inspect(next, pkgRef.current);
      else setInspection(null);
    },
    [desktop, inspect],
  );

  const refresh = useCallback(async () => {
    if (lock.current) return;
    lock.current = true;
    setBusy(zh ? '正在查找已连接的手机…' : 'Looking for connected phones…');
    setError('');
    setConflict('');
    try {
      await readStatus();
    } catch (reason) {
      if (mounted.current) setError(errorText(reason));
    } finally {
      lock.current = false;
      if (mounted.current) setBusy('');
    }
  }, [readStatus, zh]);

  useEffect(() => {
    void refresh();
    // 只在进页面时找一次；之后由用户点“重新找手机”。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const run = useCallback(
    async (action: string, label: string, extra: Record<string, unknown> = {}): Promise<boolean> => {
      if (lock.current) return false;
      lock.current = true;
      setBusy(label);
      setError('');
      setResult('');
      setConflict('');
      lastAction.current = label;
      try {
        const text = await invoke<string>('android_installer_action', {
          request: { action, serial: serialRef.current || null, packageName: pkgRef.current || null, ...extra },
        });
        if (!mounted.current) return true;
        setResult(text);
        await readStatus(action === 'connect' ? String(extra.address || '').trim() : serialRef.current);
        return true;
      } catch (reason) {
        if (!mounted.current) return false;
        const text = errorText(reason);
        if (action === 'install' && text.includes('冲突文件SHA256')) setConflict(text);
        else setError(text);
        return false;
      } finally {
        lock.current = false;
        if (mounted.current) setBusy('');
      }
    },
    [readStatus],
  );

  const pickAndRun = useCallback(
    async (title: string, filter: string, action: string, label: string) => {
      if (lock.current) return;
      try {
        const picked = await invoke<string[]>('customize_pick_files', { title, filter, multi: false });
        if (!picked?.length) return;
        await run(action, label, { localPath: picked[0] });
      } catch (reason) {
        setError(errorText(reason));
      }
    },
    [run],
  );

  const saveLog = useCallback(async () => {
    const content = [
      '=== 星枢桌面端 · PE 安卓直连诊断日志 ===',
      `时间: ${new Date().toISOString()}`,
      `操作: ${lastAction.current || '未知'}`,
      `ADB: ${status?.adbPath || '未就绪'} (${status?.adbSource || 'none'})`,
      `设备: ${serialRef.current || '未选择'}`,
      `渠道: ${pkgRef.current || '未选择'}`,
      `核心目标: ${status?.runtimeVersion || '未知'} / APK 最新: ${status?.apkVersion || '未知'}`,
      '--- 详情 ---',
      error || conflict || result || '',
    ].join('\n');
    try {
      const saved = await invoke<string>('android_installer_action', { request: { action: 'save-failure-log', logContent: content } });
      setResult(saved);
    } catch (reason) {
      setError(errorText(reason));
    }
  }, [conflict, error, result, status]);

  const device = status?.devices.find((item) => item.serial === serial && item.state === 'device') ?? null;

  return {
    desktop,
    status,
    serial,
    pkg,
    inspection,
    inspecting,
    busy,
    result,
    error,
    conflict,
    device,
    ready: Boolean(status?.available && device),
    refresh,
    run,
    saveLog,
    // 冲突说的是上一部手机、上一个渠道的游戏文件，换了就不算数了。
    selectDevice: (next: string) => {
      serialRef.current = next;
      setSerial(next);
      setConflict('');
      void inspect(next);
    },
    selectChannel: (next: string) => {
      pkgRef.current = next;
      setPkg(next);
      setConflict('');
      void inspect(serialRef.current, next);
    },
    pickApk: () =>
      pickAndRun(
        zh ? '选择星枢手机版的 APK 安装包' : 'Choose a XingShu Android APK',
        `${zh ? 'Android 安装包' : 'Android package'} (*.apk)|*.apk`,
        'install-local-apk',
        zh ? '正在将所选的 APK 安装到手机…' : 'Installing this APK on the phone…',
      ),
    pickAdb: () =>
      pickAndRun(
        zh ? '选择电脑上的 adb.exe' : 'Choose adb.exe on this computer',
        `${zh ? 'ADB 工具' : 'ADB tool'} (adb.exe)|adb.exe`,
        'set-adb-path',
        zh ? '正在确认所选的 adb.exe 可用…' : 'Checking this adb.exe…',
      ),
    dismissResult: () => setResult(''),
    dismissError: () => setError(''),
    dismissConflict: () => setConflict(''),
  };
}

export type Phone = ReturnType<typeof usePhone>;
