# Crimson ASCII Eye

An interactive 3D spherical Gothic Crimson ASCII Eye that follows your mouse in real time.

Featuring spring-damped gaze physics, dynamic pupil constriction, anatomical eyelids, natural blinking, and optional audio-reactive glitch effects.

Now available in **three formats**:

- **Web / Wallpaper Engine** — 2K/4K GPU-accelerated experience
- **Python Desktop App** — interactive window powered by Python
- **Terminal Edition** — live mouse tracking rendered directly in your terminal

![Crimson ASCII Eye Preview](preview.jpg)

---

## Links

- **Wallpaper Engine (Steam Workshop):** [Crimson ASCII Eye [2K/4K]](https://steamcommunity.com/sharedfiles/filedetails/?id=3849944732)
- **Telegram (`larp.archive`):** Updates, interactive ASCII art, and new drops

---

## Features

### Core Eye Engine

- **3D Spherical Raycasted Gaze** — real 3D normal rotation with spring-damped physics
- **Reactive Pupil & Eyelids** — dynamic pupil constriction, organic blinking, and eyelid shadows
- **Natural Motion** — smooth gaze transitions with inertia and damping
- **Glitch Effects** — optional audio-reactive glitch pulses

### Web / Wallpaper Engine

- **2K / 4K Ready** — up to 64,000 live ASCII symbols
- **GPU-Accelerated Rendering** — pre-rendered glyph atlas designed for smooth 60 FPS performance
- **Wallpaper Engine Customization** through `project.json`:
  - Accent / Iris Color
  - ASCII Detail (`180–400` columns)
  - Eye Size (`0.45–1.15`)
  - Mouse Sensitivity
  - Auto Blink, Blink Speed, and Blink Interval
  - Audio Reactive Glitch
  - Soft / No-Flicker Mode
  - Subtle Code Backdrop

### Terminal Edition

- **Real-Time Mouse Tracking** — the eye follows your cursor directly inside the terminal
- **ANSI True Color Rendering** — crimson-colored ASCII output
- **Smooth Gaze Movement** — uses the original eye engine's physics
- **Mouse Interaction** — left-click to blink and trigger a reaction
- **Keyboard Controls** — optional blink and glitch triggers
- **Terminal Mouse Protocols** — uses DEC 1003 all-motion tracking and SGR 1006 mouse reporting

Tested with **Kitty**. Other modern terminals supporting the required mouse protocols may work, including Konsole, GNOME Terminal, and Alacritty.

---

## Quick Start

### 1. Browser / Wallpaper Engine / Lively Wallpaper

No Python installation required.

**Steam Workshop:**
Subscribe directly [here](https://steamcommunity.com/sharedfiles/filedetails/?id=3849944732).

**Local / Browser:**

1. Download the repository as a ZIP.
2. Extract the files.
3. Open `index.html` in your browser.
4. Press `F11` for fullscreen.

You can also import `index.html` into:

- **Wallpaper Engine:** Open Wallpaper → Open from File
- **Lively Wallpaper:** Import the local HTML wallpaper

### 2. Python Desktop App

Install dependencies and launch the interactive window:

```bash
pip install -r requirements.txt
python crimson_eye.py
```

**Controls:**

| Input | Action |
|---|---|
| Mouse | Look around |
| Left Click | Blink and trigger focus glitch pulse |
| Space | Blink |
| G | Glitch pulse |
| Esc | Quit |

### 3. Terminal Edition

Run the eye directly inside a compatible terminal emulator.

**Requirements:**

- Python 3
- A terminal with ANSI true-color support
- Mouse tracking support for DEC 1003 and SGR 1006 protocols

**Launch:**

```bash
python terminal_crimson_eye.py
```

**Controls:**

| Input | Action |
|---|---|
| Mouse Movement | Track cursor position |
| Left Click | Blink and trigger a reaction |
| Space | Blink |
| G | Glitch pulse |
| Q / Esc | Quit |

**Terminal compatibility:**

| Terminal | Expected Support |
|---|---|
| Kitty | Supported |
| Konsole | Supported |
| GNOME Terminal | Supported |
| Alacritty | Supported |

*Compatibility can depend on terminal version, configuration, operating system, and whether a multiplexer such as tmux is involved.*

**Important:** The terminal version uses mouse-reporting escape sequences. If mouse tracking does not work, check that your terminal supports DEC 1003 and SGR 1006 mouse reporting.

---

## Project Structure

```text
crimson-ascii-eye/
│
├── index.html                 # Web / Wallpaper Engine version
├── crimson_eye.py             # Python desktop application
├── terminal_crimson_eye.py    # Terminal edition with mouse tracking
│
├── requirements.txt           # Python dependencies
├── project.json               # Wallpaper Engine properties
├── preview.jpg                # Project preview
└── LICENSE                    # MIT License
```

*The exact file structure may vary depending on the repository version.*

---

## License

This project is licensed under the [MIT License](LICENSE).

