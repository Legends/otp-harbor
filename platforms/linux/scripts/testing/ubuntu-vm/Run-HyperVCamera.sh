#!/usr/bin/env bash
set -euo pipefail

port=${1:?Specify the loopback forwarding port.}
device=/dev/video42

for tool in ffmpeg gdbus pw-cli pw-dump python3 ss systemd-run; do
    command -v "$tool" >/dev/null || { printf 'Missing Ubuntu command: %s\n' "$tool" >&2; exit 1; }
done

if [[ ! -c $device || $(cat /sys/class/video4linux/video42/name) != OTP-Harbor-test || ! -r $device || ! -w $device ]]; then
    printf 'Prepare %s in the Ubuntu desktop terminal as documented in the desktop test guide.\n' "$device" >&2
    exit 1
fi

[[ $port =~ ^[0-9]+$ ]]

export XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/run/user/$(id -u)}
export DBUS_SESSION_BUS_ADDRESS=${DBUS_SESSION_BUS_ADDRESS:-unix:path=$XDG_RUNTIME_DIR/bus}

# Reject an sshd configuration that publishes the forwarded port on other interfaces.
listeners=$(ss -H -ltn "sport = :$port" | awk '{print $4}')
if [[ $listeners != "127.0.0.1:$port" ]]; then
    printf 'The Ubuntu SSH forwarding socket must listen only on 127.0.0.1.\n' >&2
    exit 1
fi

feeder=
publisher=
cleanup() {
    if [[ -n $publisher ]]; then kill "$publisher" 2>/dev/null || :; fi
    if [[ -n $feeder ]]; then kill "$feeder" 2>/dev/null || :; fi
    if [[ -n $publisher ]]; then wait "$publisher" 2>/dev/null || :; fi
    if [[ -n $feeder ]]; then wait "$feeder" 2>/dev/null || :; fi
}
trap cleanup EXIT
trap 'exit 0' TERM
trap 'exit 130' INT
trap 'exit 129' HUP

feed_camera() {
    for attempt in {1..60}; do
        if { exec 3<>"/dev/tcp/127.0.0.1/$port"; } 2>/dev/null; then
            # JPEG avoids DMA-BUF allocation on the loopback driver.
            exec ffmpeg -nostdin -hide_banner -loglevel error \
                -analyzeduration 1000000 -probesize 200000 -f mpegts -i pipe:3 \
                -map 0:v:0 -an -c:v mjpeg -q:v 3 -threads:v 1 -pix_fmt yuvj422p -f v4l2 "$device"
        fi
        sleep 0.25
    done
    printf 'Could not connect to the Windows camera stream.\n' >&2
    return 1
}

printf 'LISTENING\n'
feed_camera &
feeder=$!

format=/sys/class/video4linux/video42/format
for attempt in {1..60}; do
    if [[ $(cat "$format") == MJPG:* ]]; then break; fi
    kill -0 "$feeder" 2>/dev/null || exit 1
    sleep 0.25
done
if [[ $(cat "$format") != MJPG:* ]]; then
    printf 'The webcam stream did not reach %s in MJPEG format.\n' "$device" >&2
    exit 1
fi

# Keep the PipeWire client alive for as long as it owns the temporary camera node.
node_name="otp-harbor-hyperv-camera-$$"
coproc camera_publisher {
    exec pw-cli >/dev/null 2> >(grep --line-buffered -Ev '^Error: "unsupported type PipeWire:Interface:(SecurityContext|Profiler)"$' >&2)
}
publisher=$camera_publisher_PID
printf 'create-node spa-node-factory { factory.name=api.v4l2.source api.v4l2.path=%s media.class=Video/Source media.role=Camera node.name=%s node.description="OTP Harbor Hyper-V Camera" }\n' \
    "$device" "$node_name" >&"${camera_publisher[1]}"

for attempt in {1..30}; do
    if ! kill -0 "$feeder" "$publisher" 2>/dev/null; then
        printf 'The Ubuntu camera feeder or PipeWire publisher exited.\n' >&2
        exit 1
    fi
    if pw-dump | python3 -c '
import json, sys
nodes = json.load(sys.stdin)
sys.exit(not any(node.get("info", {}).get("props", {}).get("node.name") == sys.argv[1] for node in nodes))
' "$node_name" && [[ $(gdbus call --session --timeout 2 --dest org.freedesktop.portal.Desktop \
        --object-path /org/freedesktop/portal/desktop --method org.freedesktop.DBus.Properties.Get \
        org.freedesktop.portal.Camera IsCameraPresent) == '(<true>,)' ]]; then
        printf 'READY\n'
        wait -n "$feeder" "$publisher"
        exit
    fi
    sleep 0.3
done

printf 'The Ubuntu Camera portal did not see the temporary loopback source.\n' >&2
exit 1
