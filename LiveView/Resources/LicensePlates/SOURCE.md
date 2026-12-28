# License plate recognition models

Both are used with the ONNX Runtime (`Microsoft.ML.OnnxRuntime`, MIT; 1.22.1 is the last version that has a 32-bit Windows library). The projects are published under the MIT license, see [LICENSE](LICENSE); they do not say anything separately about the license of the training images.

| File | From |
|---|---|
| `detector.onnx` | `yolo-v9-t-512-license-plates-end2end.onnx` of https://github.com/ankandrew/open-image-models (release "assets") |
| `reader.onnx` | `cct_s_v2_global.onnx` of https://github.com/ankandrew/fast-plate-ocr (model `cct-s-v2-global-model`) |
