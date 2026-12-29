# Depth estimation model

It is used with the ONNX Runtime (`Microsoft.ML.OnnxRuntime`, MIT).

| File | From |
|---|---|
| `depth.onnx` | `onnx/model_uint8.onnx` of https://huggingface.co/onnx-community/depth-anything-v2-small (SHA-256 `fcf51f1b230362b28690bb9d1809bf0431f29cad20534e3f589bd7285547f20d`) |

It is the Small model of [Depth Anything V2](https://github.com/DepthAnything/Depth-Anything-V2) with 8-bit numbers, unchanged. The Small model is published under the Apache License 2.0, see [LICENSE](LICENSE). The bigger models of the project have another license that forbids the commercial use: do not replace this one with them.
