"""Pinned, unmodified Windows x64 .NET SDK for the full offline distribution."""
from contextlib import contextmanager
import hashlib
import os
from pathlib import Path
import stat
import tempfile
import zipfile

from .project import plain, require

# https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json
# Release 2026-12-08. Keep the matching host, framework and targeting pack together.
SDK = "10.0.405"
APP = "10.0.16"
NAME = f"dotnet-sdk-{SDK}-win-x64.zip"
URL = f"https://builds.dotnet.microsoft.com/dotnet/Sdk/{SDK}/{NAME}"
SIZE = 303609984
SHA512 = ("0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d1567"
          "59ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282")
ROOT = Path(__file__).resolve().parents[2] / "dotnet"
NOTICES = ("LICENSE.txt", "ThirdPartyNotices.txt")
REQUIRED = (
    "dotnet.exe", f"host/fxr/{APP}/hostfxr.dll",
    f"shared/Microsoft.NETCore.App/{APP}/hostpolicy.dll",
    f"shared/Microsoft.NETCore.App/{APP}/coreclr.dll",
    f"shared/Microsoft.NETCore.App/{APP}/System.Private.CoreLib.dll",
    f"shared/Microsoft.NETCore.App/{APP}/Microsoft.NETCore.App.deps.json",
    f"sdk/{SDK}/dotnet.dll", f"sdk/{SDK}/MSBuild.dll",
    f"sdk/{SDK}/Roslyn/bincore/csc.dll", f"sdk/{SDK}/Roslyn/bincore/csc.runtimeconfig.json",
    f"sdk/{SDK}/Roslyn/bincore/csc.deps.json", f"sdk/{SDK}/Roslyn/bincore/Microsoft.CodeAnalysis.dll",
    f"sdk/{SDK}/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll",
    f"packs/Microsoft.NETCore.App.Ref/{APP}/ref/net10.0/mscorlib.dll",
    f"packs/Microsoft.NETCore.App.Ref/{APP}/ref/net10.0/System.Runtime.dll",
)


def complete(root):
    """Only trust the sibling supplied by this kit, independent of the working directory."""
    return layout_issue(root) is None


def layout_issue(root):
    """Return only the first affected kit-relative path, never a user's absolute path."""
    if root != ROOT or not root.is_absolute() or str(root).startswith(("\\\\", "//")):
        return "dotnet/"
    checked = set()
    for rel in (*REQUIRED, *NOTICES):
        try:
            path = root / rel
            for folder in path.parents:
                if folder in checked:
                    break
                if not stat.S_ISDIR(plain(folder).st_mode):
                    return "dotnet/" + rel
                checked.add(folder)
            info = plain(path)
            if not stat.S_ISREG(info.st_mode) or not info.st_size:
                return "dotnet/" + rel
        except (OSError, ValueError):
            return "dotnet/" + rel
    return None


def child_env(binary):
    """Scope SDK selection and offline settings to the child, never the user's shell."""
    env = dict(os.environ, DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    if Path(binary).parent == ROOT:
        for key in ("DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_HOST_PATH", "MSBuildSDKsPath",
                    "DOTNET_ADDITIONAL_DEPS", "DOTNET_SHARED_STORE", "DOTNET_STARTUP_HOOKS"):
            env.pop(key.upper() if os.name == "nt" else key, None)
        env.update(DOTNET_ROOT=str(ROOT), DOTNET_ROOT_X64=str(ROOT), DOTNET_HOST_PATH=str(binary),
                   DOTNET_MULTILEVEL_LOOKUP="0", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
                   DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_ADD_GLOBAL_TOOLS_TO_PATH="false")
    return env


def _digest(stream, output=None):
    total = 0
    digest = hashlib.sha512()
    while block := stream.read(1024 * 1024):
        total += len(block)
        require(total <= SIZE, ".NET SDK 原包超出锁定大小")
        digest.update(block)
        if output is not None:
            output.write(block)
    require(total == SIZE and digest.hexdigest() == SHA512, ".NET SDK 原包长度或 SHA-512 不符")


def _fetch(dest):
    import urllib.request
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest.parent) as temp:
        path = Path(temp) / "download"
        with urllib.request.urlopen(URL, timeout=90) as response, path.open("xb") as writer:
            require(response.geturl() == URL, ".NET SDK 来源意外重定向")
            _digest(response, writer)
        try:
            if os.name == "nt":
                path.rename(dest)
            else:
                os.link(path, dest)
        except FileExistsError:
            pass


@contextmanager
def archive(root, *, fetch=False):
    """Hash the same open handle used by ZipFile. Never extract or execute cached files."""
    from .component_terms import verify_document
    path = root / NAME
    try:
        info = plain(path)
    except FileNotFoundError:
        require(fetch, f"缺少 {NAME}，请维护者先执行 runtime --full --fetch")
        _fetch(path)
        info = plain(path)
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and info.st_size == SIZE,
            ".NET SDK 原包类型或长度不符")
    with path.open("rb") as stream:
        require(os.path.samestat(info, os.fstat(stream.fileno())), ".NET SDK 原包已变化")
        _digest(stream)
        stream.seek(0)
        with zipfile.ZipFile(stream) as source:
            for name in NOTICES:
                require(name in source.namelist(), f".NET SDK 原包缺少 {name}")
                verify_document("dotnet/" + name, source.read(name))
            yield source


def inventory(source):
    from .portable import _path
    names, files = set(), []
    for info in source.infolist():
        if info.is_dir():
            continue
        name = _path(info.filename.replace("\\", "/"))
        require(not stat.S_ISLNK(info.external_attr >> 16) and name.casefold() not in names,
                ".NET SDK 原包包含链接或重名文件")
        names.add(name.casefold())
        files.append((name, info))
    for rel in (*REQUIRED, *NOTICES):
        require(rel.casefold() in names, f".NET SDK 原包缺少 {rel}")
    return files


def check(root, *, fetch=False):
    with archive(root, fetch=fetch) as source:
        files = inventory(source)
        size = sum(info.file_size for _, info in files)
        print(f".NET SDK {SDK} · Windows x64 · {len(files)} 个文件，展开约 {size/1048576:.1f} MiB，未安装或运行。")


def contents(root):
    with archive(root) as source:
        for name, info in inventory(source):
            yield "dotnet/" + name, source.read(info)
    notice = (f"# .NET SDK {SDK} · Windows x64\n\n[微软原包]({URL})  SHA-512 \x60{SHA512}\x60\n\n"
              "完整保留原包文件，许可与第三方声明见 dotnet/LICENSE.txt、dotnet/ThirdPartyNotices.txt。\n")
    yield "DOTNET.md", notice.encode("utf-8")
