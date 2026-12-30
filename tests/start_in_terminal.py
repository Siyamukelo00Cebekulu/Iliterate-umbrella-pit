"""Starts the game in a terminal nobody sees, waits for the title menu and exits.

Usage: python3 tests/start_in_terminal.py <game>

A smaller check than the acceptance tests, for macOS, where they do not run.
"""
import fcntl
import os
import pty
import re
import select
import struct
import sys
import tempfile
import termios
import time

PATIENCE = 60
COLOURS = re.compile(rb"\x1b\[[0-9;?]*[A-Za-z]")


def main(game):
    with tempfile.TemporaryDirectory() as saves:
        pid, terminal = pty.fork()
        if pid == 0:
            fcntl.ioctl(0, termios.TIOCSWINSZ, struct.pack("HHHH", 51, 160, 0, 0))
            os.environ.update(TERM="xterm-256color", LANG="en_US.UTF-8")
            os.execv(game, [game, "--saves", os.path.join(saves, "saves"), "--here"])

        output = b""
        deadline = time.monotonic() + PATIENCE
        next_key = 0.0
        while time.monotonic() < deadline:
            if select.select([terminal], [], [], 0.1)[0]:
                try:
                    output += os.read(terminal, 65536)
                except OSError:  # Linux reports a closed terminal this way.
                    pass
            done, status = os.waitpid(pid, os.WNOHANG)
            if done:
                code = os.waitstatus_to_exitcode(status)
                shown = b"LIGHTS OUT" in output and b"EXIT" in output
                print(f"Title menu shown: {shown}. Exit code: {code}.")
                return 0 if shown and code == 0 else 1
            # Down until the marker is on EXIT, then Enter. A key pressed too early is lost.
            text = COLOURS.sub(b"", output)
            if b"EXIT" in text and time.monotonic() > next_key:
                on_exit = text.rfind(b"> EXIT") > text.rfind(b"> START")
                os.write(terminal, b"\r" if on_exit else b"\x1b[B")
                next_key = time.monotonic() + 1

        os.kill(pid, 9)
        print("The game did not reach the title menu and exit. Its output:")
        print(output.decode("utf-8", "replace")[-4000:])
        return 1


if __name__ == "__main__":
    sys.exit(main(os.path.abspath(sys.argv[1])))
