#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ "${1:-}" != --private ]]; then
  exec dbus-run-session -- bash "$0" --private "$@"
fi
shift
export XDG_RUNTIME_DIR="$(mktemp -d)"
export PIPEWIRE_RUNTIME_DIR="$XDG_RUNTIME_DIR" ARS_PRIVATE_AUDIO_TEST=1
export XDG_STATE_HOME="$XDG_RUNTIME_DIR/state" XDG_CONFIG_HOME="$XDG_RUNTIME_DIR/config"
export GIO_USE_VFS=local
unset PIPEWIRE_REMOTE
mkdir -p "$XDG_CONFIG_HOME/wireplumber/wireplumber.conf.d"
cat > "$XDG_CONFIG_HOME/wireplumber/wireplumber.conf.d/99-virtual-only.conf" <<'EOF'
wireplumber.profiles = {
  main = {
    monitor.alsa = disabled
    monitor.alsa-midi = disabled
    monitor.bluez = disabled
    monitor.bluez-midi = disabled
    monitor.libcamera = disabled
    monitor.v4l2 = disabled
  }
}
EOF
cleanup() {
  if [[ -n "$wp" ]]; then kill "$wp" 2>/dev/null || true; fi
  kill "$pw" 2>/dev/null || true
  wait || true
  python3 -c 'import shutil,sys; shutil.rmtree(sys.argv[1])' "$XDG_RUNTIME_DIR"
}
pipewire >"$XDG_RUNTIME_DIR/pipe.log" 2>&1 &
pw=$!
wp=""
trap cleanup EXIT
# Wait until the private socket accepts connections. Starting WirePlumber
# before this point can leave a running graph without a session manager.
for i in {1..40}; do
  if pw-cli info 0 >/dev/null 2>&1; then break; fi
  sleep .1
done
pw-cli info 0 >/dev/null || { cat "$XDG_RUNTIME_DIR/pipe.log"; exit 1; }
wireplumber >"$XDG_RUNTIME_DIR/wire.log" 2>&1 &
wp=$!
sleep .7
kill -0 "$wp" || { cat "$XDG_RUNTIME_DIR/wire.log"; exit 1; }
if [[ -n "${ARS_QUANTUM:-}" ]]; then
  pw-metadata -n settings 0 clock.force-quantum "$ARS_QUANTUM"
fi
if ! "${1:-src/Desktop/bin/Debug/net11.0/AudioRelaySharp}" --check-pipewire "${2:-5}" "${@:3}"; then
  tail -n 15 "$XDG_RUNTIME_DIR/"*.log
  exit 1
fi
