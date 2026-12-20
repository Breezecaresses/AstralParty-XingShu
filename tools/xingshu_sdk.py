#!/usr/bin/env python3
"""Local plugin tools. Only an explicit deploy --apply can change a game installation."""
import argparse
import json
import os
import re
import shutil
import string
import subprocess
import sys
import tempfile
import zipfile
import zlib
from pathlib import Path

from community_sdk.project import (
    assembly, inputs, inspect_package, manifest, plain, require, sha, write_package,
)
from community_sdk.workspace import bundle, editor_project, publish
from community_sdk.release import VERSION, TEMPLATES, dev_snapshot, preflight, display, release_candidate, release_path
from community_sdk import devtools, environment

TOOLS = Path(__file__).resolve().parent
SDK = TOOLS / "community_sdk"
RUNTIME = TOOLS.parent / "XingShu-Dev/src/XingShu.Runtime/XingShuRuntime"
ENGINE = RUNTIME / "Engine"
REFERENCE_NAMES = ("mscorlib", "XingShu.Runtime", "System", "System.Core", "UnityEngine.CoreModule",
                   "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.TextRenderingModule",
                   "UnityEngine.InputLegacyModule", "AstralParty.Runtime", "netstandard",
                   "UnityEngine.ImageConversionModule", "UnityEngine.JSONSerializeModule",
                   "UnityEngine.IMGUIModule", "UnityEngine.AnimationModule", "UnityEngine.AssetBundleModule",
                   "UnityEngine.AudioModule", "UnityEngine.ParticleSystemModule", "UnityEngine.VideoModule",
                   "UnityEngine.UnityWebRequestModule", "UnityEngine.DirectorModule", "UnityEngine.PhysicsModule",
                   "UniTask", "Google.Protobuf.Runtime", "DOTween", "Cinemachine")


class SdkProblem(ValueError):
    """Keep local details off the shared diagnostic channel."""

    def __init__(self, code, hint, detail):
        super().__init__(detail)
        self.code = code
        self.hint = hint


def new_project(path, pid, *, show_commands=True, template="reminder"):
    require(not path.exists() and not path.is_symlink(), f"{path} 已存在，换个项目目录以免覆盖")
    data = {"id": pid, "name": "地图提醒", "version": "1.0.0", "author": "Community",
            "description": "用快捷按钮控制等待房间的地图提醒。", "category": "扩展插件",
            "apiVersion": 1, "platforms": ["windows"]}
    code = SDK / "Plugin.cs" if template == "reminder" else SDK / "examples" / (template + ".cs")
    require(code.is_file(), f"缺少示例 {template}，请重新解压 SDK")
    if template != "reminder":
        data.update(name=TEMPLATES[template], description="星枢社区示例 · " + TEMPLATES[template])
    raw = json.dumps(data, ensure_ascii=False, indent=2) + "\n"
    manifest(raw.encode())
    path.mkdir(parents=True)
    (path / "plugin.json").write_text(raw, encoding="utf-8")
    shutil.copyfile(code, path / "Plugin.cs")
    if template == "assets":
        (path / "assets").mkdir()
        (path / "assets/提示.txt").write_text("欢迎使用自定义提示", encoding="utf-8")
    (path / ".gitignore").write_text(
        "/dist/\n/references/\n/bin/\n/obj/\n/XingShu.Plugin.csproj\n"
        "/fixtures/\n*.rep\nxingshu-analysis-*.json\n", encoding="utf-8")
    extra = ""
    if template == "events":
        extra = ("在开发者窗口打开「回放模拟器」，点击「选择示例」和「预览事件」。"
                 "在「预期日志」填入「回合 2」（不含引号），再点「用回放运行插件」。"
                 "模板收到第 2 轮回调并输出对应日志后，窗口会显示「已匹配预期插件日志」。\n\n")
    elif template == "settings":
        extra = ("设置页面使用 Unity UI。test 能离线验证注册，完整界面发行前请将与核心匹配的引用放入项目 references/，"
                 "包含 UnityEngine.UI、CoreModule、UIModule、TextRenderingModule 和宿主所需引用。"
                 "先用 doctor 检查，再运行 ide、dev 和 pack。\n\n")
    (path / "README.md").write_text(
        "# 我的星枢插件\n\n在 plugin.json 填写名称、署名、版本和目标平台。"
        "修改 Plugin.cs，其他 C# 文件放在 src/，资源放在 assets/。\n\n"
        + extra + "从本目录执行以下命令。路径移动后请相应调整。\n\n"
        + "\x60\x60\x60sh\n" + commands(path) + "\n\x60\x60\x60\n\n"
        "用 studio 打开开发者窗口。deploy 默认只预览，追加 --apply 才写入指定游戏。"
        "test 和 replay --run 会执行项目代码，只测试可信源码。原始回放和战报放在 fixtures/ 或工程外，"
        "请勿放进会随插件发布的 assets/。切勿将 references/ 中的游戏与宿主文件随插件发布。\n",
        encoding="utf-8")
    if show_commands:
        if extra:
            print(extra.strip())
        print(f"已创建 {path}。编辑 plugin.json 和 Plugin.cs，然后执行\n{commands(path, False)}")


def commands(path, inside=True):
    try:
        cmd = os.path.relpath(__file__, path if inside else Path.cwd())
    except ValueError:  # Windows drive boundary
        cmd = str(Path(__file__).resolve())
    project = "." if inside else str(path)
    terminal = "\n".join(f'python "{cmd}" {action} "{project}"'
                         for action in ("check", "doctor", "ide", "test", "dev", "pack", "preflight"))
    return f'# 开发者窗口\npython "{cmd}" studio "{project}"\n\n# 命令行操作，按需选择\n{terminal}'


def reference_pack(sdk, major):
    packs = sdk.parents[1] / "packs/Microsoft.NETCore.App.Ref"
    stable = (p for p in packs.glob(f"{major}.0.*") if re.fullmatch(r"\d+\.\d+\.\d+", p.name)
              and (p / "ref" / f"net{major}.0" / "System.Runtime.dll").is_file())
    return max(stable, key=lambda p: int(p.name.split(".")[-1]), default=None)


def select_sdk():
    """Respect PATH order, skipping runtime-only hosts, broken SDKs and previews."""
    tried = set()
    for entry in environment.sdk_roots():
        if not entry:
            continue
        binary = Path(entry.strip('"')) / ("dotnet.exe" if os.name == "nt" else "dotnet")
        if not binary.is_absolute() or binary in tried or not binary.is_file():
            continue
        tried.add(binary)
        try:
            output = subprocess.check_output([str(binary), "--list-sdks"], text=True,
                                             stderr=subprocess.DEVNULL, timeout=15)
        except (OSError, UnicodeError, subprocess.SubprocessError):
            continue
        choices = []
        for line in output.splitlines():
            match = re.fullmatch(r"((\d+)\.\d+\.\d+) \[(.+)\]", line.strip())
            if not match or int(match[2]) < 8:
                continue
            path = Path(match[3]) / match[1]
            if (path / "Roslyn/bincore/csc.dll").is_file() and reference_pack(path, match[2]):
                choices.append((tuple(map(int, match[1].split("."))), path))
        if choices:
            version, sdk = max(choices, key=lambda x: x[0])
            return str(binary), version, sdk
    message = "需要带有 Roslyn 和引用包的 .NET SDK 8 或更高正式版。请检查 dotnet --list-sdks，便携安装可将 DOTNET_ROOT 指向含 dotnet 的目录。"
    raise SdkProblem("sdk_unavailable", message, message)


def simulate_layout(folder, m, dll, resources):
    plugins = folder / "plugins"
    target = plugins / m["id"]
    target.mkdir(parents=True)
    shutil.copyfile(dll, target / dll.name)
    info = dict(m, assembly=assembly(m), file=dll.name, sha256=sha(dll.read_bytes()))
    (target / "plugin.json").write_text(json.dumps(info, ensure_ascii=False), encoding="utf-8")
    for rel, data in resources.items():
        dest = target / rel
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_bytes(data)
    return plugins


class Compiler:
    """Invoke the SDK's own Roslyn with explicit references, no project targets or restore."""

    def __init__(self):
        self.quiet = False
        self.dotnet, version, self.sdk = select_sdk()
        self.major = version[0]
        self.roslyn = self.sdk / "Roslyn/bincore/csc.dll"
        require(self.roslyn.is_file(), f"缺少编译器 {self.roslyn}")
        pack = reference_pack(self.sdk, self.major)
        require(pack, f"缺少可用的 .NET {self.major} 正式引用包")
        self.framework = f"net{self.major}.0"
        self.ref = pack / "ref" / self.framework

    def run(self, folder, *args, timeout=90):
        result = subprocess.run([self.dotnet, *map(str, args)], cwd=folder, timeout=timeout,
                                env=dict(os.environ, DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1"),
                                capture_output=self.quiet)
        if result.returncode:
            step = ("compile" if args[0] == self.roslyn else "simulation" if Path(args[0]).name == "Smoke.dll"
                    else "references" if args[1] == "refs" else "verification")
            hint = {"compile": "发行编译未通过，请在本机核对编译错误及引用模块。",
                    "simulation": "插件模拟失败，请检查回调与预期日志。",
                    "references": "宿主引用未通过检查，请核对 DLL 身份和 API 版本。",
                    "verification": "程序集或临时试装未通过，请核对插件入口和包结构。"}[step]
            detail = ""
            if self.quiet:
                detail = (result.stdout + result.stderr)[-8192:].decode("utf-8", "replace")
            raise SdkProblem(step, hint, detail + "\n" + hint if detail else f"{Path(args[0]).name} 未通过，请检查上面的错误信息")

    def build(self, folder, name, files, *, references=None, extra=(), exe=False, ref_only=False, simulated=False):
        dll = folder / (name + ".dll")
        refs = references if references is not None else sorted(self.ref.glob("*.dll"))
        args = ["-nologo", "-nostdlib+", "-deterministic+", "-optimize+", "-utf8output",
                "-langversion:11", "-target:" + ("exe" if exe else "library"), f'-out:"{dll}"']
        if ref_only:
            args.append("-refonly")
        if simulated:
            args.append("-define:XINGSHU_SIMULATOR")
        for path in [dll, *refs, *extra, *files]:
            require(not any(c in str(path) for c in '"\r\n'), f"编译路径含无效字符 {path}")
        args.extend(f'-reference:"{p}"' for p in [*refs, *extra])
        args.extend(f'"{p}"' for p in files)
        # Response files keep long Windows paths inside the command line limit.
        rsp = folder / "compile.rsp"
        rsp.write_text("\n".join(args), encoding="utf-8-sig")
        self.run(folder, self.roslyn, "-noconfig", "@" + str(rsp))
        if exe:
            opts = {"tfm": self.framework, "framework": {"name": "Microsoft.NETCore.App",
                                                       "version": f"{self.major}.0.0"}}
            dll.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": opts}))
        return dll

    def inspector(self, folder):
        files = [ENGINE / f for f in ("XingShuPluginMetadata.cs", "XingShuPluginHotUpdaterCore.cs",
                                      "PluginInstallTransaction.cs", "XingShuZipReader.cs")]
        return self.build(folder, "Inspect", [*files, SDK / "Inspect.cs"], exe=True)


def framework_library():
    if sys.platform == "win32" and os.environ.get("WINDIR"):
        for arch in ("Framework64", "Framework"):
            path = Path(os.environ["WINDIR"]) / "Microsoft.NET" / arch / "v4.0.30319/mscorlib.dll"
            if path.is_file():
                return path
    return None


def references(project, location):
    explicit = environment.reference_root(project, location)
    directory = Path(explicit).expanduser().resolve() if explicit else project / "references"
    if not explicit and not directory.exists():
        return []
    refs = [directory / (name + ".dll") for name in REFERENCE_NAMES]
    missing = [p.name for p in refs[:2] if not p.is_file()]
    if missing:
        origin = environment.reference_source(project, location)
        hint = (f"缺少 {', '.join(missing)}。当前引用来源为{origin}。"
                "请按优先级核对 --refs、XINGSHU_SDK_REFS、项目 references/ 和本机偏好。")
        if origin == "本机偏好":
            hint += "可用 env --save --refs 新目录 更新，或用 env --reset 清除偏好。"
        raise SdkProblem("missing_references", hint, f"{directory} {hint}暂时没有引用可先运行 test")
    return [p for p in refs if p.is_file()]


def plugin_sources(folder, m, sources):
    template = string.Template((SDK / "PluginBase.cs.in").read_text(encoding="utf-8"))
    src = template.substitute({k: json.dumps(v, ensure_ascii=False) for k, v in m.items()})
    generated = folder / "PluginBase.g.cs"
    generated.write_text(src, encoding="utf-8")
    return [generated, *sources]


def contract_files(folder):
    text = (RUNTIME / "UI/XingShuCenterPluginHost.cs").read_text(encoding="utf-8-sig")
    match = re.search(r"public interface IXingShuExternalPage\b.*?^\s{4}\}", text, re.S | re.M)
    require(match, "找不到 IXingShuExternalPage 定义，请检查运行时源码是否与 SDK 同版")
    page = folder / "Page.cs"
    page.write_text("using UnityEngine;\nnamespace XingShuRuntime.UI {\n" + match[0] + "\n}", encoding="utf-8")
    return [ENGINE / "IXingShuPlugin.cs", page]


def basic_references(compiler, folder):
    core = framework_library()
    require(core, "未找到 Windows .NET Framework 4，请用 --refs 指定真实游戏引用")
    # Resolve non-SDK types only while compiling the reference contract. Never pass
    # these placeholders to the plugin compiler or ship them with an artifact.
    placeholders = compiler.build(folder, "Sdk.Placeholders", [SDK / "ContractStubs.cs"],
                                  references=[core], ref_only=True)
    contract = compiler.build(folder, "XingShu.Runtime", contract_files(folder),
                              references=[core, placeholders], ref_only=True)
    if not compiler.quiet:
        print("使用基础模式。需要 Unity、游戏类型或完整 UI 时请用 --refs 指定真实引用。", flush=True)
    return [core, contract]


def mock_host(compiler, folder):
    return compiler.build(folder, "XingShu.Runtime", [*contract_files(folder), SDK / "ContractStubs.cs"])


def smoke(compiler, folder, m, files, *, host=None, resources=None, replay=None, platforms=("desktop", "mobile")):
    # Compile plugin and host separately so an inaccessible member fails at compile time.
    host = host or mock_host(compiler, folder)
    runner = compiler.build(folder, "Smoke", [SDK / "Smoke.cs"], extra=[host], exe=True)
    dll = compiler.build(folder, assembly(m), files, extra=[host], simulated=True)
    print("即将执行可信项目代码。仅验证模拟回调，不提供沙箱、Unity 渲染或地图事件。发行兼容性请用 check --compile。", flush=True)
    results = []
    failed = False
    for platform in platforms:
        try:
            work = folder / platform
            plugins = simulate_layout(work, m, dll, resources or {})
            extra = []
            if replay is not None:
                # Never pass the recording, its path or player identities to the simulator.
                path = work / "callbacks.json"
                path.write_text(json.dumps(replay, ensure_ascii=False), encoding="utf-8")
                extra.append(path)
            compiler.run(work, runner, plugins / m["id"] / dll.name, m["id"], m["version"], plugins, platform,
                         *extra, timeout=90 if replay is not None else 30)
        except (OSError, ValueError, subprocess.SubprocessError) as error:
            failed = True
            results.append(f"[{platform}] 失败 · {error}")
        else:
            results.append(f"[{platform}] 通过")
    if failed:
        raise SdkProblem("simulation_failed", "请逐个平台核对插件模拟结果。", "\n".join(results))


def verify(compiler, folder, inspector, archive, *, stage=False):
    m, data = inspect_package(archive)
    inspected = folder / "checked.bin"
    inspected.write_bytes(data)
    digest = sha(archive.read_bytes())
    args = [inspector, "stage" if stage else "inspect", inspected, m["assembly"]]
    if stage:
        args.extend([archive, folder / "stage", m["id"], m["name"], m["version"], digest])
    compiler.run(folder, *args)
    if not compiler.quiet:
        print(f"已核对 {m['id']}  {m['version']}  ·  ZIP SHA-256 {digest}" + (" · 临时试装通过" if stage else ""))


def build_zip(compiler, folder, project, m, files, resources, location, *, release=None):
    refs = references(project, location)
    inspector = compiler.inspector(folder)
    if refs:
        compiler.run(folder, inspector, "refs", refs[1], refs[0])
    else:
        refs = basic_references(compiler, folder)
    try:
        dll = compiler.build(folder, assembly(m), files, references=refs)
    except SdkProblem as exc:
        if not any(p.name == "UnityEngine.UI.dll" for p in refs) and any(
                b"XingShuCenterPluginHost" in p.read_bytes() for p in files):
            hint = ("设置页需要 Unity UI 引用。请将匹配的引用放入项目 references/ 或用 --refs 指定目录，"
                    "再运行 doctor 检查 UI 编译。没有引用时仍可用 test 验证离线回调。")
            raise SdkProblem("ui_references", hint, hint) from exc
        raise
    artifact = folder / "plugin.zip"
    write_package(artifact, m, dll.read_bytes(), resources)
    if release is not None:
        artifact = release_candidate(artifact, release)
    verify(compiler, folder, inspector, artifact, stage=True)
    return artifact


def pack(compiler, folder, project, m, files, resources, location, *, demo=False):
    final = release_path(project, m)
    if demo:
        # Leave dist/<id>-1.0.0.zip free for the author's first real build.
        final.parent.mkdir(exist_ok=True)
        plain(final.parent)
        final = final.parent / "demo" / final.name
    artifact = build_zip(compiler, folder, project, m, files, resources, location, release=final)
    publish(artifact, final)
    if artifact != folder / "plugin.zip":
        print("压缩结果不同，逐文件核对一致。已验证并保留原发行包。")
    if not demo and (m["id"] == "com.example.hello" or m["author"].casefold() == "community"):
        print("仍在使用示例身份。请修改插件 ID 和署名后再投稿。")
    print(("示例包保存在" if demo else "发行包保存在") + f"\n{final}")


def demo(project, location):
    require(not project.exists() and not project.is_symlink(),
            f"{project} 已存在，未改动或运行其中的代码。请换一个新目录，或对可信项目使用 test")
    compiler = Compiler()
    refs = references(project, location)
    if refs:
        with tempfile.TemporaryDirectory() as tmp:
            compiler.run(Path(tmp), compiler.inspector(Path(tmp)), "refs", refs[1], refs[0])
    print("正在创建并执行 SDK 自带的地图提醒示例。不会启动游戏或安装插件。", flush=True)
    new_project(project, "com.example.hello", show_commands=False)
    m, _, _ = inputs(project)
    # Compile only our bundled template. Never pick up other code from the destination.
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        files = plugin_sources(folder, m, [SDK / "Plugin.cs"])
        host = mock_host(compiler, folder)
        editor_project(project, compiler.framework, files[0], refs or [host], real=bool(refs))
        smoke(compiler, folder, m, files, host=host)
        if refs or framework_library():
            release = folder / "release"
            release.mkdir()
            pack(compiler, release, project, m, files, {}, location, demo=True)
        else:
            print("本机没有 Windows .NET Framework 4，已完成离线自测。打包时请用 --refs 指定真实引用。")
    print(f"下一步，编辑 {project / 'Plugin.cs'} 里的提醒文字，再用 test 试跑。")


def doctor(project, location, as_json):
    refs = references(project, location)
    compiler = Compiler()
    compiler.quiet = as_json
    source = environment.reference_source(project, location)
    result = {"sdk": VERSION, "api": 1, "python": sys.version.split()[0], "dotnet": compiler.sdk.name,
              "referenceSource": source, "references": [p.name for p in refs],
               "ignoredCount": 0, "basicCompile": "untested", "uiCompile": "untested", "moduleCompile": "untested",
               "game": "untested"}
    for f in (ENGINE / "IXingShuPlugin.cs", RUNTIME / "UI/XingShuCenterPluginHost.cs", SDK / "PluginBase.cs.in"):
        require(f.is_file(), f"缺少 {f.name}，请重新解压 SDK")
    if not as_json:
        print(f"星枢 SDK {VERSION} · Python {result['python']} · .NET SDK {compiler.sdk.name}")
        print("编译器", compiler.roslyn)
        print("项目", project)
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        if refs:
            other = sorted(p.name for p in refs[0].parent.iterdir() if p.suffix.lower() == ".dll" and p not in refs)
            result["ignoredCount"] = len(other)
            if not as_json:
                print("引用来源", source, refs[0].parent)
                print("使用", ", ".join(result["references"]))
                if other:
                    print("忽略的引用", ", ".join(other))
            compiler.run(folder, compiler.inspector(folder), "refs", refs[1], refs[0])
            actual = refs
        elif framework_library():
            actual = basic_references(compiler, folder)
        else:
            actual = []
        if actual:
            m = dict(id="org.example.probe", name="Probe", author="SDK", version="1.0.0",
                     category="Tests", description="Compile check")
            files = plugin_sources(folder, m, [SDK / "Plugin.cs"])
            compiler.build(folder, "Probe", files, references=actual)
            result["basicCompile"] = "pass"
            if refs:
                # Exercise dependent type signatures, not just filenames. Never run the probes.
                names = {p.stem for p in refs}
                probes = []
                if {"System.Core", "System"} <= names:
                    probes.append("new System.Collections.Generic.HashSet<string>().Add(string.Empty);")
                if {"UnityEngine.UnityWebRequestModule", "UnityEngine.CoreModule", "System"} <= names:
                    probes.append("UnityEngine.Networking.UnityWebRequest.Get(string.Empty);")
                if probes:
                    source_file = folder / "Modules.cs"
                    source_file.write_text("class Modules { static void Probe() { " + " ".join(probes) + " } }",
                                           encoding="utf-8")
                    try:
                        compiler.build(folder, "Modules", [source_file], references=actual)
                    except SdkProblem as exc:
                        hint = ("引用组合未通过编译。请确认 System.dll、System.Core.dll 和 Unity 模块来自匹配的引用集，"
                                "不要混用不同来源的同名程序集。")
                        raise SdkProblem("incompatible_modules", hint, hint) from exc
                    result["moduleCompile"] = "pass"
            if any(p.name == "UnityEngine.UI.dll" for p in refs):
                compiler.build(folder, "UiProbe", [files[0], SDK / "examples/settings.cs"], references=actual)
                result["uiCompile"] = "pass"
    if as_json:
        print(json.dumps(result, ensure_ascii=False))
    else:
        print("基础插件编译通过" if actual else "可离线自测。正式打包需要 --refs 或 Windows .NET Framework 4。")
        if result["moduleCompile"] == "pass":
            print("可用模块的引用组合通过编译检查。")
        print("UI 示例编译通过" if result["uiCompile"] == "pass" else "UI 编译未验证，需要 Unity UI 和配套模块。")
        print("未启动游戏。")


def replay_project(args):
    events = devtools.read_replay(args)
    if args.run is None:
        return
    project = args.run.absolute()
    m, sources, resources = inputs(project)
    platforms = ("desktop", "mobile") if args.platform == "both" else (args.platform or "desktop",)
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        smoke(Compiler(), folder, m, plugin_sources(folder, m, sources), resources=resources, platforms=platforms,
              replay={"events": events, "trace": args.events, "expectedLog": args.expect_log})


def prepare_deployment(project, game, *, restore=False, apply=False, refs=None, quiet=False, confirm=None):
    from community_sdk.deploy import deploy, read_restore_id

    def install(m, package):
        options = {"restore": True} if restore else {}
        if apply and confirm is not None:
            plan = deploy(game, project, m, package, apply=False, **options)
            if plan["blocked"] or plan["action"] == "unchanged" or not confirm(plan):
                return plan
            options["expected"] = plan["plan"]
        return deploy(game, project, m, package, apply=apply, **options)

    if restore:
        require(not refs, "恢复无需编译，请移除 --refs")
        return install({"id": read_restore_id(project)}, None)
    m, sources, resources = inputs(project)
    require("windows" in m["platforms"], "请仅向 Windows 游戏部署支持 windows 的插件")
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        compiler = Compiler()
        compiler.quiet = quiet
        package = build_zip(compiler, folder, project, m, plugin_sources(folder, m, sources), resources, refs)
        return install(m, package)


def deploy_project(args):
    result = prepare_deployment(args.project.absolute(), args.game.absolute(), restore=args.restore,
                                apply=args.apply, refs=args.refs, quiet=args.json)
    if args.json:
        print(json.dumps(result, ensure_ascii=False))
    else:
        print(devtools.describe_deployment(result))
    if args.apply and result.get("blocked"):
        raise SystemExit(2)


def main(argv=None):
    parser = argparse.ArgumentParser(description="星枢社区插件 SDK · 独立编译、本地自测与打包")
    parser.add_argument("--version", action="version", version=f"星枢社区 SDK {VERSION} · 引擎 2.1 / API 1")
    cmds = parser.add_subparsers(dest="action", required=True)
    devtools.add_commands(cmds)
    environment.add_commands(cmds)
    design = cmds.add_parser("design", allow_abbrev=False, help="检查可视化设计与源码，不编译或运行插件")
    design.add_argument("project", type=Path)
    mode = design.add_mutually_exclusive_group()
    mode.add_argument("--print", dest="preview", action="store_true", help="只预览生成的 Plugin.cs")
    mode.add_argument("--write", action="store_true", help="从 design.json 更新设计器生成的源码")
    cmds.add_parser("examples", help="列出可用模板")
    trial = cmds.add_parser("demo", help="在新目录创建、试跑并尝试打包 SDK 自带示例")
    trial.add_argument("project", type=Path, nargs="?", default=Path("HelloParty"))
    trial.add_argument("--refs", type=Path, help="可选的真实引用目录")
    new = cmds.add_parser("new", help="创建独立插件项目")
    kit = cmds.add_parser("bundle", help="导出可独立使用的 SDK 源码包")
    kit.add_argument("output", type=Path, nargs="?", default=Path("dist/XingShu-SDK.zip"))
    new.add_argument("project", type=Path)
    new.add_argument("--id", default="com.example.hello", help="长期稳定的唯一 ID")
    new.add_argument("--template", default="reminder", choices=(*TEMPLATES, "visual"))
    for action, help_text in (("doctor", "用最小示例检查实际编译环境"),
                              ("check", "检查源码项目或临时试装 SDK ZIP，不执行作者代码"),
                              ("ide", "生成可供编辑器打开的 C# 工程"),
                              ("test", "运行可信源码的离线生命周期测试"),
                              ("dev", "生成隔离预览，或切回上一次开发包"),
                              ("preflight", "检查发行信息、比较上一版并生成投稿提示"),
                              ("pack", "构建 ZIP 并在临时目录试装")):
        cmd = cmds.add_parser(action, help=help_text)
        if action == "doctor":
            cmd.add_argument("project", nargs="?", default=Path.cwd(), type=Path)
        else:
            cmd.add_argument("project", type=Path)
        if action != "test":
            cmd.add_argument("--refs", type=Path, help="优先于 XINGSHU_SDK_REFS 和项目 references/")
        if action in ("doctor", "preflight"):
            cmd.add_argument("--json", action="store_true", help="输出不含本机绝对路径的 JSON")
        if action in ("check", "preflight"):
            cmd.add_argument("--compile", action="store_true", help="用发行引用编译并临时试装，不写正式包")
        if action == "dev":
            cmd.add_argument("--restore", action="store_true", help="切回上一份本地快照，不安装到游戏")
        if action == "preflight":
            cmd.add_argument("--previous", type=Path, help="对比同 ID 的上一版 ZIP")
            cmd.add_argument("--strict", action="store_true", help="有警告或未核对发行编译时返回非零")
    args = parser.parse_args(argv)
    if args.action == "env":
        return environment.run(args)
    if args.action == "design":
        from community_sdk import visual_project
        document = visual_project.load(args.project)
        if args.preview:
            print(visual_project.source(document.design).decode(), end="")
        elif args.write:
            document.save(document.design)
            print("已更新 Plugin.cs。自定义代码请写在 src/Extensions.cs。")
        else:
            require(document.current, "设计与生成源码不一致，请检查改动后使用 design 项目目录 --write")
            print("可视化设计和生成源码一致。")
        return
    if args.action == "studio":
        from community_sdk.studio import open_studio
        return open_studio(Path(__file__).absolute(), args.project, args.game, prepare_deployment)
    if args.action == "console":
        from community_sdk.console import run_console
        return run_console(args)
    if args.action == "deploy":
        return deploy_project(args)
    if args.action == "replay":
        return replay_project(args)
    if args.action == "examples":
        print("visual 可视化项目 · 使用 studio 编辑控件和事件规则")
        for key, label in TEMPLATES.items():
            print(key, label, "· 发行需要真实 Unity UI 引用" if key == "settings" else "")
        return
    if args.action == "demo":
        return demo(args.project.absolute(), args.refs)
    if args.action == "bundle":
        return bundle(TOOLS.parent, args.output.absolute())
    if args.action == "new":
        if args.template == "visual":
            from community_sdk import visual_project
            meta = visual_project.metadata(args.id, "房间提醒", "Community", "通过快捷开关控制横幅和回合日志。",
                                           "1.0.0", ["windows"])
            path = visual_project.create(args.project, meta, visual_project.starter())
            print(f"已创建 {path}。请填写 plugin.json 中的署名并使用独立 ID。用 studio 打开项目后点「可视化设计」。")
            return
        return new_project(args.project, args.id, template=args.template)
    project = args.project.absolute()
    if args.action == "doctor":
        require(project.is_dir(), "找不到项目，请指定现有目录")
        return doctor(project, args.refs, args.json)
    if args.action == "check" and project.is_file():
        plain(project)
        require(zipfile.is_zipfile(project), "检查源码请指定包含 plugin.json 的上级目录。检查发行包请指定 ZIP 文件。")
        with tempfile.TemporaryDirectory() as tmp:
            compiler = Compiler()
            folder = Path(tmp)
            verify(compiler, folder, compiler.inspector(folder), project, stage=True)
        return
    if args.action == "dev" and args.restore:
        plain(project)
        plain(project / "plugin.json")
        dev_snapshot(project, manifest((project / "plugin.json").read_bytes()))
        return
    m, sources, resources = inputs(project)
    if not getattr(args, "json", False):
        print(f"{m['name']}  {m['id']}@{m['version']}  ·  {len(sources)} 个源码文件，{len(resources)} 个资源", flush=True)
    if args.action == "check" and not args.compile:
        print("项目结构与清单通过。下一步用 test 验证可信代码，或用 check --compile 验证发行编译。")
        return
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        files = plugin_sources(folder, m, sources)
        if args.action == "preflight":
            compiled = None
            if args.compile:
                compiler = Compiler()
                compiler.quiet = args.json
                compiled = build_zip(compiler, folder, project, m, files, resources, args.refs,
                                     release=release_path(project, m))
            report = preflight(project, m, sources, resources, references(project, args.refs), args.previous, compiled)
            if compiled and compiled != folder / "plugin.zip" and "archive" in report:
                report["archive"]["rebuiltSha256"] = sha((folder / "plugin.zip").read_bytes())
            display(report, args.json)
            if args.strict and (report["warnings"] or not args.compile):
                raise SystemExit(2)
            return
        compiler = Compiler()
        if args.action == "test":
            smoke(compiler, folder, m, files, resources=resources)
        elif args.action == "ide":
            refs = references(project, args.refs)
            if refs:
                compiler.run(folder, compiler.inspector(folder), "refs", refs[1], refs[0])
            editor_project(project, compiler.framework, files[0], refs or [mock_host(compiler, folder)], real=bool(refs))
        elif args.action in ("dev", "check"):
            artifact = build_zip(compiler, folder, project, m, files, resources, args.refs)
            if args.action == "dev":
                dev_snapshot(project, m, artifact)
        else:
            pack(compiler, folder, project, m, files, resources, args.refs)


if __name__ == "__main__":
    # Redirected output contains code, manifests and paths. Keep it lossless on
    # legacy Windows code pages, including when a project has just been created.
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="backslashreplace")
    try:
        main()
    except (OSError, ValueError, subprocess.SubprocessError, zipfile.BadZipFile,
            zipfile.LargeZipFile, zlib.error, EOFError, RecursionError) as error:
        if "--json" in sys.argv:
            print(json.dumps({"sdk": VERSION, "api": 1, "python": sys.version.split()[0],
                              "error": getattr(error, "code", type(error).__name__), "status": "failed",
                              "hint": getattr(error, "hint", "请去掉 --json 在本机查看详细诊断。")}, ensure_ascii=False))
            sys.exit(1)
        sys.exit(f"星枢 SDK · {error}")
