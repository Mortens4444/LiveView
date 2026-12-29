# Face match: adatkezelési tájékoztató (MediaPipe) / privacy notice

Ezt a szöveget az ügyfél szerződésébe vagy adatkezelési tájékoztatójába kell átvenni, ha a program **Face match** ablaka
elérhető. Jogi szakemberrel még nincs átnézetve; kiadás előtt át kell nézetni.

## Magyar

**Mikor történik adatküldés?** Csak akkor, ha a Face match ablakban a felhasználó bejelöli a *fej elfordulása és
arcarányok (MediaPipe)* jelölőnégyzetet. Alapból nincs bejelölve, és bejelölés nélkül a MediaPipe nem töltődik be.

**Mit küld?** A Google MediaPipe könyvtára a saját függvényeinek teljesítményéről és használatáról küld mérőszámokat.

**Mit nem küld?** A képeket és az arcokról kiszámolt adatokat nem: a Google tájékoztatója szerint a bemeneti adatok
feldolgozása a gépen történik, és nem kerülnek a Google szervereire.

**Kinek?** A Google-nek (`https://play.googleapis.com/log`). A Google a mérőszámokat a teljesítmény és a használat
mérésére, hibakeresésre, karbantartásra és a MediaPipe fejlesztésére használja.

**Hozzájárulás.** A jelölőnégyzet bejelölése a felhasználó hozzájárulása. A hozzájárulás bármikor visszavonható a jelölés
levételével; a Face match ablakot be kell zárni, hogy a már betöltött könyvtár is leálljon.

**Adatvédelmi tájékoztatók:** https://goo.gle/mediapipe-privacy, https://policies.google.com/privacy

## English

**When is anything sent?** Only when the user ticks the *head turn and face proportions (MediaPipe)* box of the Face match
window. It is not ticked by default, and without it MediaPipe is not loaded.

**What is sent?** Google's MediaPipe library sends metrics about the performance and utilization of its functions.

**What is not sent?** The pictures and the data computed from the faces: according to Google's notice the input data is
processed on the device and is not sent to Google's servers.

**To whom?** To Google (`https://play.googleapis.com/log`). Google uses the metrics to measure performance and usage, to
debug, maintain and improve MediaPipe.

**Consent.** Ticking the box is the user's consent. It can be withdrawn at any time by clearing the box; close the Face match
window so that the already loaded library stops too.

**Privacy notices:** https://goo.gle/mediapipe-privacy, https://policies.google.com/privacy

## Keresés a körözöttek között (ha nincs B kép)

A program minden körözött police.hu-n közzétett képéről 128 számot olvas ki, és ezeket a gépen tárolja
(`%LOCALAPPDATA%\Sziltech\LiveView\WantedFaces.json`); a képeket nem őrzi meg. Aki lekerül a listáról, a következő
beolvasáskor törlődik. Ez sok ember biometrikus, bűnügyi adata (GDPR 9. és 10. cikk, az EU MI-rendelete): használat előtt
jogásszal kell egyeztetni. A találati lista hasonlóság, nem azonosítás.
