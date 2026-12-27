"""Compile-only signatures for SDK pages and handwritten plugins. Never deployed."""
from dataclasses import replace
import re
import tempfile
from pathlib import Path

from .project import plain, require, sha
from .visual_store import read

MODULES = ("UnityEngine.TextRenderingModule", "UnityEngine.UIModule", "UnityEngine.UI")
_HANDWRITTEN = {
    "UnityEngine.ImageConversionModule": rb"ImageConversion|EncodeToPNG|EncodeToJPG|LoadImage",
    "UnityEngine.InputLegacyModule": rb"Input|Touch|TouchPhase",
    "UnityEngine.IMGUIModule": rb"GUI",
    "UnityEngine.AnimationModule": rb"Animator",
    "UnityEngine.UnityWebRequestModule": (rb"UnityEngine\s*\.\s*Networking|UnityWebRequest|"
                                         rb"UnityWebRequestAsyncOperation|DownloadHandler|DownloadHandlerBuffer"),
    "UnityEngine.PhysicsModule": (rb"Physics|Collider|BoxCollider|SphereCollider|Rigidbody|RaycastHit|"
                                  rb"Collision|CharacterController|CollisionFlags|QueryTriggerInteraction|ForceMode"),
    "UnityEngine.Physics2DModule": rb"Collider2D|Rigidbody2D|PolygonCollider2D|CompositeCollider2D|Collision2D",
    "UnityEngine.ParticleSystemModule": rb"ParticleSystem|ParticleSystemStopBehavior",
    "UnityEngine.DirectorModule": rb"PlayableDirector",
    "UnityEngine.VideoModule": rb"VideoPlayer|VideoSource|VideoRenderMode|VideoAspectRatio",
    "UnityEngine.ScreenCaptureModule": rb"ScreenCapture",
    "UnityEngine.UnityWebRequestTextureModule": rb"UnityWebRequestTexture|DownloadHandlerTexture",
    "UnityEngine.TextCoreFontEngineModule": rb"FaceInfo|Glyph|GlyphRect|GlyphMetrics",
    "UnityEngine.AudioModule": rb"AudioClip",
    "UnityEngine.AndroidJNIModule": rb"AndroidJavaObject|AndroidJavaClass",
}
_TEXTURE = "UnityEngine.UnityWebRequestTextureModule"
_REQUEST = "UnityEngine.UnityWebRequestModule"
_PHYSICS_2D = "UnityEngine.Physics2DModule"
# These two assemblies, rather than the host, consume Physics2D in the supported game.
_PHYSICS_SOURCES = {
    "Cinemachine.dll": "b6627af98d686812345236c620e3151cb3229f5c0b0ddf59b4fd5b770024d4c3",
    "UniTask.dll": "01d900c18b4d8c639260a339b15e92fb4c6848c1b48627619f372bbf06a67823",
}
_GAME = "1e6c75f08ca8f51330a95d067717c9ca751ba621eeba1959d9a0b36f95615bd6"
DIRECTORY = Path(__file__).with_name("contracts")

# Observed together in the Steam CN 3.3.0 Windows client (Unity 2022.3.62f3).
# Matching by file name or the frequently reused 0.0.0.0 assembly version is insufficient.
_BASE = {
    "mscorlib.dll": "3eb27e19c40166e8f4b1682fa0be98acb082055e429c33cd4fe0c85e3c177828",
    "UnityEngine.CoreModule.dll": "2fe31d172eaac6a40a76d1605377620d496343894d48961eba3efb0342b413d9",
}


def _matches(selected):
    images = selected.images
    if not images or selected.manual:
        return False
    if not {"XingShu.Runtime.dll", "AstralParty.Runtime.dll"} <= images.keys():
        return False
    return all(name in images and sha(images[name]) == digest for name, digest in _BASE.items())


def _present(modules):
    try:
        plain(DIRECTORY)
        for module in modules:
            source = DIRECTORY / (module + ".cs")
            if not plain(source).st_size or not source.is_file():
                return False
    except (OSError, ValueError):
        return False
    return True


def available(selected):
    """Only supplement a known, automatic set that lacks the entire trio."""
    return (_matches(selected) and not any(m + ".dll" in selected.images for m in MODULES)
            and _present(MODULES))


def in_order(available_modules, requested):
    """Keep the SDK dependency order and never replace a real or previously added module."""
    names = set(requested)
    if _TEXTURE in names:
        names.add(_REQUEST)
    return tuple(n for n in available_modules if n in names)


def extensions(selected, files=None):
    """All candidates for IDE/doctor or just those used by a release. Real modules win."""
    if not _matches(selected) or sha(selected.images["AstralParty.Runtime.dll"]) != _GAME:
        return ()
    missing = {name: re.compile(rb"\b(?:" + pattern + rb")\b") for name, pattern in _HANDWRITTEN.items()
               if name + ".dll" not in selected.images and _present([name])}
    if _PHYSICS_2D in missing and not all(
            name in selected.images and sha(selected.images[name]) == digest for name, digest in _PHYSICS_SOURCES.items()):
        del missing[_PHYSICS_2D]
    if _REQUEST not in missing and _REQUEST + ".dll" not in selected.images:
        missing.pop(_TEXTURE, None)
    if files is None or not missing:
        return tuple(missing)
    needed = set()
    for path in files:
        data = path.read_bytes()
        needed.update(n for n, pattern in missing.items() if pattern.search(data))
    return in_order(missing, needed)


def supplement(compiler, work, inspector, refs, modules=MODULES, *, plan=None):
    """Call only after validating the game set. Keep all intermediate files under work."""
    paths = {p.name: p for p in refs}
    base = [paths[name] for name in _BASE]
    # Check what this exact game and host target before generating any reference.
    compiler.run(work, inspector, "ui", paths["XingShu.Runtime.dll"], paths["AstralParty.Runtime.dll"], *modules)
    dest = Path(tempfile.mkdtemp(dir=work, prefix="unity-api-"))
    added = []
    count = 0
    for module in modules:
        source = DIRECTORY / (module + ".cs")
        existing = [paths[_REQUEST + ".dll"]] if module == _TEXTURE and _REQUEST + ".dll" in paths else []
        references = [*base, *added, *existing]
        if plan and module in plan.sources:
            expanded = dest / source.name
            with expanded.open("x", encoding="utf-8", newline="\n") as stream:
                stream.write(plan.sources[module])
            try:
                dll = compiler.build(dest, module, [expanded], references=references,
                                     ref_only=True, report=dest / f"unity-{len(added)}.sarif")
            except ValueError as exc:
                if getattr(exc, "code", None) != "compile":
                    raise
                if not compiler.quiet:
                    print(f"{module} 本机扩展声明未通过，改用随包声明。", flush=True)
            else:
                count += plan.counts[module]
                added.append(dll)
                continue
        added.append(compiler.build(dest, module, [source], references=references, ref_only=True))
    compiler.run(work, inspector, "ui-contracts", *added)
    if not compiler.quiet:
        print("SDK 仅供编译的声明　" + "、".join(modules), flush=True)
        if count:
            print(f"从本机托管引用补充 {count} 项方法或属性。", flush=True)
    return added


def editor_references(selected, checked):
    """Only an IDE project needs the declarations after this command exits."""
    added = {path.name: read(path, 512 << 10) for path in checked if path.name not in selected.names}
    if not added:
        return selected.for_editor()
    expected = (*MODULES, *extensions(selected)) if available(selected) else extensions(selected)
    require(set(added) == {m+".dll" for m in expected}, "Unity 编译声明不完整")
    return replace(selected, images={**selected.images, **added}).for_editor()
