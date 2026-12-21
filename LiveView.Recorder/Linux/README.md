# LiveView.Recorder on Linux

The recorder records the motion of the cameras of its settings file and serves their MJPEG streams to the LiveView camera windows.
It needs no database and no LiveView on the same computer.

## Install

1. Publish it on a computer with the .NET SDK (self-contained: the Linux computer needs no .NET):

   ```sh
   dotnet publish LiveView.Recorder -c Release -r linux-x64 --self-contained -o publish
   ```

   Use `linux-arm64` for a 64-bit ARM computer (e.g. a Raspberry Pi 4 or 5).
2. Copy the `publish` folder to the Linux computer and run `sudo sh install.sh` in it. It
   - creates the `liveview-recorder` system user,
   - copies the files to `/opt/liveview-recorder`,
   - creates `/etc/liveview-recorder/recorder.json` from the sample (an existing one is kept),
   - installs and starts the `liveview-recorder` systemd service.
3. Edit `/etc/liveview-recorder/recorder.json`: the cameras and the folders of the images. The service reads it again when it is saved.
   The folders must be writable by the `liveview-recorder` user (`sudo chown liveview-recorder /srv/video`), and must not be under `/home`, `/usr` or `/etc`.
4. Open the port of the recorder (4445 by default) in the firewall, e.g. `sudo ufw allow 4445/tcp`.
5. In LiveView: General options, Recorder tab: paste the `ConnectionUrl` of `/var/lib/liveview-recorder/registration.json`
   (`sudo cat /var/lib/liveview-recorder/registration.json`).

## Files

| What | Where |
|------|-------|
| Settings | `/etc/liveview-recorder/recorder.json` |
| Certificate and access key | `/var/lib/liveview-recorder/identity.json` (only the service can read it) |
| Connection data for LiveView | `/var/lib/liveview-recorder/registration.json` |
| Log | `journalctl -u liveview-recorder`, and `/var/log/liveview-recorder` |

Deleting `identity.json` creates a new certificate and access key at the next start: LiveView needs the new `ConnectionUrl` then.

## Run by hand

`./LiveView.Recorder --config recorder.json` runs it in the terminal (stop it with Ctrl+C); its files go to `~/.local/share/liveview-recorder` then.
