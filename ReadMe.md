# LiveView Application Documentation

## Overview

The application can be started with the `LiveView.exe`. When you want to show a full-screen camera application on a display device, it will start the `CameraApp.exe`.

You can create predefined grids in the LiveView application, which can be shown in a Sequence application (`Sequence.exe`) continuously, or multiple grids with specific timings for each grid.

In a grid, you can display one or more cameras.

How to add, watch and record a camera, step by step: [Adding and recording cameras](Documentation/Adding%20cameras.md).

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
    <add key="LiveView.Server.IpAddress" value="192.168.0.134" />
    <add key="LiveView.Server.ListenerPort" value="4444" />
  </appSettings>
</configuration>
```

### Configuration Parameters

- **LiveView.Server.IpAddress**: The IP address of the LiveView machine.
- **LiveView.Server.ListenerPort**: The port where LiveView listens for connections.
- **StartCameras**: A JSON list of the video sources and video files that should be started.
  - Example: `<add key="StartCameras" value="[&quot;1&quot;]" />` starts the video source with index `1`.
  - Alternatively, a specific video file can be started by providing the file path, with `\\` for every `\`.
  - `[]` starts none.

### The agent of the LiveView computer

LiveView can start the agent of its own computer, so the webcams and the desktop of this computer can be watched like those of the others.

1. Turn on **Options > General options > General > Start agent on this computer when program starts** (off by default).
2. Restart LiveView. The agent starts without a window, and stops with LiveView.
3. To share the screens as cameras, open **Main > Server and camera management**, select the agent of this computer under **Agents** (or its "Screen cameras: not available" line), press **Modify**, and set a password of 8-32 characters.

Where its settings come from:

| Setting | Source |
|---|---|
| Address of LiveView, database, camera stream password | This LiveView, whatever `LiveView.Agent.dll.config` says. |
| Password of the screen cameras | The one set with **Modify**. When it is empty, `ScreenCameras.Password` of `LiveView.Agent.dll.config`. When that is empty too, the screens are not shared as cameras. |
| Everything else (`StartCameras`, the other `ScreenCameras` settings) | `LiveView.Agent.dll.config`. |

- **Modify** needs the permission to change the general options. The password is stored encrypted in the database, and a running agent restarts with it at once, so its cameras stop for a few seconds. Set the new password in the cameras that show the screens, and in `recorder.json`, too.
- The password of the agent of another computer, or of one started by hand, cannot be set here: it is in the `LiveView.Agent.dll.config` next to that agent.
- A webcam in `StartCameras` is in use while the agent runs, so other programs may not be able to open it. Set `[]` to share no webcam.
- The agent also runs a VNC server, as on every computer, even when the screens are not shared as cameras: the desktop can be seen and controlled with it. It accepts connections from the network too, with a new random password at every start, which LiveView gets by itself.
- It is not started when this user already runs an agent on the computer. The reason is in the Log viewer.

### What is available

**Main > Server and camera management** shows what runs, and follows the changes while it is open:

| Under | Line | Meaning |
|---|---|---|
| **Agents** | `OFFICE (192.168.0.20:50123)` | A connected agent: the name of its computer and its address. The lines below are under it. |
| | `0` | A webcam or a video file it shares (`StartCameras`). |
| | `http://127.0.0.1:4447/screen/1` | A screen camera, the user name is `screen`. Those of another computer are listed only when they can be reached from here (`ScreenCameras.IpAddress`). |
| | `VNC: 192.168.0.20:50124` | Its desktop, for **Tools > VNC client**. |
| | `Screen cameras: not available` | Only at the agent that LiveView started: they have no password, or they could not be started (e.g. their port is in use, see the Log viewer). |
| | `Agent of this computer: Starting...` or `Not running` | The agent of the LiveView computer has not connected yet, is turned off, or has stopped. |
| **Web server** | `https://192.168.0.10:7125/mobile/` | The address to open on the phone ([LiveView on a phone](#liveview-on-a-phone)). |
| | `Starting...` or `Not running` | The web server is not available yet, is turned off, or has stopped. |

When something has stopped or could not start, the tooltip of its "Not running" line is the reason. It is in the Log viewer too.

---

## The screens of a computer as cameras

`LiveView.Agent.exe` can share the Windows screens of the computer it runs on as IP cameras (MJPEG streams), so LiveView shows them and the recorder records them like any other camera. It is off until it has a password. For the agent that LiveView starts, [set it in LiveView](#the-agent-of-the-liveview-computer). Everything else, and the password of an agent started in another way, is in `LiveView.Agent.dll.config`; restart the agent after a change:

| Setting | Meaning |
|---|---|
| `ScreenCameras.Password` | The password of the cameras. Empty: the screens are not shared. |
| `ScreenCameras.IpAddress` | `127.0.0.1` (default): only the programs of this computer can watch them. `0.0.0.0`: other computers too. |
| `ScreenCameras.Port` | 4447 by default. |
| `ScreenCameras.FPS` | Images per second, 4 by default. |
| `ScreenCameras.MaxWidth` | A wider picture is made smaller to this width. 0 (default): the size of the screen. |

- `http://127.0.0.1:4447/screen/1` is one screen. The number is the one in the name Windows gives it (`\\.\DISPLAY1`), it may differ from the one in the display settings, and the numbers may have gaps. The agent writes the addresses to the log when it starts.
- `http://127.0.0.1:4447/screens` is every screen in one picture, as they are placed on the desktop.
- `http://127.0.0.1:4447/program/notepad` is the window of a program, see below.
- The user name is `screen`. In LiveView add it as a camera with this user name and password, the full screen mode `MortoGraphy`, and the stream URL `http://{username}:{password}@127.0.0.1:4447/screen/1`: the user name and the password are sent only when they are in the URL ([step by step](Documentation/Adding%20cameras.md#7-example-a-screen-or-a-program-of-this-computer)). To record it, add it to `recorder.json` with the same `Url`, `UserName` and `Password`.
- The recorder saves the motion: a screen that does not change is not recorded. A small change (e.g. typing) is below the usual threshold, a lower `MinimumChangedPercent` of the camera records that too.
- While the computer is locked, or the screen is not connected, there is no picture.
- The connection is not encrypted, like the one of most cameras. Do not use the password of anything else, and use `0.0.0.0` only in a network you trust.

### The window of a program as a camera

Set `ScreenCameras.Programs` to the names of the programs that may be watched, e.g. `notepad;chrome`, or to `*` for every program. It is empty by default: no program can be watched.

- `http://127.0.0.1:4447/program/notepad` is the window of Notepad, also when other windows cover it. When the program has several windows, it is the biggest one. After the program is started again, the picture comes back by itself: use this one for recording.
- `http://127.0.0.1:4447/program/1234` is the program with the process id 1234 (see the Details tab of the Task Manager), for when the same program runs more than once. Its name has to be in the setting too. The id is another one at every start of the program.
- There is no picture while the program does not run, or its window is minimized. The mouse pointer and the sound are not in it, and protected videos are black.
- While the window is being resized, its picture keeps the old size with black bars. Two seconds later it takes the new one, and the recorder continues the video in a new file.

To record the screen of another computer without the recorder, open it with the VNC client of LiveView and press "Start recording": the video goes to the `LiveView` folder of the Videos of the user. It contains what arrives while the window is open; when the size of the remote screen changes, it continues in a new file.

### The screens as webcams

On Windows 11 the agent can also add the screens to Windows as webcams, which Teams, Zoom, the browsers and other applications can choose. Set `ScreenCameras.Webcams` to the numbers of the screens, `all` (every screen in one picture) and programs, e.g. `1;all;program/notepad`. Their names are `LiveView screen 1`, `LiveView screens` and `LiveView notepad`; Windows puts "Windows Virtual Camera" after them.

- They exist while the agent runs, only for the user who runs it. This setting needs no `ScreenCameras.Password` and no `ScreenCameras.Programs`: every application that may use the camera of this user can see these screens and programs.
- The picture is 1920 x 1080, with black bars when the screen has another shape, and changes at most 10 times a second. The screen is captured only while an application uses the webcam.
- The webcam itself is `LiveView.Webcam.dll`, loaded by the Camera Frame Server service of Windows. The installer registers it. After building it from the source, register it once from an administrator command prompt: `regsvr32 LiveView.Webcam.dll` (services of Windows load it from there: put it into a folder that they can read and only administrators can write, so not under `C:\Users`).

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
2. Turn on "Start web server when program starts" in the general options (General tab, off by default) and restart LiveView: it starts the web server too, and the web server stops with LiveView. The address to open on the phone (`https://...:7125/mobile/`) is in the server and camera management under **Web server**, and so is the reason when the web server cannot run (e.g. the port is in use). Both are in the Log Viewer too. The ASP.NET Core Runtime 11 (x86) must be installed.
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