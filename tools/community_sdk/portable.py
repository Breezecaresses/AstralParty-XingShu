"""Maintainer-only inputs for the Windows x64 SDK. The editor never installs packages."""
from io import BytesIO
import os
from pathlib import Path
import re
import stat
import tempfile
import zipfile

from . import environment
from .portable_lock import INPUTS
from .project import plain, require, sha
from .visual_store import read

_LAUNCHER = r"""@echo off
setlocal DisableDelayedExpansion
set "TCL_LIBRARY="
set "TK_LIBRARY="
set "TCLLIBPATH="
cd /d "%~dp0" || goto failed
for %%F in (
    runtime\python314._pth runtime\python314.dll runtime\pythonw.exe runtime\python.exe
    runtime\vcruntime140.dll runtime\vcruntime140_1.dll runtime\Lib\encodings\__init__.py
    runtime\DLLs\_tkinter.pyd runtime\DLLs\tcl90.dll runtime\DLLs\tcl9tk90.dll
    runtime\Lib\tkinter\__init__.py runtime\Lib\site-packages\PIL\Image.py
    runtime\Lib\site-packages\UnityPy\__init__.py tools\community_sdk\component_terms.py
    tools\community_sdk\portable_lock.py tools\community_sdk\PYTHON_NOTICES.txt
    tools\community_sdk\studio.py tools\xingshu_sdk.py
) do if not exist "%%F" (
    echo Missing SDK file - %%F
    goto failed
)
start "" "%~dp0runtime\pythonw.exe" -B -X utf8 "%~dp0tools\xingshu_sdk.py" studio
if not errorlevel 1 exit /b 0
:failed
echo Please extract the entire XingShu SDK ZIP to a local folder and try again.
pause
exit /b 1
"""
_PATHS = b".\r\nDLLs\r\nLib\r\nLib\\site-packages\r\n..\\tools\r\n"
_REQUIRED = {
    "python.exe", "pythonw.exe", "python3.dll", "python314.dll", "LICENSE.txt",
    "vcruntime140.dll", "vcruntime140_1.dll", "DLLs/_tkinter.pyd", "DLLs/tcl90.dll",
    "DLLs/tcl9tk90.dll", "Lib/tkinter/__init__.py", "Lib/encodings/__init__.py",
    "Lib/site-packages/PIL/Image.py", "Lib/site-packages/PIL/ImageTk.py", "Lib/site-packages/PIL/_imaging.cp314-win_amd64.pyd",
    "Lib/site-packages/UnityPy/__init__.py",
    "Lib/site-packages/UnityPy/export/SpriteHelper.py", "Lib/site-packages/UnityPy/export/Texture2DConverter.py",
    "Lib/site-packages/UnityPy/export/__init__.py", "Lib/site-packages/UnityPy/helpers/TypeTreeNode.py",
    "Lib/site-packages/UnityPy/helpers/Tpk.py", "Lib/site-packages/UnityPy/enums/CommonString.py",
    "licenses/tcl.terms", "licenses/tk.terms",
    "Lib/site-packages/texture2ddecoder/_texture2ddecoder.pyd", "Lib/site-packages/attrs/__init__.py",
    "Lib/site-packages/fsspec/implementations/memory.py", "Lib/site-packages/lz4/block/__init__.py",
    "Lib/site-packages/_brotli.cp314-win_amd64.pyd",
}


def cache_dir():
    # Keep checkouts independent. No input is read from the plugin or the current directory.
    custom = os.environ.get("XINGSHU_SDK_RUNTIME_CACHE")
    root = Path(custom) if custom else environment._profile_file().with_suffix(".windows-x64")
    require(environment._local(root) and ".." not in root.parts, "SDK 便携依赖目录必须是本机绝对路径")
    for folder in (*reversed(root.parents), root):
        try:
            require(stat.S_ISDIR(plain(folder).st_mode), "SDK 便携依赖目录无效")
        except FileNotFoundError:
            break
    return root


def select_mode(mode):
    if mode == "source":
        return False
    return (mode in ("portable", "full") or os.environ.get("XINGSHU_REQUIRE_SDK") == "1"
            or bool(os.environ.get("XINGSHU_SDK_RUNTIME_CACHE")) or cache_dir().is_dir())


def verified(item, data):
    require(len(data) == item.size and sha(data) == item.digest, f"{item.filename} 大小或 SHA-256 不符")
    return data


def _fetch(item, dest):
    """Only invoked by the explicit runtime --fetch command, never by bundle or studio."""
    import urllib.request
    require(item.url.startswith(("https://www.python.org/ftp/python/", "https://files.pythonhosted.org/")),
            "未知的 SDK 依赖来源")
    with urllib.request.urlopen(item.url, timeout=60) as response:
        require(response.geturl() == item.url, "SDK 依赖来源意外重定向")
        data = verified(item, response.read(item.size + 1))
    # A bad download never becomes visible as an input. Do not overwrite another process's file.
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest.parent) as temp:
        path = Path(temp) / "download"
        path.write_bytes(data)
        try:
            if os.name == "nt":
                path.rename(dest)
            else:
                os.link(path, dest)
        except FileExistsError:
            pass


def _input(root, item, fetch):
    path = root / item.filename
    try:
        data = read(path, item.size)
    except FileNotFoundError:
        require(fetch, f"缺少 {item.filename}，请维护者先执行 runtime --fetch 或指定已校验的依赖目录")
        _fetch(item, path)
        data = read(path, item.size)
    return verified(item, data)


def _path(name):
    parts = name.split("/")
    require(all(p not in ("", ".", "..") and not p.endswith((" ", "."))
                and not re.search(r'[\\:*?"<>|\x00-\x1f]', p) for p in parts), "依赖归档中有不安全的路径")
    return name


def _python_file(name):
    if name.startswith("Lib/"):
        return not name.startswith(("Lib/site-packages/", "Lib/ensurepip/", "Lib/idlelib/", "Lib/venv/"))
    if name.startswith("DLLs/"):
        return name.endswith((".dll", ".pyd"))
    return name in _REQUIRED


def adapt_unity(name, data):
    """Narrow the pinned MIT library to static PC artwork. Never patch a user's Python."""
    if name == "UnityPy/helpers/Tpk.py":
        # ObjectReader already prefers an embedded type tree. Do not ship the
        # external database or fetch a replacement for a stripped bundle.
        require(data.count(b'"lzma.tpk"') == 1 and data.count(b"def get_typetree_node(") == 1,
                "UnityPy 外部类型数据入口有变化")
        return (b"from .UnityVersion import UnityVersion\n"
                b"from ..exceptions import TypeTreeError\n\n"
                b"def get_typetree_node(class_id, version):\n"
                b"    raise TypeTreeError('This SDK requires an embedded type tree', None)\n")
    if name == "UnityPy/helpers/TypeTreeNode.py":
        # Use the library's own common field-name dictionary with the client
        # schema. No type information from a different Unity installation.
        source = data.replace(b"\r\n", b"\n")
        head, sep, rest = source.partition(b"COMMONSTRING_CACHE:")
        old, next_def, tail = rest.partition(b"def _get_blob_node_struct(")
        require(sep and next_def and b"def get_common_strings(" in old and b"TPKTYPETREE" in old,
                "UnityPy 字段名称表有变化")
        return (head + b"def get_common_strings(version=None):\n"
                b"    from ..enums.CommonString import CommonString\n"
                b"    return CommonString\n\n\n" + next_def + tail)
    if name == "UnityPy/export/__init__.py":
        # UnityPy imports the FMOD converter eagerly, even for a single texture.
        lines = data.splitlines(keepends=True)
        kept = [line for line in lines if line.strip() not in (b"AudioClipConverter,", b'"AudioClipConverter",')]
        require(len(lines) - len(kept) == 2, "UnityPy 音频入口有变化，请重新核对读图依赖")
        return b"".join(kept)
    if name == "UnityPy/export/Texture2DConverter.py":
        # The PC samples use BC7. Defer the separate mobile ASTC implementation.
        source = data.replace(b"\r\n", b"\n")
        require(source.count(b"\nimport astc_encoder\n") == 1, "UnityPy 贴图入口有变化")
        source = source.replace(b"\nimport astc_encoder\n", b"\n")
        source, count = re.subn(rb"^(def (?:compress_astc|astc|_get_astc_context)\([^\n]*:\n)",
                                rb"\1    import astc_encoder\n", source, flags=re.M)
        require(count == 3, "请重新核对 UnityPy 贴图格式")
        return source
    return data


def _members(item, raw):
    python = item.name == "CPython"
    license_found = False
    with zipfile.ZipFile(BytesIO(raw)) as archive:
        for info in archive.infolist():
            if info.is_dir():
                continue
            name = _path(info.filename)
            require(not stat.S_ISLNK(info.external_attr >> 16), "依赖归档不能包含链接")
            if python:
                if not _python_file(name):
                    continue
            else:
                require(not name.endswith((".pth", ".exe", ".pyc")) and ".data/" not in name, "不支持的 wheel 布局")
                if item.name in ("UnityPy", "Pillow") and name.endswith(".dist-info/RECORD"):
                    continue  # These two wheels are intentionally reduced.
                if item.name == "Pillow" and name.startswith("PIL/_avif."):
                    continue  # The preview accepts only PNG, JPEG and WebP.
                if item.name == "UnityPy" and (name.endswith((".pyd", ".tpk", ".dist-info/entry_points.txt"))
                        or name.startswith(("UnityPy/cli/", "UnityPy/tools/", "UnityPy/resources/"))
                        or name in {"UnityPy/__main__.py", "UnityPy/export/AudioClipConverter.py",
                                    "UnityPy/UnityPyBoost.pyi"}):
                    continue
            data = archive.read(info)
            if python and name in ("DLLs/tcl90.dll", "DLLs/tcl9tk90.dll"):
                lib = "tcl" if name == "DLLs/tcl90.dll" else "tk"
                with zipfile.ZipFile(BytesIO(data)) as embedded:
                    terms = embedded.read(lib + "_library/license.terms")
                    require(terms.strip(), f"{lib} 许可文件为空")
                    yield "licenses/" + lib + ".terms", terms
            if item.name == "UnityPy":
                data = adapt_unity(name, data)
            if name.rsplit("/", 1)[-1].upper().startswith("LICENSE") and data:
                license_found = True
            yield name if python else "Lib/site-packages/" + name, data
    require(license_found, f"{item.name} 许可文件缺失")


def contents(root, *, fetch=False):
    """Yield only authenticated input members, never local site-packages, games or settings."""
    from .component_terms import verify_document
    seen = set()
    for item in INPUTS:
        raw = _input(root, item, fetch)
        for name, data in _members(item, raw):
            key = name.casefold()
            require(key not in seen, f"便携依赖存在重名文件 {name}")
            seen.add(key)
            if name == "LICENSE.txt":
                verify_document("runtime/" + name, data)
            yield "runtime/" + name, data
    missing = [name for name in sorted(_REQUIRED) if name.casefold() not in seen]
    require(not missing, "便携依赖缺少 " + ", ".join(missing))
    yield "runtime/python314._pth", _PATHS
    yield "启动星枢 SDK.cmd", _LAUNCHER.replace("\n", "\r\n").encode("ascii")
    notes = ["# Windows x64 便携运行环境", "",
             "使用前请阅读 [Python 及所含微软组件条款](LICENSE.txt)、"
             "[Python 第三方声明](../tools/community_sdk/PYTHON_NOTICES.txt)、[Tcl](licenses/tcl.terms)、"
             "[Tk](licenses/tk.terms)、各库 dist-info 内的许可和[原生解码库声明]"
             "(../tools/community_sdk/THIRD_PARTY_NOTICES.txt)。",
             "CPython 使用独立 ._pth 搜索路径，省略 pip、ensurepip、IDLE、venv、文档和开发文件。"
             "Pillow 省略 AVIF 原生模块。UnityPy 只读取客户端内置的类型结构，使用库内字段名表，"
             "移除外部类型数据库、下载及导出工具、原生加速和音频导出，延迟加载 ASTC 编码库。"
             "两份裁剪后的库均省略原 wheel 文件清单。不含 FMOD、ASTC 编码库或游戏资源。", "",
             "This software is based in part on the work of the Independent JPEG Group.",
             "This software is based in part on the work of the FreeType Team (https://freetype.org/).", ""]
    for item in INPUTS:
        notes.append(f"- [{item.name} {item.version}]({item.url})  SHA-256 \x60{item.digest}\x60")
    yield "runtime/NOTICE.md", ("\n".join(notes) + "\n").encode("utf-8")


def check(fetch=False):
    from .component_terms import python_notices
    python_notices(Path(__file__).resolve().parents[2])
    total = sum(len(data) for _, data in contents(cache_dir(), fetch=fetch))
    print(f"已核对 Python 第三方声明及 {len(INPUTS)} 份依赖的摘要和许可文件存在性，展开约 {total / 1048576:.1f} MiB。"
          "未安装或打包，外发前仍需核对分发条件。")
