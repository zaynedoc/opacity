#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$(realpath "$0")")"
command -v dotnet >/dev/null
command -v ffmpeg >/dev/null
dir=$(mktemp -d)
echo "Results in $dir"
{
  uname -rm
  printf 'Session %s\n' "${XDG_SESSION_TYPE:-unknown}"
  grep '^MemTotal:' /proc/meminfo
  grep -m1 '^model name' /proc/cpuinfo || true
  pacman -Q dotnet-runtime-10.0 libvlc vlc-plugins-base vlc-plugin-ffmpeg vlc-plugin-pulse
} >"$dir/environment.txt"
timeout 100 ./Opacity.Desktop --verify="$dir/verify" 2>&1 | tee "$dir/audio.txt"
./Opacity.Desktop --reopen="$dir/verify" 2>&1 | tee "$dir/reopen.txt"
timeout 120 ./Opacity.Desktop --sample="$dir/short" "$@" 2>&1 | tee "$dir/sample.txt"
test -s "$dir/short/samples.csv"
echo "Samples in $dir/short/samples.csv"
