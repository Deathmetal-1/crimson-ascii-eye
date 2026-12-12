# Crimson ASCII Eye

An interactive 3D spherical Gothic Crimson ASCII Eye that follows your mouse in real time.

Featuring spring-damped gaze physics, dynamic pupil constriction, anatomical eyelids, natural blinking, and optional audio-reactive glitch effects.

Now available in **three formats**:

* **Web / Wallpaper Engine** — 2K/4K GPU-accelerated experience

* **Python Desktop App** — interactive window powered by Python

* **Terminal Edition** — full-screen live mouse tracking in your terminal, with both **crimson red** and **live Kitty palette** modes

## Links

* **Wallpaper Engine (Steam Workshop):** [Crimson ASCII Eye \[2K/4K\]](https://www.google.com/search?q=https%3A%2F%2Fsteamcommunity.com%2Fsharedfiles%2Ffiledetails%2F%3Fid%3D3849944732)

* **Telegram (`larp.archive`):** Updates, interactive ASCII art, and new drops

## Features

### Core Eye Engine

* **3D Spherical Raycasted Gaze** — real 3D normal rotation with spring-damped physics

* **Reactive Pupil & Eyelids** — dynamic pupil constriction, organic blinking, and eyelid shadows

* **Natural Motion** — smooth gaze transitions with inertia and damping

* **Glitch Effects** — optional audio-reactive glitch pulses

### Web / Wallpaper Engine

* **2K / 4K Ready** — up to 64,000 live ASCII symbols

* **GPU-Accelerated Rendering** — pre-rendered glyph atlas designed for smooth 60 FPS performance

* **Wallpaper Engine Customization** through `project.json`:

  * Accent / Iris Color

  * ASCII Detail (`180–400` columns)

  * Eye Size (`0.45–1.15`)

  * Mouse Sensitivity

  * Auto Blink, Blink Speed, and Blink Interval

  * Audio Reactive Glitch

  * Soft / No-Flicker Mode

  * Subtle Code Backdrop

### Terminal Edition

* **Full-Screen Viewport** — fills the terminal cleanly with no on-screen keybind overlay

* **Real-Time Mouse Tracking** — follows your cursor using DEC 1003 all-motion tracking and SGR 1006 mouse reporting

* **Two Color Modes**:

  * **Crimson Red (`crimsoneye`)** — ANSI true-color crimson rendering

  * **Live Kitty Palette (`crimsoneye -c`)** — queries Kitty's live foreground (`OSC 10`), background (`OSC 11`), and 16-color palette (`OSC 4`) every 0.5s (with native ANSI 16-color fallback), so timed theme switchers, `kitten themes`, `pywal`, or `kitty @ set-colors` updates recolor the eye automatically

* **Unified Controls** — mouse look, left-click blink & focus glitch pulse, `Space` blink, `G` glitch pulse, and `Esc` / `Ctrl+C` quit

Tested with **Kitty**. Other modern terminals supporting DEC 1003 and SGR 1006 mouse protocols may work for the standard red variant, including Konsole, GNOME Terminal, and Alacritty.

## Quick Start

### 1. Browser / Wallpaper Engine / Lively Wallpaper

No Python installation required.

**Steam Workshop:**
Subscribe directly [here](https://www.google.com/search?q=https%3A%2F%2Fsteamcommunity.com%2Fsharedfiles%2Ffiledetails%2F%3Fid%3D3849944732).

**Local / Browser:**

1. Download the repository as a ZIP.

2. Extract the files.

3. Open `index.html` in your browser.

4. Press `F11` for fullscreen.

You can also import `index.html` into:

* **Wallpaper Engine:** Open Wallpaper → Open from File

* **Lively Wallpaper:** Import the local HTML wallpaper

### 2. Terminal Edition (Recommended: `crimsoneye` CLI)

#### Installation (`install.sh`)

Creates an isolated `.venv`, installs dependencies from `requirements.txt`, and links the `crimsoneye` command into `~/.local/bin`:

```bash
git clone https://github.com/<your-username>/crimson-ascii-eye.git
cd crimson-ascii-eye
./install.sh
```

If `~/.local/bin` is not already in your `PATH`, add it to `~/.bashrc`:

```bash
echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.bashrc
source ~/.bashrc
```

#### Launch Commands

```bash
crimsoneye      # Crimson red edition
crimsoneye -c   # Live Kitty terminal palette edition
```

*(You can also run the scripts directly after `pip install -r requirements.txt` with `python3 terminal_crimson_eye.py` or `python3 terminal_crimson_eye_palette.py`.)*

#### Controls

| Input | Action | 
| ----- | ----- | 
| Mouse | Look around | 
| Left Click | Blink & focus glitch pulse | 
| Space | Blink | 
| G | Glitch pulse | 
| Esc / Ctrl+C | Quit | 

#### Terminal Compatibility

| Terminal | Standard (`crimsoneye`) | Live Palette (`crimsoneye -c`) | 
| ----- | ----- | ----- | 
| Kitty | Supported | Supported | 
| Konsole | Supported | ANSI 16-color fallback | 
| GNOME Terminal | Supported | ANSI 16-color fallback | 
| Alacritty | Supported | ANSI 16-color fallback | 

*Compatibility can depend on terminal version, configuration, operating system, and whether a multiplexer such as `tmux` is involved. If mouse tracking does not work, verify that DEC 1003 and SGR 1006 mouse reporting are enabled.*

### 3. Python Desktop App

Install dependencies and launch the interactive window:

```bash
pip install -r requirements.txt
python3 crimson_eye.py
```

**Controls:**

| Input | Action | 
| ----- | ----- | 
| Mouse | Look around | 
| Left Click | Blink and trigger focus glitch pulse | 
| Space | Blink | 
| G | Glitch pulse | 
| Esc | Quit | 

## Project Structure

```text
crimson-ascii-eye/
│
├── index.html                        # Web / Wallpaper Engine version
├── crimson_eye.py                    # Core engine & Python desktop application
├── terminal_crimson_eye.py           # Terminal edition (crimson red)
├── terminal_crimson_eye_palette.py   # Terminal edition (live Kitty palette)
├── crimsoneye_cli.py                 # CLI entrypoint (`crimsoneye` / `crimsoneye -c`)
│
├── pyproject.toml                    # Package metadata & console script config
├── requirements.txt                  # Python dependencies
├── install.sh                        # Linux one-command installer
├── project.json                      # Wallpaper Engine properties
├── preview.jpg                       # Project preview
└── LICENSE                           # MIT License
```

*The exact file structure may vary depending on the repository version.*

## License

This project is licensed under the [MIT License](https://www.google.com/search?q=LICENSE).
