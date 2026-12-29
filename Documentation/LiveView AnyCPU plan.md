# LiveView AnyCPU

A `LiveView.exe` 64 bites folyamat. Ami a 32 bites `VideoControl4.ocx`-et használja, azt a **`LiveView.VideoControl.exe`**
(x86) futtatja. Az ablakok kódja a `LiveView` projektben maradt: a 32 bites program hivatkozik rá, és onnan nyitja meg
őket (`LiveView.VideoWindows`), ahogy a `Camera.VideoControl.exe` a `CameraApp`-ot.

| Mód | Tartalom |
|---|---|
| `server` | videószerver lekérdezése látható felület nélkül (kérés és válasz a standard bemeneten és kimeneten) |
| `grid <felhasználó>` | rácsszerkesztő |
| `synchron <felhasználó>` | `SynchronView` |
| `motion <felhasználó>` | mozgásfigyelés és `MotionPopup` |

Fordítás a Visual Studio MSBuildjével (COM-hivatkozások). A `LiveView.VideoControl` a saját fájljait a `LiveView`
kimenete mellé másolja: a megoldást (vagy ezt a projektet) kell fordítani, a `LiveView` projekt egyedül nem hozza létre.

## Ellenőrizve

- Fordítás; `LiveView.Tests` 350/350 (64 biten).
- A 64 bites LiveView elindul, bejelentkezés, térkép, joystick.
- A `grid` és a `synchron` mód megnyílik bejelentkezett felhasználóval. A `motion` mód elindul.
- A `SynchronView` négy videóablaka visszakerült (a `10d3708` átnevezéskor veszett el a `Designer`-ből).
- A `server` mód elérhetetlen szerverre hibakódot és időtúllépést ad.

## Még kipróbálandó (videószerver és kamera kell)

- Videószerver kameralistája és felvevő állapota (`AddCameras`, szerverkezelő, szerver tulajdonságai).
- `AxVideoPlayer` kamera előnézete a rácsszerkesztőben; mozgásra felugró ablak.
- Rács mentése a külön ablakból, és a rácslista frissülése; ügynökök videóforrásai a szerkesztőben.
- `SynchronView`: kamera választása a jobb gombos menüből, lejátszás, léptetés, dátumra ugrás.
- Rendszámfelismerés és 3D kép 64 biten, hardverkulcs.
- Telepítő: `Harvest files.bat`, majd telepítés tiszta gépre.

## Későbbi lehetőség

Az ONNX Runtime frissíthető (`LiveView`, `LiveView.Depth`, `LiveView.FaceMatch` együtt).
