"""
Crimson ASCII Eye — Kitty terminal edition (live palette).

Put this file beside the repository's original crimson_eye.py and run:
    python terminal_crimson_eye_palette.py

Kitty features:
    - Enables SGR mouse reporting (1006) and all-motion reporting (1003).
    - Queries Kitty's live color palette (OSC 4, 10, 11) in real time so any
      dynamic theme or timed palette changes are reflected automatically.
    - Falls back to native ANSI 16-color SGR codes before OSC responses arrive.

Controls:
    Mouse            : look around
    Left Click       : blink & focus glitch pulse
    Space            : blink
    G                : glitch pulse
    Esc / Ctrl+C     : quit

The eye fills the terminal viewport. Requires NumPy and the original
CrimsonEyeEngine; no Pygame window is opened.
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
DISABLE_AUTOWRAP = "\x1b[?7l"
ENABLE_AUTOWRAP = "\x1b[?7h"

# Batch query for foreground (10), background (11), and ANSI colors 0..15 (4).
PALETTE_QUERY = (
    "\x1b]10;?\x07"
    "\x1b]11;?\x07"
    + "".join(f"\x1b]4;{i};?\x07" for i in range(16))
)
PALETTE_REFRESH_INTERVAL = 0.5


def _parse_osc_rgb(spec: str) -> Optional[tuple[int, int, int]]:
    """Parse an OSC color response ('rgb:RRRR/GGGG/BBBB' or '#RRGGBB')."""
    spec = spec.strip()
    if spec.startswith("rgb:"):
        parts = spec[4:].split("/")
        if len(parts) != 3:
            return None
        rgb: list[int] = []
        for part in parts:
            if not part:
                return None
            try:
                val = int(part, 16)
            except ValueError:
                return None
            if len(part) == 4:
                val >>= 8
            elif len(part) == 3:
                val >>= 4
            elif len(part) == 1:
                val *= 17
            rgb.append(max(0, min(255, val)))
        return (rgb[0], rgb[1], rgb[2])
    if spec.startswith("#") and len(spec) == 7:
        try:
            return (
                int(spec[1:3], 16),
                int(spec[3:5], 16),
                int(spec[5:7], 16),
            )
        except ValueError:
            return None
    return None


class KittyPalette:
    """Tracks Kitty's live terminal palette via OSC 4/10/11 and maps frames."""

    def __init__(self) -> None:
        self.fg: Optional[tuple[int, int, int]] = None
        self.bg: Optional[tuple[int, int, int]] = None
        self.colors: dict[int, tuple[int, int, int]] = {}
        self.last_query = 0.0
        self._dirty = True
        self._cached_arrays: Optional[dict[str, np.ndarray]] = None

    @property
    def ready(self) -> bool:
        return len(self.colors) >= 10 and (
            self.fg is not None or 15 in self.colors
        )

    def maybe_query(self, now: float) -> None:
        if now - self.last_query >= PALETTE_REFRESH_INTERVAL:
            self.last_query = now
            sys.stdout.write(PALETTE_QUERY)
            sys.stdout.flush()

    def handle_osc(self, payload: str) -> None:
        parts = payload.split(";", 2)
        if len(parts) < 2:
            return
        code = parts[0]
        if code == "10":
            rgb = _parse_osc_rgb(parts[1])
            if rgb is not None and rgb != self.fg:
                self.fg = rgb
                self._dirty = True
        elif code == "11":
            rgb = _parse_osc_rgb(parts[1])
            if rgb is not None and rgb != self.bg:
                self.bg = rgb
                self._dirty = True
        elif code == "4" and len(parts) == 3:
            try:
                idx = int(parts[1])
            except ValueError:
                return
            if 0 <= idx < 16:
                rgb = _parse_osc_rgb(parts[2])
                if rgb is not None and self.colors.get(idx) != rgb:
                    self.colors[idx] = rgb
                    self._dirty = True

    def _get_anchors(self) -> dict[str, np.ndarray]:
        if not self._dirty and self._cached_arrays is not None:
            return self._cached_arrays

        def arr(idx: int, fallback: tuple[int, int, int]) -> np.ndarray:
            return np.array(self.colors.get(idx, fallback), dtype=np.float32)

        bg = np.array(
            self.bg if self.bg is not None else self.colors.get(0, (12, 12, 16)),
            dtype=np.float32,
        )
        fg = np.array(
            self.fg if self.fg is not None else self.colors.get(15, (235, 235, 240)),
            dtype=np.float32,
        )

        # Primary ramp uses Kitty's red/accent slots (1 & 9) plus dim (8).
        red = arr(1, (190, 40, 50))
        bright_red = arr(9, (255, 85, 95))
        dim = arr(8, tuple(int(v) for v in (bg * 0.65 + red * 0.35)))

        self._cached_arrays = {
            "bg": bg,
            "fg": fg,
            "dim": dim,
            "red": red,
            "bright_red": bright_red,
            "green": arr(2, (80, 200, 120)),
            "bright_green": arr(10, (120, 240, 150)),
            "yellow": arr(3, (220, 180, 70)),
            "bright_yellow": arr(11, (250, 220, 110)),
            "blue": arr(4, (70, 130, 220)),
            "bright_blue": arr(12, (110, 170, 255)),
            "magenta": arr(5, (190, 90, 200)),
            "bright_magenta": arr(13, (235, 135, 245)),
            "cyan": arr(6, (70, 190, 200)),
            "bright_cyan": arr(14, (120, 235, 245)),
        }
        self._dirty = False
        return self._cached_arrays

    def map_frame(self, colors: np.ndarray) -> np.ndarray:
        """Remap engine RGB frame (rows, cols, 3) onto Kitty's live palette."""
        a = self._get_anchors()
        c = colors.astype(np.float32) / 255.0

        r_ch = c[..., 0]
        g_ch = c[..., 1]
        b_ch = c[..., 2]
        max_c = np.max(c, axis=-1)
        min_c = np.min(c, axis=-1)
        lum = np.clip(0.2126 * r_ch + 0.7152 * g_ch + 0.0722 * b_ch, 0.0, 1.0)

        # Combine peak channel and perceptual luminance so saturated reds stay vivid.
        intensity = np.clip(0.65 * max_c + 0.35 * lum, 0.0, 1.0)[..., None]
        whiteness = np.clip(min_c, 0.0, 1.0)[..., None]

        # 4-stop ramp: bg -> dim -> color1 -> color9
        out = np.empty_like(c)
        m1 = intensity <= 0.25
        m2 = (intensity > 0.25) & (intensity <= 0.60)
        m3 = intensity > 0.60

        t1 = np.clip(intensity / 0.25, 0.0, 1.0)
        t2 = np.clip((intensity - 0.25) / 0.35, 0.0, 1.0)
        t3 = np.clip((intensity - 0.60) / 0.40, 0.0, 1.0)

        ramp1 = a["bg"] * (1.0 - t1) + a["dim"] * t1
        ramp2 = a["dim"] * (1.0 - t2) + a["red"] * t2
        ramp3 = a["red"] * (1.0 - t3) + a["bright_red"] * t3
        out = np.where(m1, ramp1, np.where(m2, ramp2, ramp3))

        # Preserve non-red glitch/accent hues by pulling from matching ANSI slots.
        chroma = max_c - min_c
        non_red = (chroma > 0.08) & ((g_ch > r_ch + 0.08) | (b_ch > r_ch + 0.08))
        if np.any(non_red):
            # Classify dominant non-red hue into green/yellow/cyan/blue/magenta.
            is_yellow = (r_ch > b_ch + 0.15) & (g_ch > b_ch + 0.15)
            is_cyan = (g_ch > r_ch + 0.15) & (b_ch > r_ch + 0.15)
            is_magenta = (r_ch > g_ch + 0.15) & (b_ch > g_ch + 0.15)
            is_green = (g_ch >= r_ch) & (g_ch >= b_ch) & ~is_yellow & ~is_cyan

            hue_mid = np.where(
                is_yellow[..., None], a["yellow"],
                np.where(
                    is_cyan[..., None], a["cyan"],
                    np.where(
                        is_magenta[..., None], a["magenta"],
                        np.where(is_green[..., None], a["green"], a["blue"]),
                    ),
                ),
            )
            hue_hi = np.where(
                is_yellow[..., None], a["bright_yellow"],
                np.where(
                    is_cyan[..., None], a["bright_cyan"],
                    np.where(
                        is_magenta[..., None], a["bright_magenta"],
                        np.where(is_green[..., None], a["bright_green"], a["bright_blue"]),
                    ),
                ),
            )
            hue_color = np.where(
                intensity <= 0.55,
                a["bg"] * (1.0 - intensity / 0.55) + hue_mid * (intensity / 0.55),
                hue_mid * (1.0 - (intensity - 0.55) / 0.45)
                + hue_hi * ((intensity - 0.55) / 0.45),
            )
            out = np.where(non_red[..., None], hue_color, out)

        # Blend specular highlights and white core toward Kitty's foreground.
        hi_mix = np.clip((whiteness - 0.35) / 0.65, 0.0, 1.0)
        out = out * (1.0 - hi_mix) + a["fg"] * hi_mix
        return np.clip(out, 0, 255).astype(np.uint8)


def _rgb_to_ansi16(r: int, g: int, b: int) -> int:
    """Fallback mapping to native ANSI 16-color SGR codes (30-37, 90-97)."""
    mx = max(r, g, b)
    mn = min(r, g, b)
    if mx < 38:
        return 30
    if mx - mn < 28:
        if mx < 115:
            return 90
        if mx < 200:
            return 37
        return 97

    bright = mx >= 165
    thresh = mx * 0.55
    idx = (1 if r >= thresh else 0) | (2 if g >= thresh else 0) | (4 if b >= thresh else 0)
    if idx == 0:
        idx = 1
    return (90 if bright else 30) + idx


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
            CLEAR_SCREEN + HOME + HIDE_CURSOR + DISABLE_AUTOWRAP + ENABLE_MOUSE
        )
        sys.stdout.flush()
        return self

    def __exit__(self, exc_type, exc, tb):
        # Turn off mouse reporting before restoring the normal terminal.
        try:
            sys.stdout.write(
                DISABLE_MOUSE + ENABLE_AUTOWRAP + "\x1b[0m" + SHOW_CURSOR + "\n"
            )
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
    """Non-blocking parser for keys, SGR mouse reports, and OSC palette replies."""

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
            kind = self.buffer[1]

            if kind == "]":
                # OSC sequence: ESC ] ... BEL (\x07) or ST (ESC \)
                bel_idx = self.buffer.find("\x07", 2)
                st_idx = self.buffer.find("\x1b\\", 2)
                if bel_idx != -1 and (st_idx == -1 or bel_idx < st_idx):
                    payload = self.buffer[2:bel_idx]
                    self.buffer = self.buffer[bel_idx + 1:]
                    events.append(("osc", payload))
                    continue
                if st_idx != -1:
                    payload = self.buffer[2:st_idx]
                    self.buffer = self.buffer[st_idx + 2:]
                    events.append(("osc", payload))
                    continue
                if len(self.buffer) > 4096:
                    self.buffer = self.buffer[2:]
                break

            if kind != "[":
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
    palette = KittyPalette()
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

                # Periodically query Kitty's live palette so timed theme changes apply.
                palette.maybe_query(frame_start)

                term = shutil.get_terminal_size((100, 35))
                # Use the entire terminal viewport. Auto-wrap is disabled
                # during the session so the final column cannot scroll the screen.
                cols = max(1, term.columns)
                rows = max(1, term.lines)

                if engine is None or engine_size != (cols, rows):
                    engine = CrimsonEyeEngine(cols=cols, rows=rows)
                    engine_size = (cols, rows)
                    sys.stdout.write(CLEAR_SCREEN)

                # Process mouse, keyboard, and OSC palette replies.
                for event in input_reader.poll():
                    if event[0] == "osc":
                        palette.handle_osc(event[1])
                    elif event[0] == "key":
                        key = event[1]
                        if key == " ":
                            blink_t = 0.0
                            next_blink = t + 3.4 + (math.sin(t * 2.1) + 1.0) * 1.3
                        elif key == "g":
                            glitch_pulse = 1.0
                        elif key == "ESC":
                            return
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

                use_live_palette = palette.ready
                if use_live_palette:
                    mapped_colors = palette.map_frame(colors)

                out = [HOME]
                if use_live_palette:
                    # Smooth true-color gradient derived from Kitty's live palette.
                    for r in range(rows):
                        current_rgb = None
                        line = []
                        for c in range(cols):
                            ch = str(chars[r, c])
                            if ch == " ":
                                line.append(" ")
                                continue
                            rgb = tuple((int(v) // 8) * 8 for v in mapped_colors[r, c])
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
                else:
                    # Native ANSI 16-color fallback while waiting for OSC replies.
                    for r in range(rows):
                        current_sgr = None
                        line = []
                        for c in range(cols):
                            ch = str(chars[r, c])
                            if ch == " ":
                                line.append(" ")
                                continue
                            rv, gv, bv = colors[r, c]
                            sgr = _rgb_to_ansi16(int(rv), int(gv), int(bv))
                            if sgr != current_sgr:
                                line.append(f"\x1b[{sgr}m")
                                current_sgr = sgr
                            line.append(ch)
                        line.append("\x1b[0m\x1b[K")
                        if r != rows - 1:
                            line.append("\r\n")
                        out.append("".join(line))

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