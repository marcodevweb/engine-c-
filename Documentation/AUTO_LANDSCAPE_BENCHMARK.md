# Auto Landscape Material V1 — Benchmark Record

## Current measurements

| Measurement | Result |
| --- | --- |
| Automated tests (pre-final shader parameter wiring) | 112 passed, 0 failed |
| Frontend TypeScript + Vite build | Passed through a temporary `X:` SUBST path |
| Release x64 build of the edited bridge/terrain projects | Passed before final shader parameter wiring |
| D3D12 shader compilation on the target GPU | Pending live renderer launch |
| GTX 1650 / 1280×720 | Not measured |
| GTX 1650 / 1920×1080 | Not measured |
| FPS average / 1% low / CPU / GPU frametime / VRAM | Not measured |
| 2 km and 4 km terrain workload | Not measured |
| Sculpt update duration | Not measured |

## Interpretation

The repository has existing benchmark commands, but those results are not interchangeable with measurements of this new auto-landscape setup. The feature has not been assigned FPS or VRAM targets without a run on the GTX 1650. The shader evaluates terrain distribution in the pixel shader; the curvature input is a 256×256 RGBA lookup and is rebuilt when marked dirty. The current upload path does not update only the affected chunk or subregion.

Run the target hardware benchmark after opening the editor and loading a project with the three materials installed. Record GPU identity, resolution, terrain size, atmosphere settings, camera movement, run duration and preset alongside the output. Keep the engine's existing frame statistics and GPU timing data; do not extrapolate the result from compilation or unit tests.

