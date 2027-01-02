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
2. Restart LiveView, or [start the agent](#starting-and-stopping-them) at once. It has no window, and stops with LiveView.
3. To share the screens as cameras, open **Main > Server and camera management**, select the agent of this computer under **Agents** (or its "Screen cameras: not available" line), press **Modify**, and set a password of 8-32 characters.

Where its settings come from:

| Setting | Source |
|---|---|
| Address of LiveView, database, camera stream password | This LiveView, whatever `LiveView.Agent.dll.config` says. |
| Password of the screen cameras | The one set with **Modify**. When it is empty, `ScreenCameras.Password` of `LiveView.Agent.dll.config`. When that is empty too, the screens are not shared as cameras. |
| Microphone | **Its sound has the microphone of this computer too** next to the box of step 1 (off by default), whatever `ScreenCameras.Microphone` says. See [the sound](#the-sound-of-the-computer). |
| Compressed pictures | **The agent compresses its pictures (slow network)** on the same tab (off by default), whatever `ImageCaptureServer.Compress` says. See [the pictures of the agents](#the-pictures-of-the-agents). |
| Everything else (`StartCameras`, the other `ScreenCameras` settings) | `LiveView.Agent.dll.config`. |

- **Modify** needs the permission to change the general options. The password is stored encrypted in the database, and a running agent restarts with it at once, so its cameras stop for a few seconds. Set the new password in the cameras that show the screens, and in `recorder.json`, too.
- The password of the agent of another computer, or of one started by hand, cannot be set here: it is in the `LiveView.Agent.dll.config` next to that agent.
- A webcam in `StartCameras` is turned on only while somebody watches its picture (a window, the map, the license plate recognition), and a few seconds longer; it takes 1-2 seconds until the first picture. Other programs may not be able to open it meanwhile. Set `[]` to share no webcam.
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
| **LiveView server** | `Port: 4444 (192.168.0.10)` | The port of this LiveView (`LiveView.Server.ListenerPort`) and the addresses of its computer. The sequences, the camera windows and the agents connect to it, and LiveView controls them through it. The status bar of the main window shows it too (`0.0.0.0:4444`: on every address of the computer). |
| | `Sequence: Night (127.0.0.1:50125)` | A running sequence (`Sequence.exe`) and the address it has connected from. The process ID is in the tooltip. |
| | `Camera: Gate (127.0.0.1:50126)` | An open camera window (`CameraApp.exe`). The cameras inside a sequence are not listed one by one. |
| | `Not running` | The port was in use when LiveView started: it cannot control the sequences and the cameras, and the agents cannot connect. |
| **VNC clients** | `192.168.0.20:5900` | An open window of **Tools > VNC client**, and the computer it shows. |

When something has stopped or could not start, the tooltip of its "Not running" line is the reason. It is in the Log viewer too.

### Starting and stopping them

The web server and the agent of the LiveView computer can be started, stopped and restarted like a service: select one of their lines in **Main > Server and camera management** (or **Web server** itself), and press **Start**, **Stop** or **Restart**.

- It needs the permission to change the general options.
- The buttons do not change the general options: these decide what starts with LiveView the next time. What is turned off there can be started here too, and it stops with LiveView.
- Whoever uses the web server on a phone has to log in again after it was restarted.
- The agents of other computers, and one that was started by hand, cannot be started or stopped here.

---

### The pictures of the agents

The agents send the pictures of their video sources and of their desktop (VNC) as JPEG. They can also compress them more (WebP): it is about half as much data, but it takes several times as much processor time, and fewer pictures arrive in a second, so it is only for slow networks. It is off by default everywhere:

- The agent of the LiveView computer: **Options > General options > General > The agent compresses its pictures (slow network)**, the agent restarts with it.
- The other agents: `ImageCaptureServer.Compress` in `LiveView.Agent.dll.config`, restart the agent after a change.
- The phone app: **Compress the pictures** in its settings.

LiveView shows both. An older LiveView (before 2026-12-29) only shows the compressed ones: update LiveView before its agents and the phone app, or turn the compression on. The [screen cameras](#the-screens-of-a-computer-as-cameras) always send JPEG.

## The screens of a computer as cameras

`LiveView.Agent.exe` can share the Windows screens of the computer it runs on as IP cameras (MJPEG streams), so LiveView shows them and the recorder records them like any other camera. It is off until it has a password. For the agent that LiveView starts, [set it in LiveView](#the-agent-of-the-liveview-computer). Everything else, and the password of an agent started in another way, is in `LiveView.Agent.dll.config`; restart the agent after a change:

| Setting | Meaning |
|---|---|
| `ScreenCameras.Password` | The password of the cameras. Empty: the screens are not shared. |
| `ScreenCameras.IpAddress` | `127.0.0.1` (default): only the programs of this computer can watch them. `0.0.0.0`: other computers too. |
| `ScreenCameras.Port` | 4447 by default. |
| `ScreenCameras.FPS` | Images per second, 4 by default. |
| `ScreenCameras.MaxWidth` | A wider picture is made smaller to this width. 0 (default): the size of the screen. |
| `ScreenCameras.Sound` | `true` (default): the sound of the computer can be recorded with the picture, see [below](#the-sound-of-the-computer). |
| `ScreenCameras.Microphone` | `true`: the microphone is in that sound too. `false` by default. |

- `http://127.0.0.1:4447/screen/1` is one screen. The number is the one in the name Windows gives it (`\\.\DISPLAY1`), it may differ from the one in the display settings, and the numbers may have gaps. The agent writes the addresses to the log when it starts.
- `http://127.0.0.1:4447/screens` is every screen in one picture, as they are placed on the desktop.
- `http://127.0.0.1:4447/program/notepad` is the window of a program, see below.
- The user name is `screen`. In LiveView select a video server (e.g. `localhost`) in the server and camera management: **New camera** offers the screens of the connected agents, and sets the address, the user name and the password of the new camera (the password only for the agent of this computer). By hand: a camera with this user name and password, the full screen mode `MortoGraphy`, and the stream URL `http://{username}:{password}@127.0.0.1:4447/screen/1` ([step by step](Documentation/Adding%20cameras.md#7-example-a-screen-or-a-program-of-this-computer)). To record it, add it to `recorder.json` with the same `Url`, `UserName` and `Password`.
- The recorder saves the motion: a screen that does not change is not recorded. A small change (e.g. typing) is below the usual threshold, a lower `MinimumChangedPercent` of the camera records that too.
- While the computer is locked, or the screen is not connected, there is no picture.
- A camera window that is in full screen on the screen it shows is left out of the picture (Windows 10 2004 or newer), otherwise it would only see itself: what is behind it is shown.
- The connection is not encrypted, like the one of most cameras. Do not use the password of anything else, and use `0.0.0.0` only in a network you trust.

### The window of a program as a camera

Set `ScreenCameras.Programs` to the names of the programs that may be watched, e.g. `notepad;chrome`, or to `*` for every program. It is empty by default: no program can be watched.

- `http://127.0.0.1:4447/program/notepad` is the window of Notepad, also when other windows cover it. When the program has several windows, it is the biggest one. After the program is started again, the picture comes back by itself: use this one for recording.
- `http://127.0.0.1:4447/program/1234` is the program with the process id 1234 (see the Details tab of the Task Manager), for when the same program runs more than once. Its name has to be in the setting too. The id is another one at every start of the program.
- There is no picture while the program does not run, or its window is minimized. The mouse pointer is not in it, and protected videos are black.
- While the window is being resized, its picture keeps the old size with black bars. Two seconds later it takes the new one, and the recorder continues the video in a new file.

To record the screen of another computer without the recorder, open it with the VNC client of LiveView and press "Start recording": the video goes to the `LiveView` folder of the Videos of the user. It contains what arrives while the window is open; when the size of the remote screen changes, it continues in a new file.

### The sound of the computer

`http://127.0.0.1:4447/sound` is what the computer plays, with the same user name and password as the screens (a WAV stream, VLC and the browsers can open it too). The agent captures it only while somebody listens.

- **Recorder:** turn on **Record its sound too** at the camera ([step by step](Documentation/Adding%20cameras.md#6-record-it)). It works for the screens and the programs, and needs about 6 MB a minute.
- **VNC client:** the recording has the sound when the agent of that computer is connected to this LiveView, without any setting. An older agent, or one with `ScreenCameras.Sound` set to `false`, sends none: the video is then without sound.
- It is always the sound of the whole computer, also in the video of one program.
- The recorder saves the motion: while the picture does not change, the sound is not recorded either. To record a conversation or music over a still picture, turn on the continuous recording too.
- **The microphone** is off by default. For the agent of the LiveView computer turn it on with **Options > General options > General > Its sound has the microphone of this computer too**, the agent restarts with it; for the others set `ScreenCameras.Microphone` to `true`, and restart the agent. It is the default microphone of Windows, and it records everybody near the computer: in many countries people have to be told, or have to agree. Windows must allow it (Settings > Privacy & security > Microphone > Let desktop apps access your microphone).
- The sound is not encrypted on the network, like the pictures.

### Video files as cameras

The agent can play video files as cameras, over and over, e.g. to try the motion recording or the license plate recognition with a recorded picture. Add the files to `StartCameras` in `LiveView.Agent.dll.config` (a JSON list: every `\` is written twice), and restart the agent:

```xml
<add key="StartCameras" value="[&quot;0&quot;,&quot;C:\\Videos\\gate.avi&quot;]" />
```

- They are video sources of the agent, like its webcam (`0`): the control center, the grids and the maps can show them. The picture is at most 800 pixels wide and changes at most 10 times a second.
- When the screen cameras have a password, the files are IP cameras too, in full size and with at most 25 images per second: `http://127.0.0.1:4448/video/gate` is `gate.avi`. The port is `VideoCameras.Port`; the user name (`screen`), the password and `ScreenCameras.IpAddress` are those of the screen cameras. The recorder and the license plate recognition need this one. **New camera** offers it, like the screens.
- A file is read only while somebody watches it. It has no sound.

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

**Help > About** shows the version of the installer LiveView was built with, and the commit in brackets.

The **Log viewer** can show one type of entries: operations of the users, events, errors (entries with an exception), or messages (everything else, e.g. that a program has started).

The joystick and the PTZ buttons of the **Control Center** move the camera that is open in full screen. While no camera is open in full screen, they move the camera of the topmost motion window (the window that shows a camera of the recorder while there is motion on it): a click on a motion window brings it above the others. They use the custom commands of the camera, and the user needs the same PTZ permissions as for the buttons of the Control Center. A camera that is moving when its motion window is closed or covered by another one is stopped. The Pelco KBD300A keyboard and its simulator need the same permissions, and **Pattern** for the patrols; they move only the cameras that are open in full screen. The keyboard may be unplugged and plugged in again while LiveView runs: it works again after a few seconds if it gets the same COM port, otherwise choose the new port in the general options. The joystick may be plugged in, unplugged and plugged in again too: it works after a few seconds, when it has stood still for a second (that position becomes its middle).

---

## Placeholders in camera URLs

The stream URL and the custom commands of a camera (camera properties) can hold `{username}`, `{password}` and `{ip_address}` instead of the real ones, e.g. `rtsp://{username}:{password}@{ip_address}/stream` or `http://{ip_address}/ptz.cgi?command=left&user={username}&pwd={password}`.

- The URL is stored, shown and exported with the placeholders. LiveView puts in the username and the password (URL encoded) and the IP address of the camera only when it connects to the camera.
- The recorder service does not know them: `recorder.json` has its own `UserName` and `Password`.
- The URL finder (the button with the magnifier) and **Fill in the custom commands** write such URLs, see [Adding and recording cameras](Documentation/Adding%20cameras.md#3-set-its-properties).

---

## Updating an existing database

LiveView makes the tables of a new database itself, but does not change the ones that exist. A database made before December 2026 needs these once, before the new LiveView is started:

```sql
ALTER TABLE Cameras ADD Manufacturer NVARCHAR(100) NULL, RecognizePlates BIT NOT NULL CONSTRAINT DF_Cameras_RecognizePlates DEFAULT 0;
ALTER TABLE Maps ADD Model VARBINARY(MAX) NULL;
ALTER TABLE ActionObjects ADD ShowPicture BIT NOT NULL DEFAULT 0, PositionX FLOAT NULL, PositionY FLOAT NULL, PositionZ FLOAT NULL;
ALTER TABLE ReadLicensePlates ADD Status TINYINT NOT NULL DEFAULT 0;
```

Then run `Database/Scripts/Setup/CreateTables.sql`: it creates the missing tables (`RoadSections`, `SpeedViolations`, `SeenLicensePlates`), and leaves the others alone.

---

## Maps in 3D

**Map creator** loads a picture or a 3D model (`.glb`, at most 100 MB) as a map. The model can be turned with the mouse, and zoomed with the wheel or the slider in the lower right corner.

- The picture and the 3D model of the same building are two maps: a file of the other kind starts a new map. To go from one to the other, put an object on each with **Add functionality > Open map**.
- An object can be on the model or next to it, on the ground. Drag it with Shift to lift it, e.g. to the top of a pole. Its two upper corners change its size.
- An object of the map that opens a camera or a video source can show its live picture, on the picture and in the 3D view too. It is shown only to a user who may watch that camera, the others see the "no signal" picture with the text "No permission". The **Show all camera pictures** / **Hide all camera pictures** button in the corner of the map of the main window turns the pictures of all cameras on or off, also of those that are not set to show it. LiveView remembers it, after a restart too. Until the button is used the first time, they are shown as they were set in the map creator.
- It needs the Microsoft Edge WebView2 Runtime, which is part of Windows 11. The view is made with [three.js](https://threejs.org) (MIT), it is in LiveView, nothing is loaded from the internet.
- The picture of a user (**Profile**) can be a `.glb` file too, at most 20 MB.

---

## A camera picture in 3D

**Tools > 3D picture** shows the picture of a camera as a surface that can be turned with the mouse and zoomed with the wheel. The house button goes back to the place of the camera. It makes one picture; **Refresh** makes a new one, and with **Live picture** it follows the camera (a new picture in every 1 - 3 seconds).

- With one camera the depth is **estimated**: a model tells from the picture what is nearer and what is farther, but not in metres. The **Depth** slider makes the surface flatter or deeper.
- With another camera beside it (**Camera beside it**) the distances are **measured**, as with two eyes. Click on a point to see how far it is from the camera, then on another one to see how far they are from each other. The sign ≈ means that only one of the cameras saw the point, its distance is estimated.

For measuring:

- Put the two cameras beside each other or one above the other, looking at the same place. The farther they are from each other, the more precisely they measure far things, but the less they see of the near ones: 5 - 20 cm is good inside a room, more outside. It does not matter when they are not quite parallel, LiveView finds that out from the pictures.
- Give the **distance of the two cameras**, measured between the middles of their lenses: every distance is as exact as this one.
- Give the **angle of view** of both cameras, along the longer side of the picture. It is in the data sheet of the camera, and it is about 69° with the main camera of most phones. LiveView remembers these for the cameras.
- The things have to have some pattern (a white wall has none), and they must not move: the pictures of the two cameras are not taken at exactly the same time.
- When a camera was moved, LiveView notices it in most cases. **Find the position of the cameras again** does it at any time.
- The two front cameras of a phone cannot be used together: a phone usually gives the picture of one of its cameras at a time, and the two are often the same camera with a different zoom.

The calculation runs on the processor of this computer, in a program of its own (`LiveView.Depth.exe`, about 0.5 GB of memory), which stops when the window is closed. Nothing is sent to the internet. The model is the Small one of [Depth Anything V2](https://github.com/DepthAnything/Depth-Anything-V2) (Apache License 2.0), see `LiveView.Depth/Resources/SOURCE.md`.

---

## License plate recognition

LiveView can read the license plates on the pictures of a camera, look for them among the wanted ones of the Hungarian police, and calculate the average speed of a car between two cameras.

1. Choose the cameras: **Tools > License plate recognition**, **Cameras...** button. It is the same setting as **Read the license plates while LiveView runs...** in the properties of the camera (**Motion recording** tab), and it is off by default. A camera that you have no permission to view cannot be chosen.
2. The same window shows the plates with their pictures. A wanted plate opens this window at once, with a sound. A double click on it opens its page on police.hu.

It works while LiveView runs, with the cameras that the logged in user may watch. The recognition runs on this computer, while something moves in the picture, on at most two pictures of a camera in a second. A plate counts when it was read the same way on two pictures. Every passing of a car is one entry; a car that comes back gets another one after it has left the picture. The camera has to see it large enough (about 100 pixels wide) and sharp.

**Wanted plates.** The list is the one of [police.hu](https://www.police.hu/hu/koral/forgalmi-rendszam-korozesek). It is kept in the [Police database](#the-police-database), and LiveView updates it there when it is older than a day (about 6 minutes, in the background). When there is no such database (e.g. LiveView works without an SQL Server), LiveView downloads the list for itself to `%LOCALAPPDATA%\Sziltech\LiveView\WantedLicensePlates.txt`. A plate that is on the list is asked from police.hu again before it is shown as wanted. Check a hit yourself before you do anything: a misread character is another car.

**Average speed.** On the **Road sections** page set two cameras, their distance on the road and the speed limit. The plates of these cameras are read even when the check box of step 1 is off. When a car was seen by both cameras in less time than the limit allows, in either direction, it gets on the **Average speed** page with the two pictures, the distance and the calculated speed.

- The time is when the picture of the first reading has arrived, so it can be wrong by about a second: 4% on a section that takes 25 s. Longer sections are more accurate.
- It is not a certified speed meter, a fine cannot be based on it.

**What is stored.** Only the wanted cars and the ones that were too fast, with their pictures, until somebody deletes them. The other plates stay in the memory (the last 100), they are not stored, logged or sent anywhere, unless the next setting is turned on. License plates are personal data: whoever runs the cameras has to have a legal basis for reading them, and has to tell people about it.

**Storing every plate.** Turn on **Store every license plate that is read** on the **All plates** page, and set after how many days they are deleted (7 by default, at most 365). It is off by default, and changing it needs the permission to change the general options.

- The time, the camera, the plate, the certainty of the reading and its status go into the `SeenLicensePlates` table, without a picture. Every passing of a car is one row, a car that stays at the camera too: it gets another one when it has left the picture and comes back.
- The page shows the newest 1000 rows of the cameras that the user may watch, and searches a part of a plate among all of them. **Delete all** empties the table.
- LiveView deletes the old rows every hour while it runs, also after the setting was turned off. The rows of a deleted camera are deleted with it.

The wanted list is read by the `Mtf.Police` and `Mtf.Police.Database` packages, which Kalmar uses too. The two recognition models and their license (MIT) are in `LiveView/Resources/LicensePlates`.

---

## Wanted persons

**Tools > Wanted persons** shows the public picture of a wanted person beside another picture, so the operator can compare them. The program does not recognize faces, and it does not tell how similar the two pictures are.

- **The list** is the one of [police.hu](https://www.police.hu/hu/koral/elfogatoparancs-alapjan-korozott-szemelyek), kept in the [Police database](#the-police-database). **Refresh** downloads it (about 6 minutes, it goes on when the window is closed). It can be filtered by the name and the crime. A gray person was not on the list of police.hu at the last refresh.
- **Left side:** a camera that the logged in user may watch (**Freeze** keeps the picture that is seen), a picture file, or the clipboard (Ctrl+V).
- **Right side:** the picture of the selected person, downloaded from police.hu when the person is selected, or a picture file.
- **Comparing:** the left mouse button moves, the right one rotates, the wheel zooms, a double click puts back the picture. The sliders change the brightness and the contrast too. **Change both together** does the same with both pictures, **On each other** puts the right picture on the left one, the slider beside it sets how much of it is seen.
- Neither the pictures nor what was looked at is stored. **Open on police.hu** (or a double click in the list) opens the page of the person: check there whether the warrant is still valid, and tell the police, do not act yourself.

---

### The Police database

The lists of police.hu (wanted persons and license plates) are in a database of their own, which other programs (e.g. Kalmar) can use too, so the lists are downloaded only once.

- **Where it is.** The `PoliceConnectionString` in the configuration file of LiveView tells it; it may be on another SQL Server. Without it, LiveView uses the database called `Police` on its own server, with its own login. **General options > Database** shows the server and the name, and writes them into the generated configuration file.
- **Creation.** The database and its tables are created at the first use, so the login needs the right to create a database, or an empty database that it may change (`db_owner`).
- **Updates.** Only one program downloads a list at a time. A download is stored at once at its end, so a failed one changes nothing. Who is not on the list any more is kept with the date when they were last on it.
- It holds personal data about crimes: give access to it only to those who need it. It does not need a backup, it can be downloaded again.

## LiveView on a phone

`LiveView.WebApi` has a page for phones (Android and iPhone, in the browser): the cameras of the user, their live picture, PTZ and presets.

1. LiveView must use the SQL Server database (not the in-memory mode).
2. Turn on "Start web server when program starts" in the general options (General tab, off by default) and restart LiveView: it starts the web server too, and the web server stops with LiveView. It can be [started and stopped](#starting-and-stopping-them) without restarting LiveView too. The address to open on the phone (`https://...:7125/mobile/`) is in the server and camera management under **Web server**, and so is the reason when the web server cannot run (e.g. the port is in use). Both are in the Log Viewer too. The ASP.NET Core Runtime 11 (x86) must be installed.
3. If the phone cannot reach it, let the port in once, as administrator: `New-NetFirewallRule -DisplayName 'LiveView phone access' -Direction Inbound -Protocol TCP -LocalPort 7125 -Profile Private -Action Allow`
4. The phone warns about the certificate once: LiveView makes it itself, accept it. Log in with a LiveView user (again after every restart of LiveView or of the web server).
5. "Add to Home screen" in the menu of the browser makes an icon for it.

- For development it can be started without LiveView: `powershell -ExecutionPolicy Bypass -File "LiveView.WebApi\Start phone access.ps1"`. It uses the connection string in `LiveView.WebApi\App.config` and the development certificate of .NET.
- The permissions are the same as in LiveView: only the cameras of the user's groups are listed, and PTZ needs the pan, tilt, zoom and preset permissions.
- Cameras with an HTTP(S) MJPEG or an RTSP stream can be watched on a phone, through the recorder when it serves the camera, and the cameras of the agents (full screen mode `VideoSource`, e.g. the webcam of a laptop). Video server cameras cannot.
- An RTSP camera that the recorder does not serve is read by an `ffmpeg.exe` of its own for every phone that watches it, which uses the processor of the computer of LiveView. When such a camera refuses the username or the password, it is not asked again until the settings of the camera change or the web server is restarted, because many cameras lock themselves after several refused logins.
- The [LiveView Agent app](#the-phone-as-a-camera) opens the same page with its **Cameras** menu item: it asks about the certificate once, and remembers it.
- PTZ and presets use the custom commands of the camera (camera properties).
- Away from home use a VPN (e.g. WireGuard or Tailscale). Do not open the port on the router.

---

This document serves as a reference for setting up and configuring the LiveView application and its components.

### The phone as a camera

`LiveView.Agent.Maui` (the "LiveView Agent" app) shares the camera of an Android phone with LiveView.

1. In the app give the address of LiveView (`192.168.0.10:4444`) and the camera stream password of its general options (**Camera streams** tab), and tap **Start**. The app remembers the settings. They slide away after the start; the **Settings** button brings them back, with the **Stop** button.
2. The phone appears in the camera list of the Control Center while it is connected. To put it on a map or to give it a name, add a camera with the full screen mode `VideoSource`, and choose the video source of the phone.
3. With **All Cameras** every camera of the phone is a separate video source: the first one has the name of the phone, the others e.g. `Camera - Front Camera`. A phone usually opens only one camera at a time, so those that are watched take turns: each is live for 3 seconds, meanwhile the others show their last picture. A camera that is watched alone is always live.
4. The app has three switches in its settings, all are off by default:
   - **Start when the app is opened**: it starts the camera by itself, without tapping **Start**.
   - **Keep sending when the phone is locked or another app is open**: without it the picture stops then, until the app is on the screen again. With it a notification tells that LiveView can see the camera, and the camera is open only while somebody watches it. The phone stays awake meanwhile: put it on a charger if it is used for long.
   - **Compress the pictures**: less data on a slow network, but only 4-5 pictures in a second, see [the pictures of the agents](#the-pictures-of-the-agents).
5. When there is no picture, open the **Log** in the app. The `⚠` sign on the button tells that the phone is not connected, or that LiveView uses another password.
6. If the phone cannot reach LiveView, let the port in once, as administrator: `New-NetFirewallRule -DisplayName 'LiveView agents on the local network' -Direction Inbound -Protocol TCP -LocalPort 4444 -Profile Private -RemoteAddress LocalSubnet -Action Allow`

Without LiveView the picture of the phone can be watched in [LiveView Agent Viewer](https://github.com/Mortens4444/LiveView.Agent.Viewer), a minimal Windows application.

### Video call between a phone and LiveView

The sound and the picture go in both directions at the same time. Both sides can call the other, and nothing is sent until the other one answers.

1. Start the camera of the phone as above, with app version 1.0.17 or newer.
2. From the phone: tap **Call**. LiveView rings and opens its **Phone call** window: **Answer** or **Refuse**. Somebody has to be logged in to LiveView, otherwise the phone gets a refusal.
3. From LiveView: **Tools > Phone call**, choose the phone, **Call**. The phone rings while the app is open; with **Keep sending when the phone is locked or another app is open** it rings in the background too, with a notification that opens the app.
4. The phone shows LiveView above its own camera picture, LiveView shows the phone in the whole window and itself in the corner. **Hang up** ends the call on either side.

- **The phone sees** tells which camera LiveView sends: by default the webcam of this computer, when it is among the cameras. Any camera can be chosen that the user may watch, or **No picture**. The webcam is only opened during a call.
- The phone sends its front camera when all of its cameras are shared, otherwise the one that is started. During a call it tries to send at least 15 pictures in a second whatever its settings say, but smaller ones (960 pixels instead of 1280).
- LiveView uses the default microphone and the default sound output of Windows. Another **Microphone** can be chosen in the window, during the call too. Both sides remove the sound of their loudspeaker from the one of their microphone, as far as the phone and Windows can do it. If somebody still hears an echo of themselves, turn the volume down on the other side, or use a headset there.
- **Mute** sends silence, the picture goes on.
- The sound in both directions and the picture of LiveView are encrypted with a new key for every call, which is protected by the camera stream password. The picture of the phone is the ordinary camera stream of the app. Nothing of the call is recorded.
- There is one call at a time. It ends when the connection is lost, when the user of LiveView logs out, and when the app is closed or goes to the background without the setting above.

### Talking through LiveView from a phone

The app can also send only the microphone of the phone to LiveView, which plays it on the default sound output of its computer. Nobody has to answer it.

1. Start the camera of the phone as above.
2. Tap **Talk**, and allow the use of the microphone the first time. **Stop talking** ends it; it also ends when the app goes to the background or the connection is lost.

- The speech is encrypted with the camera stream password. LiveView refuses it when the password is different; the app shows the reason, and it is in the Log Viewer too.
- LiveView does not record it, and it does not go to the speaker of a camera.
- The volume is the one of LiveView in Windows. Near the loudspeaker the phone may howl.
