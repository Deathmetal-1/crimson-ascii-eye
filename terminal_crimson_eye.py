"""
Crimson ASCII Eye — Kitty terminal edition.

Put this file beside the repository's original crimson_eye.py and run:
    python terminal_crimson_eye.py

Kitty mouse tracking:
    - Enables SGR mouse reporting (1006) and all-motion reporting (1003).
    - Mouse movement inside the terminal drives the original eye physics.
    - Left click triggers the original blink/focus reaction.

Controls:
    Mouse move       : eye follows cursor
    Left click       : blink + focus/glitch reaction
    Space            : manual blink
    G                : glitch pulse
    Q / Esc          : quit

Requires NumPy. Uses the original CrimsonEyeEngine; no Pygame window is opened.
"""

from __future__ import annotations

import math
import os
import shutil
import sys
import time
from typing import Optional

import numpy as np

from crimson_eye import CrimsonEyeEngine


ENABLE_MOUSE = "\x1b[?1003h\x1b[?1006h"
DISABLE_MOUSE = "\x1b[?1003l\x1b[?1006l"
HIDE_CURSOR = "\x1b[?25l"
SHOW_CURSOR = "\x1b[?25h"
CLEAR_SCREEN = "\x1b[2J"
HOME = "\x1b[H"


class TerminalSession:
    """Set up raw-ish terminal input and restore every mode on exit."""

    def __enter__(self):
        self.old_termios = None
        self.win_handle = None
        self.old_console_mode = None

        if os.name == "nt":
            # Ask the Windows console input layer to pass VT sequences through.
            try:
                import ctypes
                kernel32 = ctypes.windll.kernel32
                self.win_handle = kernel32.GetStdHandle(-10)  # STD_INPUT_HANDLE
                mode = ctypes.c_uint()
                if kernel32.GetConsoleMode(self.win_handle, ctypes.byref(mode)):
                    self.old_console_mode = mode.value
                    ENABLE_VIRTUAL_TERMINAL_INPUT = 0x0200
                    kernel32.SetConsoleMode(
                        self.win_handle,
                        mode.value | ENABLE_VIRTUAL_TERMINAL_INPUT,
                    )
            except Exception:
                self.win_handle = None
        else:
            import termios
            import tty
            self.fd = sys.stdin.fileno()
            self.old_termios = termios.tcgetattr(self.fd)
            tty.setcbreak(self.fd)

        sys.stdout.write(
            CLEAR_SCREEN + HOME + HIDE_CURSOR + ENABLE_MOUSE
        )
        sys.stdout.flush()
        return self

    def __exit__(self, exc_type, exc, tb):
        # Turn off mouse reporting before restoring the normal terminal.
        try:
            sys.stdout.write(DISABLE_MOUSE + "\x1b[0m" + SHOW_CURSOR + "\n")
            sys.stdout.flush()
        finally:
            if self.old_termios is not None:
                import termios
                termios.tcsetattr(self.fd, termios.TCSADRAIN, self.old_termios)
            if self.win_handle is not None and self.old_console_mode is not None:
                try:
                    import ctypes
                    ctypes.windll.kernel32.SetConsoleMode(
                        self.win_handle, self.old_console_mode
                    )
                except Exception:
                    pass


class KittyInput:
    """Non-blocking parser for keys and SGR mouse reports from Kitty."""

    def __init__(self):
        self.buffer = ""
        self.escape_since = None

    def _read_available(self) -> str:
        if os.name == "nt":
            import msvcrt
            pieces = []
            while msvcrt.kbhit():
                pieces.append(msvcrt.getwch())
            return "".join(pieces)

        import select
        import os as _os
        pieces = []
        while select.select([sys.stdin], [], [], 0)[0]:
            chunk = _os.read(sys.stdin.fileno(), 4096)
            if not chunk:
                break
            pieces.append(chunk.decode("latin1", errors="ignore"))
        return "".join(pieces)

    def poll(self) -> list[tuple]:
        self.buffer += self._read_available()
        events: list[tuple] = []

        while self.buffer:
            if self.buffer[0] != "\x1b":
                ch = self.buffer[0]
                self.buffer = self.buffer[1:]
                if ch in ("\r", "\n", "\x00"):
                    continue
                events.append(("key", ch.lower()))
                continue

            # Wait for the rest of an escape sequence if it may still arrive.
            if len(self.buffer) == 1:
                if self.escape_since is None:
                    self.escape_since = time.perf_counter()
                elif time.perf_counter() - self.escape_since >= 0.08:
                    self.buffer = self.buffer[1:]
                    self.escape_since = None
                    events.append(("key", "ESC"))
                break

            self.escape_since = None
            if self.buffer[1] != "[":
                self.buffer = self.buffer[1:]
                events.append(("key", "ESC"))
                continue

            # CSI sequence: consume through its final byte.
            final_index = None
            for i in range(2, len(self.buffer)):
                if "@" <= self.buffer[i] <= "~":
                    final_index = i
                    break
            if final_index is None:
                break

            sequence = self.buffer[2:final_index]
            final = self.buffer[final_index]
            self.buffer = self.buffer[final_index + 1:]

            if sequence.startswith("<") and final in ("M", "m"):
                # SGR mouse: ESC [ < button ; column ; row M/m
                try:
                    button, x, y = map(int, sequence[1:].split(";"))
                    events.append(("mouse", button, x, y, final))
                except (ValueError, TypeError):
                    pass
            elif final in ("A", "B", "C", "D"):
                events.append((
                    "key",
                    {"A": "UP", "B": "DOWN", "C": "RIGHT", "D": "LEFT"}[final],
                ))
            # Ignore other CSI reports (for example terminal responses).

        return events


def main() -> None:
    if not sys.stdin.isatty() or not sys.stdout.isatty():
        raise SystemExit(
            "This program needs an interactive terminal. Open it directly in Kitty."
        )

    input_reader = KittyInput()
    gaze_x = 0.0
    gaze_y = 0.0
    click_pulse = 0.0
    glitch_pulse = 0.0
    blink_t = -1.0
    next_blink = 3.2
    started = time.perf_counter()
    previous = started
    engine: Optional[CrimsonEyeEngine] = None
    engine_size = None

    try:
        with TerminalSession():
            while True:
                frame_start = time.perf_counter()
                dt = min(0.05, max(0.001, frame_start - previous))
                previous = frame_start
                t = frame_start - started

                term = shutil.get_terminal_size((100, 35))
                # Reserve the final column to avoid terminal auto-wrap and
                # reserve two rows for the status line / terminal edge.
                cols = max(40, min(168, term.columns - 1))
                rows = max(18, min(74, term.lines - 2))

                if engine is None or engine_size != (cols, rows):
                    engine = CrimsonEyeEngine(cols=cols, rows=rows)
                    engine_size = (cols, rows)
                    sys.stdout.write(CLEAR_SCREEN)

                # Read all events accumulated since the previous frame.
                for event in input_reader.poll():
                    if event[0] == "key":
                        key = event[1]
                        if key in ("q", "ESC", "\x03"):
                            return
                        if key == " ":
                            blink_t = 0.0
                        elif key == "g":
                            glitch_pulse = 1.0

                    elif event[0] == "mouse":
                        button, mouse_col, mouse_row, terminator = event[1:]

                        # SGR coordinates are 1-based terminal character cells.
                        # The eye occupies the top-left cols x rows region.
                        px = min(max(mouse_col - 1, 0), cols - 1)
                        py = min(max(mouse_row - 1, 0), rows - 1)
                        gaze_x = (px / max(1, cols - 1)) * 2.0 - 1.0
                        gaze_y = (py / max(1, rows - 1)) * 2.0 - 1.0

                        # SGR button 0 is left-button press; lowercase 'm'
                        # indicates release and must not retrigger a click.
                        if (button & 3) == 0 and terminator == "M" and not (button & 32):
                            blink_t = 0.0
                            click_pulse = 1.0
                            glitch_pulse = max(glitch_pulse, 0.85)

                if t > next_blink and blink_t < 0:
                    blink_t = 0.0
                    next_blink = t + 3.4 + (math.sin(t * 2.1) + 1.0) * 1.3

                manual_blink = 0.0
                if blink_t >= 0:
                    blink_t += dt
                    if blink_t < 0.24:
                        manual_blink = math.sin((blink_t / 0.24) * math.pi)
                    else:
                        blink_t = -1.0

                click_pulse = max(0.0, click_pulse - dt * 2.2)
                glitch_pulse = max(0.0, glitch_pulse - dt * 3.5)

                yaw, pitch, pupil, lid, threat = engine.step_physics(
                    dt, gaze_x, gaze_y, t, click_pulse, manual_blink
                )
                chars, colors = engine.render_frame(
                    t, yaw, pitch, pupil, lid, threat, glitch=glitch_pulse
                )

                # ANSI true-color rendering. Group adjacent glyphs with the
                # same quantized RGB value to keep terminal output efficient.
                out = [HOME]
                for r in range(rows):
                    current_rgb = None
                    line = []
                    for c in range(cols):
                        ch = str(chars[r, c])
                        if ch == " ":
                            line.append(" ")
                            continue
                        rgb = tuple((int(v) // 8) * 8 for v in colors[r, c])
                        if rgb != current_rgb:
                            line.append(
                                f"\x1b[38;2;{rgb[0]};{rgb[1]};{rgb[2]}m"
                            )
                            current_rgb = rgb
                        line.append(ch)
                    line.append("\x1b[0m\x1b[K")
                    if r != rows - 1:
                        line.append("\r\n")
                    out.append("".join(line))

                out.append("\r\n\x1b[K")
                out.append(
                    "\x1b[38;2;190;35;52m CRIMSON EYE \x1b[0m"
                    "\x1b[38;2;135;135;135m"
                    "  Mouse: gaze  |  Space: blink  |  G: glitch  |  Q/Esc: quit"
                    "\x1b[0m"
                )
                out.append("\x1b[K")
                sys.stdout.write("".join(out))
                sys.stdout.flush()

                # Aim for 30 FPS; rendering cost may lower this on slower CPUs.
                remaining = (1.0 / 30.0) - (time.perf_counter() - frame_start)
                if remaining > 0:
                    time.sleep(remaining)

    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
