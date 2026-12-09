Babylon fits Sahar's limits: yes with one change - do not load the 9 MB `babylon.js` UMD; bundle a tree-shaken build of `@babylonjs/core` into one same-origin file (and never call the loader/inspector/environment helpers)

Study date 2026-12-06. Nothing downloaded; registry JSON, jsDelivr listings/HEAD, docs, and single files via `gh api` only.

## 1. Licence
`@babylonjs/core` 9.38.1 is Apache-2.0; `three` 0.187.0 is MIT. Both allow bundling and vendoring (Apache-2.0 needs the licence/NOTICE kept with the file).
Source: https://registry.npmjs.org/@babylonjs/core/latest , https://registry.npmjs.org/three/latest

## 2. Size (what a page loads)
- three 0.187.0: the npm package ships NO minified build. `build/three.module.js` is 658,900 B and imports `build/three.core.js` at 1,474,799 B (unminified, 2.13 MB total, two files). jsDelivr serves generated minified copies (`three.module.min.js` 392,177 B + `three.core.min.js` 422,062 B = 0.81 MB), but those are not in the package. A smaller single file needs an esbuild tree-shake of `import {...} from 'three'`.
- Babylon 9.38.1: prebuilt single file is `babylonjs/babylon.js` (UMD, minified) at 8,963,369 B - the whole engine. The docs say an ES6 tree-shaken example needs "about 700Kb versus 2.3Mb before" (GridMaterial scene, older figure); no published number for boxes + StandardMaterial. Expect roughly 0.6-1 MB after bundling and minifying; this is an estimate to measure in the bake-off, not a source figure.
Sources: https://data.jsdelivr.com/v1/packages/npm/three@0.187.0?structure=flat , https://data.jsdelivr.com/v1/packages/npm/babylonjs@9.38.1?structure=flat , https://doc.babylonjs.com/setup/frameworkPackages/es6Support

## 3. One file under `script-src 'self'`, no import map?
Yes. Option A: `babylon.js` UMD as a classic `<script src>` giving global `BABYLON` - works under CSP but is 9 MB. Option B (recommended): bundle ES imports (side-effect imports for the box/cylinder/sphere/torus builders and `Materials/standardMaterial`) with esbuild to one IIFE or ESM file in `self`. No import map needed in either case. For three, a relative-import ESM pair also works without an import map (`three.module.js` imports `./three.core.js`), but the single-file route is the bundled one.
Source: https://doc.babylonjs.com/setup/frameworkPackages/es6Support ; https://cdn.jsdelivr.net/npm/three@0.187.0/build/three.cjs (package exports are ESM-only now)

## 4. Default network loads in Babylon and how to turn each off
All are lazy: nothing is fetched by `new Engine` + meshes + StandardMaterial + lights. They fire only if you call the feature.
- CDN base: `Tools._DefaultCdnUrl = "https://cdn.babylonjs.com"`; `Tools.ScriptBaseUrl` redirects it (set to `""`/your own origin). Assets base `https://assets.babylonjs.com/core` is redirected by `Tools.AssetBaseUrl`. Fix: set both to own origin, or simply never use the features below. https://github.com/BabylonJS/Babylon.js/blob/master/packages/dev/core/src/Misc/tools.pure.ts
- Draco: defaults to `https://cdn.babylonjs.com/draco_wasm_wrapper_gltf.js`, `draco_decoder_gltf.wasm`, `.js` fallback (`DracoCompression.Configuration`). Only glTF + Draco; not used. https://github.com/BabylonJS/Babylon.js/blob/master/packages/dev/core/src/Meshes/Compression/dracoCompression.ts
- KTX2/Basis: `KhronosTextureContainer2.URLConfig` -> `https://cdn.babylonjs.com/babylon.ktx2Decoder.js` plus wasm under `ScriptBaseUrl`. Only for KTX2 textures; not used. https://github.com/BabylonJS/Babylon.js/blob/master/packages/dev/core/src/Misc/khronosTextureContainer2.ts
- Inspector: `DebugLayer.InspectorURL = <cdn>/v<version>/inspector/babylon.inspector.bundle.js`, loaded only by `scene.debugLayer.show()`. Fix: never call it (or override `InspectorURL`). https://github.com/BabylonJS/Babylon.js/blob/master/packages/dev/core/src/Debug/debugLayer.pure.ts
- Default environment/BRDF textures: `scene.createDefaultEnvironment/Skybox`, PBR BRDF DDS (`assets.babylonjs.com/environments/*.dds`), `EnvironmentHelper`. Not touched by StandardMaterial with plain ambient + directional light. Fix: avoid PBRMaterial and the "createDefault*" helpers.
- Shader includes: GLSL is compiled into the library (`ShaderStore`); `ShadersRepository = "src/Shaders/"` is used only for shaders missing from the store, so a bundled build never fetches. WebGPU would pull glslang/twgsl from the CDN; use WebGL (`new Engine`, not `WebGPUEngine`).
- Loaders (glTF/OBJ plugins): `SceneLoader` fetches plugin scripts from the CDN when missing; the scene uses no models.

## 5. `blob:`, wasm, workers, eval
- Babylon: not for primitives + StandardMaterial + lights. `blob:` appears (`createObjectURL`) in image/file/environment-texture tools and the video recorder, workers/wasm only for Draco, KTX2/Basis, physics, audio engines - none used. A source search for a literal `new Function(` in `packages/dev/core/src` found none in the engine paths checked (code search is fuzzy; a runtime check under the real CSP is still worth doing in Task 5). The CSP has no `blob:`, which is fine for img/script; do not load textures from blobs.
- three.js: `WebGLRenderer` + built-in geometries + MeshStandardMaterial need none of them; `createObjectURL` appears only in `LoadingManager` (image loading) and `new Function` only in the node/TSL (WebGPU) code, which the WebGL build path does not import. No wasm, no workers (those belong to Draco/KTX2 loaders and `examples/jsm`).
Sources: https://github.com/BabylonJS/Babylon.js/tree/master/packages/dev/core/src/Misc , https://github.com/mrdoob/three.js/tree/dev/src

## For Task 3 (what to ask him to approve vendoring)
- three: package `three` @ 0.187.0, files `build/three.module.js` (658,900 B) + `build/three.core.js` (1,474,799 B) - two files, ESM, unminified; the 'single file' version is a build output (esbuild) from these.
- Babylon: package `babylonjs` @ 9.38.1, file `babylon.js` (UMD global `BABYLON`), 8,963,369 B (single file, minified, whole library). Smaller option: `@babylonjs/core` @ 9.38.1 bundled with esbuild to one file (size to measure; package unpacked is 74 MB, so install only into a scratch dir, never commit it).

## Concerns
- three has no prebuilt minified single file at this version; both libraries need a bundle step to be small.
- Babylon's only ready-made single file is 9 MB.
