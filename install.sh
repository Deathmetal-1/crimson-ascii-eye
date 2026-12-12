#!/usr/bin/env bash
set -e

python3 -m venv .venv
.venv/bin/pip install --upgrade pip
.venv/bin/pip install -r requirements.txt
.venv/bin/pip install --no-deps .

mkdir -p "$HOME/.local/bin"
ln -sf "$(pwd)/.venv/bin/crimsoneye" "$HOME/.local/bin/crimsoneye"

echo "Installed! Make sure ~/.local/bin is in your PATH, then run:"
echo "  crimsoneye      # crimson red"
echo "  crimsoneye -c   # live Kitty palette"
