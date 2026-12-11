# Universal PBR V3 — GTX 1650 benchmark

Measured with the published Release x64 engine on an NVIDIA GeForce GTX 1650 (3935 MiB reported dedicated VRAM). Each resolution was run alone; the terrain runner measured 300 idle frames per terrain size and also performed sculpt, smooth, camera movement, raycast, save, and load measurements. Reports are the source of record: `Screenshots/UniversalPBR/V3/Benchmarks/terrain_benchmark_1280x720.json` and `terrain_benchmark_1920x1080.json`.

| Resolution | Terrain | Idle FPS | 1% low | Frame ms | GPU ms | CPU ms | VRAM MB | Process RAM MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 1280×720 | 2×2 km | 61.4 | 47.1 | 16.42 | 12.65 | 10.00 | 219 | 274 |
| 1920×1080 | 2×2 km | 61.4 | 51.8 | 16.52 | 10.49 | 12.17 | 313 | 311 |

The 500 m, 1 km, and 4 km cases are in the JSON files. These measurements are terrain-system benchmarks, not a controlled A/B matrix for PBR features. The runner uses its own generated terrain case and the renderer's current GTX1650 preset; it does not separately measure stochastic, meso, macro, POM on/off, Ultra, shader-only cost, or a camera flythrough at both resolutions. The approximately 60 FPS result is capped/steady-state behavior and should not be read as peak GPU throughput. No 30 FPS Ultra target was tested.
