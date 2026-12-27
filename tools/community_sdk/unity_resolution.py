"""Choose only known SDK compiler references from Roslyn's local SARIF diagnostics."""
import json
import re

from . import ui_contracts as ui
from .visual_store import read

# Never resolve paths, URLs or package IDs from the diagnostic. This is a fixed map of SDK sources.
_MAX_LOG = 4 << 20
MAX_RETRIES = 3
_ASSEMBLY = {"CS0012", "CS1068", "CS1069", "CS1070"}
_SYMBOL = {"CS0103", "CS0234", "CS0246"}
_MEMBERS = {"LoadImage", "EncodeToJPG", "EncodeToPNG"}
# Compiler messages use straight quotes or localized typographic quotes. Only accept identifiers.
_QUOTE = re.compile(r"""['"‘“「『]([A-Za-z_][A-Za-z0-9_.]{0,120})(?:,\s*Version=[^'"’”」』\r\n]{1,240})?['"’”」』]""")
_UI = {"Canvas", "CanvasGroup", "TextAnchor", "FontStyle", "Font", "HorizontalWrapMode",
       "VerticalWrapMode", "RenderMode", "UIBehaviour", "Button", "Image", "Toggle", "Slider",
       "RawImage", "Text", "ScrollRect", "Graphic", "MaskableGraphic", "Selectable"}


def candidates(selected):
    pages = ui.MODULES if ui.available(selected) else ()
    return pages + ui.extensions(selected)


def _names(message):
    text = message.get("text", "")
    if not isinstance(text, str) or len(text) > 8192:
        return set()
    values = set(_QUOTE.findall(text))
    args = message.get("arguments", [])
    if isinstance(args, list):
        values.update(s for s in args if isinstance(s, str) and re.fullmatch(r"[a-zA-Z_][a-zA-Z0-9_.]{0,120}", s))
    return values


def _match(code, names, remaining, symbols):
    if code in _ASSEMBLY:
        return names.intersection(remaining)
    if code == "CS1061":
        # These are extension methods. A missing property of a known type cannot
        # be fixed by fabricating a second version of its declaring assembly.
        return {"UnityEngine.ImageConversionModule"} if names & _MEMBERS else set()
    if code not in _SYMBOL:
        return set()
    matches = set()
    if code == "CS0234":
        if "UnityEngine" in names:
            if names & {"UI", "EventSystems"}:
                matches.update(ui.MODULES)
            if "Networking" in names:
                matches.add("UnityEngine.UnityWebRequestModule")
            if "Video" in names:
                matches.add("UnityEngine.VideoModule")
            if "TextCore" in names:
                matches.add("UnityEngine.TextCoreFontEngineModule")
        elif not any(n.startswith("UnityEngine.") for n in names):
            return set()
    identifiers = {n.rsplit(".", 1)[-1] for n in names if "." not in n or n.startswith("UnityEngine.")}
    matches.update(symbols[n] for n in identifiers if n in symbols and symbols[n] in remaining)
    if identifiers & _UI:
        matches.update(ui.MODULES)
    for module, pattern in ui._HANDWRITTEN.items():
        if module in remaining and any(re.fullmatch(pattern, n.encode("ascii")) for n in identifiers):
            matches.add(module)
    return matches


def next_modules(report, remaining, symbols=None):
    """Stop for malformed logs, unrelated errors or when there is no progress."""
    try:
        log = json.loads(read(report, _MAX_LOG))
        if log.get("version") != "2.1.0" or len(log["runs"]) != 1:
            return ()
        results = log["runs"][0]["results"]
        if not isinstance(results, list) or len(results) > 4096:
            return ()
        needed = set()
        for row in results:
            if row.get("level") != "error":
                continue
            code = row["ruleId"]
            if code not in _ASSEMBLY | _SYMBOL | {"CS1061"}:
                return ()
            needed.update(_match(code, _names(row["message"]), remaining, symbols or {}))
        if needed.intersection(ui.MODULES):
            needed.update(ui.MODULES)
        return ui.in_order(remaining, needed)
    except (OSError, ValueError, IndexError, KeyError, TypeError, AttributeError, RecursionError, OverflowError):
        return ()
