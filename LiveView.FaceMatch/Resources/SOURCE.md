# Face match models

| File | From | Licence |
|---|---|---|
| `yunet.onnx` | `face_detection_yunet_2023mar.onnx` of https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet (SHA-256 `8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4`) | MIT |
| `sface.onnx` | `face_recognition_sface_2021dec.onnx` of https://github.com/opencv/opencv_zoo/tree/main/models/face_recognition_sface (SHA-256 `0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79`). Zhong et al., "SFace", IEEE TIP 2021 | Apache License 2.0, see [LICENSE](LICENSE) |
| `age_model.json` | A regression from SFace's numbers to FairFace's age bins (Karkkainen and Joo, WACV 2021, CC BY 4.0) | made by us |

## `..\MediaPipe`

| File | From | Licence |
|---|---|---|
| `libmediapipe.dll` | `mediapipe/tasks/c/` of the Python package `mediapipe` 1.2.0 (SHA-256 `c979df9fdb3fc96e6724776a81fda132c61205e3744613712f567d494efc11d8`) | Apache License 2.0 |
| `face_landmarker.task` | https://ai.google.dev/edge/mediapipe/solutions/vision/face_landmarker (SHA-256 `64184e229b263107bc2b804c6625db1341ff2bb731874b0bcc2fe6544e0bc9ff`) | Apache License 2.0 |

**MediaPipe sends metrics about the use of its functions to Google** (https://play.googleapis.com/log), not the pictures. Its terms require the informed consent of the program's users
(https://goo.gle/mediapipe-privacy). The window therefore loads it only when its box is ticked.

The percentage (`Score.cs`) was fitted on the LFW and CALFW pictures, which are for research: they are not part of the program.
