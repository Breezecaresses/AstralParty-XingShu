using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.SkinEngine
{
    /// <summary>
    /// Zero-UnityAudioModule, Zero-P/Invoke, IL2CPP-safe polyphonic audio &amp; looping BGM backend for SkinEngine.
    /// - Windows Desktop: hidden STA PowerShell helper hosting WPF System.Windows.Media.MediaPlayer
    ///   (6 polyphonic one-shot voice/SFX channels + 1 looping Battle BGM channel, supports WAV/MP3/M4A,
    ///    launched via Application.OpenURL on a pure-byte .lnk targeting wscript.exe — identical proven
    ///    pattern to WindowsLobbyAudioPlayer &amp; WindowsHpAudioBackend).
    /// - Android PE: pure reflected-JNI android.media.MediaPlayer pool (6 one-shot voices/SFX + 1 looping BGM,
    ///   supports WAV/MP3/OGG, zero stripped void Call() dependencies).
    /// </summary>
    internal sealed class SkinAudioBackend : IDisposable
    {
#if !XINGSHU_ANDROID_PREVIEW
        private const string ScriptFileName = "xingshu_skin_audio_v1.ps1";
        private const int MaxLaunchAttempts = 4;
        private const double LaunchRetryCooldownSeconds = 6.0;
        private const double HelperHeartbeatTimeoutSeconds = 5.5;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private const string HelperScriptContent = @"param(
    [int]$ParentPid = 0,
    [string]$CmdFile = """",
    [string]$StateFile = """",
    [string]$VbsFile = """",
    [string]$LnkFile = """"
)

$ErrorActionPreference = 'SilentlyContinue'
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase

$dispatcher = [System.Windows.Threading.Dispatcher]::CurrentDispatcher
$utf8 = New-Object System.Text.UTF8Encoding($false)

$script:oneShots = @()
for ($i = 0; $i -lt 6; $i++) {
    $p = New-Object System.Windows.Media.MediaPlayer
    $script:oneShots += $p
}
$script:shotCursor = 0

$script:bgm = New-Object System.Windows.Media.MediaPlayer
$script:bgmOpened = $false
$script:bgmPlaying = $false
$script:bgmPath = """"
$script:bgmVol = 0.70

$script:lastShotSeq = 0L
$script:lastBgmGen = -1
$script:lastCmdText = """"
$script:lastStateWrite = [DateTime]::MinValue

function Read-TextShared([string]$p) {
    $fs = New-Object System.IO.FileStream($p, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
    try {
        $sr = New-Object System.IO.StreamReader($fs, $utf8)
        try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
    } finally { $fs.Dispose() }
}

function Write-TextShared([string]$p, [string]$content) {
    $fs = New-Object System.IO.FileStream($p, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::ReadWrite)
    try {
        $bytes = $utf8.GetBytes($content)
        $fs.Write($bytes, 0, $bytes.Length)
        $fs.Flush()
    } finally { $fs.Dispose() }
}

function Write-State([bool]$force) {
    if ([string]::IsNullOrEmpty($StateFile)) { return }
    $now = [DateTime]::UtcNow
    if (-not $force -and ($now - $script:lastStateWrite).TotalMilliseconds -lt 600) { return }
    $script:lastStateWrite = $now
    try {
        $bp = if ($script:bgmPlaying) { ""1"" } else { ""0"" }
        Write-TextShared $StateFile ""READY|$($script:lastShotSeq)|$($script:lastBgmGen)|$bp""
    } catch {}
}

$script:bgm.add_MediaOpened({
    $script:bgmOpened = $true
    try {
        $script:bgm.Volume = [Math]::Max(0.0, [Math]::Min(1.0, $script:bgmVol))
        if ($script:bgmPlaying) {
            $script:bgm.Play()
        }
    } catch {}
    Write-State $true
})

$script:bgm.add_MediaEnded({
    if ($script:bgmOpened -and $script:bgmPlaying) {
        try {
            $script:bgm.Position = [TimeSpan]::Zero
            $script:bgm.Play()
        } catch {}
    }
})

function Play-OneShot([string]$filePath, [double]$vol) {
    if ([string]::IsNullOrEmpty($filePath) -or -not [System.IO.File]::Exists($filePath)) { return }
    $mp = $script:oneShots[$script:shotCursor]
    $script:shotCursor = ($script:shotCursor + 1) % $script:oneShots.Count
    try {
        $mp.Stop()
        $mp.Close()
        $mp.Volume = [Math]::Max(0.0, [Math]::Min(1.0, $vol))
        $mp.Open((New-Object System.Uri($filePath)))
        $mp.Play()
    } catch {}
}

function Safe-DeleteFile([string]$p) {
    try {
        if (-not [string]::IsNullOrEmpty($p) -and [System.IO.File]::Exists($p)) {
            [System.IO.File]::Delete($p)
        }
    } catch {}
}

function Shutdown-Helper() {
    try { $timer.Stop() } catch {}
    foreach ($p in $script:oneShots) {
        try { $p.Stop() } catch {}
        try { $p.Close() } catch {}
    }
    try { $script:bgm.Stop() } catch {}
    try { $script:bgm.Close() } catch {}
    Safe-DeleteFile $CmdFile
    Safe-DeleteFile $StateFile
    Safe-DeleteFile $VbsFile
    Safe-DeleteFile $LnkFile
    try { $dispatcher.InvokeShutdown() } catch {}
}

$script:parentCheckCounter = 0
$timer = New-Object System.Windows.Threading.DispatcherTimer
$timer.Interval = [TimeSpan]::FromMilliseconds(20)

$timer.add_Tick({
    $script:parentCheckCounter++
    if ($ParentPid -gt 0 -and ($script:parentCheckCounter % 25 -eq 0)) {
        try {
            $proc = [System.Diagnostics.Process]::GetProcessById($ParentPid)
            if ($null -eq $proc -or $proc.HasExited) {
                Shutdown-Helper
                return
            }
        } catch {
            Shutdown-Helper
            return
        }
    }

    if (-not [string]::IsNullOrEmpty($CmdFile) -and [System.IO.File]::Exists($CmdFile)) {
        try {
            $text = Read-TextShared $CmdFile
            if (-not [string]::IsNullOrEmpty($text) -and $text -ne $script:lastCmdText) {
                $script:lastCmdText = $text
                foreach ($rawLine in ($text -split ""`n"")) {
                    $line = $rawLine.Trim()
                    if ([string]::IsNullOrEmpty($line)) { continue }
                    $parts = $line -split '\|', 4
                    if ($parts.Count -lt 1) { continue }
                    $op = $parts[0]
                    if ($op -eq 'QUIT') {
                        Shutdown-Helper
                        return
                    }
                    elseif ($op -eq 'STOPALL') {
                        foreach ($p in $script:oneShots) { try { $p.Stop() } catch {} }
                        try { $script:bgm.Stop() } catch {}
                        $script:bgmPlaying = $false
                    }
                    elseif ($op -eq 'SHOT' -and $parts.Count -ge 4) {
                        $seq = 0L
                        [long]::TryParse($parts[1], [ref]$seq) | Out-Null
                        if ($seq -gt $script:lastShotSeq) {
                            $script:lastShotSeq = $seq
                            $vol = 1.0
                            [double]::TryParse($parts[2], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$vol) | Out-Null
                            Play-OneShot $parts[3] $vol
                        }
                    }
                    elseif ($op -eq 'BGM' -and $parts.Count -ge 4) {
                        $gen = 0
                        [int]::TryParse($parts[1], [ref]$gen) | Out-Null
                        $vol = 0.7
                        [double]::TryParse($parts[2], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$vol) | Out-Null
                        $bpath = $parts[3]
                        $script:bgmVol = [Math]::Max(0.0, [Math]::Min(1.0, $vol))
                        if ([string]::IsNullOrEmpty($bpath)) {
                            if ($script:bgmPlaying -or $script:bgmOpened) {
                                try { $script:bgm.Stop() } catch {}
                                try { $script:bgm.Close() } catch {}
                                $script:bgmOpened = $false
                                $script:bgmPlaying = $false
                            }
                            $script:bgmPath = """"
                            $script:lastBgmGen = $gen
                        }
                        elseif ($gen -ne $script:lastBgmGen -or $bpath -ne $script:bgmPath) {
                            $script:lastBgmGen = $gen
                            $script:bgmPath = $bpath
                            $script:bgmPlaying = $true
                            if ([System.IO.File]::Exists($bpath)) {
                                try {
                                    $script:bgmOpened = $false
                                    $script:bgm.Stop()
                                    $script:bgm.Close()
                                    $script:bgm.Volume = $script:bgmVol
                                    $script:bgm.Open((New-Object System.Uri($bpath)))
                                    $script:bgm.Play()
                                } catch {}
                            }
                        }
                        else {
                            try { $script:bgm.Volume = $script:bgmVol } catch {}
                        }
                    }
                }
                Write-State $true
            }
        } catch {}
    }

    Write-State $false
})

$timer.Start()
Write-State $true
[System.Windows.Threading.Dispatcher]::Run()
";

        private sealed class PendingShot
        {
            public long Seq;
            public string FullPath;
            public float Volume;
        }

        private readonly object _lock = new object();
        private readonly string _scriptPath;
        private readonly string _cmdPath;
        private readonly string _statePath;
        private readonly string _vbsPath;
        private readonly string _lnkPath;
        private readonly int _selfPid;

        private readonly List<PendingShot> _recentShots = new List<PendingShot>(16);
        private long _shotSeq;
        private int _bgmGen;
        private string _bgmPath = string.Empty;
        private float _bgmVol = 0.72f;
        private bool _bgmActive;

        private Thread _worker;
        private DateTime _nextLaunchAllowedUtc = DateTime.MinValue;
        private int _launchAttempts;
        private bool _launchedOnce;
        private volatile string _pendingOpenUrlPath;
        private volatile bool _helperReady;
        private bool _prewarmRequested;
        private bool _dirty;
        private bool _disposed;

        public SkinAudioBackend()
        {
            int pid = 0;
            try { pid = Process.GetCurrentProcess().Id; } catch { }
            _selfPid = pid;
            string tag = Guid.NewGuid().ToString("N").Substring(0, 8);
            string tempDir = Path.GetTempPath();
            _scriptPath = Path.Combine(tempDir, ScriptFileName);
            _cmdPath = Path.Combine(tempDir, $"xingshu_skin_audio_{pid}_{tag}.cmd");
            _statePath = Path.Combine(tempDir, $"xingshu_skin_audio_{pid}_{tag}.state");
            _vbsPath = Path.Combine(tempDir, $"xingshu_skin_audio_{pid}_{tag}.vbs");
            _lnkPath = Path.Combine(tempDir, $"xingshu_skin_audio_{pid}_{tag}.lnk");
        }

        public int ActiveVoiceCount => _helperReady ? 1 : 0;
        public bool IsBgmPlaying => _bgmActive;

        public void Prewarm()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _prewarmRequested = true;
                _dirty = true;
                EnsureWorkerThreadLocked();
                Monitor.PulseAll(_lock);
            }
        }

        public void PrewarmBgm(string fullPath)
        {
            if (!string.IsNullOrEmpty(fullPath))
            {
                Prewarm();
            }
        }

        public void PrewarmWav(string fullPath)
        {
            if (!string.IsNullOrEmpty(fullPath))
            {
                Prewarm();
            }
        }

        public bool PlayFile(string fullPath, float volume = 1f)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                return false;
            }
            float clampedVol = Mathf.Clamp01(volume);
            if (clampedVol <= 0.001f)
            {
                return true;
            }

            lock (_lock)
            {
                if (_disposed) return false;
                _prewarmRequested = true;
                _shotSeq++;
                _recentShots.Add(new PendingShot
                {
                    Seq = _shotSeq,
                    FullPath = fullPath,
                    Volume = clampedVol,
                });
                while (_recentShots.Count > 12)
                {
                    _recentShots.RemoveAt(0);
                }
                _dirty = true;
                EnsureWorkerThreadLocked();
                Monitor.PulseAll(_lock);
            }
            return true;
        }

        public bool PlayLoopingBgm(string fullPath, float volume = 0.72f)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                return false;
            }
            float cv = Mathf.Clamp01(volume);
            lock (_lock)
            {
                if (_disposed) return false;
                _prewarmRequested = true;
                if (_bgmActive && string.Equals(_bgmPath, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (Math.Abs(_bgmVol - cv) >= 0.005f)
                    {
                        _bgmVol = cv;
                        _dirty = true;
                        EnsureWorkerThreadLocked();
                        Monitor.PulseAll(_lock);
                    }
                    return true;
                }
                _bgmActive = true;
                _bgmPath = fullPath;
                _bgmVol = cv;
                _bgmGen++;
                _dirty = true;
                EnsureWorkerThreadLocked();
                Monitor.PulseAll(_lock);
            }
            return true;
        }

        public void SetBgmVolume(float volume)
        {
            float cv = Mathf.Clamp01(volume);
            lock (_lock)
            {
                if (_disposed || !_bgmActive) return;
                if (Math.Abs(_bgmVol - cv) < 0.005f) return;
                _bgmVol = cv;
                _dirty = true;
                EnsureWorkerThreadLocked();
                Monitor.PulseAll(_lock);
            }
        }

        public void StopLoopingBgm()
        {
            lock (_lock)
            {
                if (_disposed || !_bgmActive) return;
                _bgmActive = false;
                _bgmPath = string.Empty;
                _bgmGen++;
                _dirty = true;
                if (_worker != null) Monitor.PulseAll(_lock);
            }
        }

        public void Tick()
        {
            string pathToOpen = _pendingOpenUrlPath;
            if (pathToOpen == null) return;

            lock (_lock)
            {
                pathToOpen = _pendingOpenUrlPath;
                _pendingOpenUrlPath = null;
                if (_disposed || string.IsNullOrEmpty(pathToOpen)) return;
                _launchedOnce = true;
            }

            try
            {
                Application.OpenURL(pathToOpen);
                XingShuRuntimeHost.LogLifecycle("[XingShu SkinAudio] 已拉起 Windows 皮肤音频伴随进程 (语音/音效/战斗BGM)");
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[XingShu SkinAudio] 拉起音频伴随进程异常: " + ex.Message);
            }
        }

        public void ClearCacheAndStopAll()
        {
            StopLoopingBgm();
        }

        public void Dispose()
        {
            bool sendQuit;
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _bgmActive = false;
                _bgmPath = string.Empty;
                _pendingOpenUrlPath = null;
                _helperReady = false;
                sendQuit = _launchedOnce || _worker != null;
                _dirty = true;
                Monitor.PulseAll(_lock);
            }
            if (sendQuit)
            {
                try { WriteAllTextShared(_cmdPath, "QUIT\n", Utf8NoBom); } catch { }
            }
        }

        private void EnsureWorkerThreadLocked()
        {
            if (_worker != null) return;
            _worker = new Thread(SyncLoop)
            {
                IsBackground = true,
                Name = "XingShu_SkinAudioSync",
            };
            _worker.Start();
        }

        private void SyncLoop()
        {
            string lastWritten = null;
            while (true)
            {
                bool disposed;
                bool active;
                string payload;

                lock (_lock)
                {
                    if (!_dirty && !_disposed)
                    {
                        Monitor.Wait(_lock, 120);
                    }
                    disposed = _disposed;
                    _dirty = false;
                    active = _prewarmRequested || _bgmActive || _recentShots.Count > 0;
                    payload = BuildCommandPayloadLocked();
                }

                if (disposed) return;

                if (active)
                {
                    if (!string.Equals(payload, lastWritten, StringComparison.Ordinal))
                    {
                        try
                        {
                            WriteAllTextShared(_cmdPath, payload, Utf8NoBom);
                            lastWritten = payload;
                        }
                        catch { }
                    }

                    bool alive = IsHelperAlive();
                    _helperReady = alive;
                    if (!alive && DateTime.UtcNow >= _nextLaunchAllowedUtc && _launchAttempts < MaxLaunchAttempts)
                    {
                        QueueHelperLaunch();
                    }
                }
            }
        }

        private string BuildCommandPayloadLocked()
        {
            var sb = new StringBuilder(512);
            sb.Append("BGM|")
              .Append(_bgmGen.ToString(CultureInfo.InvariantCulture))
              .Append('|')
              .Append(_bgmVol.ToString("0.###", CultureInfo.InvariantCulture))
              .Append('|')
              .Append(_bgmActive ? (_bgmPath ?? string.Empty) : string.Empty)
              .Append('\n');

            for (int i = 0; i < _recentShots.Count; i++)
            {
                PendingShot s = _recentShots[i];
                sb.Append("SHOT|")
                  .Append(s.Seq.ToString(CultureInfo.InvariantCulture))
                  .Append('|')
                  .Append(s.Volume.ToString("0.###", CultureInfo.InvariantCulture))
                  .Append('|')
                  .Append(s.FullPath)
                  .Append('\n');
            }
            return sb.ToString();
        }

        private bool IsHelperAlive()
        {
            try
            {
                if (!File.Exists(_statePath)) return false;
                return (DateTime.UtcNow - File.GetLastWriteTimeUtc(_statePath)).TotalSeconds < HelperHeartbeatTimeoutSeconds;
            }
            catch
            {
                return false;
            }
        }

        private void QueueHelperLaunch()
        {
            try
            {
                WriteAllTextShared(_scriptPath, HelperScriptContent, Utf8NoBom);
                string psExe = ResolvePowerShellExe();
                string vbsText = CustomLobbyBgPolicy.BuildWindowsVbsLauncher(
                    psExe, _scriptPath, _selfPid, _cmdPath, _statePath, _vbsPath, _lnkPath);
                WriteAllTextShared(_vbsPath, vbsText, Encoding.Unicode);
                byte[] lnkBytes = CustomLobbyBgPolicy.BuildWindowsShortcutLnk(
                    @"%SystemRoot%\System32\wscript.exe",
                    "//B //Nologo \"" + _vbsPath + "\"");
                File.WriteAllBytes(_lnkPath, lnkBytes);

                lock (_lock)
                {
                    if (_disposed) return;
                    _launchAttempts++;
                    _nextLaunchAllowedUtc = DateTime.UtcNow.AddSeconds(LaunchRetryCooldownSeconds);
                    _pendingOpenUrlPath = _lnkPath;
                }
            }
            catch { }
        }

        private static string ResolvePowerShellExe()
        {
            try
            {
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(winDir))
                {
                    string candidate = Path.Combine(winDir, @"System32\WindowsPowerShell\v1.0\powershell.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return "powershell.exe";
        }

        private static void WriteAllTextShared(string path, string content, Encoding encoding)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                byte[] data = encoding.GetBytes(content ?? string.Empty);
                fs.Write(data, 0, data.Length);
                fs.Flush();
            }
        }
#else
        private sealed class PendingShot
        {
            public string FullPath;
            public float Volume;
        }

        private readonly object _lock = new object();
        private readonly Queue<PendingShot> _shotQueue = new Queue<PendingShot>(16);
        private string _desiredBgmPath = string.Empty;
        private string _prewarmBgmPath = string.Empty;
        private float _desiredBgmVol = 0.72f;
        private bool _desiredBgmPlaying;
        private int _desiredBgmGen;
        private bool _stopAllRequested;
        private bool _disposed;
        private Thread _worker;

        // Owned EXCLUSIVELY by the attached JNI worker thread (ZERO Unity main-thread MediaPlayer calls!)
        private readonly IntPtr[] _shotPool = new IntPtr[6];
        private int _shotCursor;
        private IntPtr _bgmPlayer = IntPtr.Zero;
        private string _preparedBgmPath = string.Empty;
        private bool _bgmIsPrepared;
        private bool _bgmIsPlaying;
        private float _appliedBgmVol = -1f;
        private int _appliedBgmGen = -1;

        private static IntPtr _clsMediaPlayer;
        private static IntPtr _midCtor;
        private static IntPtr _midSetDataSource;
        private static IntPtr _midSetLooping;
        private static IntPtr _midSetVolume;
        private static IntPtr _midPrepare;
        private static IntPtr _midStart;
        private static IntPtr _midPause;
        private static IntPtr _midSeekTo;
        private static IntPtr _midStop;
        private static IntPtr _midReset;
        private static IntPtr _midRelease;
        private static IntPtr _midIsPlaying;
        private static bool _jniReady;

        public int ActiveVoiceCount => _shotQueue.Count;
        public bool IsBgmPlaying => _desiredBgmPlaying;

        public void Prewarm()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            lock (_lock)
            {
                if (_disposed) return;
                EnsureWorkerLocked();
                Monitor.PulseAll(_lock);
            }
        }

        public void PrewarmWav(string fullPath)
        {
            if (!string.IsNullOrEmpty(fullPath)) Prewarm();
        }

        public void PrewarmBgm(string fullPath)
        {
            if (Application.platform != RuntimePlatform.Android || string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                return;
            }
            lock (_lock)
            {
                if (_disposed) return;
                _prewarmBgmPath = fullPath;
                EnsureWorkerLocked();
                Monitor.PulseAll(_lock);
            }
        }

        public bool PlayFile(string fullPath, float volume = 1f)
        {
            if (Application.platform != RuntimePlatform.Android || string.IsNullOrEmpty(fullPath))
            {
                return false;
            }
            float clamped = Mathf.Clamp01(volume);
            if (clamped <= 0.001f) return true;

            lock (_lock)
            {
                if (_disposed) return false;
                while (_shotQueue.Count >= 10)
                {
                    _shotQueue.Dequeue();
                }
                _shotQueue.Enqueue(new PendingShot { FullPath = fullPath, Volume = clamped });
                EnsureWorkerLocked();
                Monitor.PulseAll(_lock);
            }
            return true;
        }

        public bool PlayLoopingBgm(string fullPath, float volume = 0.72f)
        {
            if (Application.platform != RuntimePlatform.Android || string.IsNullOrEmpty(fullPath))
            {
                return false;
            }
            float clamped = Mathf.Clamp01(volume);
            lock (_lock)
            {
                if (_disposed) return false;
                if (_desiredBgmPlaying && string.Equals(_desiredBgmPath, fullPath, StringComparison.Ordinal))
                {
                    if (Math.Abs(_desiredBgmVol - clamped) >= 0.005f)
                    {
                        _desiredBgmVol = clamped;
                        Monitor.PulseAll(_lock);
                    }
                    return true;
                }
                _desiredBgmPath = fullPath;
                _prewarmBgmPath = fullPath;
                _desiredBgmVol = clamped;
                _desiredBgmPlaying = true;
                _desiredBgmGen++;
                EnsureWorkerLocked();
                Monitor.PulseAll(_lock);
            }
            return true;
        }

        public void SetBgmVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            lock (_lock)
            {
                if (_disposed || !_desiredBgmPlaying) return;
                if (Math.Abs(_desiredBgmVol - clamped) < 0.005f) return;
                _desiredBgmVol = clamped;
                if (_worker != null) Monitor.PulseAll(_lock);
            }
        }

        public void StopLoopingBgm()
        {
            lock (_lock)
            {
                if (_disposed || !_desiredBgmPlaying) return;
                _desiredBgmPlaying = false;
                _desiredBgmGen++;
                if (_worker != null) Monitor.PulseAll(_lock);
            }
        }

        public void Tick()
        {
            // Zero work on Unity main thread! All MediaPlayer operations execute on the attached JNI worker thread.
        }

        public void ClearCacheAndStopAll()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _shotQueue.Clear();
                _desiredBgmPlaying = false;
                _desiredBgmGen++;
                _stopAllRequested = true;
                if (_worker != null) Monitor.PulseAll(_lock);
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _shotQueue.Clear();
                _desiredBgmPlaying = false;
                Monitor.PulseAll(_lock);
            }
        }

        private void EnsureWorkerLocked()
        {
            if (_worker != null) return;
            _worker = new Thread(AndroidAudioWorkerLoop)
            {
                IsBackground = true,
                Name = "XingShu_AndroidSkinAudio",
            };
            _worker.Start();
        }

        private void AndroidAudioWorkerLoop()
        {
            bool attached = false;
            try
            {
                attached = AndroidJNI.AttachCurrentThread() == 0;
                if (!attached || !EnsureMediaPlayerJni())
                {
                    return;
                }

                while (true)
                {
                    PendingShot shot = null;
                    bool disposed;
                    bool stopAll;
                    string wantBgmPath;
                    string prewarmBgmPath;
                    float wantBgmVol;
                    bool wantBgmPlay;
                    int wantBgmGen;

                    lock (_lock)
                    {
                        bool hasWork = _disposed
                            || _stopAllRequested
                            || _shotQueue.Count > 0
                            || _desiredBgmGen != _appliedBgmGen
                            || (_desiredBgmPlaying && Math.Abs(_desiredBgmVol - _appliedBgmVol) >= 0.005f)
                            || (!string.IsNullOrEmpty(_prewarmBgmPath) && !string.Equals(_prewarmBgmPath, _preparedBgmPath, StringComparison.Ordinal));

                        if (!hasWork)
                        {
                            Monitor.Wait(_lock, 300);
                        }

                        disposed = _disposed;
                        stopAll = _stopAllRequested;
                        _stopAllRequested = false;
                        if (_shotQueue.Count > 0) shot = _shotQueue.Dequeue();
                        wantBgmPath = _desiredBgmPath;
                        prewarmBgmPath = _prewarmBgmPath;
                        wantBgmVol = _desiredBgmVol;
                        wantBgmPlay = _desiredBgmPlaying;
                        wantBgmGen = _desiredBgmGen;
                    }

                    if (disposed) return;

                    if (stopAll)
                    {
                        WorkerPauseBgm();
                        WorkerResetOneShots();
                        _appliedBgmGen = wantBgmGen;
                        continue;
                    }

                    // 1. Sync Battle BGM (uses pause+seekTo(0) on exit instead of stop+release -> 0ms stutter!)
                    if (wantBgmGen != _appliedBgmGen)
                    {
                        _appliedBgmGen = wantBgmGen;
                        if (wantBgmPlay && !string.IsNullOrEmpty(wantBgmPath))
                        {
                            WorkerStartOrResumeBgm(wantBgmPath, wantBgmVol);
                        }
                        else
                        {
                            WorkerPauseBgm();
                        }
                    }
                    else if (wantBgmPlay && _bgmIsPlaying && _bgmPlayer != IntPtr.Zero
                        && Math.Abs(wantBgmVol - _appliedBgmVol) >= 0.005f)
                    {
                        WorkerSetVolume(_bgmPlayer, wantBgmVol);
                        _appliedBgmVol = wantBgmVol;
                    }

                    // 2. Dispatch one-shot voice / katana SFX using pooled MediaPlayer (reset -> setDataSource -> prepare -> start)
                    if (shot != null)
                    {
                        WorkerPlayOneShot(shot.FullPath, shot.Volume);
                    }

                    // 3. Proactively prewarm Battle BGM off-thread when idle so Fight #1 starts in ~2ms!
                    if (!wantBgmPlay && !string.IsNullOrEmpty(prewarmBgmPath)
                        && !string.Equals(prewarmBgmPath, _preparedBgmPath, StringComparison.Ordinal))
                    {
                        WorkerPrepareBgm(prewarmBgmPath);
                    }
                }
            }
            catch { }
            finally
            {
                try { WorkerReleaseAll(); } catch { }
                if (attached)
                {
                    try { AndroidJNI.DetachCurrentThread(); } catch { }
                }
            }
        }

        private static bool EnsureMediaPlayerJni()
        {
            if (_jniReady) return _clsMediaPlayer != IntPtr.Zero && _midStart != IntPtr.Zero;
            IntPtr localCls = IntPtr.Zero;
            try
            {
                localCls = AndroidJNI.FindClass("android/media/MediaPlayer");
                if (ClearEx() || localCls == IntPtr.Zero) return false;
                _clsMediaPlayer = AndroidJNI.NewGlobalRef(localCls);
                _midCtor = AndroidJNI.GetMethodID(_clsMediaPlayer, "<init>", "()V");
                _midSetDataSource = AndroidJNI.GetMethodID(_clsMediaPlayer, "setDataSource", "(Ljava/lang/String;)V");
                _midSetLooping = AndroidJNI.GetMethodID(_clsMediaPlayer, "setLooping", "(Z)V");
                _midSetVolume = AndroidJNI.GetMethodID(_clsMediaPlayer, "setVolume", "(FF)V");
                _midPrepare = AndroidJNI.GetMethodID(_clsMediaPlayer, "prepare", "()V");
                _midStart = AndroidJNI.GetMethodID(_clsMediaPlayer, "start", "()V");
                _midPause = AndroidJNI.GetMethodID(_clsMediaPlayer, "pause", "()V");
                _midSeekTo = AndroidJNI.GetMethodID(_clsMediaPlayer, "seekTo", "(I)V");
                _midStop = AndroidJNI.GetMethodID(_clsMediaPlayer, "stop", "()V");
                _midReset = AndroidJNI.GetMethodID(_clsMediaPlayer, "reset", "()V");
                _midRelease = AndroidJNI.GetMethodID(_clsMediaPlayer, "release", "()V");
                _midIsPlaying = AndroidJNI.GetMethodID(_clsMediaPlayer, "isPlaying", "()Z");
                if (ClearEx()) return false;
                _jniReady = _midCtor != IntPtr.Zero && _midSetDataSource != IntPtr.Zero
                    && _midPrepare != IntPtr.Zero && _midStart != IntPtr.Zero && _midReset != IntPtr.Zero;
                return _jniReady;
            }
            catch
            {
                ClearEx();
                return false;
            }
            finally
            {
                if (localCls != IntPtr.Zero) AndroidJNI.DeleteLocalRef(localCls);
            }
        }

        private static IntPtr WorkerCreatePlayer()
        {
            IntPtr localObj = IntPtr.Zero;
            try
            {
                localObj = AndroidJNI.NewObject(_clsMediaPlayer, _midCtor, Array.Empty<jvalue>());
                if (ClearEx() || localObj == IntPtr.Zero) return IntPtr.Zero;
                return AndroidJNI.NewGlobalRef(localObj);
            }
            catch
            {
                ClearEx();
                return IntPtr.Zero;
            }
            finally
            {
                if (localObj != IntPtr.Zero) AndroidJNI.DeleteLocalRef(localObj);
            }
        }

        private bool WorkerPrepareBgm(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return false;
            if (_bgmPlayer == IntPtr.Zero)
            {
                _bgmPlayer = WorkerCreatePlayer();
                if (_bgmPlayer == IntPtr.Zero) return false;
            }
            else
            {
                CallVoid(_bgmPlayer, _midReset, Array.Empty<jvalue>());
            }

            _bgmIsPrepared = false;
            _bgmIsPlaying = false;
            _preparedBgmPath = string.Empty;

            if (!CallSetDataSource(_bgmPlayer, fullPath)) return false;
            CallVoid(_bgmPlayer, _midSetLooping, new[] { new jvalue { z = true } });
            if (!CallVoid(_bgmPlayer, _midPrepare, Array.Empty<jvalue>())) return false;

            _preparedBgmPath = fullPath;
            _bgmIsPrepared = true;
            return true;
        }

        private void WorkerStartOrResumeBgm(string fullPath, float vol)
        {
            if (!_bgmIsPrepared || _bgmPlayer == IntPtr.Zero || !string.Equals(_preparedBgmPath, fullPath, StringComparison.Ordinal))
            {
                if (!WorkerPrepareBgm(fullPath)) return;
            }
            else
            {
                // Already prepared & warm -> jump cleanly to 0:00 shamisen intro in ~2ms!
                CallVoid(_bgmPlayer, _midSeekTo, new[] { new jvalue { i = 0 } });
            }

            WorkerSetVolume(_bgmPlayer, vol);
            _appliedBgmVol = vol;
            if (CallVoid(_bgmPlayer, _midStart, Array.Empty<jvalue>()))
            {
                _bgmIsPlaying = true;
            }
        }

        private void WorkerPauseBgm()
        {
            if (_bgmPlayer == IntPtr.Zero || !_bgmIsPrepared) return;
            if (_bgmIsPlaying)
            {
                // Pause + rewind to 0:00 instead of stop+release -> ZERO Binder teardown hitch on battle exit!
                try
                {
                    if (_midIsPlaying == IntPtr.Zero || AndroidJNI.CallBooleanMethod(_bgmPlayer, _midIsPlaying, Array.Empty<jvalue>()))
                    {
                        CallVoid(_bgmPlayer, _midPause, Array.Empty<jvalue>());
                    }
                    ClearEx();
                }
                catch { ClearEx(); }
                CallVoid(_bgmPlayer, _midSeekTo, new[] { new jvalue { i = 0 } });
                _bgmIsPlaying = false;
            }
        }

        private void WorkerPlayOneShot(string fullPath, float vol)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return;
            int idx = _shotCursor;
            _shotCursor = (_shotCursor + 1) % _shotPool.Length;

            IntPtr mp = _shotPool[idx];
            if (mp == IntPtr.Zero)
            {
                mp = WorkerCreatePlayer();
                if (mp == IntPtr.Zero) return;
                _shotPool[idx] = mp;
            }
            else
            {
                CallVoid(mp, _midReset, Array.Empty<jvalue>());
            }

            if (!CallSetDataSource(mp, fullPath)) return;
            if (!CallVoid(mp, _midPrepare, Array.Empty<jvalue>())) return;
            WorkerSetVolume(mp, vol);
            CallVoid(mp, _midStart, Array.Empty<jvalue>());
        }

        private void WorkerResetOneShots()
        {
            for (int i = 0; i < _shotPool.Length; i++)
            {
                if (_shotPool[i] != IntPtr.Zero)
                {
                    CallVoid(_shotPool[i], _midReset, Array.Empty<jvalue>());
                }
            }
        }

        private void WorkerReleaseAll()
        {
            if (_bgmPlayer != IntPtr.Zero)
            {
                WorkerReleaseSingle(_bgmPlayer);
                _bgmPlayer = IntPtr.Zero;
            }
            _bgmIsPrepared = false;
            _bgmIsPlaying = false;
            _preparedBgmPath = string.Empty;

            for (int i = 0; i < _shotPool.Length; i++)
            {
                if (_shotPool[i] != IntPtr.Zero)
                {
                    WorkerReleaseSingle(_shotPool[i]);
                    _shotPool[i] = IntPtr.Zero;
                }
            }
        }

        private static void WorkerReleaseSingle(IntPtr mp)
        {
            if (mp == IntPtr.Zero) return;
            try { CallVoid(mp, _midStop, Array.Empty<jvalue>()); } catch { }
            try { CallVoid(mp, _midRelease, Array.Empty<jvalue>()); } catch { }
            try { AndroidJNI.DeleteGlobalRef(mp); } catch { }
        }

        private static void WorkerSetVolume(IntPtr mp, float vol)
        {
            float cv = Mathf.Clamp01(vol);
            CallVoid(mp, _midSetVolume, new[] { new jvalue { f = cv }, new jvalue { f = cv } });
        }

        private static bool CallSetDataSource(IntPtr mp, string path)
        {
            IntPtr jStr = IntPtr.Zero;
            try
            {
                jStr = AndroidJNI.NewString(path ?? string.Empty);
                if (ClearEx() || jStr == IntPtr.Zero) return false;
                return CallVoid(mp, _midSetDataSource, new[] { new jvalue { l = jStr } });
            }
            catch
            {
                ClearEx();
                return false;
            }
            finally
            {
                if (jStr != IntPtr.Zero) AndroidJNI.DeleteLocalRef(jStr);
            }
        }

        private static bool CallVoid(IntPtr obj, IntPtr mid, jvalue[] args)
        {
            if (obj == IntPtr.Zero || mid == IntPtr.Zero) return false;
            try
            {
                AndroidJNI.CallVoidMethod(obj, mid, args);
                return !ClearEx();
            }
            catch
            {
                ClearEx();
                return false;
            }
        }

        private static bool ClearEx()
        {
            if (AndroidJNI.ExceptionOccurred() != IntPtr.Zero)
            {
                AndroidJNI.ExceptionClear();
                return true;
            }
            return false;
        }
#endif
    }
}
