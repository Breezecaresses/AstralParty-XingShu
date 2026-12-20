"""Recoverable file exchange for a visual project. No existing destination is overwritten."""
from contextlib import ExitStack
from dataclasses import dataclass
import os
from pathlib import Path
import stat

from .project import plain, require


MARKER = ".xingshu-designer"
IDENTITY = b"XingShu Designer v1"
LOCK = ".xingshu-design-saving"
_DESIGN_LIMIT = 256 * 1024
_SOURCE_LIMIT = 1024 * 1024


def read(path, limit, *, allow_shared=False):
    info = plain(path)
    require(stat.S_ISREG(info.st_mode) and (allow_shared or info.st_nlink == 1) and info.st_size <= limit,
            f"请检查 {path.name} 的文件类型、链接与大小")
    with path.open("rb") as stream:
        require(os.path.samestat(info, os.fstat(stream.fileno())), "文件已变化，请重新打开")
        data = stream.read(limit + 1)
    require(len(data) <= limit, f"{path.name} 超过读取上限")
    return data


def _optional(path, limit):
    try:
        return read(path, limit)
    except FileNotFoundError:
        return None


def snapshot(root):
    marker = _optional(root / MARKER, 128)
    require(marker in (None, IDENTITY), "可视化项目标记损坏或版本未知，请从版本库恢复 .xingshu-designer。")
    return (read(root / "plugin.json", 16384), read(root / "design.json", _DESIGN_LIMIT),
            _optional(root / "Plugin.cs", _SOURCE_LIMIT), marker)


def _move(src, dest):
    """Publish only into a free name, including during rollback."""
    if os.name == "nt":
        src.rename(dest)
    elif dest.parent.name == LOCK:
        # Capture in the private, newly created lock directory with one rename.
        # Linking then unlinking the public name could delete an intervening edit.
        require(not os.path.lexists(dest), "临时备份路径被占用")
        src.rename(dest)
    else:
        os.link(src, dest, follow_symlinks=False)
        src.unlink()


def _write(path, data):
    with path.open("xb") as stream:
        stream.write(data)


def _guard_backup(path, guards):
    """Keep Windows writers from modifying the displaced file through an old handle."""
    info = plain(path)
    require(stat.S_ISREG(info.st_mode) and info.st_mode & 0o222, f"文件只读或类型异常，未更新 {path.name}")
    if os.name != "nt":
        return
    import ctypes
    from ctypes import wintypes
    api = ctypes.WinDLL("kernel32", use_last_error=True)
    api.CreateFileW.restype = wintypes.HANDLE
    # GENERIC_READ, share READ | DELETE (for rename/rollback), OPEN_EXISTING.
    handle = api.CreateFileW(str(path), 0x80000000, 0x5, None, 3, 0x00200000, None)
    if handle in (None, ctypes.c_void_p(-1).value):
        raise ValueError(f"{path.name} 仍被其他程序写入或无法锁定，请关闭占用后重试。")
    guards.callback(api.CloseHandle, wintypes.HANDLE(handle))


@dataclass
class _Change:
    path: Path
    name: str
    old: bytes | None
    new: bytes
    taken: bool = False
    published: bool = False

    @property
    def backup(self):
        return self.path.parent / LOCK / (self.name + ".bak")

    @property
    def stage(self):
        return self.path.parent / LOCK / (self.name + ".new")

    def exchange(self, guards):
        if self.old is not None:
            # Capture the actual file atomically, not a copy of the pre-check snapshot.
            _move(self.path, self.backup)
            self.taken = True
            _guard_backup(self.backup, guards)
            require(plain(self.backup).st_size == len(self.old) and read(self.backup, len(self.old)) == self.old,
                    f"{self.path.name} 在写入前已变化，请检查外部修改")
        _move(self.stage, self.path)
        self.published = True

    def undo(self, guards):
        if self.published:
            _move(self.path, self.stage)
            try:
                _guard_backup(self.stage, guards)
                require(read(self.stage, len(self.new)) == self.new, "已发布文件又被外部程序修改")
            except (OSError, ValueError):
                # Put the external edit back. If another file appeared in the
                # meantime, keep all displaced files for manual recovery.
                _move(self.stage, self.path)
                raise
        if self.taken:
            _move(self.backup, self.path)


def commit(root, original, design, code):
    """Under a project lock, compare displaced files and never clobber a racing writer."""
    with ExitStack() as guards:
        return _commit(root, original, design, code, guards)


def _commit(root, original, design, code, guards):
    expected = (original[0], design, code, IDENTITY)
    changes = [_Change(root / filename, name, original[i], expected[i])
               for i, (filename, name) in enumerate((("design.json", "design"), ("Plugin.cs", "source"),
                                                      (MARKER, "identity")), 1)
               if original[i] != expected[i]]
    lock = root / LOCK
    if not changes:
        # A second Ctrl+S is a verification only. Avoid creating a second lock
        # directory immediately after a potentially delayed Windows deletion.
        require(not os.path.lexists(lock), f"设计正在保存或上次写入中断。请先核对 {LOCK} 备份。")
        require(snapshot(root) == original, "项目在其他窗口中已变化，请重新打开。未覆盖。")
        return expected
    try:
        lock.mkdir()
    except FileExistsError as exc:
        raise ValueError(f"另一窗口正在保存，或上次写入中断。请先核对 {LOCK} 备份。") from exc
    try:
        require(snapshot(root) == original, "项目在其他窗口中已变化，请重新打开。未覆盖。")
        for change in changes:
            if change.old is not None:
                require(plain(change.path).st_mode & 0o222, f"{change.path.name} 只读，请先取消只读再保存")
            _write(change.stage, change.new)
        require(snapshot(root) == original, "保存时文件发生变化，请重新打开")
        for change in changes:
            change.exchange(guards)
        require(snapshot(root) == expected, "保存期间文件已变化，请核对后重新打开")
        for change in changes:
            if change.taken:
                require(read(change.backup, len(change.old)) == change.old, "外部编辑器仍在写入原文件")
    except (OSError, ValueError) as exc:
        problems = []
        for change in reversed(changes):
            try:
                change.undo(guards)
            except (OSError, ValueError) as problem:
                problems.append(str(problem))
        if problems:
            # Keep both the user's draft and any versions captured by exchange/undo.
            for change in changes:
                try:
                    _write(lock / (change.name + ".draft"), change.new)
                except OSError as problem:
                    problems.append(str(problem))
            raise ValueError(f"保存发生冲突，未覆盖外部文件。请先备份并核对 {LOCK} 中的文件。"
                             + " / ".join(problems)) from exc
        for change in changes:
            change.stage.unlink(missing_ok=True)
        guards.close()
        lock.rmdir()
        raise

    # Once cleanup begins there may be no complete set of backups left. Never
    # try to roll the new pair back because one of the deletions failed.
    try:
        for change in changes:
            if change.taken:
                change.backup.unlink()
        guards.close()  # Finish deferred Windows deletes before removing the directory.
        lock.rmdir()
    except OSError as exc:
        raise ValueError(f"设计与源码已写入，但备份未能清理。请核对 {LOCK}。") from exc
    return expected
