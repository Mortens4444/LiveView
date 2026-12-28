# three.js 0.187.0

The files of this folder are unchanged copies from the npm package `three@0.187.0` (https://www.npmjs.com/package/three/v/0.187.0,
`examples/jsm` is `jsm` here). The 3D maps are drawn by them, see `../map3d.js` and `Map3DView.cs`: LiveView serves them to WebView2
from its own resources, nothing is loaded from the network.

- three.js: MIT, see `LICENSE`.
- `jsm/libs/meshopt_decoder.module.js` (meshoptimizer, Arseny Kapoulkine): MIT, see the head of the file.
- `jsm/libs/draco` (Draco, The Draco Authors, https://github.com/google/draco): Apache License 2.0, see `jsm/libs/draco/LICENSE`.

Only the files that `map3d.js` and `GLTFLoader.js` import are here. KTX2 (Basis) textures are not supported: their decoder is missing.
