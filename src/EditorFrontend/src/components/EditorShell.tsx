import { useFoliage } from './Foliage'
import { useEffect, useRef, useState } from 'react'
import * as DropdownMenu from '@radix-ui/react-dropdown-menu'
import * as Tooltip from '@radix-ui/react-tooltip'
import { motion } from 'motion/react'
import {
  ArrowLeft,
  Box,
  Check,
  ChevronRight,
  Circle,
  ClipboardCopy,
  ClipboardPaste,
  Cloud,
  CloudFog,
  Compass,
  Copy,
  Crosshair,
  Cylinder,
  Eye,
  EyeOff,
  FileCode2,
  FileImage,
  FileJson,
  FileMusic,
  FileText,
  Folder,
  FolderOpen,
  Globe,
  Grid3x3,
  Layers,
  Loader2,
  Magnet,
  Maximize,
  Mountain,
  MousePointer2,
  Move,
  Plus,
  Redo2,
  RotateCcw,
  RotateCw,
  Save,
  Search,
  Sliders,
  Sparkles,
  Sun,
  SunDim,
  Trash2,
  Undo2,
  AlertTriangle,
} from 'lucide-react'
import { engineBridge } from '../bridge/engineBridge'
import { AssetStoreModal } from './AssetStoreModal'
import { useEngineStore } from '../store/useEngineStore'
import { BrandLogo } from './BrandLogo'
import {
  PostProcessingInspector,
  PrimitiveMaterialInspector,
  SkyAtmosphereInspector,
  SkyLightInspector,
  SunInspector,
  VolumetricCloudsInspector,
  VolumetricLightingInspector,
} from './EnvironmentInspectors'
import { FogVolumeInspector } from './FogVolumeInspector'
import { LandscapeToolsOverlay, TerrainLandscapeInspector } from './TerrainLandscapeInspector'
import type {
  ContentItem,
  DebugViewMode,
  FogVolumeKind,
  FogVolumeShape,
  GizmoMode,
  GraphicsPreset,
  SceneEntity,
  Vec3,
} from '../types/engine'

const DEBUG_VIEW_OPTIONS: Array<{ value: DebugViewMode; label: string }> = [
  { value: 'lit', label: 'Iluminado (Padrão)' },
  { value: 'unlit', label: 'Sem Iluminação' },
  { value: 'albedo', label: 'Albedo (Cor Base)' },
  { value: 'normals', label: 'Normais' },
  { value: 'depth', label: 'Profundidade' },
  { value: 'roughness', label: 'Rugosidade' },
  { value: 'metallic', label: 'Metalicidade' },
  { value: 'directLighting', label: 'Iluminação Direta' },
  { value: 'indirectLighting', label: 'Iluminação Indireta' },
  { value: 'ambientOcclusion', label: 'Oclusão Ambiental' },
  { value: 'shadowCascades', label: 'Cascatas de Sombra' },
  { value: 'lightmaps', label: 'Mapas de Luz (Lightmaps)' },
  { value: 'lightProbes', label: 'Sondas de Luz (Probes)' },
  { value: 'hdrLuminance', label: 'Luminância HDR' },
  { value: 'cloudDensity', label: 'Nuvens: Densidade Volumétrica' },
  { value: 'baseShapeNoise', label: 'Nuvens: Ruído Forma Base 3D' },
  { value: 'detailNoise', label: 'Nuvens: Ruído de Detalhes 3D' },
  { value: 'weatherMap', label: 'Nuvens: Mapa Meteorológico' },
  { value: 'cloudTransmittance', label: 'Nuvens: Transmitância' },
  { value: 'cloudLighting', label: 'Nuvens: Iluminação Volumétrica' },
  { value: 'cloudSelfShadows', label: 'Nuvens: Auto-Sombra Interna' },
  { value: 'cloudShadowMap', label: 'Nuvens: Mapa de Sombras no Terreno' },
  { value: 'rayMarchStepCount', label: 'Nuvens: Contagem de Passos Raymarch' },
  { value: 'temporalHistory', label: 'Nuvens: Histórico Temporal' },
  { value: 'historyRejection', label: 'Nuvens: Rejeição de Histórico' },
  { value: 'solarRadiance', label: 'Sol: Radiância Solar HDR' },
  { value: 'froxelDensity', label: 'Volumétrico: Densidade Froxels' },
  { value: 'froxelLighting', label: 'Volumétrico: Iluminação Froxels' },
  { value: 'volumetricScattering', label: 'Volumétrico: Espalhamento (God Rays)' },
  { value: 'volumetricTransmittance', label: 'Volumétrico: Transmitância' },
  { value: 'cloudOcclusion', label: 'Volumétrico: Oclusão de Nuvens' },
  { value: 'objectOcclusion', label: 'Volumétrico: Oclusão de Objetos (CSM)' },
  { value: 'volumetricShadows', label: 'Volumétrico: Sombras Combinadas' },
  { value: 'volumetricTemporalHistory', label: 'Volumétrico: Histórico Temporal' },
  { value: 'volumetricHistoryRejection', label: 'Volumétrico: Rejeição Temporal' },
  { value: 'godRaysOnly', label: 'Volumétrico: Somente God Rays' },
  { value: 'nearFieldScattering', label: 'Volumétrico: Scattering Próximo (Near-Field)' },
  { value: 'farFieldScattering', label: 'Volumétrico: Raios Distantes (Far-Field)' },
  { value: 'atmosphericHaloOnly', label: 'Sol: Somente Halo Atmosférico' },
  { value: 'bloomOnly', label: 'Pós-Proc: Somente Bloom HDR' },
  { value: 'fogDensity', label: 'Névoa: Densidade Volumétrica' },
  { value: 'fogExtinction', label: 'Névoa: Extinção / Opacidade' },
  { value: 'fogTransmittance', label: 'Névoa: Transmitância' },
  { value: 'fogScattering', label: 'Névoa: Espalhamento e God Rays' },
  { value: 'fogAlbedo', label: 'Névoa: Albedo / Cor Física' },
  { value: 'localVolumeBounds', label: 'Névoa: Máscara de Limites SDF' },
  { value: 'volumeOverlap', label: 'Névoa: Sobreposição de Volumes' },
  { value: 'terrainFollowingDebug', label: 'Névoa: Acompanhar Terreno' },
  { value: 'fogNoiseDensity', label: 'Névoa: Ruído Procedural 3D' },
  { value: 'fogWindDirection', label: 'Névoa: Direção do Vento' },
  { value: 'froxelGridDebug', label: 'Névoa: Grade Froxel' },
  { value: 'fogAnimatedNoise', label: 'Névoa: Ruído 3D Animado' },
  { value: 'volumetricUpsampling', label: 'Volumétrico: Upsampling Bilateral' },
  { value: 'volumetricHistoryWeight', label: 'Volumétrico: Peso do Histórico' },
  { value: 'volumetricFrameDifference', label: 'Volumétrico: Diferença Entre Frames' },
  { value: 'volumeCountPerTile', label: 'Névoa: Volumes Ativos por Raio' },
  { value: 'terrainHeightmap', label: 'Terreno: Mapa de Alturas (Heightmap)' },
  { value: 'terrainWireframe', label: 'Terreno: Malha (Wireframe)' },
  { value: 'terrainNormals', label: 'Terreno: Normais de Superfície' },
  { value: 'terrainSlope', label: 'Terreno: Declividade / Inclinação' },
  { value: 'terrainChunks', label: 'Terreno: Divisão em Chunks' },
  { value: 'terrainLod', label: 'Terreno: Níveis de Detalhe (LOD)' },
  { value: 'terrainDirtyRegions', label: 'Terreno: Regiões Modificadas (Dirty)' },
  { value: 'terrainBrushInfluence', label: 'Terreno: Influência do Pincel' },
  { value: 'terrainRaycastHit', label: 'Terreno: Ponto de Raycast' },
  { value: 'terrainCollision', label: 'Terreno: Colisão do Terreno' },
  { value: 'terrainBounds', label: 'Terreno: Limites e AABBs' },
  { value: 'terrainErosionFlow', label: 'Terreno: Fluxo de Erosão' },
  { value: 'materialBaseColor', label: 'Material PBR: Base Color (Albedo)' },
  { value: 'materialNormalMap', label: 'Material PBR: Normal Map' },
  { value: 'materialDetailNormal', label: 'Material PBR: Detail Normal (Micro)' },
  { value: 'materialRoughness', label: 'Material PBR: Roughness' },
  { value: 'materialAo', label: 'Material PBR: Ambient Occlusion' },
  { value: 'materialHeight', label: 'Material PBR: Height / Displacement' },
  { value: 'materialLayerWeights', label: 'Material PBR: Peso das Camadas' },
  { value: 'materialWeightMaps', label: 'Material PBR: Weight Map' },
  { value: 'materialTriplanarWeights', label: 'Material PBR: Pesos Triplanar' },
  { value: 'materialNearScale', label: 'Material PBR: Escala Próxima (Near)' },
  { value: 'materialMediumScale', label: 'Material PBR: Escala Média (Medium)' },
  { value: 'materialMacroScale', label: 'Material PBR: Escala Macro + Warping' },
  { value: 'materialStochasticTiles', label: 'Material PBR: Células Estocásticas' },
  { value: 'materialTextureDerivatives', label: 'Material PBR: Derivadas de Textura' },
  { value: 'materialPomDepth', label: 'Material PBR: Profundidade POM' },
  { value: 'materialMipLevels', label: 'Material PBR: Nível de Mipmap' },
  { value: 'materialTextureLod', label: 'Material PBR: Texture LOD' },
  { value: 'materialFootprintLod', label: 'Material PBR: Footprint LOD' },
  { value: 'materialScaleWeights', label: 'Material PBR: Pesos Multiescala' },
  { value: 'materialMesoStructure', label: 'Material PBR: Estrutura Meso' },
  { value: 'materialRegionalStructure', label: 'Material PBR: Estrutura Regional' },
  { value: 'materialMacroStructure', label: 'Material PBR: Estrutura Macro' },
  { value: 'materialNormalVariance', label: 'Material PBR: Variância de Normais' },
  { value: 'materialComplexity', label: 'Material PBR: Complexidade do Shader' },
]

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

function AssetIcon({ item }: { item: ContentItem }) {
  if (item.isDirectory) return <Folder className="w-4 h-4 text-[#60A5FA]" />
  switch (item.extension) {
    case '.png':
    case '.jpg':
    case '.jpeg':
    case '.tga':
      return <FileImage className="w-4 h-4 text-[#A78BFA]" />
    case '.hlsl':
    case '.cs':
      return <FileCode2 className="w-4 h-4 text-[#34D399]" />
    case '.json':
      return <FileJson className="w-4 h-4 text-[#FBBF24]" />
    case '.wav':
    case '.ogg':
    case '.mp3':
      return <FileMusic className="w-4 h-4 text-[#F472B6]" />
    case '.fbx':
    case '.glb':
    case '.gltf':
    case '.obj':
      return <Box className="w-4 h-4 text-[#38BDF8]" />
    default:
      return <FileText className="w-4 h-4 text-[#98A2B3]" />
  }
}

function EntityIcon({ entity, selected }: { entity: SceneEntity; selected: boolean }) {
  const cls = `w-3.5 h-3.5 shrink-0 ${selected ? 'text-white' : 'text-[#60A5FA]'}`
  switch (entity.kind) {
    case 'folder':
      return <Folder className={cls} />
    case 'terrain':
      return <Mountain className={cls} />
    case 'atmosphere':
      return <Globe className={cls} />
    case 'sun':
      return <Sun className={`w-3.5 h-3.5 shrink-0 ${selected ? 'text-white' : 'text-[#FBBF24]'}`} />
    case 'skyLight':
      return <Layers className={cls} />
    case 'volumetricClouds':
      return <Cloud className={`w-3.5 h-3.5 shrink-0 ${selected ? 'text-white' : 'text-[#93C5FD]'}`} />
    case 'volumetricLighting':
      return <SunDim className={`w-3.5 h-3.5 shrink-0 ${selected ? 'text-white' : 'text-[#FCD34D]'}`} />
    case 'fogVolume':
      return <CloudFog className={`w-3.5 h-3.5 shrink-0 ${selected ? 'text-white' : 'text-[#38BDF8]'}`} />
    case 'postProcessing':
      return <Sliders className={cls} />
    case 'primitive':
      if (entity.primitive?.shape === 'sphere') return <Circle className={cls} />
      if (entity.primitive?.shape === 'cylinder') return <Cylinder className={cls} />
      return <Box className={cls} />
  }
}

function Vec3Editor({
  label,
  value,
  step = 0.5,
  onChange,
}: {
  label: string
  value: Vec3
  step?: number
  onChange: (next: Vec3) => void
}) {
  const axes: Array<{ key: keyof Vec3; tag: string; color: string }> = [
    { key: 'x', tag: 'X', color: 'text-[#EF4444]' },
    { key: 'y', tag: 'Y', color: 'text-[#22C55E]' },
    { key: 'z', tag: 'Z', color: 'text-[#3B82F6]' },
  ]

  return (
    <div className="space-y-1">
      <div className="text-[11px] font-medium text-[#98A2B3]">{label}</div>
      <div className="grid grid-cols-3 gap-1.5">
        {axes.map((a) => (
          <label
            key={a.key}
            className="flex items-center h-7 rounded bg-[#0D0F13] border border-white/[0.08] focus-within:border-[#3B82F6] px-1.5 gap-1"
          >
            <span className={`text-[10px] font-semibold ${a.color}`}>{a.tag}</span>
            <input
              type="number"
              step={step}
              value={Number(value[a.key].toFixed(2))}
              onChange={(e) => {
                const n = Number(e.target.value)
                if (!Number.isNaN(n)) {
                  onChange({ ...value, [a.key]: n })
                }
              }}
              className="w-full bg-transparent text-[11px] text-[#E6EAF2] tabular-nums focus:outline-none"
            />
          </label>
        ))}
      </div>
    </div>
  )
}

export function EditorShell() {
  const {
    activeProject,
    isValidationScene,
    layout,
    scene,
    telemetry,
    saveStatus,
    assets,
    currentAssetPath,
    assetSearch,
    setModal,
    selectEntity,
    updateEntity,
    deleteEntity,
    createPrimitive,
    openValidationScene,
    applyGraphicsPreset,
    setDebugView,
    undo,
    redo,
    saveScene,
    returnToBrowser,
    focusSelected,
    resetCamera,
    updateRenderSettings,
    updateLayout,
    loadAssets,
    openAssetsFolder,
    selectedEntityIds,
    gizmoState,
    placementPreview,
    hasCopiedFog,
    createFogVolume,
    duplicateFogVolume,
    copyFogProperties,
    pasteFogProperties,
    toggleMultiSelectEntity,
    setFogPlacementMode,
    setEditorGizmo,
    landscape,
    setLandscapeMode,
  } = useEngineStore()

  const flora=useFoliage()
  const [drive,setDrive]=useState<any>(null)
  useEffect(()=>{if(drive?.driving)void setLandscapeMode('select')},[drive?.driving])
  const [driveError,setDriveError]=useState('')
  useEffect(()=>{
    const sync=()=>engineBridge.sendRequest<any>('car.status').then(setDrive).catch(()=>{})
    void sync()
    const timer=setInterval(sync,drive?.driving?150:1500)
    return ()=>clearInterval(timer)
  },[drive?.driving])
  useEffect(()=>{ if(flora.active) void setLandscapeMode("select") },[flora.active])
  const [carDrag,setCarDrag]=useState<{x:number,y:number}|null>(null)
  const viewportRef = useRef<HTMLDivElement>(null)
  const [draggingSplit, setDraggingSplit] = useState<'left' | 'right' | 'bottom' | null>(null)
  const [localLeft, setLocalLeft] = useState(layout.leftPanelWidth)
  const [localRight, setLocalRight] = useState(layout.rightPanelWidth)
  const [localBottom, setLocalBottom] = useState(layout.bottomPanelHeight)
  const [assetStoreTab, setAssetStoreTab] = useState<null | 'descobrir' | 'biblioteca' | 'instalados' | 'instalacoes'>(new URLSearchParams(location.search).has('store') ? 'descobrir' : null)
  const [captureOpen, setCaptureOpen] = useState(false)
  const [captureResolution, setCaptureResolution] = useState('1920x1080')
  const [captureStatus, setCaptureStatus] = useState('')

  useEffect(() => engineBridge.onEvent<{ success: boolean; path?: string; error?: string }>('viewport.captureCompleted', (data) => {
    setCaptureStatus(data.success ? `Imagem salva: ${data.path}` : (data.error ?? 'Falha na captura.'))
  }), [])

  useEffect(() => {
    setLocalLeft(layout.leftPanelWidth)
    setLocalRight(layout.rightPanelWidth)
    setLocalBottom(layout.bottomPanelHeight)
  }, [layout.leftPanelWidth, layout.rightPanelWidth, layout.bottomPanelHeight])

  useEffect(() => {
    const el = viewportRef.current
    if (!el) return

    const syncRect = () => {
      const r = el.getBoundingClientRect()
      engineBridge
        .sendRequest('viewport.setRect', {
          x: r.left,
          y: r.top,
          width: r.width,
          height: r.height,
          dpr: window.devicePixelRatio || 1,
          visible: r.width >= 64 && r.height >= 64,
        })
        .catch(() => {})
    }

    syncRect()
    const observer = new ResizeObserver(syncRect)
    observer.observe(el)
    window.addEventListener('resize', syncRect)

    return () => {
      observer.disconnect()
      window.removeEventListener('resize', syncRect)
    }
  }, [localLeft, localRight, localBottom, isValidationScene])

  useEffect(() => {
    if (!draggingSplit) return

    const onMove = (e: MouseEvent) => {
      if (draggingSplit === 'left') setLocalLeft(Math.max(200, Math.min(460, e.clientX)))
      else if (draggingSplit === 'right') setLocalRight(Math.max(250, Math.min(540, window.innerWidth - e.clientX)))
      else if (draggingSplit === 'bottom') setLocalBottom(Math.max(130, Math.min(360, window.innerHeight - 24 - e.clientY)))
    }

    const onUp = () => {
      setDraggingSplit(null)
      updateLayout({
        leftPanelWidth: localLeft,
        rightPanelWidth: localRight,
        bottomPanelHeight: localBottom,
      })
    }

    window.addEventListener('mousemove', onMove)
    window.addEventListener('mouseup', onUp)
    return () => {
      window.removeEventListener('mousemove', onMove)
      window.removeEventListener('mouseup', onUp)
    }
  }, [draggingSplit, localLeft, localRight, localBottom, updateLayout])

  const selectedEntity: SceneEntity | null =
    scene?.entities.find((e) => e.id === scene.selectedEntityId) ?? null

  const rootEntities = scene?.entities.filter((e) => !e.parentId) ?? []
  const getChildren = (parentId: string) => scene?.entities.filter((e) => e.parentId === parentId) ?? []

  const selectEnvKind = (kind: SceneEntity['kind']) => {
    const found = scene?.entities.find((e) => e.kind === kind)
    if (found) selectEntity(found.id)
  }

  const breadcrumbs = currentAssetPath ? currentAssetPath.split('/').filter(Boolean) : []

  const menuItemClass =
    'flex items-center justify-between gap-4 px-2.5 py-1.5 rounded text-[12px] text-[#E6EAF2] hover:bg-[#3B82F6] hover:text-white cursor-pointer outline-none'

  return (
    <Tooltip.Provider delayDuration={300}>
      <div className="w-full h-full flex flex-col bg-transparent text-[#E6EAF2] overflow-hidden">
        {/* Menu Superior */}
        <div className="h-7 px-2 bg-[#161920] border-b border-white/[0.08] flex items-center gap-1 shrink-0">
          <div className="flex items-center gap-1.5 pr-2 mr-1 border-r border-white/[0.08]">
            <BrandLogo size={16} />
          </div>

          <DropdownMenu.Root>
            <DropdownMenu.Trigger className="px-2 py-0.5 rounded text-[12px] text-[#CBD5E1] hover:bg-white/[0.08] hover:text-white cursor-pointer outline-none">
              Arquivo
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content sideOffset={2} className="z-50 min-w-[220px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                {!isValidationScene && (
                  <DropdownMenu.Item onSelect={() => saveScene()} className={menuItemClass}>
                    <span>Salvar Projeto</span>
                    <span className="text-[11px] opacity-70">Ctrl+S</span>
                  </DropdownMenu.Item>
                )}
                <DropdownMenu.Item onSelect={() => openValidationScene()} className={menuItemClass}>
                  <span>Abrir Cena de Validação</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => returnToBrowser()} className={menuItemClass}>
                  <span>Voltar aos Projetos</span>
                </DropdownMenu.Item>
                <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                <DropdownMenu.Item onSelect={() => engineBridge.sendRequest('window.close')} className={menuItemClass}>
                  <span>Sair do Motor</span>
                </DropdownMenu.Item>
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>

          <DropdownMenu.Root>
            <DropdownMenu.Trigger className="px-2 py-0.5 rounded text-[12px] text-[#CBD5E1] hover:bg-white/[0.08] hover:text-white cursor-pointer outline-none">
              Editar
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content sideOffset={2} className="z-50 min-w-[210px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                <DropdownMenu.Item disabled={!scene?.canUndo} onSelect={() => undo()} className={menuItemClass}>
                  <span>Desfazer</span>
                  <span className="text-[11px] opacity-70">Ctrl+Z</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item disabled={!scene?.canRedo} onSelect={() => redo()} className={menuItemClass}>
                  <span>Refazer</span>
                  <span className="text-[11px] opacity-70">Ctrl+Y</span>
                </DropdownMenu.Item>
                <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                <DropdownMenu.Item onSelect={() => focusSelected()} className={menuItemClass}>
                  <span>Enquadrar Selecionado</span>
                  <span className="text-[11px] opacity-70">F</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => resetCamera()} className={menuItemClass}>
                  <span>Redefinir Câmera</span>
                </DropdownMenu.Item>
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>

          <DropdownMenu.Root>
            <DropdownMenu.Trigger className="px-2 py-0.5 rounded text-[12px] text-[#CBD5E1] hover:bg-white/[0.08] hover:text-white cursor-pointer outline-none">
              Exibir
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content sideOffset={2} className="z-50 min-w-[220px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                <DropdownMenu.Item onSelect={() => updateRenderSettings({ showGrid: !layout.showGrid })} className={menuItemClass}>
                  <span>{layout.showGrid ? 'Ocultar Grade de Referência' : 'Exibir Grade de Referência'}</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => updateRenderSettings({ vsync: !layout.vsync })} className={menuItemClass}>
                  <span>{layout.vsync ? 'Desativar VSync' : 'Ativar VSync'}</span>
                </DropdownMenu.Item>
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>

          <DropdownMenu.Root>
            <DropdownMenu.Trigger className="px-2 py-0.5 rounded text-[12px] text-[#CBD5E1] hover:bg-white/[0.08] hover:text-white cursor-pointer outline-none">
              Ferramentas
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content sideOffset={2} className="z-50 min-w-[220px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                <DropdownMenu.Item onSelect={() => setModal('createTerrain')} className={menuItemClass}>
                  <span>+ Criar Terreno</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => { setCaptureStatus(''); setCaptureOpen(true) }} className={menuItemClass}>
                  <span>Capturar imagem do viewport…</span>
                  <FileImage className="w-3.5 h-3.5 opacity-75" />
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => createPrimitive('cube', 'Cubo')} className={menuItemClass}>
                  <span>+ Adicionar Cubo PBR</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => createPrimitive('sphere', 'Esfera')} className={menuItemClass}>
                  <span>+ Adicionar Esfera PBR</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => createPrimitive('cylinder', 'Cilindro')} className={menuItemClass}>
                  <span>+ Adicionar Cilindro PBR</span>
                </DropdownMenu.Item>
                <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                <DropdownMenu.Item onSelect={() => setAssetStoreTab('descobrir')} className={menuItemClass}>
                  <span>Loja de Assets</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => setAssetStoreTab('biblioteca')} className={menuItemClass}>
                  <span>Biblioteca de Assets</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => setAssetStoreTab('instalados')} className={menuItemClass}>
                  <span>Gerenciador de Materiais</span>
                </DropdownMenu.Item>
                <DropdownMenu.Item onSelect={() => setAssetStoreTab('instalacoes')} className={menuItemClass}>
                  <span>Gerenciador de Instalações</span>
                </DropdownMenu.Item>
                {!isValidationScene && (
                  <>
                    <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                    <DropdownMenu.Item onSelect={() => openAssetsFolder()} className={menuItemClass}>
                      <span>Abrir Pasta de Recursos</span>
                    </DropdownMenu.Item>
                  </>
                )}
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>

          <DropdownMenu.Root>
            <DropdownMenu.Trigger className="px-2 py-0.5 rounded text-[12px] text-[#CBD5E1] hover:bg-white/[0.08] hover:text-white cursor-pointer outline-none">
              Ajuda
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content sideOffset={2} className="z-50 min-w-[190px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                <DropdownMenu.Item onSelect={() => setModal('about')} className={menuItemClass}>
                  <span>Sobre e Controles</span>
                </DropdownMenu.Item>
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>
        </div>

        {/* Barra de Ferramentas Principal */}
        <div className="h-10 px-3 bg-[#191C22] border-b border-white/[0.08] flex items-center justify-between gap-2 shrink-0">
          <div className="flex items-center gap-2 min-w-0">
            <Tooltip.Root>
              <Tooltip.Trigger asChild>
                <button
                  onClick={() => returnToBrowser()}
                  className="h-7 px-2.5 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[12px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors shrink-0"
                >
                  <ArrowLeft className="w-3.5 h-3.5 text-[#98A2B3]" />
                  <span>Voltar aos Projetos</span>
                </button>
              </Tooltip.Trigger>
              <Tooltip.Content className="z-50 px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.1] text-[11px]">
                Salva o projeto e retorna ao gerenciador inicial
              </Tooltip.Content>
            </Tooltip.Root>

            <div className="h-4 w-px bg-white/[0.08]" />

            <span className="text-[13px] font-semibold text-[#E6EAF2] truncate max-w-[180px]">
              {activeProject?.name ?? 'Projeto'}
            </span>
          </div>

          {/* Ferramentas Centrais + Menu Ambiente */}
          <div className="flex items-center gap-1.5">
            {!isValidationScene && (
              <button
                onClick={() => saveScene()}
                title="Salvar projeto e capturar miniatura (Ctrl+S)"
                className="h-7 px-2.5 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[12px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors"
              >
                <Save className="w-3.5 h-3.5" />
                <span>Salvar</span>
              </button>
            )}

            <button
              onClick={() => undo()}
              disabled={!scene?.canUndo}
              title="Desfazer (Ctrl+Z)"
              className="h-7 px-2 rounded bg-[#111318] hover:bg-[#232833] disabled:opacity-35 border border-white/[0.08] text-[12px] flex items-center gap-1 cursor-pointer"
            >
              <Undo2 className="w-3.5 h-3.5 text-[#CBD5E1]" />
              <span>Desfazer</span>
            </button>

            <button
              onClick={() => redo()}
              disabled={!scene?.canRedo}
              title="Refazer (Ctrl+Y)"
              className="h-7 px-2 rounded bg-[#111318] hover:bg-[#232833] disabled:opacity-35 border border-white/[0.08] text-[12px] flex items-center gap-1 cursor-pointer"
            >
              <Redo2 className="w-3.5 h-3.5 text-[#CBD5E1]" />
              <span>Refazer</span>
            </button>

            <div className="h-4 w-px bg-white/[0.08] mx-0.5" />

            {/* Menu Ambiente obrigatório */}
            <DropdownMenu.Root>
              <DropdownMenu.Trigger className="h-7 px-2.5 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.1] text-[12px] font-medium text-[#93C5FD] flex items-center gap-1.5 cursor-pointer outline-none">
                <Sparkles className="w-3.5 h-3.5" />
                <span>Ambiente</span>
              </DropdownMenu.Trigger>
              <DropdownMenu.Portal>
                <DropdownMenu.Content sideOffset={4} className="z-50 min-w-[235px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                  <DropdownMenu.Item onSelect={() => selectEnvKind('atmosphere')} className={menuItemClass}>
                    <span>Atmosfera do Céu</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => selectEnvKind('volumetricClouds')} className={menuItemClass}>
                    <span>Nuvens Volumétricas</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'nuvens')} className={menuItemClass}>
                    <span>Clima e Sombras das Nuvens</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => selectEnvKind('volumetricLighting')} className={menuItemClass}>
                    <span>Iluminação Volumétrica e God Rays</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'volumetricos')} className={menuItemClass}>
                    <span>Neblina de Altura e Sombras Volumétricas</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => selectEnvKind('sun')} className={menuItemClass}>
                    <span>Configurações do Sol</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'tempoReal')} className={menuItemClass}>
                    <span>Luz Direcional e Sombras</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'gi')} className={menuItemClass}>
                    <span>Iluminação Global</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'ao')} className={menuItemClass}>
                    <span>Oclusão Ambiental</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'pos')} className={menuItemClass}>
                    <span>Pós-Processamento</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'ambiente')} className={menuItemClass}>
                    <span>Configurações de Iluminação...</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => setModal('lightingSettings', 'baked')} className={menuItemClass}>
                    <span>Calcular Iluminação (Bake)...</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                  <DropdownMenu.Item onSelect={() => openValidationScene()} className={menuItemClass}>
                    <span>Abrir Cena de Validação</span>
                  </DropdownMenu.Item>
                </DropdownMenu.Content>
              </DropdownMenu.Portal>
            </DropdownMenu.Root>

            <button type="button" className="px-2 rounded border border-blue-400/50 text-blue-200 py-1 bg-[#162837] whitespace-nowrap" onClick={async()=>{
              try{
                setDriveError('')
                flora.close()
                await setLandscapeMode('select')
                setDrive(await engineBridge.sendRequest('car.toggle',{},90000))
              }catch(e){setDriveError(String(e))}
            }}>{drive?.driving?'Estacionar':'Dirigir 911'}</button>
            {!drive?.driving&&flora.button}
            {/* Botão Landscape / Terreno na Toolbar Principal */}
            <DropdownMenu.Root>
              <DropdownMenu.Trigger
                className={`h-7 px-2.5 rounded border text-[12px] font-medium flex items-center gap-1.5 cursor-pointer outline-none transition-colors ${
                  landscape?.mode.toLowerCase() === 'sculpt'
                    ? 'bg-[#3B82F6] border-[#60A5FA] text-white'
                    : 'bg-[#111318] hover:bg-[#232833] border-white/[0.1] text-[#CBD5E1]'
                }`}
              >
                <Mountain className="w-3.5 h-3.5" />
                <span>Terreno / Landscape</span>
              </DropdownMenu.Trigger>
              <DropdownMenu.Portal>
                <DropdownMenu.Content sideOffset={4} className="z-50 min-w-[210px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                  <DropdownMenu.Item onSelect={() => {flora.close(); void setLandscapeMode('select')}} className={menuItemClass}>
                    <span>Selecionar</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => {flora.close(); void setLandscapeMode('sculpt')}} className={menuItemClass}>
                    <span>Esculpir Terreno</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => {flora.close(); void setLandscapeMode('paint')}} className={menuItemClass}>
                    <span>Pintar com pincel</span>
                  </DropdownMenu.Item>
                  <DropdownMenu.Item onSelect={() => {flora.close(); void setLandscapeMode('settings')}} className={menuItemClass}>
                    <span>Configurações do Terreno</span>
                  </DropdownMenu.Item>
                </DropdownMenu.Content>
              </DropdownMenu.Portal>
            </DropdownMenu.Root>

            <button
              onClick={() => updateRenderSettings({ showGrid: !layout.showGrid })}
              title="Exibir ou ocultar grade de referência"
              className={`h-7 px-2 rounded border text-[12px] flex items-center gap-1 cursor-pointer transition-colors ${
                layout.showGrid
                  ? 'bg-[#3B82F6]/15 border-[#3B82F6]/45 text-[#93C5FD]'
                  : 'bg-[#111318] border-white/[0.08] text-[#98A2B3] hover:text-white'
              }`}
            >
              <Grid3x3 className="w-3.5 h-3.5" />
              <span>Grade</span>
            </button>

            <button
              onClick={() => resetCamera()}
              title="Redefinir posição da câmera"
              className="h-7 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[12px] text-[#CBD5E1] flex items-center gap-1 cursor-pointer"
            >
              <RotateCcw className="w-3.5 h-3.5 text-[#98A2B3]" />
              <span>Câmera</span>
            </button>

            <button
              onClick={() => updateRenderSettings({ vsync: !layout.vsync })}
              className={`h-7 px-2 rounded border text-[11px] font-medium cursor-pointer transition-colors ${
                layout.vsync
                  ? 'bg-[#22C55E]/15 border-[#22C55E]/35 text-[#86EFAC]'
                  : 'bg-[#111318] border-white/[0.08] text-[#98A2B3]'
              }`}
            >
              VSync: {layout.vsync ? 'Ligado' : 'Desligado'}
            </button>
          </div>

          {/* Indicador de Salvamento */}
          <div className="flex items-center gap-2 text-[11px] shrink-0">
            <div
              className={`px-2.5 py-1 rounded border flex items-center gap-1.5 ${
                saveStatus.state === 'saving'
                  ? 'bg-[#3B82F6]/15 border-[#3B82F6]/30 text-[#93C5FD]'
                  : saveStatus.state === 'dirty'
                    ? 'bg-[#F59E0B]/12 border-[#F59E0B]/30 text-[#FCD34D]'
                    : saveStatus.state === 'error'
                      ? 'bg-[#EF4444]/15 border-[#EF4444]/30 text-[#FCA5A5]'
                      : 'bg-[#111318] border-white/[0.07] text-[#98A2B3]'
              }`}
            >
              {saveStatus.state === 'saving' && <Loader2 className="w-3 h-3 animate-spin" />}
              {saveStatus.state === 'saved' && <Check className="w-3 h-3 text-[#22C55E]" />}
              {saveStatus.state === 'error' && <AlertTriangle className="w-3 h-3 text-[#EF4444]" />}
              <span>
                {isValidationScene
                  ? 'Cena de Validação'
                  : saveStatus.state === 'saving'
                    ? 'Salvando...'
                    : saveStatus.state === 'dirty'
                      ? 'Salvamento pendente'
                      : saveStatus.state === 'error'
                        ? 'Erro ao salvar'
                        : 'Salvo'}
              </span>
            </div>
          </div>
        </div>

        {/* Linha do Meio: Hierarquia | Viewport | Inspetor */}
        <div className="flex-1 min-h-0 flex bg-transparent" style={flora.active ? {display:"grid",width:"100%",gridTemplateColumns:`${localLeft || 260}px 4px minmax(0,1fr) 4px ${Math.max(310,localRight || 310)}px`} : undefined}>
          {/* Painel Esquerdo: Hierarquia */}
          <aside
            style={{ width: drive?.driving ? 0 : localLeft,overflow:drive?.driving?"hidden":undefined }}
            className="shrink-0 bg-[#191C22] border-r border-white/[0.08] flex flex-col min-h-0"
          >
            <div className="h-8 px-3 border-b border-white/[0.07] flex items-center justify-between bg-[#161920] shrink-0">
              <div className="flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                <Layers className="w-3.5 h-3.5 text-[#3B82F6]" />
                <span>Hierarquia</span>
              </div>

              <DropdownMenu.Root>
                <DropdownMenu.Trigger asChild>
                  <button
                    title="Adicionar entidade à cena"
                    className="w-5 h-5 rounded flex items-center justify-center text-[#98A2B3] hover:text-white hover:bg-white/[0.08] cursor-pointer"
                  >
                    <Plus className="w-3.5 h-3.5" />
                  </button>
                </DropdownMenu.Trigger>
                <DropdownMenu.Portal>
                  <DropdownMenu.Content sideOffset={4} className="z-50 min-w-[175px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                    <DropdownMenu.Item onSelect={() => setModal('createTerrain')} className={menuItemClass}>
                      <span>Terreno</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createPrimitive('cube', 'Cubo')} className={menuItemClass}>
                      <span>Cubo PBR</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createPrimitive('sphere', 'Esfera')} className={menuItemClass}>
                      <span>Esfera PBR</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createPrimitive('cylinder', 'Cilindro')} className={menuItemClass}>
                      <span>Cilindro PBR</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createPrimitive('plane', 'Plano')} className={menuItemClass}>
                      <span>Plano PBR</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                    <DropdownMenu.Item onSelect={() => createFogVolume('global', 'box')} className={menuItemClass}>
                      <span>Névoa Global</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createFogVolume('ground', 'box')} className={menuItemClass}>
                      <span>Névoa Rasteira</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createFogVolume('local', 'box')} className={menuItemClass}>
                      <span>Névoa Local — Caixa</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createFogVolume('local', 'sphere')} className={menuItemClass}>
                      <span>Névoa Local — Esfera</span>
                    </DropdownMenu.Item>
                    <DropdownMenu.Item onSelect={() => createFogVolume('layered', 'box')} className={menuItemClass}>
                      <span>Névoa em Camadas</span>
                    </DropdownMenu.Item>
                  </DropdownMenu.Content>
                </DropdownMenu.Portal>
              </DropdownMenu.Root>
            </div>

            <div className="flex-1 overflow-y-auto p-1.5 space-y-0.5">
              <div
                onClick={() => selectEntity(null)}
                className={`px-2 py-1.5 rounded text-[12px] flex items-center gap-1.5 cursor-pointer ${
                  scene?.selectedEntityId === null
                    ? 'bg-[#3B82F6]/20 text-[#93C5FD]'
                    : 'text-[#E6EAF2] hover:bg-white/[0.05]'
                }`}
              >
                <ChevronRight className="w-3.5 h-3.5 rotate-90 text-[#667085]" />
                <Compass className="w-3.5 h-3.5 text-[#60A5FA]" />
                <span className="font-medium truncate">{scene?.name ?? 'Cena Principal'}</span>
              </div>

              <div className="pl-3 space-y-0.5">
                {(() => {
                  const renderEntityNode = (entity: SceneEntity, depth: number): React.ReactNode => {
                    const selected =
                      scene?.selectedEntityId === entity.id || selectedEntityIds.includes(entity.id)
                    const children = getChildren(entity.id)
                    return (
                      <div key={entity.id} className="space-y-0.5">
                        <div
                          onClick={(e) => {
                            if ((e.ctrlKey || e.metaKey) && entity.kind !== 'folder') {
                              toggleMultiSelectEntity(entity.id)
                            } else {
                              selectEntity(entity.id)
                            }
                          }}
                          className={`group px-2 py-1 rounded text-[12px] flex items-center justify-between gap-1 cursor-pointer transition-colors ${
                            selected
                              ? 'bg-[#3B82F6] text-white'
                              : 'text-[#CBD5E1] hover:bg-white/[0.06]'
                          }`}
                        >
                          <div className="flex items-center gap-1.5 min-w-0">
                            <EntityIcon entity={entity} selected={selected} />
                            <span className="truncate">{entity.name}</span>
                          </div>

                          {entity.kind !== 'folder' && (
                            <div className="flex items-center gap-0.5 shrink-0">
                              <button
                                onClick={(e) => {
                                  e.stopPropagation()
                                  selectEntity(entity.id)
                                  focusSelected()
                                }}
                                title="Enquadrar na viewport"
                                className="w-5 h-5 rounded hidden group-hover:flex items-center justify-center opacity-80 hover:opacity-100 hover:bg-black/20 cursor-pointer"
                              >
                                <Crosshair className="w-3 h-3" />
                              </button>
                              {entity.kind === 'fogVolume' && (
                                <>
                                  <button
                                    onClick={(e) => {
                                      e.stopPropagation()
                                      duplicateFogVolume(entity.id)
                                    }}
                                    title="Duplicar volume"
                                    className="w-4.5 h-4.5 rounded hidden group-hover:flex items-center justify-center hover:bg-black/20 cursor-pointer"
                                  >
                                    <Copy className="w-2.5 h-2.5" />
                                  </button>
                                  <button
                                    onClick={(e) => {
                                      e.stopPropagation()
                                      copyFogProperties(entity.id)
                                    }}
                                    title="Copiar propriedades"
                                    className="w-4.5 h-4.5 rounded hidden group-hover:flex items-center justify-center hover:bg-black/20 cursor-pointer"
                                  >
                                    <ClipboardCopy className="w-2.5 h-2.5" />
                                  </button>
                                  {hasCopiedFog && (
                                    <button
                                      onClick={(e) => {
                                        e.stopPropagation()
                                        pasteFogProperties(entity.id)
                                      }}
                                      title="Colar propriedades"
                                      className="w-4.5 h-4.5 rounded hidden group-hover:flex items-center justify-center hover:bg-black/20 cursor-pointer"
                                    >
                                      <ClipboardPaste className="w-2.5 h-2.5" />
                                    </button>
                                  )}
                                </>
                              )}
                              <button
                                onClick={(e) => {
                                  e.stopPropagation()
                                  updateEntity(entity.id, { visible: !entity.visible })
                                }}
                                title={entity.visible ? 'Ocultar' : 'Exibir'}
                                className="w-5 h-5 rounded flex items-center justify-center opacity-75 hover:opacity-100 hover:bg-black/20 cursor-pointer"
                              >
                                {entity.visible ? <Eye className="w-3 h-3" /> : <EyeOff className="w-3 h-3 opacity-60" />}
                              </button>
                            </div>
                          )}
                        </div>

                        {children.length > 0 && depth < 4 && (
                          <div className="pl-3.5 space-y-0.5">
                            {children.map((child) => renderEntityNode(child, depth + 1))}
                          </div>
                        )}
                      </div>
                    )
                  }
                  return rootEntities.map((entity) => renderEntityNode(entity, 0))
                })()}
              </div>
            </div>
          </aside>

          <div
            onMouseDown={() => setDraggingSplit('left')}
            className="w-1 bg-[#111318] hover:bg-[#3B82F6] cursor-ew-resize shrink-0 transition-colors"
          />

          {/* Centro: Recorte Transparente DirectX 12 + HUD */}
          <div
            ref={viewportRef}
            className="relative flex-1 min-w-[200px] min-h-[200px] bg-transparent overflow-hidden"
          >
            {carDrag && <div className="fixed z-[999] pointer-events-none rounded bg-slate-900 border border-sky-400 p-1 text-xs text-white" style={{left:carDrag.x+10,top:carDrag.y+10}}><img className="w-28" src="/porsche911.png"/>Solte no terreno</div>}
            {flora.hud}
            {driveError&&<div className="absolute bottom-14 left-2 bg-black text-red-300 p-2">{driveError}</div>}
            {drive?.driving&&<div className="absolute bottom-2 left-3 z-20 pointer-events-none bg-[#0b1019ed] border border-white/20 rounded-lg p-3 shadow-lg text-[11px] text-slate-300">
              <div className="flex gap-3 items-center tabular-nums"><strong className="text-xl text-white">{drive.speed} km/h</strong><b className="text-sky-300">{drive.gear===-1?'R':'D'+drive.gear}</b>{drive.rpm} rpm
              {drive.lights&&<span className="text-blue-300">Faróis</span>}{drive.brake&&<span className="text-red-400">Freio</span>}
              <span className="text-amber-300">{drive.signal===2?'Alerta':drive.signal===-1?'←':drive.signal===1?'→':''}</span></div>
              W acelerar · S frear / ré · Shift potência / freio máximo · A/D virar · Espaço freio de mão<br/>H faróis · Z/C setas · X alerta · V câmera · R nivelar · Esc sair
            </div>}
            {/* Barra HUD Superior + Ferramentas Landscape sem sobreposição */}
            <div className="absolute top-2.5 left-2.5 right-2.5 flex flex-col gap-2 pointer-events-none">
              <div className="flex flex-wrap items-center justify-between gap-1.5 pointer-events-none">
              <div className="flex flex-wrap items-center gap-1.5 pointer-events-auto">
                <div className="h-6.5 px-2 rounded bg-[#111318]/85 border border-white/[0.1] text-[11px] font-medium text-[#E6EAF2] flex items-center gap-1.5">
                  <span className="w-1.5 h-1.5 rounded-full bg-[#3B82F6]" />
                  <span>Perspectiva</span>
                </div>

                <select
                  value={scene?.environment.debugView ?? 'lit'}
                  onChange={(e) => setDebugView(e.target.value as DebugViewMode)}
                  aria-label="Modo de Visualização"
                  className="h-6.5 px-1.5 rounded bg-[#111318]/90 border border-white/[0.1] text-[11px] text-[#E6EAF2] cursor-pointer focus:outline-none focus:border-[#3B82F6]"
                >
                  {DEBUG_VIEW_OPTIONS.map((opt) => (
                    <option key={opt.value} value={opt.value}>
                      {opt.label}
                    </option>
                  ))}
                </select>

                <select
                  value={scene?.environment.preset ?? 'gtx1650Optimized'}
                  onChange={(e) => applyGraphicsPreset(e.target.value as GraphicsPreset)}
                  aria-label="Predefinição Gráfica"
                  className="h-6.5 px-1.5 rounded bg-[#111318]/90 border border-white/[0.1] text-[11px] text-[#93C5FD] cursor-pointer focus:outline-none focus:border-[#3B82F6]"
                >
                  <option value="low">Qualidade: Baixo</option>
                  <option value="medium">Qualidade: Médio</option>
                  <option value="high">Qualidade: Alto</option>
                  <option value="ultra">Qualidade: Ultra</option>
                  <option value="gtx1650Optimized">GTX 1650 Otimizado</option>
                </select>

                <motion.button
                  whileTap={{ scale: 0.97 }}
                  onClick={() => setModal('createTerrain')}
                  className="h-6.5 px-2.5 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[11px] font-medium flex items-center gap-1 shadow cursor-pointer transition-colors"
                >
                  <Plus className="w-3.5 h-3.5" />
                  <span>Criar Terreno</span>
                </motion.button>

                {/* Menu + Criar Névoa */}
                <DropdownMenu.Root>
                  <DropdownMenu.Trigger asChild>
                    <button
                      title="Criar volume ou camada de névoa volumétrica"
                      className="h-6.5 px-2.5 rounded bg-[#0EA5E9] hover:bg-[#0284C7] text-white text-[11px] font-medium flex items-center gap-1 shadow cursor-pointer transition-colors"
                    >
                      <CloudFog className="w-3.5 h-3.5" />
                      <span>+ Criar Névoa</span>
                    </button>
                  </DropdownMenu.Trigger>
                  <DropdownMenu.Portal>
                    <DropdownMenu.Content sideOffset={4} className="z-50 min-w-[245px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl">
                      <DropdownMenu.Label className="px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                        Criar Imediatamente
                      </DropdownMenu.Label>
                      <DropdownMenu.Item onSelect={() => createFogVolume('global', 'box')} className={menuItemClass}>
                        <span>Névoa Global</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('ground', 'box')} className={menuItemClass}>
                        <span>Névoa Rasteira (Acompanha Terreno)</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('local', 'box')} className={menuItemClass}>
                        <span>Névoa Local — Caixa</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('local', 'sphere')} className={menuItemClass}>
                        <span>Névoa Local — Esfera</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('local', 'ellipsoid')} className={menuItemClass}>
                        <span>Névoa Local — Elipsoide</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('local', 'cylinder')} className={menuItemClass}>
                        <span>Névoa Local — Cilindro</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('local', 'capsule')} className={menuItemClass}>
                        <span>Névoa Local — Cápsula</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Item onSelect={() => createFogVolume('layered', 'box')} className={menuItemClass}>
                        <span>Névoa em Camadas</span>
                      </DropdownMenu.Item>
                      <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                      <DropdownMenu.Label className="px-2 py-1 text-[10px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                        Criar na Viewport 3D
                      </DropdownMenu.Label>
                      {(
                        [
                          ['box', 'Caixa'],
                          ['sphere', 'Esfera'],
                          ['ellipsoid', 'Elipsoide'],
                          ['cylinder', 'Cilindro'],
                          ['capsule', 'Cápsula'],
                        ] as Array<[FogVolumeShape, string]>
                      ).map(([shape, label]) => (
                        <DropdownMenu.Item
                          key={`click-${shape}`}
                          onSelect={() => setFogPlacementMode('clickPlace', 'local' as FogVolumeKind, shape)}
                          className={menuItemClass}
                        >
                          <span>Por Clique — {label}</span>
                        </DropdownMenu.Item>
                      ))}
                      <DropdownMenu.Item
                        onSelect={() => setFogPlacementMode('areaDrag', 'local', 'box')}
                        className={menuItemClass}
                      >
                        <span>Definir Área (Arrastar no Terreno)</span>
                      </DropdownMenu.Item>
                    </DropdownMenu.Content>
                  </DropdownMenu.Portal>
                </DropdownMenu.Root>

                {/* Barra compacta de Gizmos 3D */}
                <div className="h-6.5 px-1 rounded bg-[#111318]/90 border border-white/[0.1] flex items-center gap-0.5">
                  {(
                    [
                      ['select', MousePointer2, 'Selecionar (1)'],
                      ['translate', Move, 'Mover (2)'],
                      ['rotate', RotateCw, 'Rotacionar (3)'],
                      ['scale', Maximize, 'Escalar (4)'],
                    ] as Array<[GizmoMode, typeof Move, string]>
                  ).map(([mode, Icon, tip]) => (
                    <button
                      key={mode}
                      type="button"
                      title={tip}
                      onClick={() => setEditorGizmo({ gizmoMode: mode })}
                      className={`w-5.5 h-5 rounded flex items-center justify-center cursor-pointer transition-colors ${
                        gizmoState.gizmoMode === mode
                          ? 'bg-[#3B82F6] text-white'
                          : 'text-[#98A2B3] hover:text-white hover:bg-white/[0.08]'
                      }`}
                    >
                      <Icon className="w-3 h-3" />
                    </button>
                  ))}
                  <div className="h-3.5 w-px bg-white/[0.1] mx-0.5" />
                  <button
                    type="button"
                    title="Alternar espaço Global / Local"
                    onClick={() => setEditorGizmo({ gizmoSpace: gizmoState.gizmoSpace === 'world' ? 'local' : 'world' })}
                    className="px-1.5 h-5 rounded text-[10px] font-medium text-[#CBD5E1] hover:bg-white/[0.08] cursor-pointer"
                  >
                    {gizmoState.gizmoSpace === 'world' ? 'Global' : 'Local'}
                  </button>
                  <button
                    type="button"
                    title="Exibir / ocultar limites de névoa na viewport"
                    onClick={() => setEditorGizmo({ showFogBounds: !gizmoState.showFogBounds })}
                    className={`px-1.5 h-5 rounded text-[10px] font-medium cursor-pointer ${
                      gizmoState.showFogBounds
                        ? 'bg-[#38BDF8]/20 text-[#7DD3FC]'
                        : 'text-[#98A2B3] hover:text-white'
                    }`}
                  >
                    Limites
                  </button>
                  <button
                    type="button"
                    title="Ativar / desativar Snap de transformação"
                    onClick={() => setEditorGizmo({ snapEnabled: !gizmoState.snapEnabled })}
                    className={`w-5.5 h-5 rounded flex items-center justify-center cursor-pointer ${
                      gizmoState.snapEnabled ? 'bg-[#3B82F6]/30 text-[#93C5FD]' : 'text-[#98A2B3] hover:text-white'
                    }`}
                  >
                    <Magnet className="w-3 h-3" />
                  </button>
                </div>
              </div>

              <div className="px-2.5 py-1 rounded bg-[#111318]/85 border border-white/[0.1] text-[#E6EAF2] flex items-center gap-2 text-[11px] tabular-nums">
                <span>
                  <strong className="text-[#22C55E] font-semibold">
                    {telemetry ? telemetry.fps.toFixed(0) : '—'}
                  </strong>{' '}
                  FPS
                </span>
                <span className="text-[#667085]">|</span>
                <span className="text-[#98A2B3]">
                  {telemetry ? `${telemetry.viewportWidth}×${telemetry.viewportHeight}` : '—'}
                </span>
                <span className="text-[#667085]">|</span>
                <span className="text-[#98A2B3]">
                  Câm:{' '}
                  {telemetry
                    ? `${telemetry.cameraPosition.x.toFixed(1)}, ${telemetry.cameraPosition.y.toFixed(1)}, ${telemetry.cameraPosition.z.toFixed(1)}`
                    : '0.0, 18.0, 38.0'}
                </span>
              </div>
              </div>

              {/* Ferramentas e HUD do Landscape Editor */}
              <div className="flex items-start gap-2 pointer-events-none">
                {!drive?.driving && !flora.active && <LandscapeToolsOverlay />}
              </div>
            </div>

            {/* HUD Inferior Esquerda */}
            <div hidden={drive?.driving} style={{display:drive?.driving?"none":undefined}} className="absolute bottom-2.5 left-2.5 right-2.5 pointer-events-none flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <div className="px-2.5 py-1 rounded bg-[#111318]/85 border border-white/[0.1] flex items-center gap-2 text-[11px] font-semibold">
                  <span className="text-[#EF4444]">X</span>
                  <span className="text-[#22C55E]">Y</span>
                  <span className="text-[#3B82F6]">Z</span>
                </div>
                <div className="px-2 py-1 rounded bg-[#111318]/85 border border-white/[0.08] text-[10.5px] text-[#CBD5E1] whitespace-nowrap">
                  {flora.active ? 'Clique para plantar • Ctrl + clique para apagar' : landscape?.mode.toLowerCase() === 'sculpt'
                    ? 'Esq.: Esculpir • Esq.+Dir.: Rebaixar • Shift+Esq.: Suavizar • Alt+Roda: Raio • Ctrl+Roda: Força • [ / ]: Raio • Esc: Sair'
                    : 'Botão Dir.: Olhar • Esq.: Selecionar/Gizmo • Roda: Zoom • WASD/QE • 1-4: Gizmos • F: Focar'}
                </div>
              </div>

              {(placementPreview !== null || gizmoState.placementMode !== 'none') && (
                <div className="pointer-events-auto px-2.5 py-1 rounded bg-[#0C4A6E]/90 border border-[#38BDF8]/60 text-[11px] text-white flex items-center gap-2.5 shadow">
                  <span className="font-medium">
                    {gizmoState.placementMode === 'areaDrag'
                      ? gizmoState.isDraggingArea
                        ? 'Arrastando área da névoa'
                        : 'Clique e arraste no terreno para definir a área'
                      : 'Clique no terreno para posicionar a névoa'}
                  </span>
                  {placementPreview && (
                    <span className="text-[#BAE6FD] tabular-nums">
                      {placementPreview.width.toFixed(1)} × {placementPreview.height.toFixed(1)} × {placementPreview.length.toFixed(1)} m
                    </span>
                  )}
                  <button
                    type="button"
                    onClick={() => setFogPlacementMode('none')}
                    className="px-1.5 py-0.5 rounded bg-black/30 hover:bg-black/50 text-[10px] cursor-pointer"
                  >
                    Cancelar (Esc)
                  </button>
                </div>
              )}
            </div>
          </div>

          <div
            onMouseDown={() => setDraggingSplit('right')}
            className="w-1 bg-[#111318] hover:bg-[#3B82F6] cursor-ew-resize shrink-0 transition-colors"
          />

          {/* Painel Direito: Inspetor */}
          <aside
            style={{ width: drive?.driving ? 0 : flora.active ? "100%" : localRight, overflow: drive?.driving ? "hidden" : undefined, minHeight:0 }}
            className="shrink-0 bg-[#191C22] border-l border-white/[0.08] flex flex-col min-h-0"
          >
            <div className="h-8 px-3 border-b border-white/[0.07] flex items-center justify-between bg-[#161920] shrink-0">
              <span className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                Inspetor
              </span>
              {selectedEntity &&
                selectedEntity.kind !== 'folder' &&
                selectedEntity.kind !== 'atmosphere' &&
                selectedEntity.kind !== 'sun' &&
                selectedEntity.kind !== 'skyLight' &&
                selectedEntity.kind !== 'volumetricClouds' &&
                selectedEntity.kind !== 'volumetricLighting' &&
                selectedEntity.kind !== 'postProcessing' && (
                  <button
                    onClick={() => deleteEntity(selectedEntity.id)}
                    title="Remover entidade"
                    className="w-5 h-5 rounded flex items-center justify-center text-[#98A2B3] hover:text-[#EF4444] hover:bg-white/[0.06] cursor-pointer"
                  >
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                )}
            </div>

            <div className="flex-1 overflow-y-auto p-3 space-y-4">
              {flora.active ? flora.panel : !selectedEntity ? (
                <div className="py-12 px-3 text-center text-[12px] text-[#667085]">
                  Selecione uma entidade na Hierarquia para inspecionar e editar suas propriedades.
                </div>
              ) : selectedEntity.kind === 'atmosphere' ? (
                <SkyAtmosphereInspector />
              ) : selectedEntity.kind === 'sun' ? (
                <SunInspector />
              ) : selectedEntity.kind === 'skyLight' ? (
                <SkyLightInspector />
              ) : selectedEntity.kind === 'volumetricClouds' ? (
                <VolumetricCloudsInspector />
              ) : selectedEntity.kind === 'volumetricLighting' ? (
                <VolumetricLightingInspector />
              ) : selectedEntity.kind === 'fogVolume' ? (
                <FogVolumeInspector entity={selectedEntity} />
              ) : selectedEntity.kind === 'postProcessing' ? (
                <PostProcessingInspector />
              ) : selectedEntity.kind === 'folder' ? (
                <div className="text-[12px] text-[#98A2B3]">
                  Grupo de organização do ambiente ({selectedEntity.name}). Selecione Atmosfera do Céu, Sol, Luz do Céu, Nuvens Volumétricas ou Pós-Processamento.
                </div>
              ) : (
                <>
                  <div className="space-y-2 pb-3 border-b border-white/[0.07]">
                    <div className="flex items-center justify-between gap-2">
                      <input
                        type="text"
                        value={selectedEntity.name}
                        onChange={(e) => updateEntity(selectedEntity.id, { name: e.target.value })}
                        className="flex-1 h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] font-medium focus:outline-none focus:border-[#3B82F6]"
                      />
                      <label className="flex items-center gap-1.5 text-[11px] text-[#CBD5E1] cursor-pointer">
                        <input
                          type="checkbox"
                          checked={selectedEntity.visible}
                          onChange={(e) => updateEntity(selectedEntity.id, { visible: e.target.checked })}
                          className="accent-[#3B82F6]"
                        />
                        <span>Visível</span>
                      </label>
                    </div>
                  </div>

                  <div className="space-y-2.5 pb-3 border-b border-white/[0.07]">
                    <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                      Transformação
                    </div>
                    <Vec3Editor
                      label="Posição (m)"
                      value={selectedEntity.transform.position}
                      step={0.5}
                      onChange={(position) =>
                        updateEntity(selectedEntity.id, { transform: { ...selectedEntity.transform, position } })
                      }
                    />
                    <Vec3Editor
                      label="Rotação (°)"
                      value={selectedEntity.transform.rotation}
                      step={1}
                      onChange={(rotation) =>
                        updateEntity(selectedEntity.id, { transform: { ...selectedEntity.transform, rotation } })
                      }
                    />
                    <Vec3Editor
                      label="Escala"
                      value={selectedEntity.transform.scale}
                      step={0.1}
                      onChange={(scale) =>
                        updateEntity(selectedEntity.id, { transform: { ...selectedEntity.transform, scale } })
                      }
                    />
                  </div>

                  {selectedEntity.primitive && (
                    <PrimitiveMaterialInspector
                      entityId={selectedEntity.id}
                      primitive={selectedEntity.primitive}
                    />
                  )}

                  {selectedEntity.terrain && <TerrainLandscapeInspector entity={selectedEntity} />}
                </>
              )}
            </div>
          </aside>
        </div>

        <div
          onMouseDown={() => setDraggingSplit('bottom')}
          className="h-1 bg-[#111318] hover:bg-[#3B82F6] cursor-ns-resize shrink-0 transition-colors"
        />

        {/* Painel Inferior: Navegador de Conteúdo */}
        <section
          style={{ height:drive?.driving ? 0 : localBottom,overflow:drive?.driving?"hidden":undefined }}
          className="shrink-0 bg-[#191C22] border-t border-white/[0.08] flex flex-col min-h-0"
        >
          <div className="h-8 px-3 border-b border-white/[0.07] bg-[#161920] flex items-center justify-between gap-3 shrink-0">
            <div className="flex items-center gap-2 min-w-0">
              <span className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                Navegador de Conteúdo
              </span>
              <div className="h-3.5 w-px bg-white/[0.08]" />

              <div className="flex items-center gap-1 text-[11px] text-[#CBD5E1] overflow-x-auto">
                <button
                  onClick={() => loadAssets('', assetSearch)}
                  className="px-1.5 py-0.5 rounded hover:bg-white/[0.08] cursor-pointer font-medium"
                >
                  Recursos
                </button>
                {breadcrumbs.map((seg, idx) => {
                  const path = breadcrumbs.slice(0, idx + 1).join('/')
                  return (
                    <div key={path} className="flex items-center gap-1">
                      <ChevronRight className="w-3 h-3 text-[#667085]" />
                      <button
                        onClick={() => loadAssets(path, assetSearch)}
                        className="px-1.5 py-0.5 rounded hover:bg-white/[0.08] cursor-pointer"
                      >
                        {seg}
                      </button>
                    </div>
                  )
                })}
              </div>
            </div>

            <div className="flex items-center gap-2 shrink-0">
              <div className="relative w-48">
                <Search className="w-3 h-3 text-[#667085] absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                <input
                  type="text"
                  value={assetSearch}
                  onChange={(e) => loadAssets(currentAssetPath, e.target.value)}
                  placeholder="Filtrar recursos..."
                  className="w-full h-6 pl-7 pr-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] placeholder:text-[#667085] focus:outline-none focus:border-[#3B82F6]"
                />
              </div>
              {!isValidationScene && (
                <button
                  onClick={() => openAssetsFolder()}
                  title="Abrir pasta de recursos no Explorador"
                  className="h-6 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[11px] flex items-center gap-1 cursor-pointer"
                >
                  <FolderOpen className="w-3 h-3 text-[#60A5FA]" />
                  <span>Explorador</span>
                </button>
              )}
            </div>
          </div>

          <div className="flex-1 overflow-y-auto p-2.5">
            {isValidationScene ? (
              <div className="h-full flex items-center justify-center text-[12px] text-[#98A2B3]">
                Cena de Validação de Iluminação ativa (Terreno, Caixa de Cornell, Colunas e Esferas PBR). Seus projetos salvos permanecem intactos.
              </div>
            ) : assets.length === 0 ? (
              <div className="h-full flex items-center justify-center text-[12px] text-[#667085]">
                {assetSearch
                  ? `Nenhum arquivo encontrado para "${assetSearch}".`
                  : 'Pasta vazia. Adicione recursos na pasta Assets do projeto.'}
              </div>
            ) : (
              <div className="grid grid-cols-2 sm:grid-cols-4 md:grid-cols-6 lg:grid-cols-8 gap-2">
                {assets.map((item) => (
                  <button
                    key={item.fullPath}
                    onPointerDown={e=>{
                      if(e.button!==0||item.relativePath!=='Carros/Porsche 911 Turbo S.mesh')return
                      e.preventDefault()
                      e.currentTarget.setPointerCapture(e.pointerId)
                      setDriveError('')
                      setCarDrag({x:e.clientX,y:e.clientY})
                    }}
                    onPointerMove={e=>{if(e.currentTarget.hasPointerCapture(e.pointerId))setCarDrag({x:e.clientX,y:e.clientY})}}
                    onLostPointerCapture={()=>setCarDrag(null)}
                    onPointerUp={async e=>{
                      if(!e.currentTarget.hasPointerCapture(e.pointerId))return
                      e.currentTarget.releasePointerCapture(e.pointerId)
                      setCarDrag(null)
                      const rect=viewportRef.current?.getBoundingClientRect()
                      if(!rect)return
                      const x=(e.clientX-rect.left)/rect.width,y=(e.clientY-rect.top)/rect.height
                      if(x<0||y<0||x>1||y>1)return
                      try{
                        await engineBridge.sendRequest('car.place',{x,y},30000)
                        setDriveError('')
                      }catch(error){setDriveError(String(error))}
                    }}
                    onClick={() => {
                      if (item.isDirectory) loadAssets(item.relativePath, '')
                    }}
                    title={item.relativePath}
                    className="p-2 rounded bg-[#111318]/80 hover:bg-[#232833] border border-white/[0.06] hover:border-[#3B82F6]/40 flex flex-col items-start gap-1.5 text-left cursor-pointer transition-colors"
                  >
                    {item.relativePath==='Carros/Porsche 911 Turbo S.mesh' ?
                      <><img draggable={false} className="w-full rounded cursor-grab pointer-events-none" src="/porsche911.png" alt="Porsche 911 Turbo S"/><span className="text-sky-300 text-[10px]">Arraste para o terreno</span></> :
                      <AssetIcon item={item} />}
                    <span className="w-full text-[11px] font-medium text-[#E6EAF2] truncate">{item.name}</span>
                    <span className="text-[10px] text-[#667085] tabular-nums">
                      {item.isDirectory ? 'Pasta' : formatBytes(item.sizeBytes)}
                    </span>
                  </button>
                ))}
              </div>
            )}
          </div>
        </section>

        {/* Barra de Status */}
        <footer className="h-6 px-3 bg-[#111318] border-t border-white/[0.08] flex items-center justify-between text-[11px] text-[#98A2B3] shrink-0 tabular-nums">
          <div className="flex items-center gap-3">
            <span className="flex items-center gap-1.5">
              <span
                className={`w-1.5 h-1.5 rounded-full ${
                  telemetry?.deviceHealthy === false ? 'bg-[#EF4444]' : 'bg-[#22C55E]'
                }`}
              />
              <span>{telemetry?.deviceHealthy === false ? 'Erro de GPU DirectX 12' : 'Pronto'}</span>
            </span>
            <span className="text-[#667085]">|</span>
            <span>
              EV100: {telemetry ? telemetry.currentEv100.toFixed(1) : '14.2'}
            </span>
          </div>

          <div className="flex items-center gap-3">
            <span>{telemetry ? `${telemetry.triangleCount.toLocaleString('pt-BR')} triângulos` : '0 triângulos'}</span>
            <span className="text-[#667085]">|</span>
            <span>{telemetry?.activeFogVolumeCount ?? 0} névoas</span>
            <span className="text-[#667085]">|</span>
            <span>{telemetry ? `${telemetry.processRamMb} MB RAM` : '—'}</span>
            <span className="text-[#667085]">|</span>
            <span>
              {telemetry ? `${telemetry.fps.toFixed(1)} FPS (GPU ${telemetry.gpuFrameTimeMs.toFixed(1)} ms)` : '—'}
            </span>
            <span className="text-[#667085]">|</span>
            <span className="text-[#CBD5E1]">{telemetry?.gpuName ?? 'GPU DirectX 12'}</span>
            <span className="text-[#667085]">|</span>
            <span className="text-[#60A5FA] font-medium">DirectX 12</span>
          </div>
        </footer>
      </div>
      {captureOpen && (
        <div className="fixed inset-0 z-[120] bg-black/65 flex items-center justify-center p-4" role="presentation">
          <section className="w-full max-w-[440px] rounded-xl border border-white/10 bg-[#191C22] shadow-2xl p-5" role="dialog" aria-modal="true" aria-labelledby="viewport-capture-title">
            <div className="flex items-center gap-2.5 mb-4">
              <FileImage className="w-5 h-5 text-[#60A5FA]" />
              <h2 id="viewport-capture-title" className="text-sm font-semibold text-white">Capturar imagem do viewport</h2>
            </div>
            <label className="block text-[11px] text-[#98A2B3] mb-1.5" htmlFor="capture-resolution">Resolução de renderização</label>
            <select id="capture-resolution" value={captureResolution} onChange={(e) => setCaptureResolution(e.target.value)} className="w-full rounded-md border border-white/10 bg-[#111318] px-3 py-2 text-sm text-[#E6EAF2] outline-none focus:border-[#3B82F6]">
              <option value="1280x720">1280 × 720</option>
              <option value="1920x1080">1920 × 1080</option>
              <option value="2560x1440">2560 × 1440</option>
              <option value="3840x2160">3840 × 2160</option>
            </select>
            <div className="mt-3 rounded-md bg-black/20 px-3 py-2 text-[11px] leading-relaxed text-[#98A2B3]">
              Formato: PNG sem perdas. Será aberta a janela do Windows para escolher nome e pasta. A imagem é capturada após tone mapping, sem gizmos do editor.
            </div>
            {captureStatus && <p className="mt-3 break-all text-[11px] text-[#93C5FD]">{captureStatus}</p>}
            <div className="mt-5 flex justify-end gap-2">
              <button type="button" onClick={() => setCaptureOpen(false)} className="rounded-md px-3 py-2 text-xs text-[#CBD5E1] hover:bg-white/[0.08]">Fechar</button>
              <button type="button" onClick={async () => {
                const [width, height] = captureResolution.split('x').map(Number)
                setCaptureStatus('Selecione o local de destino…')
                try {
                  const result = await engineBridge.sendRequest<{ accepted?: boolean; canceled?: boolean; path?: string }>('viewport.capture', { width, height })
                  setCaptureStatus(result.canceled ? 'Captura cancelada.' : `Renderizando ${width} × ${height}… ${result.path ?? ''}`)
                } catch (error) {
                  setCaptureStatus(error instanceof Error ? error.message : 'Falha ao iniciar captura.')
                }
              }} className="rounded-md bg-[#2563EB] px-3 py-2 text-xs font-medium text-white hover:bg-[#3B82F6]">Capturar PNG</button>
            </div>
          </section>
        </div>
      )}
      <AssetStoreModal
        open={assetStoreTab !== null}
        initialTab={assetStoreTab ?? 'descobrir'}
        onPaintTerrain={async id=>{flora.close(); await selectEntity(id); await setLandscapeMode("paint");window.dispatchEvent(new Event("landscape-material"))}}
        onClose={() => setAssetStoreTab(null)}
        sendBridge={(type, payload) => engineBridge.sendRequest(type, payload) as any}
      />
    </Tooltip.Provider>
  )
}
