# Asset Store Material Preview Capture

## Existing path

The active Asset Store is `AssetStoreService`, which reads ZIP PBR packages, installs their texture maps into a game project and generates a sphere thumbnail plus a preview gallery from the package maps. The gallery path now uses each package's own slug rather than the original Ground079 slug.

The current preview generator uses the existing CPU/System.Drawing image path. It is not a DirectX 12 render of a material scene. It must not be presented as a native GPU capture, and its images should not be used as proof that the renderer's lighting, shadows, or normal response have been validated.

## Local packages

Auto Landscape V1 registers the local Ground085, Ground037 and Rock060 ZIPs in the existing store at application startup. Previews are generated from each package's actual PBR maps. Original ZIPs and extracted assets stay in the ignored local `Assets/AutoLandscape/SourcePackages/` folder to avoid adding hundreds of megabytes to the source repository. On another checkout, those files must be supplied locally before the startup import can populate the central catalog.

## Outstanding native capture work

A DirectX 12 material preview scene, 1024×1024 square thumbnails, 1920×1080 near/oblique/light-response captures, asset-specific geometry, capture gallery UI, and automated validation for all existing store materials remain outstanding. No AI-generated or unrelated imagery is substituted for those captures.

