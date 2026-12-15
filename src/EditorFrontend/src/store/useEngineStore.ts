import { create } from 'zustand'
import { engineBridge } from '../bridge/engineBridge'
import type {
  ActiveProjectInfo,
  AppInfo,
  BakeProgressState,
  BakedLightingMetadata,
  CloudQualityPreset,
  ContentItem,
  DebugViewMode,
  EditorLayoutSettings,
  FogCoverageMode,
  FogPlacementMode,
  FogPreset,
  FogVolumeComponentData,
  FogVolumeKind,
  FogVolumeShape,
  GraphicsPreset,
  LandscapeEditorMode,
  LandscapeState,
  PlacementPreviewInfo,
  ProjectLoadedPayload,
  ProjectSummary,
  RenderTelemetry,
  SceneEntity,
  SceneEnvironmentData,
  SceneState,
  TerrainBrushSettings,
  TerrainProceduralPreset,
  TerrainSculptTool,
  ViewportEditorState,
  VolumetricLightingPreset,
  VolumetricQualityPreset,
  WeatherPreset,
} from '../types/engine'

export type ActiveModal = 'none' | 'createProject' | 'createTerrain' | 'lightingSettings' | 'about'
export type LightingTab = 'ambiente' | 'nuvens' | 'volumetricos' | 'tempoReal' | 'gi' | 'baked' | 'ao' | 'pos' | 'desempenho'

interface SaveStatus {
  state: 'idle' | 'dirty' | 'saving' | 'saved' | 'error'
  lastSavedUtc: string | null
  error: string | null
}

interface ToastMessage {
  id: number
  text: string
  kind: 'info' | 'success' | 'error'
}

interface EngineStore {
  initialized: boolean
  screen: 'browser' | 'editor'
  isValidationScene: boolean
  appInfo: AppInfo | null
  projects: ProjectSummary[]
  defaultProjectsDir: string
  activeProject: ActiveProjectInfo | null
  layout: EditorLayoutSettings
  scene: SceneState | null
  telemetry: RenderTelemetry | null
  saveStatus: SaveStatus
  assets: ContentItem[]
  currentAssetPath: string
  assetSearch: string
  modal: ActiveModal
  lightingTab: LightingTab
  bakeProgress: BakeProgressState
  toast: ToastMessage | null
  loadingProjects: boolean
  gizmoState: ViewportEditorState
  placementPreview: PlacementPreviewInfo | null
  selectedEntityIds: string[]
  hasCopiedFog: boolean
  recentFogColors: string[]
  landscape: LandscapeState | null

  initialize: () => Promise<void>
  refreshProjects: () => Promise<void>
  openProject: (projectFilePath: string) => Promise<void>
  createProject: (name: string, location: string) => Promise<void>
  openValidationScene: () => Promise<void>
  removeRecentProject: (id: string) => Promise<void>
  openProjectFolder: (projectDirectory: string) => Promise<void>
  returnToBrowser: () => Promise<void>

  setModal: (modal: ActiveModal, lightingTab?: LightingTab) => void
  setLightingTab: (tab: LightingTab) => void
  showToast: (text: string, kind?: 'info' | 'success' | 'error') => void

  selectEntity: (entityId: string | null) => Promise<void>
  updateEntity: (entityId: string, patch: Partial<SceneEntity>) => Promise<void>
  deleteEntity: (entityId: string) => Promise<void>
  createTerrain: (params: {
    name: string
    widthMeters: number
    lengthMeters: number
    resolution: number
    maxHeightMeters: number
    materialName: string
    tileSizeMeters: number
    autoLandscape?: boolean
    autoLandscapePreset?: string
  }) => Promise<void>
  importCreateTerrain: (params: { name: string; path: string; format: string; widthMeters: number; lengthMeters: number; resolution: number; minHeightMeters: number; maxHeightMeters: number; materialName: string; tileSizeMeters: number; sourceWidth: number; sourceHeight: number; byteOrder: 'little' | 'big'; flipY: boolean; invert: boolean; exrChannel: 'R' | 'G' | 'B' | 'A'; normalize: boolean; autoLandscape?: boolean; autoLandscapePreset?: string }) => Promise<void>
  createPrimitive: (shape: 'cube' | 'sphere' | 'cylinder' | 'plane', name?: string) => Promise<void>
  createFogVolume: (kind: FogVolumeKind, shape?: FogVolumeShape, coverTerrain?: boolean) => Promise<void>
  duplicateFogVolume: (entityId: string) => Promise<void>
  applyFogPreset: (entityId: string, preset: FogPreset) => Promise<void>
  coverTerrainWithFog: (entityId: string, coverageMode: FogCoverageMode, marginMeters?: number, terrainId?: string | null) => Promise<void>
  copyFogProperties: (entityId: string) => Promise<void>
  pasteFogProperties: (entityId: string) => Promise<void>
  resetFogDefaults: (entityId: string) => Promise<void>
  updateEntitiesBatch: (entityIds: string[], fogVolumePatch: Partial<FogVolumeComponentData>) => Promise<void>
  toggleMultiSelectEntity: (entityId: string) => void
  addRecentFogColor: (hex: string) => void
  setFogPlacementMode: (mode: FogPlacementMode, kind?: FogVolumeKind, shape?: FogVolumeShape) => Promise<void>
  setEditorGizmo: (patch: Partial<ViewportEditorState>) => Promise<void>
  updateEnvironment: (patch: Partial<SceneEnvironmentData>) => Promise<void>
  resetEarthDefaults: () => Promise<void>
  applyGraphicsPreset: (preset: GraphicsPreset) => Promise<void>
  applyWeatherPreset: (weatherPreset: WeatherPreset) => Promise<void>
  applyCloudQualityPreset: (qualityPreset: CloudQualityPreset) => Promise<void>
  resetCloudDefaults: () => Promise<void>
  applyVolumetricPreset: (volumetricPreset: VolumetricLightingPreset) => Promise<void>
  applyVolumetricQualityPreset: (qualityPreset: VolumetricQualityPreset) => Promise<void>
  resetVolumetricDefaults: () => Promise<void>
  setDebugView: (debugView: DebugViewMode) => Promise<void>
  setLandscapeMode: (mode: LandscapeEditorMode) => Promise<void>
  setLandscapeTool: (tool: TerrainSculptTool) => Promise<void>
  updateLandscapeBrush: (patch: Partial<TerrainBrushSettings>) => Promise<void>
  applyLandscapePreset: (presetId: string) => Promise<void>
  saveLandscapePreset: (name: string) => Promise<void>
  importLandscapeAlphaMask: () => Promise<void>
  generateLandscapeRelief: (opts: {
    preset: TerrainProceduralPreset
    amplitudeMeters: number
    frequency: number
    seed: number
    octaves: number
    roughness: number
    addToExisting: boolean
    applyThermalPass: boolean
    captureAsOriginal: boolean
  }) => Promise<void>
  landscapeUndo: () => Promise<void>
  landscapeRedo: () => Promise<void>
  jumpLandscapeHistory: (commandId: string) => Promise<void>
  startLandscapeErosion: (onlySelected?: boolean) => Promise<void>
  cancelLandscapeErosion: () => Promise<void>
  landscapeSelectionAction: (action: 'invert' | 'clear' | 'copy' | 'paste' | 'raise' | 'lower' | 'restore', deltaMeters?: number) => Promise<void>
  importLandscapeHeightmap: () => Promise<void>
  exportLandscapeHeightmap: (format: 'png' | 'raw') => Promise<void>
  clearLandscapeRamp: () => Promise<void>
  startBake: (meta?: Partial<BakedLightingMetadata>) => Promise<void>
  cancelBake: () => Promise<void>

  undo: () => Promise<void>
  redo: () => Promise<void>
  saveScene: () => Promise<void>
  focusSelected: () => Promise<void>
  resetCamera: () => Promise<void>
  updateRenderSettings: (patch: Partial<Pick<EditorLayoutSettings, 'showGrid' | 'vsync' | 'targetFps'>>) => Promise<void>
  updateLayout: (patch: Partial<Pick<EditorLayoutSettings, 'leftPanelWidth' | 'rightPanelWidth' | 'bottomPanelHeight'>>) => Promise<void>
  loadAssets: (relativePath?: string, search?: string) => Promise<void>
  openAssetsFolder: () => Promise<void>
}

const DEFAULT_LAYOUT: EditorLayoutSettings = {
  leftPanelWidth: 260,
  rightPanelWidth: 330,
  bottomPanelHeight: 195,
  showGrid: true,
  vsync: true,
  targetFps: 120,
  autosaveIntervalSeconds: 45,
}

let toastCounter = 0

export const useEngineStore = create<EngineStore>((set, get) => ({
  initialized: false,
  screen: 'browser',
  isValidationScene: false,
  appInfo: null,
  projects: [],
  defaultProjectsDir: '',
  activeProject: null,
  layout: DEFAULT_LAYOUT,
  scene: null,
  telemetry: null,
  saveStatus: { state: 'idle', lastSavedUtc: null, error: null },
  assets: [],
  currentAssetPath: '',
  assetSearch: '',
  modal: 'none',
  lightingTab: 'ambiente',
  bakeProgress: { running: false, stage: '', progress01: 0, elapsedSeconds: 0, estimatedRemainingSeconds: null },
  toast: null,
  loadingProjects: true,
  gizmoState: {
    gizmoMode: 'translate',
    gizmoSpace: 'world',
    showFogBounds: true,
    snapEnabled: false,
    positionSnapMeters: 1,
    rotationSnapDegrees: 15,
    scaleSnap: 0.25,
    placementMode: 'none',
    pendingFogKind: 'local',
    pendingFogShape: 'box',
    isDraggingArea: false,
    previewWidthMeters: 24,
    previewLengthMeters: 24,
    previewHeightMeters: 10,
  },
  placementPreview: null,
  selectedEntityIds: [],
  hasCopiedFog: false,
  recentFogColors: ['#EDF3FA', '#DCE8E2', '#8B5CF6', '#F59E0B', '#60A5FA'],
  landscape: null,

  initialize: async () => {
    if (get().initialized) return
    engineBridge.init()

    engineBridge.onEvent<RenderTelemetry>('engine.telemetry', (telemetry) => {
      set({ telemetry })
    })

    engineBridge.onEvent<SaveStatus>('project.saveStatus', (status) => {
      set({ saveStatus: status })
    })

    engineBridge.onEvent<SceneState>('scene.updated', (scene) => {
      set({ scene })
    })

    engineBridge.onEvent<SceneState>('scene.stateUpdated', (scene) => {
      set({ scene, selectedEntityIds: scene.selectedEntityId ? [scene.selectedEntityId] : [] })
    })

    engineBridge.onEvent<ViewportEditorState>('editor.gizmoStateChanged', (gizmoState) => {
      set((s) => ({
        gizmoState,
        placementPreview: gizmoState.placementMode === 'none' ? null : s.placementPreview,
      }))
    })

    engineBridge.onEvent<PlacementPreviewInfo>('editor.placementPreview', (placementPreview) => {
      set({ placementPreview })
    })

    engineBridge.onEvent<ProjectLoadedPayload>('scene.validationLoaded', (res) => {
      if (res && res.loaded) {
        set({
          screen: 'editor',
          isValidationScene: true,
          activeProject: res.project,
          layout: res.layout,
          scene: res.scene,
          landscape: res.landscape ?? null,
          modal: 'none',
          assets: [],
        })
      }
    })

    engineBridge.onEvent<LandscapeState>('landscape.stateUpdated', (landscape) => {
      set({ landscape })
    })

    engineBridge.onEvent<{ progress: number }>('landscape.erosionProgress', ({ progress }) => {
      set((s) => (s.landscape ? { landscape: { ...s.landscape, erosionRunning: true, erosionProgress: progress } } : s))
    })

    engineBridge.onEvent<{ ok: boolean; error?: string }>('landscape.erosionCompleted', (res) => {
      if (res.ok) {
        get().showToast('Erosão hidráulica concluída.', 'success')
      } else if (res.error) {
        get().showToast(`Erosão: ${res.error}`, 'info')
      }
    })

    engineBridge.onEvent<BakeProgressState>('lighting.bakeProgress', (bp) => {
      set({ bakeProgress: bp })
    })

    engineBridge.onEvent<{ ok: boolean; cancelled?: boolean; error?: string; probeCount?: number }>('lighting.bakeCompleted', (res) => {
      set({ bakeProgress: { running: false, stage: '', progress01: 0, elapsedSeconds: 0, estimatedRemainingSeconds: null } })
      if (res.ok) {
        get().showToast(`Iluminação pré-calculada concluída (${res.probeCount ?? 0} sondas).`, 'success')
      } else if (res.cancelled) {
        get().showToast('Cálculo de iluminação cancelado.', 'info')
      } else if (res.error) {
        get().showToast(`Erro no cálculo: ${res.error}`, 'error')
      }
    })

    engineBridge.onEvent('assets.changed', () => {
      const { currentAssetPath, assetSearch, screen, isValidationScene } = get()
      if (screen === 'editor' && !isValidationScene) {
        get().loadAssets(currentAssetPath, assetSearch).catch(() => {})
      }
    })

    if (!engineBridge.isNativeHost) {
      set({ initialized: true, loadingProjects: false })
      return
    }

    try {
      const [appInfo, listRes] = await Promise.all([
        engineBridge.sendRequest<AppInfo>('app.getInfo'),
        engineBridge.sendRequest<{ projects: ProjectSummary[]; defaultLocation: string }>('projects.list'),
      ])
      set({
        initialized: true,
        appInfo,
        projects: listRes.projects,
        defaultProjectsDir: listRes.defaultLocation || appInfo.defaultProjectsDir,
        loadingProjects: false,
      })
      const driveProject = new URLSearchParams(location.search).get('driveProject')
      if (driveProject) {
        await get().openProject(driveProject)
        if (location.search.includes('&parked=1')) await get().loadAssets(get().projects.some(p=>p.name==='Teste Engine') && driveProject.endsWith('Teste Engine.engineproject')?'Carros':'','')
        else await engineBridge.sendRequest('car.toggle', {}, 90000)
      }
    } catch (err) {
      set({ initialized: true, loadingProjects: false })
      get().showToast((err as Error).message, 'error')
    }
  },

  refreshProjects: async () => {
    if (!engineBridge.isNativeHost) return
    set({ loadingProjects: true })
    try {
      const res = await engineBridge.sendRequest<{ projects: ProjectSummary[]; defaultLocation: string }>('projects.list')
      set({ projects: res.projects, defaultProjectsDir: res.defaultLocation, loadingProjects: false })
    } catch (err) {
      set({ loadingProjects: false })
      get().showToast((err as Error).message, 'error')
    }
  },

  openProject: async (projectFilePath) => {
    const res = await engineBridge.sendRequest<ProjectLoadedPayload>('projects.open', { projectFilePath }, 120000)
    set({
      screen: 'editor',
      isValidationScene: Boolean(res.isValidationScene),
      activeProject: res.project,
      layout: res.layout,
      scene: res.scene,
      landscape: res.landscape ?? null,
      modal: 'none',
      currentAssetPath: '',
      assetSearch: '',
      saveStatus: { state: 'saved', lastSavedUtc: new Date().toISOString(), error: null },
    })
    await get().loadAssets('', '')
    if (res.recoveredFromBackup) {
      get().showToast('Cena restaurada automaticamente a partir do backup de recuperação.', 'info')
    }
  },

  createProject: async (name, location) => {
    const res = await engineBridge.sendRequest<ProjectLoadedPayload>('projects.create', { name, location })
    set({
      screen: 'editor',
      isValidationScene: false,
      activeProject: res.project,
      layout: res.layout,
      scene: res.scene,
      landscape: res.landscape ?? null,
      modal: 'none',
      currentAssetPath: '',
      assetSearch: '',
      saveStatus: { state: 'saved', lastSavedUtc: new Date().toISOString(), error: null },
    })
    await get().loadAssets('', '')
    get().showToast(`Projeto "${res.project.name}" criado.`, 'success')
  },

  openValidationScene: async () => {
    const res = await engineBridge.sendRequest<ProjectLoadedPayload>('scene.openValidationScene')
    set({
      screen: 'editor',
      isValidationScene: true,
      activeProject: res.project,
      layout: res.layout,
      scene: res.scene,
      landscape: res.landscape ?? null,
      modal: 'none',
      assets: [],
      saveStatus: { state: 'saved', lastSavedUtc: new Date().toISOString(), error: null },
    })
    get().showToast('Cena de Validação (Terreno 2×2 km e Iluminação) carregada.', 'success')
  },

  removeRecentProject: async (id) => {
    const res = await engineBridge.sendRequest<{ projects: ProjectSummary[] }>('projects.removeRecent', { id })
    set({ projects: res.projects })
    get().showToast('Projeto removido da lista de recentes.', 'info')
  },

  openProjectFolder: async (projectDirectory) => {
    await engineBridge.sendRequest('projects.openFolder', { projectDirectory })
  },

  returnToBrowser: async () => {
    await engineBridge.sendRequest('viewport.setRect', { x: 0, y: 0, width: 0, height: 0, visible: false })
    const res = await engineBridge.sendRequest<{ projects: ProjectSummary[] }>('projects.returnToBrowser')
    set({
      screen: 'browser',
      isValidationScene: false,
      activeProject: null,
      scene: null,
      projects: res.projects,
      modal: 'none',
    })
  },

  setModal: (modal, lightingTab) => {
    set((s) => ({ modal, lightingTab: lightingTab ?? s.lightingTab }))
    engineBridge.sendRequest('viewport.setUiBlocking', { blocking: modal !== 'none' }).catch(() => {})
  },

  setLightingTab: (lightingTab) => set({ lightingTab }),

  showToast: (text, kind = 'info') => {
    const id = ++toastCounter
    set({ toast: { id, text, kind } })
    window.setTimeout(() => {
      if (get().toast?.id === id) set({ toast: null })
    }, 3400)
  },

  selectEntity: async (entityId) => {
    const scene = await engineBridge.sendRequest<SceneState>('scene.selectEntity', { entityId })
    set({ scene, selectedEntityIds: entityId ? [entityId] : [] })
  },

  updateEntity: async (entityId, patch) => {
    const scene = await engineBridge.sendRequest<SceneState>('scene.updateEntity', { entityId, ...patch })
    set({ scene })
  },

  deleteEntity: async (entityId) => {
    try {
      const scene = await engineBridge.sendRequest<SceneState>('scene.deleteEntity', { entityId })
      set({ scene })
    } catch (err) {
      get().showToast((err as Error).message, 'error')
    }
  },

  createTerrain: async (params) => {
    const scene = await engineBridge.sendRequest<SceneState>('terrain.create', params)
    set({ scene, modal: 'none' })
    engineBridge.sendRequest('viewport.setUiBlocking', { blocking: false }).catch(() => {})
    if (params.autoLandscape) await engineBridge.sendRequest('paint.applyAutoLandscape', { enabled: true, preset: params.autoLandscapePreset ?? 'PaisagemNatural' })
    get().showToast(`Terreno "${params.name}" criado (${params.widthMeters}×${params.lengthMeters} m).`, 'success')
  },

  importCreateTerrain: async (params) => {
    const result = await engineBridge.sendRequest<SceneState | { cancelled: boolean }>('terrain.importCreate', params)
    if ('cancelled' in result && result.cancelled) return
    const scene = result as SceneState
    set({ scene, modal: 'none', selectedEntityIds: scene.selectedEntityId ? [scene.selectedEntityId] : [] })
    engineBridge.sendRequest('viewport.setUiBlocking', { blocking: false }).catch(() => {})
    if (params.autoLandscape) await engineBridge.sendRequest('paint.applyAutoLandscape', { enabled: true, preset: params.autoLandscapePreset ?? 'PaisagemNatural' })
    get().showToast(`Terreno "${params.name}" importado.`, 'success')
  },

  createPrimitive: async (shape, name) => {
    const scene = await engineBridge.sendRequest<SceneState>('primitive.create', { shape, name })
    set({ scene, selectedEntityIds: scene.selectedEntityId ? [scene.selectedEntityId] : [] })
  },

  createFogVolume: async (kind, shape = 'box', coverTerrain = false) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.create', { kind, shape, coverTerrain })
    set({ scene, selectedEntityIds: scene.selectedEntityId ? [scene.selectedEntityId] : [] })
    get().showToast('Volume de névoa volumétrica criado na cena.', 'success')
  },

  duplicateFogVolume: async (entityId) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.duplicate', { entityId })
    set({ scene, selectedEntityIds: scene.selectedEntityId ? [scene.selectedEntityId] : [] })
    get().showToast('Volume de névoa duplicado.', 'info')
  },

  applyFogPreset: async (entityId, preset) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.applyPreset', { entityId, preset })
    set({ scene })
    get().showToast('Preset de névoa aplicado.', 'info')
  },

  coverTerrainWithFog: async (entityId, coverageMode, marginMeters = 20, terrainId = null) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.coverTerrain', {
      entityId,
      coverageMode,
      marginMeters,
      terrainId,
    })
    set({ scene })
    get().showToast('Cobertura do terreno atualizada.', 'success')
  },

  copyFogProperties: async (entityId) => {
    await engineBridge.sendRequest('fog.copyProperties', { entityId })
    set({ hasCopiedFog: true })
    get().showToast('Propriedades de névoa copiadas.', 'info')
  },

  pasteFogProperties: async (entityId) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.pasteProperties', { entityId })
    set({ scene })
    get().showToast('Propriedades de névoa coladas.', 'success')
  },

  resetFogDefaults: async (entityId) => {
    const scene = await engineBridge.sendRequest<SceneState>('fog.resetDefaults', { entityId })
    set({ scene })
    get().showToast('Névoa restaurada para o padrão.', 'info')
  },

  updateEntitiesBatch: async (entityIds, fogVolumePatch) => {
    const scene = await engineBridge.sendRequest<SceneState>('scene.updateEntitiesBatch', {
      entityIds,
      fogVolumePatch,
    })
    set({ scene })
  },

  toggleMultiSelectEntity: (entityId) => {
    const cur = get().selectedEntityIds
    const next = cur.includes(entityId) ? cur.filter((id) => id !== entityId) : [...cur, entityId]
    set({ selectedEntityIds: next })
  },

  addRecentFogColor: (hex) => {
    const norm = hex.toUpperCase()
    set((s) => ({
      recentFogColors: [norm, ...s.recentFogColors.filter((c) => c.toUpperCase() !== norm)].slice(0, 8),
    }))
  },

  setFogPlacementMode: async (mode, kind = 'local', shape = 'box') => {
    const gizmoState = await engineBridge.sendRequest<ViewportEditorState>('fog.setPlacementMode', {
      mode,
      kind,
      shape,
    })
    set({ gizmoState, placementPreview: null })
    if (mode === 'clickPlace') {
      get().showToast('Clique sobre o terreno na viewport para posicionar a névoa (Esc cancela).', 'info')
    } else if (mode === 'areaDrag') {
      get().showToast('Clique e arraste sobre o terreno para definir largura e comprimento (Esc cancela).', 'info')
    }
  },

  setEditorGizmo: async (patch) => {
    const gizmoState = await engineBridge.sendRequest<ViewportEditorState>('editor.setGizmo', patch)
    set({ gizmoState })
  },

  updateEnvironment: async (patch) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.update', patch)
    set({ scene })
  },

  resetEarthDefaults: async () => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.resetEarthDefaults')
    set({ scene })
    get().showToast('Atmosfera restaurada para os padrões físicos da Terra.', 'info')
  },

  applyGraphicsPreset: async (preset) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.applyPreset', { preset })
    set({ scene })
    get().showToast('Predefinição gráfica aplicada.', 'info')
  },

  applyWeatherPreset: async (weatherPreset) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.applyWeatherPreset', { weatherPreset })
    set({ scene })
    get().showToast('Predefinição meteorológica aplicada.', 'info')
  },

  applyCloudQualityPreset: async (qualityPreset) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.applyCloudQualityPreset', { qualityPreset })
    set({ scene })
    get().showToast('Qualidade volumétrica das nuvens atualizada.', 'info')
  },

  resetCloudDefaults: async () => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.resetClouds')
    set({ scene })
    get().showToast('Nuvens volumétricas restauradas para o padrão.', 'info')
  },

  applyVolumetricPreset: async (volumetricPreset) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.applyVolumetricPreset', { volumetricPreset })
    set({ scene })
    get().showToast('Predefinição de iluminação volumétrica aplicada.', 'info')
  },

  applyVolumetricQualityPreset: async (qualityPreset) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.applyVolumetricQualityPreset', { qualityPreset })
    set({ scene })
    get().showToast('Qualidade dos froxels volumétricos atualizada.', 'info')
  },

  resetVolumetricDefaults: async () => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.resetVolumetricLighting')
    set({ scene })
    get().showToast('Iluminação volumétrica restaurada para o padrão.', 'info')
  },

  setDebugView: async (debugView) => {
    const scene = await engineBridge.sendRequest<SceneState>('environment.setDebugView', { debugView })
    set({ scene })
  },

  setLandscapeMode: async (mode) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.setMode', { mode })
    set({ landscape })
  },

  setLandscapeTool: async (tool) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.setTool', { tool })
    set({ landscape })
  },

  updateLandscapeBrush: async (patch) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.updateBrush', patch)
    set({ landscape })
  },

  applyLandscapePreset: async (presetId) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.applyPreset', { presetId })
    set({ landscape })
    get().showToast('Preset de pincel aplicado.', 'info')
  },

  saveLandscapePreset: async (name) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.savePreset', { name })
    set({ landscape })
    get().showToast(`Preset "${name}" salvo.`, 'success')
  },

  importLandscapeAlphaMask: async () => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.importAlphaMask')
    set({ landscape })
  },

  generateLandscapeRelief: async (opts) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.generateRelief', opts)
    set({ landscape })
    get().showToast('Relevo procedural gerado com sucesso.', 'success')
  },

  landscapeUndo: async () => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.undo')
    set({ landscape })
  },

  landscapeRedo: async () => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.redo')
    set({ landscape })
  },

  jumpLandscapeHistory: async (commandId) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.jumpHistory', { commandId })
    set({ landscape })
  },

  startLandscapeErosion: async (onlySelected = false) => {
    await engineBridge.sendRequest('landscape.erosionStart', { onlySelected })
  },

  cancelLandscapeErosion: async () => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.erosionCancel')
    set({ landscape })
  },

  landscapeSelectionAction: async (action, deltaMeters = 10) => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.selectionAction', { action, deltaMeters })
    set({ landscape })
  },

  importLandscapeHeightmap: async () => {
    const landscape = await engineBridge.sendRequest<LandscapeState>('landscape.importHeightmap')
    set({ landscape })
    get().showToast('Heightmap importado para o terreno ativo.', 'success')
  },

  exportLandscapeHeightmap: async (format) => {
    const res = await engineBridge.sendRequest<{ exported: boolean; path?: string }>('landscape.exportHeightmap', { format })
    if (res.exported) {
      get().showToast(`Heightmap exportado (${format.toUpperCase()}).`, 'success')
    }
  },

  clearLandscapeRamp: async () => {
    await engineBridge.sendRequest('landscape.clearRamp')
  },

  startBake: async (meta) => {
    await engineBridge.sendRequest('lighting.bakeStart', meta ?? get().scene?.environment.bakedLighting ?? {})
  },

  cancelBake: async () => {
    await engineBridge.sendRequest('lighting.bakeCancel')
  },

  undo: async () => {
    const res = await engineBridge.sendRequest<SceneState & { changed?: boolean }>('scene.undo')
    if (res && res.entities) set({ scene: res })
  },

  redo: async () => {
    const res = await engineBridge.sendRequest<SceneState & { changed?: boolean }>('scene.redo')
    if (res && res.entities) set({ scene: res })
  },

  saveScene: async () => {
    await engineBridge.sendRequest('scene.save')
    get().showToast('Projeto salvo com sucesso.', 'success')
  },

  focusSelected: async () => {
    await engineBridge.sendRequest('camera.focusSelected')
  },

  resetCamera: async () => {
    await engineBridge.sendRequest('camera.reset')
  },

  updateRenderSettings: async (patch) => {
    const next = await engineBridge.sendRequest<EditorLayoutSettings>('render.updateSettings', patch)
    set({ layout: next })
  },

  updateLayout: async (patch) => {
    set((s) => ({ layout: { ...s.layout, ...patch } }))
    await engineBridge.sendRequest('editor.updateLayout', patch).catch(() => {})
  },

  loadAssets: async (relativePath = '', search = '') => {
    if (get().isValidationScene) return
    const res = await engineBridge.sendRequest<{ items: ContentItem[] }>('assets.list', {
      relativePath,
      search: search || undefined,
    })
    set({ assets: res.items, currentAssetPath: relativePath, assetSearch: search })
  },

  openAssetsFolder: async () => {
    await engineBridge.sendRequest('assets.openFolder')
  },
}))
