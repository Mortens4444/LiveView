# LiveView Application Documentation

## Overview

The application can be started with the `LiveView.exe`. When you want to show a full-screen camera application on a display device, it will start the `CameraApp.exe`.

You can create predefined grids in the LiveView application, which can be shown in a Sequence application (`Sequence.exe`) continuously, or multiple grids with specific timings for each grid.

In a grid, you can display one or more cameras.

---

## LiveView.Agent.exe

### Configuration

The `LiveView.Agent.exe` uses an `App.config` file for its settings. Below is an example configuration:

```xml
<?xml version="1.0" encoding="utf-8" ?>
<configuration>
  <connectionStrings configProtectionProvider="DataProtectionConfigurationProvider">
    <EncryptedData>
      <CipherData>
        <CipherValue>....</CipherValue>
      </CipherData>
    </EncryptedData>
  </connectionStrings>
  <appSettings>
    <add key="StartCameras" value="[&quot;0&quot;,&quot;E:\\Video\\Natasha Bedingfield - Pocketful of Sunshine (Official Video).mp4&quot;]" />
    <add key="LiveViewServer.IpAddress" value="192.168.0.134" />
    <add key="LiveViewServer.ListenerPort" value="4444" />
  </appSettings>
</configuration>
```

### Configuration Parameters

- **LiveViewServer.IpAddress**: The IP address of the LiveView machine.
- **LiveViewServer.ListenerPort**: The port where LiveView listens for connections.
- **StartCameras**: Specifies which video files or video sources should be started.
  - Example: `<add key="StartCameras" value="1" />` starts the video source with index `1`.
  - Alternatively, a specific video file can be started by providing the file path.

---

## Usage

- **LiveView.exe**: The main application to manage and view live camera feeds.
- **CameraApp.exe**: The full-screen camera viewer, automatically started when needed.
- **Sequence.exe**: Manages the predefined grids and sequences for display.
- **LiveView.Agent.exe**: Handles background processing and configurations for video sources.

---

## Placeholders in camera URLs

The stream URL and the custom commands of a camera (camera properties) can hold `{username}`, `{password}` and `{ip_address}` instead of the real ones, e.g. `rtsp://{username}:{password}@{ip_address}/stream` or `http://{ip_address}/ptz.cgi?command=left&user={username}&pwd={password}`.

- The URL is stored, shown and exported with the placeholders. LiveView puts in the username and the password (URL encoded) and the IP address of the camera only when it connects to the camera.
- The recorder service does not know them: `recorder.json` has its own `UserName` and `Password`.

---

## LiveView on a phone

`LiveView.WebApi` has a page for phones (Android and iPhone, in the browser): the cameras of the user, their live picture, PTZ and presets.

1. LiveView must use the SQL Server database (not the in-memory mode).
2. Turn on "Start web server when program starts" in the general options (General tab, off by default) and restart LiveView: it starts the web server too, and the web server stops with LiveView. The address to open on the phone (`https://...:7125/mobile/`) is in the Log Viewer, and so is the reason when the web server cannot run (e.g. the port is in use). The ASP.NET Core Runtime 11 (x86) must be installed.
3. If the phone cannot reach it, let the port in once, as administrator: `New-NetFirewallRule -DisplayName 'LiveView phone access' -Direction Inbound -Protocol TCP -LocalPort 7125 -Profile Private -Action Allow`
4. The phone warns about the certificate once: LiveView makes it itself, accept it. Log in with a LiveView user (again after every restart of LiveView).
5. "Add to Home screen" in the menu of the browser makes an icon for it.

- For development it can be started without LiveView: `powershell -ExecutionPolicy Bypass -File "LiveView.WebApi\Start phone access.ps1"`. It uses the connection string in `LiveView.WebApi\App.config` and the development certificate of .NET.
- The permissions are the same as in LiveView: only the cameras of the user's groups are listed, and PTZ needs the pan, tilt, zoom and preset permissions.
- Only cameras with an HTTP(S) MJPEG stream can be watched on a phone, through the recorder when it serves the camera. RTSP, video server and agent cameras cannot.
- PTZ and presets use the custom commands of the camera (camera properties).
- Away from home use a VPN (e.g. WireGuard or Tailscale). Do not open the port on the router.

---

This document serves as a reference for setting up and configuring the LiveView application and its components.