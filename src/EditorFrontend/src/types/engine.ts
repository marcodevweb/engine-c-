export interface Vec3 {
  x: number
  y: number
  z: number
}

export type GraphicsPreset = 'low' | 'medium' | 'high' | 'ultra' | 'gtx1650Optimized' | 'cinematic' | 'custom'

export type DebugViewMode =
  | 'lit'
  | 'unlit'
  | 'albedo'
  | 'normals'
  | 'depth'
  | 'roughness'
  | 'metallic'
  | 'directLighting'
  | 'indirectLighting'
  | 'ambientOcclusion'
  | 'shadowCascades'
  | 'lightmaps'
  | 'lightProbes'
  | 'hdrLuminance'
  | 'cloudDensity'
  | 'baseShapeNoise'
  | 'detailNoise'
  | 'weatherMap'
  | 'cloudTransmittance'
  | 'cloudLighting'
  | 'cloudSelfShadows'
  | 'cloudShadowMap'
  | 'rayMarchStepCount'
  | 'temporalHistory'
  | 'historyRejection'
  | 'solarRadiance'
  | 'froxelDensity'
  | 'froxelLighting'
  | 'volumetricScattering'
  | 'volumetricTransmittance'
  | 'cloudOcclusion'
  | 'objectOcclusion'
  | 'volumetricShadows'
  | 'volumetricTemporalHistory'
    | 'volumetricHistoryRejection'
    | 'godRaysOnly'
    | 'nearFieldScattering'
    | 'farFieldScattering'
    | 'atmosphericHaloOnly'
    | 'bloomOnly'
    | 'fogDensity'
    | 'fogExtinction'
    | 'fogTransmittance'
    | 'fogScattering'
    | 'fogAlbedo'
    | 'localVolumeBounds'
    | 'volumeOverlap'
    | 'terrainFollowingDebug'
    | 'fogNoiseDensity'
    | 'fogWindDirection'
    | 'froxelGridDebug'
    | 'volumeCountPerTile'
    | 'fogAnimatedNoise'
    | 'volumetricUpsampling'
    | 'volumetricHistoryWeight'
    | 'volumetricFrameDifference'
  | 'terrainHeightmap'
  | 'terrainWireframe'
  | 'terrainNormals'
  | 'terrainSlope'
  | 'terrainChunks'
  | 'terrainLod'
  | 'terrainDirtyRegions'
  | 'terrainBrushInfluence'
  | 'terrainRaycastHit'
  | 'terrainCollision'
  | 'terrainBounds'
  | 'terrainErosionFlow'
  | 'materialBaseColor'
  | 'materialNormalMap'
  | 'materialRoughness'
  | 'materialMetallic'
  | 'materialAo'
  | 'materialHeight'
  | 'materialIds'
  | 'materialWeightMaps'
  | 'materialLayerWeights'
  | 'materialTexCoords'
  | 'materialTriplanarWeights'
  | 'materialStochasticTiles'
  | 'materialMacroVariation'
  | 'materialMipLevels'
  | 'materialBrushInfluence'
  | 'materialComplexity'
  | 'materialDetailNormal'
  | 'materialNearScale'
  | 'materialMediumScale'
  | 'materialMacroScale'
  | 'materialTextureDerivatives'
  | 'materialPomDepth'
  | 'materialTextureLod'
  | 'materialFootprintLod'
  | 'materialScaleWeights'
  | 'materialMesoStructure'
  | 'materialRegionalStructure'
  | 'materialMacroStructure'
  | 'materialNormalVariance'

export type LandscapeEditorMode = 'select' | 'sculpt' | 'paint' | 'settings'
export type TerrainSculptTool =
  | 'sculpt'
  | 'lower'
  | 'smooth'
  | 'flatten'
  | 'ramp'
  | 'noise'
  | 'thermalErosion'
  | 'hydraulicErosion'
  | 'terrace'
  | 'restore'
  | 'select'
  | 'stamp'
export type TerrainBrushShape = 'circle' | 'square' | 'ellipse' | 'alphaBrush' | 'patternBrush'
export type TerrainBrushFalloffProfile =
  | 'linear'
  | 'smooth'
  | 'spherical'
  | 'gaussian'
  | 'broadHill'
  | 'mountain'
  | 'plateau'
  | 'tip'
  | 'hard'
  | 'customCurve'
export type TerrainFlattenMode = 'both' | 'raiseOnly' | 'lowerOnly'
export type TerrainFlattenTarget = 'firstClick' | 'manualHeight' | 'regionAverage' | 'eyedropper'
export type TerrainNoiseKind = 'perlin' | 'simplex' | 'fbm' | 'ridged' | 'cellular' | 'domainWarp'
export type TerrainRestoreMode = 'original' | 'zero' | 'customHeight'
export type TerrainSelectionMode = 'rectangle' | 'circle' | 'brush' | 'freehand'
export type TerrainStampType = 'mountainPeak' | 'ridge' | 'crater' | 'mesa' | 'dune' | 'canyon'
export type TerrainProceduralPreset = 'mountains' | 'hills' | 'plains' | 'valleys' | 'island' | 'rocky' | 'custom'

export interface TerrainBrushHit {
  isValid: boolean
  worldPosition: Vec3
  localPosition: Vec3
  gridX: number
  gridZ: number
  normal: Vec3
  slopeDegrees: number
  terrainId: string
  chunkX: number
  chunkZ: number
  distance: number
  mouseLocalX: number
  mouseLocalY: number
  ndcX: number
  ndcY: number
  reprojectionErrorPx: number
}

export interface TerrainBrushPreset {
  id: string
  name: string
  radiusMeters: number
  strength: number
  falloff: number
  falloffProfile: TerrainBrushFalloffProfile
  raiseSpeedMps: number
  autoSmoothEnabled: boolean
  autoSmoothStrength: number
  isCustom?: boolean
}

export interface TerrainBrushSettings {
  activePresetId: string
  radiusMeters: number
  strength: number
  raiseSpeedMps: number
  falloff: number
  smoothness: number
  spacing: number
  rotationDegrees: number
  horizontalScale: number
  verticalScale: number
  previewOpacity: number
  pressure: number
  shape: TerrainBrushShape
  falloffProfile: TerrainBrushFalloffProfile
  customCurvePoints: number[]
  invertMask: boolean
  activeAlphaMaskName: string
  stampType: TerrainStampType
  smoothIterations: number
  smoothKernelSize: number
  smoothDetailPreservation: number
  smoothEdgePreservation: number
  flattenMode: TerrainFlattenMode
  flattenTarget: TerrainFlattenTarget
  flattenHeightMeters: number
  flattenSoftness: number
  rampWidthMeters: number
  rampSoftness: number
  noiseKind: TerrainNoiseKind
  noiseSeed: number
  noiseFrequency: number
  noiseAmplitude: number
  noiseOctaves: number
  noiseLacunarity: number
  noiseGain: number
  noiseWarpStrength: number
  noiseDirectionAngle: number
  erosionIterations: number
  erosionRain: number
  erosionEvaporation: number
  erosionSedimentCapacity: number
  erosionDeposition: number
  erosionCriticalSlopeDeg: number
  erosionHardness: number
  erosionScale: number
  terraceStepHeightMeters: number
  terraceLevels: number
  terraceSoftness: number
  terraceSlope: number
  restoreMode: TerrainRestoreMode
  restoreCustomHeightMeters: number
  selectionMode: TerrainSelectionMode
  autoSmoothEnabled: boolean
  autoSmoothStrength: number
  autoSmoothRadiusScale: number
  autoSmoothIterations: number
  autoSmoothDetailPreservation: number
  autoSmoothHeightPreservation: number
  showRaycastDebug: boolean
}

export interface TerrainStats {
  totalChunks: number
  visibleChunks: number
  renderedTriangles: number
  activeLod0Chunks: number
  activeLod1Chunks: number
  activeLod2Chunks: number
  activeLod3Chunks: number
  lastUpdateMs: number
  ramBytes: number
  estimatedVramBytes: number
  selectedSamples: number
  selectionAreaSqM: number
  selectionMinY: number
  selectionMaxY: number
  selectionAvgY: number
}

export interface TerrainHistoryEntry {
  id: string
  operationName: string
  patchWidth: number
  patchHeight: number
  memoryBytes: number
  isCurrentOrApplied: boolean
}

export interface TerrainRampState {
  hasStart: boolean
  hasEnd: boolean
  startWorld: Vec3
  endWorld: Vec3
  widthMeters: number
  softness: number
}

export interface LandscapeState {
  mode: string
  activeTool: string
  effectiveTool: string
  activeTerrainId: string | null
  hasRaycastHit: boolean
  hitWorldPos: Vec3
  hitNormal: Vec3
  hitSlopeDegrees: number
  lastHit?: TerrainBrushHit
  isSculpting: boolean
  isTwoButtonLowering: boolean
  brush: TerrainBrushSettings
  presets?: TerrainBrushPreset[]
  resolutionWarning?: string | null
  stats: TerrainStats | null
  ramp: TerrainRampState
  canUndo: boolean
  canRedo: boolean
  history: TerrainHistoryEntry[]
  erosionRunning: boolean
  erosionProgress: number
}

export type VolumetricLightingPreset =
  | 'naturalDaylight'
  | 'cloudBreak'
  | 'realisticCloudGodRays'
  | 'morningAtmosphere'
  | 'goldenHour'
  | 'forestLightShafts'
  | 'denseFog'
export type VolumetricQualityPreset = 'low' | 'medium' | 'high' | 'ultra' | 'gtx1650Optimized'

export type CloudType = 'cumulus' | 'stratocumulus' | 'stratus' | 'cumulonimbus'
export type WeatherPreset = 'clearSky' | 'fewClouds' | 'partlyCloudy' | 'mostlyCloudy' | 'overcast' | 'toweringCumulus'
export type CloudQualityPreset = 'low' | 'medium' | 'high' | 'ultra' | 'gtx1650Optimized'
export type CloudRenderResolution = 'quarter' | 'half' | 'full'

export type LightingMode = 'realtime' | 'baked' | 'mixed'
export type ShadowFilterMode = 'pcf' | 'pcss'
export type GlobalIlluminationMode = 'off' | 'skyIrradiance' | 'bakedProbes' | 'ssgi' | 'hybrid'
export type AmbientOcclusionMode = 'off' | 'ssao' | 'gtao'
export type ExposureMode = 'manual' | 'auto'
export type ToneMappingOperator = 'acesFilmic' | 'neutralFilmic'

export interface AtmosphereSettings {
  enabled: boolean
  rayleighScattering: Vec3
  rayleighDensityKm: number
  mieScattering: number
  mieAbsorption: number
  mieAnisotropy: number
  ozoneAbsorption: Vec3
  atmosphereHeightKm: number
  groundAlbedo: Vec3
  aerialPerspective: number
  skyIntensity: number
  skyQuality: number
}

export interface SunSettings {
  enabled: boolean
  elevationDegrees: number
  azimuthDegrees: number
  intensityLux: number
  temperatureKelvin: number
  angularDiameterDegrees: number
  castShadows: boolean
  shadowFilter: ShadowFilterMode
  shadowResolution: number
  shadowDistance: number
  cascadeCount: number
  shadowStrength: number
  shadowBias: number
  normalBias: number
  shadowSoftness: number
  cascadeSplitLambda: number
  indirectLightingIntensity: number
  lightingMode: LightingMode
  atmosphericHalo: number
  limbDarkening: number
  cloudOcclusion: boolean
}

export interface GlobalIlluminationSettings {
  mode: GlobalIlluminationMode
  skyIrradianceIntensity: number
  bounceIntensity: number
  ssgiIntensity: number
  ssgiDistance: number
  probeSpacingMeters: number
  showProbesInViewport: boolean
}

export interface AmbientOcclusionSettings {
  mode: AmbientOcclusionMode
  radius: number
  intensity: number
  falloff: number
  bias: number
  halfResolution: boolean
}

export interface PostProcessingSettings {
  exposureMode: ExposureMode
  manualEv100: number
  autoExposureMinEv: number
  autoExposureMaxEv: number
  adaptationSpeed: number
  toneMapper: ToneMappingOperator
  whiteBalanceTemperatureK: number
  whiteBalanceTint: number
  bloomEnabled: boolean
  bloomIntensity: number
  bloomThreshold: number
  bloomRadius: number
}

export interface VolumetricCloudSettings {
  enabled: boolean
  cloudType: CloudType
  weatherPreset: WeatherPreset
  seed: number
  qualityPreset: CloudQualityPreset
  coverage: number
  density: number
  baseShapeScale: number
  detailScale: number
  erosionStrength: number
  turbulence: number
  weatherMapScale: number
  baseAltitudeMeters: number
  topAltitudeMeters: number
  maxRenderDistanceMeters: number
  scattering: number
  absorption: number
  extinction: number
  forwardScattering: number
  backScattering: number
  multipleScattering: number
  ambientContribution: number
  silverLining: number
  windDirectionDegrees: number
  windSpeedMps: number
  shapeAnimationSpeed: number
  detailAnimationSpeed: number
  weatherEvolutionSpeed: number
  animationEnabled: boolean
  selfShadowing: boolean
  cloudShadowsEnabled: boolean
  shadowResolution: number
  shadowDistanceMeters: number
  shadowIntensity: number
  shadowSoftness: number
  shadowUpdateRate: number
  renderResolution: CloudRenderResolution
  primaryRaySteps: number
  lightRaySteps: number
  temporalReprojection: boolean
  emptySpaceSkipping: boolean
  adaptiveSampling: boolean
}

export interface BakedLightingMetadata {
  hasBakedData: boolean
  isDirty: boolean
  lastBakedUtc: string | null
  bakedSunElevation: number
  bakedSunAzimuth: number
  lightmapResolution: number
  texelsPerMeter: number
  samplesPerTexel: number
  bounceCount: number
  maxRayDistance: number
  denoising: boolean
  probeCount: number
}

export interface VolumetricLightingSettings {
  enabled: boolean
  godRaysEnabled: boolean
  preset: VolumetricLightingPreset
  qualityPreset: VolumetricQualityPreset
  volumetricDistanceMeters: number
  nearFieldDistanceMeters: number
  farFieldDistanceMeters: number
  atmosphericLightShaftsEnabled: boolean
  cloudShadowContrast: number
  scatteringIntensity: number
  scatteringAlbedo: Vec3
  absorption: number
  extinction: number
  anisotropy: number
  multipleScattering: number
  ambientContribution: number
  heightFogEnabled: boolean
  fogDensity: number
  baseHeightMeters: number
  heightFalloff: number
  maxFogDistanceMeters: number
  cloudShadowsEnabled: boolean
  objectShadowsEnabled: boolean
  shadowStrength: number
  shadowFiltering: boolean
  densityNoiseEnabled: boolean
  noiseScale: number
  noiseStrength: number
  noiseSpeed: number
  froxelWidth: number
  froxelHeight: number
  depthSlices: number
  noise3DResolution: number
  interpolationQuality: number
  temporalReprojection: boolean
  temporalBlend: number
  jitterEnabled: boolean
  highQualityUpsampling: boolean
  spatialSmoothing: number
  integrationQuality: number
}

export interface SceneEnvironmentData {
  preset: GraphicsPreset
  debugView: DebugViewMode
  atmosphere: AtmosphereSettings
  sun: SunSettings
  globalIllumination: GlobalIlluminationSettings
  ambientOcclusion: AmbientOcclusionSettings
  postProcessing: PostProcessingSettings
  volumetricClouds: VolumetricCloudSettings
  volumetricLighting: VolumetricLightingSettings
  bakedLighting: BakedLightingMetadata
}

export interface AppInfo {
  name: string
  version: string
  defaultProjectsDir: string
  gpuName: string
  dedicatedVramMb: number
  graphicsApi: string
  maximized: boolean
}

export interface ProjectSummary {
  id: string
  name: string
  projectDirectory: string
  projectFilePath: string
  lastModifiedUtc: string
  hasThumbnail: boolean
  thumbnailDataUrl: string | null
  isValid: boolean
}

export interface ProjectValidationResult {
  isValid: boolean
  errorMessage: string | null
  finalDirectory: string
}

export interface TerrainComponentData {
  widthMeters: number
  lengthMeters: number
  resolution: number
  maxHeightMeters: number
  materialName: string
  tileSizeMeters: number
  minHeightMeters?: number
  chunkSizeQuads?: number
  lodScreenErrorScale?: number
  primaryColorHex: string
  secondaryColorHex: string
  lineIntensity: number
  roughness: number
  metallic: number
  triplanarCheckerboard?: boolean
}

export interface PbrMaterialData {
  isCheckerboard: boolean
  baseColorHex: string
  metallic: number
  roughness: number
  aoFactor: number
  emissiveHex: string
  emissiveIntensity: number
  isStatic: boolean
  castShadows: boolean
}

export interface PrimitiveComponentData {
  shape: 'cube' | 'sphere' | 'cylinder' | 'plane'
  material: PbrMaterialData
}

export interface TransformData {
  position: Vec3
  rotation: Vec3
  scale: Vec3
}

export type FogVolumeKind = 'global' | 'ground' | 'local' | 'height' | 'layered'
export type FogVolumeShape = 'box' | 'sphere' | 'ellipsoid' | 'cylinder' | 'capsule'
export type FogCoverageMode = 'wholeWorld' | 'selectedTerrain' | 'customRegion'
export type FogMovementMode = 'internalFlow' | 'volumeDrift' | 'combined'
export type FogBlendMode = 'additive' | 'maximum' | 'override'
export type FogPreset =
  | 'softGroundFog'
  | 'morningMist'
  | 'forestFog'
  | 'riverFog'
  | 'mountainFog'
  | 'denseFog'
  | 'roadFog'
  | 'nightFog'
  | 'coloredFog'
  | 'custom'
export type FogQualityPreset = 'low' | 'medium' | 'high' | 'ultra' | 'gtx1650Optimized'
export type FogPlacementMode = 'none' | 'clickPlace' | 'areaDrag'
export type GizmoMode = 'select' | 'translate' | 'rotate' | 'scale'
export type GizmoSpace = 'world' | 'local'

export interface ViewportEditorState {
  gizmoMode: GizmoMode
  gizmoSpace: GizmoSpace
  showFogBounds: boolean
  snapEnabled: boolean
  positionSnapMeters?: number
  rotationSnapDegrees?: number
  scaleSnap?: number
  placementMode: FogPlacementMode
  pendingFogKind: FogVolumeKind
  pendingFogShape: FogVolumeShape
  isDraggingArea?: boolean
  previewWidthMeters?: number
  previewLengthMeters?: number
  previewHeightMeters?: number
}

export interface PlacementPreviewInfo {
  width: number
  length: number
  height: number
}

export interface FogVolumeComponentData {
  enabled: boolean
  kind: FogVolumeKind
  shape: FogVolumeShape
  coverageMode: FogCoverageMode
  targetTerrainId: string | null
  coverageMarginMeters: number
  preset: FogPreset
  showBounds: boolean
  blendMode: FogBlendMode
  priority: number
  widthMeters: number
  lengthMeters: number
  heightMeters: number
  colorHex: string
  transparencyPercent: number
  density: number
  intensity: number
  extinction: number
  absorption: number
  emissiveColorHex: string
  emissiveIntensity: number
  terrainFollowing: boolean
  baseHeightMeters: number
  heightOffsetMeters: number
  layerThicknessMeters: number
  minAltitudeMeters: number
  maxAltitudeMeters: number
  heightFalloff: number
  terrainReliefInfluence: number
  depressionConcentration: number
  elevationDissipation: number
  edgeSoftness: number
  horizontalFalloff: number
  verticalFalloff: number
  radialFalloff: number
  bottomFade: number
  topFade: number
  fadeDistanceMeters: number
  noiseEnabled: boolean
  noiseScale: number
  noiseStrength: number
  noiseContrast: number
  detailScale: number
  detailStrength: number
  turbulence: number
  noiseSeed: number
  octaves: number
  animationEnabled: boolean
  animationPaused: boolean
  movementMode: FogMovementMode
  windSpeedMps: number
  windDirectionDegrees: number
  windDirectionX: number
  windDirectionZ: number
  verticalMovement: number
  turbulenceSpeed: number
  detailAnimationSpeed: number
  movementScale: number
  animationTimeScale: number
  useGlobalWind: boolean
  loopMovement: boolean
  maxDriftDistanceMeters: number
  receiveSunLight: boolean
  receiveSkyLight: boolean
  receiveObjectShadows: boolean
  receiveCloudShadows: boolean
  affectGodRays: boolean
  anisotropy: number
  scattering: number
  multipleScattering: number
  maxRenderDistanceMeters: number
  qualityPreset: FogQualityPreset
  lodLevel: number
  temporalReprojection: boolean
}

export interface SceneEntity {
  id: string
  parentId?: string | null
  name: string
  kind: 'folder' | 'terrain' | 'primitive' | 'atmosphere' | 'sun' | 'skyLight' | 'volumetricClouds' | 'volumetricLighting' | 'postProcessing' | 'fogVolume'
  visible: boolean
  transform: TransformData
  terrain?: TerrainComponentData
  primitive?: PrimitiveComponentData
  fogVolume?: FogVolumeComponentData
}

export interface SceneCameraState {
  position: Vec3
  yawDegrees: number
  pitchDegrees: number
  moveSpeed: number
  fovDegrees: number
  nearPlane: number
  farPlane: number
}

export interface SceneState {
  name: string
  selectedEntityId: string | null
  camera: SceneCameraState
  environment: SceneEnvironmentData
  entities: SceneEntity[]
  canUndo?: boolean
  canRedo?: boolean
}

export interface EditorLayoutSettings {
  leftPanelWidth: number
  rightPanelWidth: number
  bottomPanelHeight: number
  showGrid: boolean
  vsync: boolean
  targetFps: number
  autosaveIntervalSeconds: number
}

export interface ActiveProjectInfo {
  id: string
  name: string
  directory: string
  projectFilePath: string
  lastModifiedUtc: string
}

export interface ProjectLoadedPayload {
  loaded: boolean
  recoveredFromBackup?: boolean
  isValidationScene?: boolean
  project: ActiveProjectInfo
  layout: EditorLayoutSettings
  scene: SceneState
  landscape?: LandscapeState
}

export interface RenderPassTiming {
  name: string
  gpuMs: number
}

export interface RenderTelemetry {
  fps: number
  onePercentLowFps: number
  frameTimeMs: number
  gpuFrameTimeMs: number
  cpuFrameTimeMs: number
  viewportWidth: number
  viewportHeight: number
  gpuName: string
  graphicsApi: string
  dedicatedVramMb: number
  vramUsedMb: number
  processRamMb: number
  drawCalls: number
  triangleCount: number
  deviceHealthy: boolean
  averageLuminance: number
  currentEv100: number
  passTimings: RenderPassTiming[]
  cameraPosition: Vec3
  cameraSpeed: number
  activeFogVolumeCount?: number
  saveState: 'idle' | 'dirty' | 'saving' | 'saved' | 'error'
  lastSavedUtc: string
}

export interface TerrainEstimate {
  vertexCount: number
  triangleCount: number
  estimatedMemoryBytes: number
  isValid: boolean
  validationError: string | null
  estimatedRamBytes?: number
  chunkCount?: number
}

export interface ContentItem {
  name: string
  relativePath: string
  fullPath: string
  isDirectory: boolean
  extension: string
  sizeBytes: number
  lastModifiedUtc: string
}

export interface BakeProgressState {
  running: boolean
  stage: string
  progress01: number
  elapsedSeconds: number
  estimatedRemainingSeconds: number | null
}
