#!/bin/sh
# Installs LiveView.Recorder as the systemd service liveview-recorder. Run it as root from the publish folder:
#   dotnet publish LiveView.Recorder -c Release -r linux-x64 --self-contained -o publish
#   cd publish && sudo sh install.sh
# An existing /etc/liveview-recorder/recorder.json is kept.
set -eu

TARGET=/opt/liveview-recorder
SOURCE=$(cd "$(dirname "$0")" && pwd)

if ! id liveview-recorder >/dev/null 2>&1; then
    useradd --system --no-create-home --shell /usr/sbin/nologin liveview-recorder
fi

if systemctl is-active --quiet liveview-recorder; then
    systemctl stop liveview-recorder
fi

mkdir -p "$TARGET"
cp -R "$SOURCE"/. "$TARGET"/
chmod 755 "$TARGET/LiveView.Recorder"

# The settings hold the camera passwords: readable only by root and the service.
install -d -m 0750 -o root -g liveview-recorder /etc/liveview-recorder
if [ ! -f /etc/liveview-recorder/recorder.json ]; then
    install -m 0640 -o root -g liveview-recorder "$TARGET/recorder.sample.json" /etc/liveview-recorder/recorder.json
    echo "Edit /etc/liveview-recorder/recorder.json (cameras, folders); the recorder reads it again when it is saved."
fi

install -m 0644 "$TARGET/liveview-recorder.service" /etc/systemd/system/liveview-recorder.service
systemctl daemon-reload
systemctl enable --now liveview-recorder
systemctl --no-pager status liveview-recorder || true
echo "LiveView on another computer needs the ConnectionUrl of /var/lib/liveview-recorder/registration.json (General options, Recorder)."
