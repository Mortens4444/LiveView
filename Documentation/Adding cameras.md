# Adding and recording cameras

How to add a camera to LiveView, watch it and record it. The names of the menus and buttons in Hungarian are [at the end](#names-in-hungarian).

1. [Which kind of camera is it?](#1-which-kind-of-camera-is-it)
2. [Add the camera](#2-add-the-camera)
3. [Set its properties](#3-set-its-properties)
4. [Give the permission to watch it](#4-give-the-permission-to-watch-it)
5. [Watch it](#5-watch-it)
6. [Record it](#6-record-it)
7. [Example: a screen or a program of this computer](#7-example-a-screen-or-a-program-of-this-computer)
8. [When there is no picture](#8-when-there-is-no-picture)
9. [A Kinect as a camera](#9-a-kinect-as-a-camera)

## 1. Which kind of camera is it?

| Camera | Fullscreen mode | What it needs |
|---|---|---|
| IP camera with an HTTP(S) MJPEG stream; the screens and programs shared by the agent | `MortoGraphy` | Stream URL. The recorder service can record it. |
| Kinect for Windows (version 1) on the computer of the recorder | `MortoGraphy` | The stream URL `kinect://color`, see [section 9](#9-a-kinect-as-a-camera). |
| IP camera with another stream (e.g. RTSP) | `Vlc`, `FFMpeg`, `OpenCvSharp` or `OpenCvSharp4` | Stream URL. If one does not show the camera, try another. The recorder service can record an RTSP stream, whatever the mode is. |
| Webcam or video file of a LiveView agent (Windows, Android) | `VideoSource` | The agent is connected to LiveView. |
| Camera of a Sziltech video server | `AxVideoPlayer` | The video server. |
| Sunell camera | `SunellCamera` or `SunellLegacyCamera` | IP address, username, password and stream ID, no URL. |

## 2. Add the camera

Every camera belongs to a video server in LiveView. A camera that is not on a real one needs a video server too, which only holds such cameras together.

1. Open **Main > Server and camera management**.
2. When there is no video server for the camera yet:
   - Press **New video server**.
   - Fill in **Displayed name** and **DNS name or IP address**. If it only holds cameras together, any name will do (e.g. `IP cameras`) with the address `127.0.0.1`; the username and password can stay empty.
   - Press **Add** once, then **Close**. The window stays open after **Add**; pressing it again adds the server a second time.
3. Select the video server in the tree. **New camera** is available only then.
4. Press **New camera**. The list on the left, **Server cameras**, offers:
   - the cameras of the video server. "Not available" above the list only means that there is no real video server at that address;
   - the cameras of the connected agents that no camera shows yet, as `address - name`;
   - **Other camera (its properties have to be set)**: any other camera, e.g. an IP camera or a shared screen.
5. Select the camera on the left and press the button with the plus sign: it goes to the list on the right, **Cameras to view**.
   Do not remove the others from the right-hand list: those cameras would be deleted with their settings and permissions.
6. Press **Add**. "Other camera" can be added once at a time; open **New camera** again for the next one.

The cameras of a video server or an agent are ready. "Other camera" is now in the tree with the name `Camera`, and needs its properties.

## 3. Set its properties

Select the camera in the tree, press **Modify**, and fill in the **General** tab:

1. **Camera name**.
2. **IP address**, **Username** and **Password** of the camera.
3. **Stream URL**, with placeholders instead of the real data:
   - MJPEG: `http://{username}:{password}@{ip_address}/videostream.cgi`
   - RTSP: `rtsp://{username}:{password}@{ip_address}/stream`

   When the URL has no login data, LiveView sends the username and the password of the camera as if `{username}:{password}@` were in it. A camera that wants them somewhere else (e.g. `?user={username}&pwd={password}`) needs the placeholders there. The path after the address depends on the camera, see its manual, or let LiveView find it:

   - Press the button with the magnifier. The window opens with the IP address, the username, the password and the manufacturer of the camera; correct them if needed.
   - Choose the **Manufacturer** (or **All**, which takes longer) and press **Search**. LiveView tries the known URLs of the manufacturer. It prefers a video to a still picture.
   - Press **Use for the camera**: the URL, the login data and the manufacturer get into the camera properties, with the fullscreen mode that shows such a stream. They are stored by **Save**.

   When nothing is found, the message tells the reason: the camera does not answer, it refuses the username or the password, or it has no picture at these URLs. The search stops after a few refused logins, because many cameras lock themselves after more.
4. **Fullscreen mode**: see the table in step 1.
5. **Manufacturer** (optional): choose it from the list or type it. The URL search starts with it next time.
6. Press **Save**, then **Close**.

**Custom commands** (moving the camera, presets, infrared light...): **Fill in the custom commands** asks the camera which commands it knows, and adds the missing ones to the **Custom commands** tab at once. The commands that are already there are not changed. It knows these kinds of cameras:

| Commands | Cameras |
|---|---|
| Netwave | MJPEG cameras such as Foscam FI89xx, Maginon IPC, Apexis, Tenvis |
| Foscam HD | Foscam FI98xx, C1, R2... |
| Hi3510 | INSTAR 720p and others with a HiSilicon processor |
| ONVIF | Cameras that can be moved with ONVIF on port 8000: Arenti and CloudEdge (Meari), Hikvision... ONVIF has to be turned on in the camera or its app first. |

An ONVIF command is a URL too: `onvif://{username}:{password}@{ip_address}:8000/ptz/left`, where the end is `left`, `right`, `up`, `down`, `up-left`, `up-right`, `down-left`, `down-right`, `zoom-in`, `zoom-out`, `stop`, `home`, `save/1` or `preset/1`. For a camera with ONVIF on another port add them by hand with that port. After a refused login no command is sent for 10 minutes, so that the camera does not lock itself.

The camera cannot tell which commands it really has a motor or a light for: delete those that do nothing. Only the first 8 presets are filled in. Reboot and factory reset are left out on purpose. The lists are in `LiveView/Resources/CameraCommands`.

## 4. Give the permission to watch it

A new camera can be watched only by the groups that get it. (In in-memory mode, without a database, everybody can watch every camera, skip this step.)

1. Open **Users > User and group management**, select the group and press **Modify**.
2. Select the user event the permission is for, usually the first one.
3. Select the camera in **Selectable operations and cameras** and press the button with the plus sign: it goes to **Executable operations and visible cameras**.
4. Press **Save permissions**.

Without the permission the camera window opens, but it shows a "no permission" text instead of the picture.

## 5. Watch it

- Full screen: open the **Control center** and click the camera in **Select a camera to view**. It opens on the full screen display chosen in **Options > Display settings**, or, when none is chosen, on the display selected in the Control center. The same settings window has **Show on control center's selected display**: then it is always the selected one.
- Several cameras at once: make a grid in **Main > Grid management**. A camera has its own mode in every grid (**Change camera mode**), it is not taken from the properties of the camera later.

## 6. Record it

The recorder service (`LiveViewRecorder`) saves the motion of the cameras, also when LiveView does not run. It can record only HTTP(S) MJPEG streams, RTSP streams and [a Kinect](#9-a-kinect-as-a-camera).

1. Select the camera in **Main > Server and camera management**, press **Modify**, and open the **Motion recording** tab. It shows whether the recorder runs, records this camera and receives its images.
2. Turn on **Record the motion of this camera**, and press **Save**. A camera that the recorder does not know yet is added to its settings with the stream URL, the username and the password of its **General** tab.
3. After a few seconds the tab shows the new state. To turn the recording off, clear the box and press **Save** again.

- **Record everything, not only the motion**: see continuous recording below.
- **Record its sound too**: see sound below.
- The boxes are disabled when the recorder does not run or is older than LiveView, the stream of the camera is neither an MJPEG nor an RTSP one, or the user may not change cameras.
- An RTSP stream is changed to JPEG images by the recorder (`ffmpeg.exe`): at most 10 images per second and 1920 pixels wide, without sound. Look at the picture in LiveView first: when the camera refuses the username or the password, the recorder does not try again until its settings change or it restarts.
- The recorder needs a folder for the recordings (`MotionRecording.Folder`, see below). When there is none, **Save** tells it.
- When the address or the password of the camera changes later, it has to be changed in the settings file of the recorder too.

**The settings file.** The rest is set in the settings file of the recorder: `C:\ProgramData\Sziltech\LiveView\Recorder\recorder.json` (open it as administrator), on Linux `/etc/liveview-recorder/recorder.json`. On Linux the service may only read this file, so the cameras have to be added and changed in it too. A camera is an item of `Cameras`:

   ```json
   {
     "Id": 5,
     "Name": "Front door",
     "Url": "http://192.168.0.10/videostream.cgi",
     "UserName": "admin",
     "Password": "the password of the camera"
   }
   ```

- `"Id"` is the id of the camera in LiveView: `Opening camera '...' (id: 5, ...)` in **Tools > Log viewer** shows it after the camera was opened from the Control center. Every `Id` can be used only once. With the same id as in LiveView, the camera windows in `MortoGraphy` mode watch the camera through the recorder, so the camera sends its stream only once.
- The placeholders (`{username}` etc.) do not work here.
- `"Record": false`: the camera is not recorded, only served to the camera windows.
- `"Continuous": true` and `"Sound": true`: the other two boxes of the tab.
- `"Folder"`: a folder of its own; otherwise the videos go to `MotionRecording.Folder\camera name\date`.
- `ImagesAfterMotion` / `ImagesPerSecond` is how many seconds are still recorded after the motion (20 / 2 = 10 seconds by default).

Save the file. The service reads it again by itself, no restart is needed.

Only motion is saved by default. When small changes are missed, set a lower `MinimumChangedPercent` for the camera (1.5 by default). Every setting is explained in `LiveView.Recorder/recorder.sample.json`.

**Continuous recording.** With **Record everything, not only the motion** (`"Continuous": true`) the camera is recorded all the time, in 10 minutes long videos (`MaxVideoMinutes`). It needs much space: a 640x480 camera with 15 images per second makes about 50 GB a day. `RetentionDays` deletes the old videos, set it to what the disk can hold. When less than 2 GB is free, the continuous recording waits, and only the motion is recorded.

**Sound.** With **Record its sound too** (`"Sound": true`) the videos have the sound of the microphone of the camera. It works with Netwave cameras (Foscam FI89xx, Maginon IPC, Apexis, Tenvis: their stream URL has `videostream.cgi`), and needs about 1 MB a minute. With the screens and the programs of an agent (section 7) it is the sound of their computer, about 6 MB a minute, see the [ReadMe](../ReadMe.md#the-sound-of-the-computer). When the camera refuses the username or the password, the recorder does not try the sound again until the settings of the camera change, because these cameras lock themselves after several refused logins. In many countries people have to be told, or have to agree, that they are recorded with sound.

The screen of another computer can be recorded without the recorder too: **Tools > VNC client**, then **Start recording**. The video goes to the `LiveView` folder of the Videos of the user, and has the sound of that computer when its agent is connected to LiveView.

## 7. Example: a screen or a program of this computer

1. Only for the window of a program: open `LiveView.Agent.dll.config` (after an installation in `C:\Program Files\Sziltech\LiveView`) as administrator, and set the names of the programs. The other settings are in the [ReadMe](../ReadMe.md#the-screens-of-a-computer-as-cameras).

   ```xml
   <add key="ScreenCameras.Programs" value="notepad" />
   ```
2. Turn on **Options > General options > General > Start agent on this computer when program starts**. In the server and camera management select the agent of this computer under **Agents**, press **Start** if it does not run, then **Modify**, and give the screens a password of their own (8-32 characters). A few seconds later the addresses of the screens are under the agent. What else the agent does: [ReadMe](../ReadMe.md#the-agent-of-the-liveview-computer).
3. Select a video server (e.g. `localhost`) and press **New camera**: the list has the screens, e.g. `MYPC screen 1`. Put them on the right side, then save. Every property is set, go on with step 4 below. By hand: add an "Other camera" (step 2) with these properties (step 3):

   | Property | Value |
   |---|---|
   | IP address | `127.0.0.1` |
   | Username | `screen` |
   | Password | the one set above |
   | Stream URL of a screen | `http://{username}:{password}@{ip_address}:4447/screen/1` |
   | Stream URL of every screen in one picture | `http://{username}:{password}@{ip_address}:4447/screens` |
   | Stream URL of a program | `http://{username}:{password}@{ip_address}:4447/program/notepad` |
   | Fullscreen mode | `MortoGraphy` |

4. Give the permission (step 4).
5. To record it, add it to `recorder.json` (step 6) with `"Url": "http://127.0.0.1:4447/screen/1"`, `"UserName": "screen"` and the password. `"Sound": true` records what the computer plays too.

## 8. When there is no picture

| What you see | What to check |
|---|---|
| Nothing, and the camera has a password | `{username}:{password}@` is in the stream URL. |
| A camera that worked does not answer any more after wrong passwords | Many cameras lock themselves after refused logins. Wait or restart the camera, then use the right password. |
| "The camera refuses the username or the password." | In the mode `FFMpeg` the window does not try it again, so that the camera does not lock itself. Type the right login in the properties of the camera, press **Save** (the recorder gets it too), then open the camera again. |
| "No permission" | Step 4. |
| Nothing from an RTSP camera | The mode is not `MortoGraphy`; try `Vlc` or `FFMpeg`. |
| An RTSP camera starts with a colour bar for some seconds | In the mode `FFMpeg` the picture starts with the first whole image of the camera, some send one only every few seconds. A shorter key frame (I-frame) interval in the settings of the camera makes it faster. |
| The move buttons of the Control Center say that a camera has to be opened first | They move the camera that is shown in full screen. |
| Nothing from a screen or a program | The agent runs (the tooltip of "Not running" under **Agents** in the server and camera management is the reason when it has stopped), the password of the camera is the one set there, the computer is not locked, and the window of the program is not minimized. |
| Nothing from the camera of an agent | The agent is listed under **Agents** in the server and camera management, and has the password of **Options > General options > Camera streams**. |
| Nothing from a Kinect | The log of the recorder in `C:\ProgramData\Sziltech\LiveView\Logs` tells the reason: another program uses it, it has no power, or its driver does not run (section 9). |
| It is shown, but not recorded | The **Motion recording** tab of the camera, and the log of the recorder in `C:\ProgramData\Sziltech\LiveView\Logs`. |

## 9. A Kinect as a camera

The recorder service can record the colour camera of a Kinect for Windows (version 1, with a power supply of its own) that is connected to its computer: 1280x960 pixels, about 12 images per second. The Kinect of the Xbox One (version 2) does not work.

1. Install the [Kinect for Windows Runtime 1.8](https://www.microsoft.com/download/details.aspx?id=40277) of Microsoft on the computer of the recorder. It is for Windows only.
2. Windows 11 does not load the driver of the camera (`kinectcamera.sys`, from 2012) while **Memory integrity** is on (Windows Security > Device security > Core isolation); the Device Manager shows code 39 then. Turning it off makes the whole computer less protected, so decide whether the camera is worth it. Restart the computer afterwards.
3. Add an "Other camera" (step 2) with the stream URL `kinect://color` and the fullscreen mode `MortoGraphy`. It has no IP address, username and password.
4. Give the permission (step 4), and turn on the recording (step 6).

- Only the recorder opens the Kinect, the camera windows watch it through the recorder. Without the recorder there is no picture.
- Only one program can use a Kinect at a time. While it is recorded, the recorder uses it all the time; when the recording is turned off, only while somebody watches it. When another program uses it, the recorder tries again every 5 seconds.
- A second `LiveView.Recorder.exe` in the Task Manager is no fault: it reads the Kinect for the recorder and is ended when nobody needs the Kinect, because the sensor is free for other programs only then.
- Its sound and its depth picture are not recorded.

## Names in Hungarian

| English | Hungarian |
|---|---|
| Main > Server and camera management | Főmenü > Szerver és kamera menedzsment |
| New video server | Új videó szerver |
| Displayed name | Megjelenített név |
| DNS name or IP address | DNS név vagy IP cím |
| New camera | Új kamera |
| Server cameras / Cameras to view | Szerver kamerái / Megjelenítendő kamerák |
| Add / Modify / Save / Close | Hozzáad / Módosít / Mentés / Bezár |
| General | Általános |
| Camera name / IP address | Kameranév / IP cím |
| Username / Password | Felhasználónév / Jelszó |
| Stream URL | Adatfolyam URL |
| Fullscreen mode | Teljes képernyős mód |
| Manufacturer / Search | Gyártó / Keresés |
| Custom commands | Egyéni parancsok |
| Users > User and group management | Felhasználók > Felhasználó- és csoport menedzsment |
| Selectable operations and cameras | Kiválasztható műveletek és kamerák |
| Executable operations and visible cameras | Végrehajtható műveletek és megjeleníthető kamerák |
| Save permissions | Jogosultságok mentése |
| Control center | Vezérlőpult |
| Options > Display settings | Beállítások > Kijelző beállítások |
| Show on control center's selected display | Mutassa a vezérlőközpont által kiválasztott kijelzőn |
| Select a camera to view | Válasszon egy kamerát a megtekintéshez |
| Main > Grid management | Főmenü > Rácsozat menedzsment |
| Change camera mode | Kamera mód módosítása |
| Tools > Log viewer / VNC client | Eszközök > Log néző / VNC kliens |
| Options > General options | Beállítások > Általános beállítások |

"Other camera (its properties have to be set)", "Motion recording", "Camera streams", "Start agent on this computer when program starts", "Its sound has the microphone of this computer too", "The agent compresses its pictures (slow network)", "Agents", "Web server", "LiveView server", "Use for the camera", "Fill in the custom commands", "Start recording", "VNC clients", "Messages", "It can be on the model or next to it. Hold down Shift to lift it.", "The map name cannot be empty.", "its password has to be set", "The Home key sets the mouse position", "Show all camera pictures", "Hide all camera pictures", "choose the ones whose license plates are read", "no permission to view it, see User and group management", "No permission", "You have no permission to view this camera, see User and group management.", "The New camera button of a video server offers it", "Update the list", "Wanted", "Average speed", "Road sections", "First camera", "Second camera" and "Speed limit" have no translation yet, they are in English in every language.
