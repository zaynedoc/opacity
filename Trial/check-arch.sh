#!/usr/bin/env bash
# Run from the extracted linux-x64 trial folder on an Arch desktop.
set -euo pipefail
cd "$(dirname "$(realpath "$0")")"
[[ -f Opacity.Trial.dll ]] || { echo "Extract the trial first." >&2; exit 1; }
command -v dotnet >/dev/null
command -v ffmpeg >/dev/null
results=$(mktemp -d "${TMPDIR:-/tmp}/opacity-results-XXXXXXXX")
echo "Results: $results"
{
    uname -rm
    grep '^MemTotal:' /proc/meminfo
    grep -m1 '^model name' /proc/cpuinfo || true
    echo "Session: ${XDG_SESSION_TYPE:-unknown}"
    pacman -Q dotnet-runtime-10.0 mpv libvlc vlc-plugins-base vlc-plugin-ffmpeg vlc-plugin-pulse
} >"$results/environment.txt"
for backend in vlc mpv; do
    timeout 60 dotnet Opacity.Trial.dll --engine="$backend" --verify 2>&1 | tee "$results/$backend-audio.txt"
    for mode in default software; do
        target="$results/$backend-$mode"
        opts=()
        if [[ $mode == software ]]; then opts+=(--software); fi
        timeout 120 dotnet Opacity.Trial.dll --engine="$backend" --capture="$target" "${opts[@]}" 2>&1 | tee "$target.txt"
        [[ $(find "$target" -name '*.png' | wc -l) == 18 ]]
    done
done
echo "Completed all checks. Local results: $results"
