"""Editor integration and explicit SDK contents. No binaries from the local Python installation."""
from pathlib import Path
import tempfile
import zipfile
import xml.etree.ElementTree as ET
import os
import shutil

from .project import plain, require


def _same_contents(left, right):
    """Compare even a full offline distribution with bounded memory."""
    if left.stat().st_size != right.stat().st_size:
        return False
    with left.open("rb") as a, right.open("rb") as b:
        while chunk := a.read(1024 * 1024):
            if chunk != b.read(len(chunk)):
                return False
        return not b.read(1)


def publish(src, dest):
    """Preserve existing builds, including when two pack commands finish at once."""
    ancestor = dest.parent
    while not ancestor.exists() and not ancestor.is_symlink() and ancestor != ancestor.parent:
        ancestor = ancestor.parent
    if ancestor.exists() or ancestor.is_symlink():
        plain(ancestor)
    dest.parent.mkdir(parents=True, exist_ok=True)
    plain(dest.parent)
    if dest.exists() or dest.is_symlink():
        plain(dest)
        require(_same_contents(dest, src),
                f"已有不同产物 {dest}。请提升 version 或手动移走旧的本地测试包")
        return
    with tempfile.TemporaryDirectory(dir=dest.parent) as tmp:
        path = Path(tmp) / "publish.zip"
        shutil.copyfile(src, path)
        try:
            if os.name == "nt":
                path.rename(dest)  # On Windows rename never replaces an existing path.
            else:
                os.link(path, dest)
        except FileExistsError:
            plain(dest)
            require(_same_contents(dest, path),
                    f"另一个任务刚写入不同产物 {dest}，已保留原文件")
        except OSError as exc:
            raise ValueError(f"无法安全发布 {dest}。请检查目录权限、剩余空间和文件系统支持，或使用本地磁盘。{exc}") from exc


def kit_files():
    # Explicit list: never forward checkout contents, private references or local test projects.
    runtime = "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/"
    files = ["LICENSE", "docs/community-sdk.md", "tools/xingshu_sdk.py", "tools/test_community_sdk.py",
             "tools/test_sdk_deploy.py", "tools/test_sdk_console.py", "tools/test_sdk_replay.py",
             "tools/test_sdk_devtools.py", "tools/community_sdk/examples/replay.json",
             "tools/test_sdk_environment.py", "tools/test_sdk_visual_code.py", "tools/test_sdk_visual_editor.py",
             "tools/test_sdk_visual_project.py", "tools/test_sdk_preflight.py", "tools/test_sdk_hud.py",
             "tools/test_sdk_scenes.py", "tools/test_sdk_game_art.py", "tools/test_sdk_portable.py",
             "tools/test_sdk_dotnet_runtime.py", "tools/test_sdk_game_references.py", "tools/test_sdk_ui_contracts.py",
             "tools/test_sdk_unity_references.py", "tools/test_sdk_unity_resolution.py",
             "tools/test_sdk_unity_metadata.py", "tools/test_sdk_component_terms.py"]
    files += ["tools/community_sdk/" + f for f in (
        "REFERENCES.md", "THIRD_PARTY_NOTICES.txt", "PYTHON_NOTICES.txt",
        "project.py", "workspace.py", "release.py", "studio.py", "devtools.py", "deploy.py", "console.py",
        "environment.py", "component_terms.py", "visual_project.py", "visual_store.py", "visual_code.py",
        "visual_editor.py", "designer.py", "scene_controls.py",
        "preflight.py", "hud_preview.py", "scene_layout.py", "scene_assets.py", "game_art.py", "game_catalog.py", "game_references.py",
        "portable.py", "portable_lock.py", "dotnet_runtime.py", "replay.py", "Plugin.cs", "PluginBase.cs.in",
        "Smoke.cs", "ContractStubs.cs", "Inspect.cs", "ui_contracts.py", "unity_resolution.py",
        "managed_signatures.py", "unity_metadata.py")]
    from .ui_contracts import MODULES, _HANDWRITTEN
    files += ["tools/community_sdk/contracts/" + name + ".cs" for name in (*MODULES, *_HANDWRITTEN)]
    files += ["tools/community_sdk/examples/" + name + ".cs" for name in
              ("assets", "events", "legacy", "migration", "settings")]
    files += [runtime + "Engine/" + f for f in (
        "IXingShuPlugin.cs", "XingShuPluginMetadata.cs", "XingShuPluginHotUpdaterCore.cs", "PluginInstallTransaction.cs", "XingShuZipReader.cs")]
    files.append(runtime + "UI/XingShuCenterPluginHost.cs")
    return sorted(files)


def _check_edition(members, include_runtime, include_dotnet):
    """Check the actual member list before publishing. Never promote or downgrade a kit."""
    from . import component_terms, dotnet_runtime
    require(not include_dotnet or include_runtime, "离线开发包不能缺少运行环境")
    names, folded = set(), set()
    for path in members:
        require(path.startswith("XingShu-SDK/") and "\\" not in path, f"SDK 文件目录不符 {path}")
        name = path.removeprefix("XingShu-SDK/")
        key = name.casefold()
        require(key not in folded, f"SDK 包内文件重名 {name}")
        names.add(name)
        folded.add(key)
    require(component_terms.PYTHON_NOTICES in names, "缺少 Python 第三方声明")
    for selected, folder, required in (
        (include_runtime, "runtime/", {"启动星枢 SDK.cmd", component_terms.NOTICE, "runtime/python.exe",
                                      "runtime/NOTICE.md", "runtime/LICENSE.txt"}),
        (include_dotnet, "dotnet/", {"DOTNET.md", "dotnet/dotnet.exe",
                                    *("dotnet/" + s for s in dotnet_runtime.NOTICES)}),
    ):
        if selected:
            missing = sorted(required - names)
            require(not missing, "所选 SDK 包型缺少 " + ", ".join(missing))
        else:
            require(folded.isdisjoint(n.casefold() for n in required) and not any(n.startswith(folder) for n in folded),
                    f"所选 SDK 包型不应包含 {folder} 或对应的启动与许可文件")


def bundle(root, target, *, include_runtime=False, include_dotnet=False):
    from . import component_terms
    require(not include_dotnet or include_runtime, "离线开发包需要同时提供编辑器运行环境")
    require(target.suffix.lower() == ".zip", "工具包输出应为 ZIP")
    with tempfile.TemporaryDirectory() as work:
        artifact = Path(work) / "kit.zip"
        with zipfile.ZipFile(artifact, "x") as z:
            for name in kit_files():
                f = root / name
                require(f.resolve().is_relative_to(root.resolve()) and f.is_file(), f"缺少 SDK 源文件 {name}")
                plain(f)
                data = component_terms.python_notices(root) if name == component_terms.PYTHON_NOTICES else f.read_bytes()
                z.writestr(zipfile.ZipInfo("XingShu-SDK/" + name), data, compress_type=zipfile.ZIP_DEFLATED)
            if include_runtime:
                from . import portable
                z.writestr(zipfile.ZipInfo("XingShu-SDK/" + component_terms.NOTICE),
                           component_terms.notice(include_dotnet))
                for name, data in portable.contents(portable.cache_dir()):
                    z.writestr(zipfile.ZipInfo("XingShu-SDK/" + name), data,
                               compress_type=zipfile.ZIP_DEFLATED, compresslevel=1)
            if include_dotnet:
                from . import dotnet_runtime
                for name, data in dotnet_runtime.contents(portable.cache_dir()):
                    z.writestr(zipfile.ZipInfo("XingShu-SDK/" + name), data,
                               compress_type=zipfile.ZIP_DEFLATED, compresslevel=1)
            z.writestr(zipfile.ZipInfo("XingShu-SDK/README.md"), kit_intro(include_runtime, include_dotnet))
            _check_edition(z.namelist(), include_runtime, include_dotnet)
        publish(artifact, target)
    edition = "Windows x64 离线开发包" if include_dotnet else "Windows x64 便携包" if include_runtime else "源码包"
    print(f"已生成 SDK {edition} {target}")


def kit_intro(include_runtime, include_dotnet=False):
    python = "runtime\\python.exe" if include_runtime else "python"
    extra_terms = ("完整版还需阅读 [.NET 许可](dotnet/LICENSE.txt)及[随附声明](dotnet/ThirdPartyNotices.txt)。"
                   if include_dotnet else "")
    first = ("Windows x64 请完整解压。启动前可离线阅读[组件使用条款](COMPONENT-TERMS.txt)、"
             "[Python 与所含微软组件条款](runtime/LICENSE.txt)、"
             "[Python 第三方声明](tools/community_sdk/PYTHON_NOTICES.txt)"
             f"和[运行环境说明](runtime/NOTICE.md)。{extra_terms}"
             "双击「启动星枢 SDK.cmd」，首次使用请阅读并选择「同意并继续」或退出。"
             "同一用户和相同条款只需确认一次，之后可在窗口右上角「组件许可」查阅。"
             "已包含 Python、Tk、Pillow 和 UnityPy。"
             "无需联网安装组件。游戏目录可留空，场景预览会自动查找本机游戏。\n\n"
             if include_runtime else
             "源码包需带 Tk 的 Python 3.10+。运行 `python tools/xingshu_sdk.py studio` 打开开发者窗口。"
             "预览本机游戏素材另需 Pillow 与 UnityPy。\n\n")
    build = ("内含 Windows x64 .NET SDK。"
             "在「部署与调试」选择「离线编译」检查代码，再用「离线试跑」测试可信项目。无需安装系统工具或配置 PATH。"
             "发行时自动查找本机游戏。匹配后可使用内置设置页和常用手写接口。请在开发环境核对覆盖范围。\n\n"
             if include_dotnet else "编译或运行插件还需 .NET SDK 8+，也可使用完整的 Windows x64 离线开发包。\n\n")
    return ("# 星枢社区开发工具\n\nCopyright (c) 2026 Breezecaresses. All rights reserved.\n\n"
            "[上游项目](https://github.com/Breezecaresses/AstralParty-XingShu) · [项目许可](LICENSE)"
            " · [引用来源与分发条件](tools/community_sdk/REFERENCES.md)\n\n" + first + build +
            "项目目录留空时，点「体验场景预览」即可试用示例。点「用示例新建」可按示例功能创建项目。\n\n"
            "使用「新建项目」设计界面和规则，"
            "在「场景预览」试用开关与名牌收纳，在「开发环境」检查依赖。"
            "正式编译请打开「发行打包」，验证后点击「生成发行 ZIP」。\n\n"
            "首次使用可将「发行引用」留空。只运行可信源码。工具包不附带游戏素材、游戏 DLL 或 Unity 原版 DLL。"
            "请勿把游戏目录、编辑器引用缓存或 dotnet/ 中的同名程序集复制进插件。\n\n"
            f"运行 `{python} tools/xingshu_sdk.py new BoardNote --template hud` 创建局内提示示例。"
            f"用 `{python} tools/xingshu_sdk.py preflight BoardNote --review` 做只读的发布前检查。\n\n"
            "见 [快速入门](docs/community-sdk.md)。工坊只提交 pack 生成的插件包。\n")


def editor_project(project, framework, base_file, references, *, real):
    """Give IDEs real symbols, without coupling release builds to MSBuild or NuGet."""
    path = project / "XingShu.Plugin.csproj"
    marker = "<!-- Generated by xingshu_sdk.py ide -->"
    if path.exists() or path.is_symlink():
        plain(path)
        require(path.read_text(encoding="utf-8").startswith(marker), f"已有手写工程 {path}，已保留")
    cache = project / "obj" / "XingShuSdk"
    for folder in (cache.parent, cache):
        folder.mkdir(exist_ok=True)
        plain(folder)
    pref = "obj/XingShuSdk/"
    contents = [(base_file, cache / base_file.name)]
    if not real:
        contents.append((references[0], cache / references[0].name))
    for src, dst in contents:
        if dst.exists() or dst.is_symlink():
            plain(dst)
        with tempfile.TemporaryDirectory(dir=cache) as tmp:
            new = Path(tmp) / src.name
            shutil.copyfile(src, new)
            new.replace(dst)

    root = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    group = ET.SubElement(root, "PropertyGroup")
    properties = dict(TargetFramework=framework, EnableDefaultItems="false", IsPackable="false",
                      LangVersion="11", NuGetAudit="false", GenerateAssemblyInfo="false",
                      GenerateTargetFrameworkAttribute="false", AssemblyName="EditorOnly")
    if real:
        properties.update(DisableImplicitFrameworkReferences="true", NoStdLib="true")
    else:
        properties.update(DefineConstants="XINGSHU_SIMULATOR")
    for key, value in properties.items():
        ET.SubElement(group, key).text = value
    items = ET.SubElement(root, "ItemGroup")
    for include in ("*.cs", "src/**/*.cs", pref + base_file.name):
        ET.SubElement(items, "Compile", Include=include)
    for dll in references:
        ref = ET.SubElement(items, "Reference", Include=dll.stem)
        ET.SubElement(ref, "HintPath").text = str(dll) if real else pref + dll.name
        ET.SubElement(ref, "Private").text = "false"
    ET.indent(root, space="  ")
    with tempfile.TemporaryDirectory(dir=cache) as tmp:
        new = Path(tmp) / path.name
        new.write_text(marker + "\n" + ET.tostring(root, encoding="unicode") + "\n", encoding="utf-8")
        new.replace(path)
    print(f"可打开 {path} 获取代码提示。编辑器构建仅供检查，发行请用 pack。")
