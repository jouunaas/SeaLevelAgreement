"""Start a test player in a real, muted window the owner can watch, without taking focus (the owner asked for visible
runs, 2026-12-03). The visible twin of run_hidden.py: no console, no crash dialogs, and Windows is asked to show the
window without activating it. The caller drops -batchmode and passes -slaMute itself (Tools/coop.py launch, sla.sh).

    py -3.11 Tools/run_visible.py [--slot N] [--keep-window-prefs] [--hidden] -- <exe> <args...>

--slot N             tile the window into cell N of a 3 x 2 grid on the primary screen's work area (moved with
                     SWP_NOACTIVATE once it appears; only this process's own window is touched).
--hidden             no window at all (SW_HIDE, as run_hidden.py): for a hidden run that should keep the prefs.
--keep-window-prefs  snapshot the game's saved window size/position (Unity's "Screenmanager *" registry values) and
                     put them back when the player exits, so a test window never changes how the owner's own
                     `sla.sh play` opens. Hidden batch players write them on exit too (found 2026-12-03: every hidden
                     test had been leaving 1280x720). Multi-process tests do this once around the whole test instead
                     (window_prefs_snapshot / window_prefs_restore, used by Tools/coop.py).
"""
import ctypes
import ctypes.wintypes as wt
import os
import subprocess
import sys
import threading
import time
import winreg

KEY = r"Software\NewUnityPatch\Sea Level Agreement"   # ProjectSettings companyName \ productName
SW_SHOWNOACTIVATE = 4
SWP_NOSIZE, SWP_NOZORDER, SWP_NOACTIVATE = 0x0001, 0x0004, 0x0010
COLS, ROWS = 3, 2
u32 = ctypes.windll.user32


def window_prefs_snapshot():
    """The Screenmanager values as {name: (value, type)}; None when the key does not exist yet."""
    try:
        k = winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY)
    except OSError:
        return None
    out, i = {}, 0
    with k:
        while True:
            try:
                name, value, kind = winreg.EnumValue(k, i)
            except OSError:
                break
            if name.startswith("Screenmanager"):
                out[name] = (value, kind)
            i += 1
    return out


def window_prefs_restore(snap):
    """Put the Screenmanager values back exactly: rewrite the saved ones, delete any a test player added."""
    try:
        k = winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY, 0, winreg.KEY_READ | winreg.KEY_SET_VALUE)
    except OSError:
        return
    with k:
        now = window_prefs_snapshot() or {}
        for name in now:
            if snap is None or name not in snap:
                try:
                    winreg.DeleteValue(k, name)
                except OSError:
                    pass
        for name, (value, kind) in (snap or {}).items():
            if now.get(name) != (value, kind):
                winreg.SetValueEx(k, name, 0, kind, value)


def _windows_of(pid):
    found = []

    @ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)
    def each(hwnd, _):
        owner = wt.DWORD()
        u32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and u32.IsWindowVisible(hwnd):
            cls = ctypes.create_unicode_buffer(64)
            u32.GetClassNameW(hwnd, cls, 64)
            if cls.value == "UnityWndClass":
                found.append(hwnd)
        return True

    u32.EnumWindows(each, 0)
    return found


def _place(pid, slot):
    """Move this player's window into its grid cell, without activating it, as soon as it shows (up to 60 s)."""
    area = wt.RECT()
    u32.SystemParametersInfoW(0x0030, 0, ctypes.byref(area), 0)   # SPI_GETWORKAREA, primary screen
    w, h = (area.right - area.left) // COLS, (area.bottom - area.top) // ROWS
    x, y = area.left + (slot % COLS) * w, area.top + (slot // COLS % ROWS) * h
    end = time.time() + 60
    while time.time() < end:
        for hwnd in _windows_of(pid):
            u32.SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE)
            return
        time.sleep(0.25)


if __name__ == "__main__":
    args = sys.argv[1:]
    if "--" not in args:
        raise SystemExit(__doc__)
    opts, cmd = args[:args.index("--")], args[args.index("--") + 1:]
    slot = int(opts[opts.index("--slot") + 1]) if "--slot" in opts else None
    snap = window_prefs_snapshot() if "--keep-window-prefs" in opts else None
    ctypes.windll.kernel32.SetErrorMode(0x0001 | 0x0002 | 0x8000)
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 0 if "--hidden" in opts else SW_SHOWNOACTIVATE
    # a relative exe path ("Build/SeaLevelAgreement/...") is not found by CreateProcess (FileNotFoundError, 2026-12-03)
    if cmd and os.path.isfile(cmd[0]):
        cmd[0] = os.path.abspath(cmd[0])
    process = subprocess.Popen(cmd, startupinfo=startup, creationflags=subprocess.CREATE_NO_WINDOW)
    print(("Hidden" if "--hidden" in opts else "Visible") + " process PID:", process.pid, flush=True)
    if slot is not None and "--hidden" not in opts:
        threading.Thread(target=_place, args=(process.pid, slot), daemon=True).start()
    rc = process.wait()
    if "--keep-window-prefs" in opts:
        window_prefs_restore(snap)
    sys.exit(rc)
