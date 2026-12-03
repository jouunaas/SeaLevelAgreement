# Copied from MoneyBin Tools/run_hidden_capture.py (2026-12-02): starts a process hidden, no console, no crash dialogs.
"""Run an explicitly requested build/capture without focus, consoles or crash dialogs."""
import ctypes
import subprocess
import sys


if __name__ == '__main__':
    ctypes.windll.kernel32.SetErrorMode(0x0001 | 0x0002 | 0x8000)
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 0
    process = subprocess.Popen(sys.argv[1:], startupinfo=startup,
                               creationflags=subprocess.CREATE_NO_WINDOW)
    print('Hidden process PID:', process.pid, flush=True)
    sys.exit(process.wait())
