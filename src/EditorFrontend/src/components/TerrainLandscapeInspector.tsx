import { useEffect, useState, type ReactNode } from 'react'
import { engineBridge } from '../bridge/engineBridge'
import {
  ArrowDownToLine,
  ArrowUpFromLine,
  ChevronDown,
  ChevronRight,
  Copy,
  Eraser,
  Flame,
  FolderInput,
  FolderOutput,
  Layers,
  Minus,
  MousePointerClick,
  Mountain,
  PaintBucket,
  Paintbrush,
  Plus,
  Redo2,
  RotateCcw,
  Scissors,
  Sliders,
  Sparkles,
  SquareMousePointer,
  Stamp,
  Trash2,
  TrendingUp,
  Undo2,
  Waves,
  Droplets,
  Wind,
} from 'lucide-react'
import { useEngineStore } from '../store/useEngineStore'
import type {
  LandscapeEditorMode,
  SceneEntity,
  TerrainBrushFalloffProfile,
  TerrainBrushShape,
  TerrainFlattenMode,
  TerrainFlattenTarget,
  TerrainNoiseKind,
  TerrainProceduralPreset,
  TerrainRestoreMode,
  TerrainSculptTool,
  TerrainSelectionMode,
  TerrainStampType,
} from '../types/engine'

export const SCULPT_TOOLS: Array<{
  id: TerrainSculptTool
  label: string
  shortLabel: string
  color: string
  tip: string
  icon: typeof Mountain
}> = [
  { id: 'sculpt', label: 'Elevar Terreno', shortLabel: 'Elevar', color: 'text-[#60A5FA]', tip: 'Botão Esquerdo: eleva o relevo (Esq+Dir: rebaixa)', icon: ArrowUpFromLine },
  { id: 'lower', label: 'Rebaixar Terreno', shortLabel: 'Rebaixar', color: 'text-[#F87171]', tip: 'Botão Esquerdo: rebaixa e escava vales', icon: ArrowDownToLine },
  { id: 'smooth', label: 'Suavizar Terreno', shortLabel: 'Suavizar', color: 'text-[#4ADE80]', tip: 'Suaviza picos mantendo bordas (atalho: Shift + Esq)', icon: Wind },
  { id: 'flatten', label: 'Aplanar Terreno', shortLabel: 'Aplanar', color: 'text-[#FACC15]', tip: 'Nivela o terreno para uma cota alvo', icon: Minus },
  { id: 'ramp', label: 'Criar Rampa', shortLabel: 'Rampa', color: 'text-[#FB923C]', tip: 'Clique no ponto inicial e no ponto final da rampa', icon: TrendingUp },
  { id: 'noise', label: 'Ruído / Montanhas', shortLabel: 'Ruído', color: 'text-[#C084FC]', tip: 'Aplica ruído procedural orgânico (FBM / Ridged / Warp)', icon: Waves },
  { id: 'thermalErosion', label: 'Erosão Térmica', shortLabel: 'Térmica', color: 'text-[#C084FC]', tip: 'Deslizamento natural em encostas acima do ângulo crítico', icon: Flame },
  { id: 'hydraulicErosion', label: 'Erosão Hidráulica', shortLabel: 'Hidráulica', color: 'text-[#A78BFA]', tip: 'Simulação física de gotas d’água e sedimentação', icon: Droplets },
  { id: 'terrace', label: 'Terraceamento', shortLabel: 'Terraços', color: 'text-[#FDE047]', tip: 'Cria platôs e degraus geológicos configuráveis', icon: Layers },
  { id: 'restore', label: 'Restaurar Terreno', shortLabel: 'Restaurar', color: 'text-[#38BDF8]', tip: 'Restaura para a altura original ou cota zero', icon: RotateCcw },
  { id: 'select', label: 'Selecionar Região', shortLabel: 'Selecionar', color: 'text-[#FB923C]', tip: 'Marca áreas para copiar, colar ou editar isoladamente', icon: SquareMousePointer },
  { id: 'stamp', label: 'Carimbo Geológico', shortLabel: 'Carimbo', color: 'text-[#E879F9]', tip: 'Aplica picos, crateras, cristas, mesas, dunas ou cânions', icon: Stamp },
]

function CollapsibleCard({ title, defaultOpen = true, badge, children }: { title: string; defaultOpen?: boolean; badge?: string; children: ReactNode }) {
  const [open, setOpen] = useState(defaultOpen)
  return (
    <div className="rounded bg-[#111318]/70 border border-white/[0.06] overflow-hidden">
      <button
        type="button"
        onClick={() => setOpen((o) => !o)}
        className="w-full px-2.5 py-1.5 flex items-center justify-between text-[11px] font-semibold uppercase tracking-wider text-[#CBD5E1] bg-[#161920]/90 hover:bg-[#1E222B] cursor-pointer"
      >
        <span className="flex items-center gap-1.5">
          {open ? <ChevronDown className="w-3.5 h-3.5 text-[#98A2B3]" /> : <ChevronRight className="w-3.5 h-3.5 text-[#98A2B3]" />}
          <span>{title}</span>
        </span>
        {badge && <span className="text-[10px] font-normal normal-case text-[#93C5FD] tabular-nums">{badge}</span>}
      </button>
      {open && <div className="p-2.5 space-y-2.5">{children}</div>}
    </div>
  )
}

function BrushSlider({
  label,
  value,
  min,
  max,
  step,
  unit = '',
  onChange,
}: {
  label: string
  value: number
  min: number
  max: number
  step: number
  unit?: string
  onChange: (v: number) => void
}) {
  return (
    <div className="space-y-1">
      <div className="flex items-center justify-between text-[11px]">
        <span className="text-[#98A2B3]">{label}</span>
        <div className="flex items-center gap-1">
          <input
            type="number"
            min={min}
            max={max}
            step={step}
            value={Number(value.toFixed(step < 0.01 ? 4 : step < 1 ? 2 : 1))}
            onChange={(e) => {
              const n = Number(e.target.value)
              if (!Number.isNaN(n)) onChange(Math.min(max, Math.max(min, n)))
            }}
            className="w-16 h-5 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-right text-[11px] text-[#E6EAF2] tabular-nums focus:outline-none focus:border-[#3B82F6]"
          />
          {unit && <span className="text-[10px] text-[#667085] w-6">{unit}</span>}
        </div>
      </div>
      <input
        type="range"
        min={min}
        max={max}
        step={step}
        value={value}
        onChange={(e) => onChange(Number(e.target.value))}
        className="w-full h-1.5 accent-[#3B82F6] cursor-pointer"
      />
    </div>
  )
}

function FalloffCurvePreview({ profile, falloff }: { profile: TerrainBrushFalloffProfile; falloff: number }) {
  const pts: string[] = []
  const inner = Math.max(0, 1 - Math.max(0.01, falloff))
  for (let i = 0; i <= 32; i++) {
    const r = i / 32
    let yVal = 1
    if (r > inner) {
      const t = Math.min(1, Math.max(0, (r - inner) / Math.max(1 - inner, 0.001)))
      const u = 1 - t
      const quintic = (x: number) => 1 - x * x * x * (x * (x * 6 - 15) + 10)
      switch (profile.toLowerCase()) {
        case 'linear': yVal = u; break
        case 'spherical': yVal = Math.sqrt(Math.max(0, 1 - t * t)); break
        case 'gaussian': yVal = Math.max(0, (Math.exp(-t * t * 4.2) - 0.015) / 0.985); break
        case 'broadhill': yVal = Math.pow(Math.cos(t * Math.PI * 0.5), 1.35); break
        case 'mountain': yVal = Math.pow(Math.max(0, 1 - t * t), 1.85) * (0.65 + 0.35 * u); break
        case 'plateau': yVal = t < 0.35 ? 1 : quintic((t - 0.35) / 0.65); break
        case 'tip': yVal = u * u * u; break
        case 'hard': yVal = t < 0.9 ? 1 : (1 - t) / 0.1; break
        default: yVal = quintic(t); break
      }
    }
    const sx = 6 + r * 128
    const sy = 38 - yVal * 30
    pts.push(`${sx.toFixed(1)},${sy.toFixed(1)}`)
  }
  const poly = `6,38 ${pts.join(' ')} 134,38`
  return (
    <svg viewBox="0 0 140 44" className="w-full h-11 rounded bg-[#0D0F13] border border-white/[0.06]">
      <polygon points={poly} fill="rgba(59,130,246,0.18)" />
      <polyline points={pts.join(' ')} fill="none" stroke="#60A5FA" strokeWidth="1.6" />
    </svg>
  )
}

function BrushShapePreview({ shape, radiusMeters }: { shape: TerrainBrushShape; radiusMeters: number }) {
  return (
    <div className="flex items-center gap-2 px-2 py-1.5 rounded bg-[#0D0F13] border border-white/[0.06]">
      <svg viewBox="0 0 36 36" className="w-8 h-8 shrink-0">
        {shape === 'square' ? (
          <rect x="6" y="6" width="24" height="24" rx="1" fill="rgba(59,130,246,0.18)" stroke="#60A5FA" strokeWidth="1.5" />
        ) : shape === 'ellipse' ? (
          <ellipse cx="18" cy="18" rx="14" ry="8" fill="rgba(59,130,246,0.18)" stroke="#60A5FA" strokeWidth="1.5" />
        ) : (
          <circle cx="18" cy="18" r="12" fill="rgba(59,130,246,0.18)" stroke="#60A5FA" strokeWidth="1.5" />
        )}
        <circle cx="18" cy="18" r="5" fill="none" stroke="#93C5FD" strokeWidth="1" strokeDasharray="2 2" />
      </svg>
      <div className="text-[10.5px] leading-tight text-[#CBD5E1]">
        <div className="font-medium text-white">Diâmetro: {(radiusMeters * 2).toFixed(1)} m</div>
        <div className="text-[#98A2B3]">Raio: {radiusMeters.toFixed(1)} m</div>
      </div>
    </div>
  )
}

export function LandscapeToolsOverlay() {
  const { landscape, setLandscapeTool, setLandscapeMode, clearLandscapeRamp } = useEngineStore()
  if (!landscape) return null

  const mode = landscape.mode.toLowerCase()
  if (mode !== 'sculpt' && mode !== 'paint') return null

  if (mode === 'paint') {
    return (
      <div className="absolute top-11 left-2.5 pointer-events-auto px-3 py-1.5 rounded bg-[#111318]/90 border border-[#3B82F6]/45 text-[11px] text-[#E6EAF2] shadow-lg flex items-center gap-3">
        <span className="font-semibold text-[#60A5FA]">Modo Pintar PBR</span>
        <span className="text-[10px] text-[#98A2B3]">Esq.: Pintar · Esq.+Dir.: Apagar · Shift+Esq.: Suavizar</span>
        <button
          type="button"
          onClick={() => setLandscapeMode('select')}
          className="px-2 py-0.5 rounded bg-[#1E293B] hover:bg-[#334155] text-[#CBD5E1] text-[10px] cursor-pointer"
        >
          Sair
        </button>
      </div>
    )
  }

  const activeId = landscape.activeTool.toLowerCase()
  const effId = landscape.effectiveTool.toLowerCase()
  const activeToolInfo = SCULPT_TOOLS.find((t) => t.id.toLowerCase() === effId) ?? SCULPT_TOOLS[0]

  return (
    <>
      {/* Painel Compacto de Ferramentas Landscape (12 ferramentas) */}
      <div className="pointer-events-auto w-[142px] max-h-[calc(100vh-360px)] overflow-y-auto rounded-md bg-[#111318]/92 border border-white/[0.1] p-1 shadow-xl space-y-1">
        <div className="px-1 py-0.5 flex items-center justify-between text-[9.5px] font-semibold uppercase tracking-wider text-[#98A2B3]">
          <span>Esculpir</span>
          <button
            type="button"
            title="Sair do modo Esculpir (Esc)"
            onClick={() => setLandscapeMode('select')}
            className="text-[9.5px] text-[#60A5FA] hover:underline cursor-pointer normal-case"
          >
            Sair
          </button>
        </div>
        <div className="grid grid-cols-2 gap-0.5">
          {SCULPT_TOOLS.map((tool) => {
            const Icon = tool.icon
            const selected = activeId === tool.id.toLowerCase()
            return (
              <button
                key={tool.id}
                type="button"
                title={tool.tip}
                onClick={() => setLandscapeTool(tool.id)}
                className={`px-1 py-1 rounded text-[9.5px] font-medium flex flex-col items-center gap-0.5 border cursor-pointer transition-colors ${
                  selected
                    ? 'bg-[#3B82F6]/25 border-[#3B82F6] text-white'
                    : 'bg-[#191C22]/85 border-white/[0.06] text-[#CBD5E1] hover:bg-[#232833]'
                }`}
              >
                <Icon className={`w-3 h-3 ${selected ? 'text-white' : tool.color}`} />
                <span className="truncate max-w-full">{tool.shortLabel}</span>
              </button>
            )
          })}
        </div>

        <div className="pt-0.5 border-t border-white/[0.08] px-1 text-[9.5px] text-[#98A2B3] flex items-center justify-between tabular-nums">
          <span>R: <strong className="text-[#E6EAF2]">{landscape.brush.radiusMeters.toFixed(0)}m</strong></span>
          <span>F: <strong className="text-[#E6EAF2]">{Math.round(landscape.brush.strength * 100)}%</strong></span>
        </div>
      </div>

      {/* HUD de Estado da Escultura e Raycast Real */}
      <div className="pointer-events-none flex flex-wrap items-center gap-2">
        <div className="px-2.5 py-1 rounded bg-[#111318]/88 border border-white/[0.1] text-[10.5px] flex items-center gap-2 text-[#E6EAF2] tabular-nums">
          <span className={`font-semibold ${activeToolInfo.color}`}>
            {landscape.isTwoButtonLowering ? 'Rebaixando (Esq + Dir)' : activeToolInfo.label}
          </span>
          <span className="text-[#667085]">|</span>
          {landscape.hasRaycastHit ? (
            <span className="text-[#CBD5E1]">
              Pos: ({landscape.hitWorldPos.x.toFixed(1)}, {landscape.hitWorldPos.y.toFixed(1)}, {landscape.hitWorldPos.z.toFixed(1)}) • Inclinação: {landscape.hitSlopeDegrees.toFixed(1)}°
              {landscape.brush.showRaycastDebug && landscape.lastHit?.isValid && (
                <> • Chunk ({landscape.lastHit.chunkX},{landscape.lastHit.chunkZ}) • Erro: {landscape.lastHit.reprojectionErrorPx.toFixed(2)}px</>
              )}
            </span>
          ) : (
            <span className="text-[#98A2B3]">Aponte o mouse sobre o terreno</span>
          )}
        </div>

        {landscape.resolutionWarning && (
          <div className="pointer-events-none px-2 py-1 rounded bg-[#78350F]/90 border border-[#F59E0B]/50 text-[10px] text-[#FDE68A]">
            {landscape.resolutionWarning}
          </div>
        )}

        {activeId === 'ramp' && landscape.ramp.hasStart && (
          <div className="pointer-events-auto px-2.5 py-1 rounded bg-[#7C2D12]/90 border border-[#FB923C]/50 text-[10.5px] text-white flex items-center gap-2">
            <span>Ponto inicial definido — clique no ponto final da rampa</span>
            <button type="button" onClick={() => clearLandscapeRamp()} className="px-1.5 py-0.5 rounded bg-black/30 hover:bg-black/50 cursor-pointer">
              Limpar
            </button>
          </div>
        )}
      </div>
    </>
  )
}

export function TerrainLandscapeInspector({ entity }: { entity: SceneEntity }) {
  const {
    landscape,
    updateEntity,
    setLandscapeMode,
    updateLandscapeBrush,
    applyLandscapePreset,
    saveLandscapePreset,
    importLandscapeAlphaMask,
    generateLandscapeRelief,
    landscapeUndo,
    landscapeRedo,
    jumpLandscapeHistory,
    startLandscapeErosion,
    cancelLandscapeErosion,
    landscapeSelectionAction,
    importLandscapeHeightmap,
    exportLandscapeHeightmap,
  } = useEngineStore()

  const [reliefPreset, setReliefPreset] = useState<TerrainProceduralPreset>('mountains')
  const [reliefAmp, setReliefAmp] = useState(140)
  const [reliefFreq, setReliefFreq] = useState(0.0028)
  const [reliefSeed, setReliefSeed] = useState(2026)
  const [reliefOctaves, setReliefOctaves] = useState(5)
  const [reliefRoughness, setReliefRoughness] = useState(0.5)
  const [reliefAdd, setReliefAdd] = useState(false)
  const [reliefThermal, setReliefThermal] = useState(true)
  const [reliefCaptureOrig, setReliefCaptureOrig] = useState(true)
  const [customPresetName, setCustomPresetName] = useState('')
  const [customMatPresetName, setCustomMatPresetName] = useState('')
  const [paintError,setPaintError]=useState('')
  const [paintState, setPaintState] = useState<any>(null)

  const updateTuning = async (patch: Record<string, unknown>) => {
    const next = { ...(paintState?.tuning ?? {}), ...patch }
    const res = await engineBridge.sendRequest('material.updateTuning', next)
    setPaintState(res)
  }

  const terrain = entity.terrain
  const mode = (landscape?.mode?.toLowerCase() ?? 'select') as LandscapeEditorMode

  const refreshPaintState = async () => {
    try {
      const res = await engineBridge.sendRequest('paint.getState', {})
      setPaintState(res)
    } catch {
      // ignore if bridge not ready
    }
  }

  useEffect(() => {
    if (mode === 'paint') {
      void refreshPaintState()
      const refresh=()=>void refreshPaintState()
      window.addEventListener('landscape-material',refresh)
      return ()=>window.removeEventListener('landscape-material',refresh)
    }
  }, [mode, entity.id])

  if (!terrain) return null

  const activeTool = (landscape?.activeTool?.toLowerCase() ?? 'sculpt')
  const brush = landscape?.brush
  const stats = landscape?.stats

  const updateBrush = (patch: Record<string, unknown>) => updateLandscapeBrush(patch as never)

  return (
    <div className="space-y-3">
      {/* Seletor de Modo do Landscape Editor */}
      <div className="rounded bg-[#111318] border border-white/[0.08] p-1 grid grid-cols-4 gap-1">
        {(
          [
            ['select', 'Selecionar', MousePointerClick],
            ['sculpt', 'Esculpir', Mountain],
            ['paint', 'Pintar', Paintbrush],
            ['settings', 'Config.', Sliders],
          ] as Array<[LandscapeEditorMode, string, typeof Mountain]>
        ).map(([mId, mLabel, MIcon]) => (
          <button
            key={mId}
            type="button"
            onClick={() => setLandscapeMode(mId)}
            className={`py-1.5 px-1 rounded text-[10.5px] font-medium flex flex-col items-center gap-0.5 cursor-pointer transition-colors ${
              mode === mId
                ? 'bg-[#3B82F6] text-white'
                : 'text-[#98A2B3] hover:text-white hover:bg-white/[0.05]'
            }`}
          >
            <MIcon className="w-3.5 h-3.5" />
            <span>{mLabel}</span>
          </button>
        ))}
      </div>

      {mode === 'paint' && (
        <div className="space-y-3">
          <section className="rounded-md border border-[#355d54] bg-[#131e20] p-2.5 space-y-2 text-[11px] text-[#d3e2e0]">
            <div className="flex items-center gap-2 font-semibold"><Paintbrush size={14} className="text-emerald-300"/> Pincel de material</div>
            <select aria-label="Material do pincel" className="w-full bg-[#0d1014] p-1.5 rounded border border-white/10" value={paintState?.settings?.activeLayerId??'default'}
              onChange={async e=>{
                const id=e.target.value
                await engineBridge.sendRequest('paint.selectLayer',{layerId:id})
                setPaintState(await engineBridge.sendRequest('paint.setTool',{tool:'Paint'}))
              }}>
              {(paintState?.layers??[]).map((l:any)=><option key={l.id} value={l.id}>{l.name}</option>)}
            </select>
            <div className="grid grid-cols-2 gap-1">
            {['Paint','Erase'].map((tool,i)=><button key={tool} type="button" onClick={async()=>setPaintState(await engineBridge.sendRequest('paint.setTool',{tool}))}
              className={'rounded border py-1.5 '+(paintState?.tool===tool?'bg-[#205044] text-emerald-200 border-[#47a985]':'bg-[#1b222c] border-white/10')}>{i?'Apagar':'Pintar'}</button>)}
            </div>
            {paintError && <p role="alert" className="text-red-300">{paintError}</p>}
            {paintState?.settings?.activeLayerId==='default'?<p>Escolha abaixo um material instalado para começar.</p>:<p>Arraste com o botão esquerdo para aplicar só sob o pincel. Shift suaviza a borda.</p>}
            <BrushSlider label="Raio (m)" min={0.5} max={100} step={0.5} value={paintState?.brush?.radiusMeters??10} onChange={async radiusMeters=>setPaintState(await engineBridge.sendRequest('paint.updateBrush',{radiusMeters}))}/>
            <BrushSlider label="Força" min={0.01} max={1} step={0.01} value={paintState?.brush?.strength??1} onChange={async strength=>setPaintState(await engineBridge.sendRequest('paint.updateBrush',{strength}))}/>
            {(()=>{
              const layer=paintState?.layers?.find((l:any)=>l.id===paintState?.settings?.activeLayerId)
              if(!layer||layer.id==='default')return null
              const meters=Number(layer.physicalScaleMeters)
              const scale=async (value:number)=>{
                const physicalScaleMeters=Math.min(64,Math.max(.25,value))
                setPaintState(await engineBridge.sendRequest('paint.updateLayer',{layerId:layer.id,physicalScaleMeters}))
              }
              return <div className="space-y-1.5 border-t border-white/10 pt-2">
                <div className="flex justify-between"><strong>Tiling</strong><span>{meters.toFixed(2)} m por repetição</span></div>
                <input type="range" aria-label="Tiling por camada" className="w-full accent-emerald-400" min={-6} max={2} step={0.125} value={-Math.log2(meters)} onChange={e=>void scale(2**-Number(e.target.value))}/>
                <div className="grid grid-cols-2 gap-1"><button className="bg-[#26303a] rounded py-1" onClick={()=>void scale(meters*2)}>− Menos repetições</button><button className="bg-[#26303a] rounded py-1" onClick={()=>void scale(meters/2)}>+ Mais repetições</button></div>
                <div className="flex gap-1">{[.5,1,2,4,8].map(m=><button className="flex-1 py-1 rounded border border-white/15 hover:bg-white/10" key={m} onClick={()=>void scale(m)}>{m} m</button>)}</div>
                <p className="text-[#a3b6b8]">Mais repetições aumentam o detalhe por metro. Afeta toda a camada ativa.</p>
              </div>
            })()}
          </section>
          <CollapsibleCard title="Auto Landscape Material" defaultOpen={false} badge={paintState?.autoLandscape?.enabled ? 'ATIVO' : 'DESATIVADO'}>
            <div className="space-y-2 text-[10.5px] text-[#CBD5E1]">
              <label className="flex items-center gap-2">
                <input type="checkbox" checked={Boolean(paintState?.autoLandscape?.enabled)} onChange={async (e) => {
                  const current = paintState?.autoLandscape ?? {}
                  const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, enabled: e.target.checked })
                  setPaintState(res)
                }} />
                Ativar distribuição automática
              </label>
              <label className="block space-y-1">
                <span className="text-[#98A2B3]">Preset</span>
                <select value={paintState?.autoLandscape?.preset ?? 'PaisagemNatural'} onChange={async (e) => {
                  const current = paintState?.autoLandscape ?? {}
                  const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, preset: e.target.value, enabled: true })
                  setPaintState(res)
                }} className="w-full h-7 rounded bg-[#0D0F13] border border-white/[0.1] px-2 text-[#E6EAF2]">
                  <option value="PaisagemNatural">Paisagem Natural</option>
                  <option value="MontanhasRochosas">Montanhas Rochosas</option>
                  <option value="ColinasVerdes">Colinas Verdes</option>
                  <option value="ValeNatural">Vale Natural</option>
                  <option value="TerrenoArido">Terreno Árido</option>
                </select>
              </label>
              <div className="grid grid-cols-2 gap-1.5">
                <label className="space-y-1"><span className="text-[#98A2B3]">Seed</span><input type="number" value={paintState?.autoLandscape?.seed ?? 1337} onChange={async (e) => {
                  const current = paintState?.autoLandscape ?? {}
                  const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, seed: Number(e.target.value), enabled: true })
                  setPaintState(res)
                }} className="w-full h-6 rounded bg-[#0D0F13] border border-white/[0.1] px-1.5" /></label>
                <label className="space-y-1"><span className="text-[#98A2B3]">Ruído {Math.round((paintState?.autoLandscape?.noiseStrength ?? 0.35) * 100)}%</span><input type="range" min={0} max={1} step={0.05} value={paintState?.autoLandscape?.noiseStrength ?? 0.35} onChange={async (e) => {
                  const current = paintState?.autoLandscape ?? {}
                  const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, noiseStrength: Number(e.target.value), enabled: true })
                  setPaintState(res)
                }} className="w-full accent-[#3B82F6]" /></label>
              </div>
              <label className="block space-y-1"><span className="text-[#98A2B3]">Suavidade da transição · {Number(paintState?.autoLandscape?.transitionWidthDegrees ?? 8).toFixed(0)}°</span><input type="range" min={1} max={30} step={1} value={paintState?.autoLandscape?.transitionWidthDegrees ?? 8} onChange={async (e) => {
                const current = paintState?.autoLandscape ?? {}
                const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, transitionWidthDegrees: Number(e.target.value), enabled: true })
                setPaintState(res)
              }} className="w-full accent-[#3B82F6]" /></label>
              <label className="block space-y-1"><span className="text-[#98A2B3]">Escala regional · {Number(paintState?.autoLandscape?.noiseScale ?? 0.012).toFixed(3)}</span><input type="range" min={0.004} max={0.04} step={0.001} value={paintState?.autoLandscape?.noiseScale ?? 0.012} onChange={async (e) => {
                const current = paintState?.autoLandscape ?? {}
                const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, noiseScale: Number(e.target.value), enabled: true })
                setPaintState(res)
              }} className="w-full accent-[#3B82F6]" /></label>
              <p className="text-[9.5px] leading-relaxed text-[#98A2B3]">Os pacotes locais contêm duas superfícies de terra e uma rocha; não há um mapa de grama nesses arquivos. Adicione os materiais na seção abaixo antes de aplicar.</p>
              <button type="button" onClick={async () => {
                const current = paintState?.autoLandscape ?? {}
                const res = await engineBridge.sendRequest('paint.applyAutoLandscape', { ...current, enabled: true })
                setPaintState(res)
              }} className="w-full h-7 rounded bg-[#1E3A32] border border-[#4D8B76]/50 text-[#C2E6D8] hover:bg-[#25483D]">Aplicar / Recalcular automaticamente</button>
            </div>
          </CollapsibleCard>
          <CollapsibleCard title="Materiais Salvos no Projeto" defaultOpen={true}>
            {!(paintState?.installedMaterials?.length > 0) ? (
              <div className="rounded bg-[#0D0F13] border border-dashed border-white/[0.12] p-2.5 text-[10.5px] text-[#98A2B3] space-y-1.5">
                <div>Nenhum material da Loja instalado neste projeto ainda.</div>
                <div>Vá em <strong>Ferramentas → Loja de Assets</strong>, escolha um material (ex: <strong>Terra</strong>) e clique em <strong>Instalar no Projeto</strong>.</div>
              </div>
            ) : (
              <div className="grid grid-cols-2 gap-1.5">
                {paintState.installedMaterials.map((mat: any) => {
                  const alreadyInLayers = (paintState.layers ?? []).some(
                    (l: any) => (l.assetId ?? '').toLowerCase() === (mat.id ?? '').toLowerCase()
                  )
                  return (
                    <button
                      key={mat.id}
                      type="button"
                      onClick={async () => {
                        setPaintError('')
                        try{
                          const res=await engineBridge.sendRequest('paint.addLayer',{assetId:mat.id,resolution:mat.resolution||'2K'},120000)
                          setPaintState(res)
                        }catch(e){setPaintError(String(e))}
                      }}
                      className={`group text-left rounded border overflow-hidden cursor-pointer transition-colors ${
                        alreadyInLayers
                          ? 'bg-[#172554]/50 border-[#3B82F6]/60'
                          : 'bg-[#0D0F13] border-white/[0.10] hover:border-[#3B82F6]'
                      }`}
                    >
                      <div className="aspect-video bg-[#080A0D] flex items-center justify-center overflow-hidden">
                        {mat.thumbnailDataUrl ? (
                          <img src={mat.thumbnailDataUrl} alt={mat.name} className="w-full h-full object-cover group-hover:scale-105 transition-transform" />
                        ) : (
                          <Layers className="w-5 h-5 text-[#475467]" />
                        )}
                      </div>
                      <div className="p-1.5">
                        <div className="text-[11px] font-medium text-white truncate flex items-center justify-between gap-1">
                          <span>{mat.name}</span>
                          <Plus className="w-3 h-3 text-[#60A5FA] shrink-0" />
                        </div>
                        <div className="text-[9.5px] text-[#98A2B3]">
                          {mat.resolution} · {alreadyInLayers ? 'Usar pincel' : 'Pintar com pincel'}
                        </div>
                      </div>
                    </button>
                  )
                })}
              </div>
            )}
          </CollapsibleCard>

          <CollapsibleCard title="Camadas do Terreno" defaultOpen={true}>
            <div className="space-y-1.5">
              {(paintState?.layers ?? []).map((layer: any) => {
                const isSelected = (paintState?.settings?.activeLayerId ?? 'default') === layer.id
                return (
                  <div
                    key={layer.id}
                    onClick={async () => {
                      const res = await engineBridge.sendRequest('paint.selectLayer', { layerId: layer.id })
                      setPaintState(res)
                    }}
                    className={`flex items-center gap-2 p-1.5 rounded border cursor-pointer transition-colors ${
                      isSelected
                        ? 'bg-[#3B82F6]/20 border-[#3B82F6] text-white'
                        : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1] hover:bg-[#1E222B]'
                    }`}
                  >
                    <div className="w-9 h-9 rounded-full bg-[#080A0D] border border-white/[0.12] overflow-hidden shrink-0 flex items-center justify-center">
                      {layer.thumbnailDataUrl ? (
                        <img src={layer.thumbnailDataUrl} alt={layer.name} className="w-full h-full object-cover" />
                      ) : (
                        <div className="w-full h-full bg-[repeating-conic-gradient(#344054_0%_25%,#1D2939_0%_50%)] bg-[length:12px_12px]" />
                      )}
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="flex items-center gap-1.5">
                        <span className="text-[11px] font-medium truncate">{layer.name}</span>
                        {layer.resolutionLabel && (
                          <span className="text-[9px] px-1 py-0.2 rounded bg-white/[0.08] text-[#98A2B3] shrink-0">
                            {layer.resolutionLabel}{layer.gpuResolution ? ` · GPU ${layer.gpuResolution}` : ''}
                          </span>
                        )}
                      </div>
                      <div className="text-[9.5px] text-[#98A2B3] truncate">
                        {isSelected ? 'Selecionada para pintar' : 'Clique para selecionar'}
                      </div>
                    </div>
                    {layer.id !== 'default' && (
                      <div className="flex items-center gap-0.5 shrink-0">
                        <button
                          type="button"
                          title="Mover camada para cima"
                          onClick={async (e) => {
                            e.stopPropagation()
                            const res = await engineBridge.sendRequest('paint.moveLayer', { layerId: layer.id, delta: -1 })
                            setPaintState(res)
                          }}
                          className="p-1 rounded hover:bg-white/[0.08] text-[#98A2B3] hover:text-white"
                        >
                          <ArrowUpFromLine className="w-3 h-3" />
                        </button>
                        <button
                          type="button"
                          title="Mover camada para baixo"
                          onClick={async (e) => {
                            e.stopPropagation()
                            const res = await engineBridge.sendRequest('paint.moveLayer', { layerId: layer.id, delta: 1 })
                            setPaintState(res)
                          }}
                          className="p-1 rounded hover:bg-white/[0.08] text-[#98A2B3] hover:text-white"
                        >
                          <ArrowDownToLine className="w-3 h-3" />
                        </button>
                        <button
                          type="button"
                          title="Visualizar máscara isolada na viewport"
                          onClick={async (e) => {
                            e.stopPropagation()
                            const idx = (paintState?.layers ?? []).findIndex((x: any) => x.id === layer.id)
                            const slotIndex = Math.max(0, Math.min(4, idx - 1))
                            const res = await engineBridge.sendRequest('paint.setDebugMask', { slotIndex })
                            setPaintState(res)
                          }}
                          className="p-1 rounded hover:bg-[#3B82F6]/30 text-[#98A2B3] hover:text-[#93C5FD]"
                        >
                          <Sparkles className="w-3 h-3" />
                        </button>
                        <button
                          type="button"
                          title="Remover camada"
                          onClick={async (e) => {
                            e.stopPropagation()
                            const res = await engineBridge.sendRequest('paint.removeLayer', { layerId: layer.id })
                            setPaintState(res)
                          }}
                          className="p-1 rounded hover:bg-[#7F1D1D]/50 text-[#98A2B3] hover:text-[#FCA5A5]"
                        >
                          <Trash2 className="w-3.5 h-3.5" />
                        </button>
                      </div>
                    )}
                  </div>
                )
              })}
            </div>

            {(() => {
              const activeLayer = (paintState?.layers ?? []).find((l: any) => l.id === (paintState?.settings?.activeLayerId ?? 'default'))
              if (!activeLayer || activeLayer.id === 'default') return null
              const updateLayerField = async (patch: Record<string, unknown>) => {
                const res = await engineBridge.sendRequest('paint.updateLayer', { layerId: activeLayer.id, ...patch })
                setPaintState(res)
              }
              return (
                <div className="mt-2 pt-2 border-t border-white/[0.08] space-y-2">
                  <div className="flex items-center justify-between">
                    <span className="text-[10.5px] font-semibold text-[#E2E8F0]">Camada: {activeLayer.name}</span>
                    <div className="flex items-center gap-1">
                      <button
                        type="button"
                        onClick={async () => {
                          const res = await engineBridge.sendRequest('paint.setDebugMask', { slotIndex: -1 })
                          setPaintState(res)
                        }}
                        className="px-1.5 py-0.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[9.5px] text-[#CBD5E1] hover:text-white cursor-pointer"
                      >
                        Lit
                      </button>
                      <button
                        type="button"
                        onClick={async () => {
                          const res = await engineBridge.sendRequest('paint.resetLayerDefaults', {})
                          setPaintState(res)
                        }}
                        className="px-1.5 py-0.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[9.5px] text-[#93C5FD] hover:text-white cursor-pointer"
                      >
                        Restaurar
                      </button>
                    </div>
                  </div>
                  <div className="grid grid-cols-2 gap-1.5 text-[10px]">
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Escala Física ({Number(activeLayer.physicalScaleMeters ?? 4).toFixed(1)}m)</span>
                      <input type="range" min={0.5} max={24} step={0.5} value={activeLayer.physicalScaleMeters ?? 4}
                        onChange={(e) => updateLayerField({ physicalScaleMeters: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Normais ({Number(activeLayer.normalStrength ?? 1).toFixed(2)})</span>
                      <input type="range" min={0} max={2.5} step={0.05} value={activeLayer.normalStrength ?? 1}
                        onChange={(e) => updateLayerField({ normalStrength: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Height Blend ({Number(activeLayer.heightInfluence ?? 0.65).toFixed(2)})</span>
                      <input type="range" min={0} max={1.5} step={0.05} value={activeLayer.heightInfluence ?? 0.65}
                        onChange={(e) => updateLayerField({ heightInfluence: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Roughness ({Number(activeLayer.roughnessScale ?? 1).toFixed(2)})</span>
                      <input type="range" min={0.4} max={1.6} step={0.02} value={activeLayer.roughnessScale ?? 1}
                        onChange={(e) => updateLayerField({ roughnessScale: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Inclinação Mín ({Number(activeLayer.slopeMinDegrees ?? 0).toFixed(0)}°)</span>
                      <input type="range" min={0} max={85} step={1} value={activeLayer.slopeMinDegrees ?? 0}
                        onChange={(e) => updateLayerField({ slopeMinDegrees: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Inclinação Máx ({Number(activeLayer.slopeMaxDegrees ?? 90).toFixed(0)}°)</span>
                      <input type="range" min={5} max={90} step={1} value={activeLayer.slopeMaxDegrees ?? 90}
                        onChange={(e) => updateLayerField({ slopeMaxDegrees: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Altitude Mín ({Number(activeLayer.altitudeMinMeters ?? -250).toFixed(0)}m)</span>
                      <input type="range" min={-300} max={400} step={5} value={activeLayer.altitudeMinMeters ?? -250}
                        onChange={(e) => updateLayerField({ altitudeMinMeters: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                    <label className="space-y-0.5">
                      <span className="text-[#98A2B3]">Curvatura ({Number(activeLayer.curvatureInfluence ?? 0).toFixed(2)})</span>
                      <input type="range" min={-1} max={1} step={0.05} value={activeLayer.curvatureInfluence ?? 0}
                        onChange={(e) => updateLayerField({ curvatureInfluence: parseFloat(e.target.value) })} className="w-full" />
                    </label>
                  </div>
                  <div className="flex flex-wrap gap-2 text-[10px] text-[#CBD5E1] pt-0.5">
                    <label className="flex items-center gap-1 cursor-pointer">
                      <input type="checkbox" checked={Boolean(activeLayer.autoDistribution)}
                        onChange={(e) => updateLayerField({ autoDistribution: e.target.checked })} />
                      Dist. Automática
                    </label>
                    <label className="flex items-center gap-1 cursor-pointer">
                      <input type="checkbox" checked={Boolean(activeLayer.antiTilingEnabled ?? true)}
                        onChange={(e) => updateLayerField({ antiTilingEnabled: e.target.checked })} />
                      Anti-Tiling
                    </label>
                    <label className="flex items-center gap-1 cursor-pointer">
                      <input type="checkbox" checked={Boolean(activeLayer.triplanarEnabled ?? true)}
                        onChange={(e) => updateLayerField({ triplanarEnabled: e.target.checked })} />
                      Triplanar
                    </label>
                  </div>
                </div>
              )
            })()}

            <div className="grid grid-cols-3 gap-1.5 pt-1">
              <button
                type="button"
                onClick={async () => {
                  if(!confirm('Preencher todo o terreno com a camada ativa?'))return
                  const res = await engineBridge.sendRequest('paint.fillLayer', {})
                  setPaintState(res)
                }}
                className="h-7 rounded bg-[#1E293B] hover:bg-[#334155] border border-white/[0.1] text-[10.5px] text-white flex items-center justify-center gap-1 cursor-pointer"
              >
                <PaintBucket className="w-3 h-3" />
                Preencher
              </button>
              <button
                type="button"
                disabled={!paintState?.canUndo}
                onClick={async () => {
                  const res = await engineBridge.sendRequest('paint.undo', {})
                  setPaintState(res)
                }}
                className="h-7 rounded bg-[#0D0F13] hover:bg-[#1E222B] disabled:opacity-40 border border-white/[0.08] text-[10.5px] text-[#CBD5E1] flex items-center justify-center gap-1 cursor-pointer"
              >
                <Undo2 className="w-3 h-3" />
                Desfazer
              </button>
              <button
                type="button"
                disabled={!paintState?.canRedo}
                onClick={async () => {
                  const res = await engineBridge.sendRequest('paint.redo', {})
                  setPaintState(res)
                }}
                className="h-7 rounded bg-[#0D0F13] hover:bg-[#1E222B] disabled:opacity-40 border border-white/[0.08] text-[10.5px] text-[#CBD5E1] flex items-center justify-center gap-1 cursor-pointer"
              >
                <Redo2 className="w-3 h-3" />
                Refazer
              </button>
            </div>
          </CollapsibleCard>

          <CollapsibleCard title="Ferramenta e Pincel de Pintura" defaultOpen={true}>
            <div className="grid grid-cols-3 gap-1">
              {(
                [
                  ['Paint', 'Pintar'],
                  ['Erase', 'Apagar'],
                  ['Smooth', 'Suavizar'],
                  ['SlopeMask', 'Declive'],
                  ['AltitudeMask', 'Altitude'],
                  ['Procedural', 'Procedural'],
                ] as const
              ).map(([tId, tLabel]) => {
                const active = (paintState?.tool ?? 'Paint') === tId
                return (
                  <button
                    key={tId}
                    type="button"
                    onClick={async () => {
                      const res = await engineBridge.sendRequest('paint.setTool', { tool: tId })
                      setPaintState(res)
                    }}
                    className={`h-7 rounded text-[10.5px] font-medium border cursor-pointer ${
                      active
                        ? 'bg-[#3B82F6] border-[#60A5FA] text-white'
                        : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1] hover:bg-[#1E222B]'
                    }`}
                  >
                    {tLabel}
                  </button>
                )
              })}
            </div>

            <div className="space-y-2 pt-1 text-[10.5px]">
              <div>
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Raio do Pincel</span>
                  <span className="tabular-nums">{(paintState?.brush?.radiusMeters ?? brush?.radiusMeters ?? 40).toFixed(1)} m</span>
                </div>
                <input
                  type="range"
                  min={1}
                  max={250}
                  step={1}
                  value={paintState?.brush?.radiusMeters ?? brush?.radiusMeters ?? 40}
                  onChange={async (e) => {
                    const res = await engineBridge.sendRequest('paint.updateBrush', { radiusMeters: Number(e.target.value) })
                    setPaintState(res)
                  }}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div>
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Força</span>
                  <span className="tabular-nums">{Math.round((paintState?.brush?.strength ?? brush?.strength ?? 0.3) * 100)}%</span>
                </div>
                <input
                  type="range"
                  min={5}
                  max={100}
                  step={1}
                  value={Math.round((paintState?.brush?.strength ?? brush?.strength ?? 0.3) * 100)}
                  onChange={async (e) => {
                    const res = await engineBridge.sendRequest('paint.updateBrush', { strength: Number(e.target.value) / 100 })
                    setPaintState(res)
                  }}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div>
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Opacidade</span>
                  <span className="tabular-nums">{Math.round((paintState?.settings?.opacity ?? 1) * 100)}%</span>
                </div>
                <input
                  type="range"
                  min={5}
                  max={100}
                  step={1}
                  value={Math.round((paintState?.settings?.opacity ?? 1) * 100)}
                  onChange={async (e) => {
                    const res = await engineBridge.sendRequest('paint.updateBrush', { opacity: Number(e.target.value) / 100 })
                    setPaintState(res)
                  }}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div>
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Suavidade (Falloff)</span>
                  <span className="tabular-nums">{Math.round((paintState?.brush?.falloff ?? brush?.falloff ?? 0.85) * 100)}%</span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={100}
                  step={1}
                  value={Math.round((paintState?.brush?.falloff ?? brush?.falloff ?? 0.85) * 100)}
                  onChange={async (e) => {
                    const res = await engineBridge.sendRequest('paint.updateBrush', { falloff: Number(e.target.value) / 100 })
                    setPaintState(res)
                  }}
                  className="w-full accent-[#3B82F6]"
                />
              </div>
            </div>

            <div className="text-[10px] text-[#98A2B3] bg-[#0D0F13] border border-white/[0.06] rounded px-2 py-1.5">
              <strong>Atalhos:</strong> Esq.: Pintar • Esq.+Dir.: Apagar • Shift+Esq.: Suavizar
            </div>
          </CollapsibleCard>

          <CollapsibleCard title="Qualidade, Presets e Diagnóstico GPU" defaultOpen={true}>
            <div className="grid grid-cols-2 gap-1.5">
              {(['Cinematic', 'Ultra', 'High', 'GTX 1650 Optimized', 'Custom'] as const).map((preset) => {
                const active = (paintState?.tuning?.qualityPreset ?? 'GTX 1650 Optimized') === preset ||
                  (preset === 'GTX 1650 Optimized' && paintState?.tuning?.qualityPreset === 'GTX 1650 Otimizado') ||
                  (preset === 'High' && paintState?.tuning?.qualityPreset === 'Alto')
                return (
                  <button
                    key={preset}
                    type="button"
                    title={`Aplicar preset gráfico ${preset}`}
                    onClick={async () => {
                      const res = await engineBridge.sendRequest('material.applyQualityPreset', { preset })
                      setPaintState(res)
                    }}
                    className={`h-7 px-1.5 rounded text-[10px] font-medium border cursor-pointer truncate ${
                      active
                        ? 'bg-[#3B82F6]/25 border-[#3B82F6] text-white'
                        : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1] hover:bg-[#1E222B]'
                    }`}
                  >
                    {preset}
                  </button>
                )
              })}
              <button
                type="button"
                title="Restaurar configurações recomendadas"
                onClick={async () => {
                  const res = await engineBridge.sendRequest('material.resetDefaults', {})
                  setPaintState(res)
                }}
                className="h-7 px-1.5 rounded text-[10px] font-medium border bg-[#0D0F13] border-white/[0.08] text-[#FCA5A5] hover:bg-[#7F1D1D]/30 cursor-pointer flex items-center justify-center gap-1"
              >
                <RotateCcw className="w-3 h-3" />
                Restaurar
              </button>
            </div>

            <div className="space-y-2 pt-1.5 text-[10.5px]">
              <div title="Ajusta o viés de seleção de mipmaps (-1 mais nítido, +1 mais suave). Padrão: 0.">
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Mip Bias (Nitidez Mipmap)</span>
                  <span className="tabular-nums">{Number(paintState?.tuning?.mipBias ?? 0).toFixed(2)}</span>
                </div>
                <input
                  type="range"
                  min={-1}
                  max={1}
                  step={0.05}
                  value={Number(paintState?.tuning?.mipBias ?? 0)}
                  onChange={(e) => void updateTuning({ mipBias: Number(e.target.value) })}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div title="Desloca a troca de LOD 0..4 (Micro/Near/Med/Macro) por distância (-2 mais detalhe distante, +2 mais leve).">
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Material LOD Bias</span>
                  <span className="tabular-nums">{Number(paintState?.tuning?.materialLodBias ?? 0).toFixed(2)}</span>
                </div>
                <input
                  type="range"
                  min={-2}
                  max={2}
                  step={0.1}
                  value={Number(paintState?.tuning?.materialLodBias ?? 0)}
                  onChange={(e) => void updateTuning({ materialLodBias: Number(e.target.value) })}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div title="Distância máxima de atenuação para o Meso Normal Map (baseado em mesoFootprintLod).">
                <div className="flex justify-between text-[#CBD5E1]">
                  <span>Distância Máx. Meso Normal (m)</span>
                  <span className="tabular-nums">{Number(paintState?.tuning?.mesoNormalMaxDistanceMeters ?? 160).toFixed(0)} m</span>
                </div>
                <input
                  type="range"
                  min={25}
                  max={500}
                  step={5}
                  value={Number(paintState?.tuning?.mesoNormalMaxDistanceMeters ?? 160)}
                  onChange={(e) => void updateTuning({ mesoNormalMaxDistanceMeters: Number(e.target.value) })}
                  className="w-full accent-[#3B82F6]"
                />
              </div>

              <div title="Filtragem anisotrópica em hardware D3D12 para ângulos rasantes.">
                <div className="flex justify-between text-[#CBD5E1] mb-1">
                  <span>Filtragem Anisotrópica</span>
                  <span className="tabular-nums">{paintState?.tuning?.anisotropicLevel ?? 8}×</span>
                </div>
                <div className="grid grid-cols-4 gap-1">
                  {[2, 4, 8, 16].map((lvl) => (
                    <button
                      key={lvl}
                      type="button"
                      onClick={() => void updateTuning({ anisotropicLevel: lvl })}
                      className={`h-6 rounded text-[10px] border cursor-pointer ${
                        (paintState?.tuning?.anisotropicLevel ?? 8) === lvl
                          ? 'bg-[#3B82F6] border-[#60A5FA] text-white font-semibold'
                          : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1]'
                      }`}
                    >
                      {lvl}×
                    </button>
                  ))}
                </div>
              </div>
            </div>

            <div className="flex items-center gap-1.5 pt-1">
              <input
                type="text"
                placeholder="Salvar preset personalizado..."
                value={customMatPresetName}
                onChange={(e) => setCustomMatPresetName(e.target.value)}
                className="flex-1 h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[10.5px] text-white"
              />
              <button
                type="button"
                onClick={async () => {
                  if (!customMatPresetName.trim()) return
                  const res = await engineBridge.sendRequest('material.saveCustomPreset', { name: customMatPresetName.trim() })
                  setPaintState(res)
                  setCustomMatPresetName('')
                }}
                className="h-7 px-2 rounded bg-[#1E293B] hover:bg-[#334155] border border-white/[0.1] text-[10px] text-white cursor-pointer"
              >
                Salvar
              </button>
            </div>

            {(paintState?.customPresets?.length ?? 0) > 0 && (
              <div className="flex flex-wrap gap-1 pt-1">
                {paintState.customPresets.map((cp: string) => (
                  <button
                    key={cp}
                    type="button"
                    onClick={async () => {
                      const res = await engineBridge.sendRequest('material.applyCustomPreset', { name: cp })
                      setPaintState(res)
                    }}
                    className="px-2 py-0.5 rounded bg-[#0D0F13] border border-[#3B82F6]/40 text-[10px] text-[#93C5FD] cursor-pointer"
                  >
                    {cp}
                  </button>
                ))}
              </div>
            )}

            {paintState?.diagnostics && (
              <div className="rounded bg-[#0D0F13] border border-white/[0.06] p-2 text-[10px] text-[#98A2B3] space-y-0.5 tabular-nums">
                <div className="text-[#CBD5E1] font-medium">Diagnóstico Real GPU (DX12)</div>
                <div>Albedo: {paintState.diagnostics.albedoWidth}×{paintState.diagnostics.albedoHeight} · {paintState.diagnostics.albedoMipLevels} mips (sRGB)</div>
                <div>Mip Bias (LOD Mipmap): {Number(paintState?.tuning?.mipBias ?? 0).toFixed(2)}</div>
                <div>Normal: {paintState.diagnostics.normalWidth}×{paintState.diagnostics.normalHeight} · {paintState.diagnostics.normalMipLevels} mips (BC5_UNorm + RNM)</div>
                <div>Rough/AO/H: {paintState.diagnostics.packedWidth}×{paintState.diagnostics.packedHeight} · {paintState.diagnostics.packedMipLevels} mips (Toksvig)</div>
                <div>Weight Map: {paintState.diagnostics.weightMapSize}×{paintState.diagnostics.weightMapSize} · VRAM: {(paintState.diagnostics.estimatedVramBytes / (1024 * 1024)).toFixed(1)} MB</div>
              </div>
            )}
          </CollapsibleCard>

          <div className="rounded border border-[#3B82F6]/35 bg-[#111820] px-2.5 py-2">
            <label className="flex items-center justify-between gap-2 text-[11px] text-[#E2E8F0] cursor-pointer">
              <span>
                <span className="block font-semibold">Material Original</span>
                <span className="block text-[9.5px] text-[#98A2B3]">Usa os mapas sem síntese, variação de cor ou anti-tiling.</span>
              </span>
              <input
                type="checkbox"
                checked={Boolean(paintState?.materialOriginalMode)}
                onChange={async (e) => {
                  const res = await engineBridge.sendRequest('material.setOriginalMode', { enabled: e.target.checked })
                  setPaintState(res)
                }}
              />
            </label>
          </div>

          <CollapsibleCard title="Aparência PBR" defaultOpen={false}>
            <div className="space-y-2 text-[10.5px]">
              {(
                [
                  ['baseColorStrength', 'Intensidade Albedo', 0.2, 2.0, 0.02, 'Multiplica a luminosidade do Base Color'],
                  ['saturation', 'Saturação', 0.0, 2.0, 0.02, 'Saturação de cor da terra'],
                  ['contrast', 'Contraste', 0.5, 2.0, 0.02, 'Contraste tonal preservando detalhes'],
                  ['roughness', 'Multiplicador de Roughness', 0.4, 1.5, 0.01, 'Escala final da rugosidade física'],
                  ['roughnessMin', 'Roughness Mínimo (Remap)', 0.1, 0.95, 0.01, 'Limite mínimo de rugosidade para solo seco'],
                  ['roughnessMax', 'Roughness Máximo (Remap)', 0.2, 1.0, 0.01, 'Limite máximo de rugosidade preservando variações'],
                  ['specularStrength', 'Força Especular (Dielétrico)', 0.0, 1.0, 0.02, 'Ajusta o F0 dielétrico para eliminar brilho molhado'],
                  ['normalVarianceStrength', 'Variância Normal (Specular AA)', 0.0, 1.5, 0.05, 'Suaviza reflexos especulares à distância sem apagar detalhes'],
                  ['normalStrength', 'Força da Normal', 0.0, 2.5, 0.05, 'Intensidade do Normal Map principal'],
                  ['aoStrength', 'Força de AO', 0.0, 1.5, 0.05, 'Oclusão ambiente do material'],
                ] as const
              ).map(([key, label, min, max, step, tip]) => (
                <div key={key} title={tip}>
                  <div className="flex justify-between text-[#CBD5E1]">
                    <span>{label}</span>
                    <span className="tabular-nums">{Number(paintState?.tuning?.[key] ?? 1).toFixed(2)}</span>
                  </div>
                  <input
                    type="range"
                    min={min}
                    max={max}
                    step={step}
                    value={Number(paintState?.tuning?.[key] ?? 1)}
                    onChange={(e) => void updateTuning({ [key]: Number(e.target.value) })}
                    className="w-full accent-[#3B82F6]"
                  />
                </div>
              ))}
            </div>
          </CollapsibleCard>

          <CollapsibleCard title="Escalas e Distâncias (Multi-Scale)" defaultOpen={false}>
            <div className="space-y-2 text-[10.5px]">
              {(
                [
                  ['microScaleMeters', 'Escala Micro (m)', 0.1, 1.5, 0.05, 'Grãos e micro-relevo próximos (0,15-0,5m)'],
                  ['physicalSizeMeters', 'Escala da 1ª camada (m)', 0.5, 12.0, 0.25, 'Escala física principal em metros'],
                  ['mediumScaleMeters', 'Escala Média (m)', 4.0, 40.0, 0.5, 'Estrutura do solo em média distância (8-25m)'],
                  ['macroScaleMeters', 'Escala Macro (m)', 15.0, 150.0, 1.0, 'Variações de grande escala até o horizonte'],
                  ['microMaxDistanceMeters', 'Alcance Micro (m)', 2.0, 30.0, 0.5, 'Distância onde microdetalhes somem suavemente'],
                  ['nearFadeEndMeters', 'Transição Near->Med (m)', 15.0, 120.0, 1.0, 'Distância de mistura suave para escala média'],
                  ['mediumFadeEndMeters', 'Transição Med->Macro (m)', 80.0, 500.0, 5.0, 'Distância de transição para variação macro'],
                ] as const
              ).map(([key, label, min, max, step, tip]) => (
                <div key={key} title={tip}>
                  <div className="flex justify-between text-[#CBD5E1]">
                    <span>{label}</span>
                    <span className="tabular-nums">{Number(paintState?.tuning?.[key] ?? 10).toFixed(1)}</span>
                  </div>
                  <input
                    type="range"
                    min={min}
                    max={max}
                    step={step}
                    value={Number(paintState?.tuning?.[key] ?? 10)}
                    onChange={(e) => void updateTuning({ [key]: Number(e.target.value) })}
                    className="w-full accent-[#3B82F6]"
                  />
                </div>
              ))}
            </div>
          </CollapsibleCard>

          <CollapsibleCard title="Anti-Tiling & Triplanar" defaultOpen={false}>
            <div className="grid grid-cols-2 gap-1.5 mb-2">
              {(['Desligado', 'Leve', 'Equilibrado', 'Máximo'] as const).map((preset) => {
                const active = (paintState?.tuning?.antiTilingPreset ?? 'Equilibrado') === preset
                return (
                  <button
                    key={preset}
                    type="button"
                    onClick={async () => {
                      const res = await engineBridge.sendRequest('material.applyAntiTilingPreset', { preset })
                      setPaintState(res)
                    }}
                    className={`h-7 rounded text-[10.5px] font-medium border cursor-pointer ${
                      active
                        ? 'bg-[#3B82F6]/20 border-[#3B82F6] text-white'
                        : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1] hover:bg-[#1E222B]'
                    }`}
                  >
                    {preset}
                  </button>
                )
              })}
            </div>

            <div className="space-y-2 text-[10.5px]">
              <label className="flex items-center justify-between text-[#CBD5E1] cursor-pointer">
                <span>Ativar Anti-Tiling (Hex Estocástico)</span>
                <input
                  type="checkbox"
                  checked={Boolean(paintState?.tuning?.antiTilingEnabled ?? true)}
                  onChange={(e) => void updateTuning({ antiTilingEnabled: e.target.checked })}
                />
              </label>
              <div title="Qualidade de amostragem estocástica (0=Desligado, 1=Rápido 2-tap, 2=Equilibrado 3-tap, 3=Alto Contraste)">
                <div className="flex justify-between text-[#CBD5E1] mb-1">
                  <span>Qualidade Anti-Tiling</span>
                  <span className="tabular-nums">{['Off', 'Rápido', 'Equilibrado', 'Alto'][Number(paintState?.tuning?.antiTilingQuality ?? 2)] ?? 'Equilibrado'}</span>
                </div>
                <div className="grid grid-cols-4 gap-1">
                  {[
                    [0, 'Off'],
                    [1, 'Rápido'],
                    [2, 'Equil.'],
                    [3, 'Alto']
                  ].map(([q, lbl]) => (
                    <button
                      key={q}
                      type="button"
                      onClick={() => void updateTuning({ antiTilingQuality: Number(q), antiTilingEnabled: Number(q) > 0 })}
                      className={`h-6 rounded text-[9.5px] border cursor-pointer ${
                        Number(paintState?.tuning?.antiTilingQuality ?? 2) === Number(q)
                          ? 'bg-[#3B82F6] border-[#60A5FA] text-white font-semibold'
                          : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1]'
                      }`}
                    >
                      {lbl}
                    </button>
                  ))}
                </div>
              </div>
              <label className="flex items-center justify-between text-[#CBD5E1] cursor-pointer">
                <span>Rotação Aleatória (Hex Tiles)</span>
                <input
                  type="checkbox"
                  checked={Boolean(paintState?.tuning?.randomRotation ?? true)}
                  onChange={(e) => void updateTuning({ randomRotation: e.target.checked })}
                />
              </label>
              <label className="flex items-center justify-between text-[#CBD5E1] cursor-pointer">
                <span>Triplanar Seletivo (Encostas)</span>
                <input
                  type="checkbox"
                  checked={Boolean(paintState?.tuning?.triplanarEnabled ?? true)}
                  onChange={(e) => void updateTuning({ triplanarEnabled: e.target.checked })}
                />
              </label>
              {(
                [
                  ['stochasticBlend', 'Força Estocástica (Hex)', 0.0, 1.0, 0.05, 'Amostragem triangular com derivadas rotacionadas'],
                  ['contrastPreservation', 'Preservação de Contraste (Hex)', 0.0, 1.0, 0.05, 'Evita desfoque ao misturar células estocásticas'],
                  ['multiLayerStrength', 'Camadas PBR Adicionais', 0.0, 1.2, 0.05, 'Combina solo principal, cascalho, sedimentos e rocha'],
                  ['heightBlendStrength', 'Height Blend (Camadas)', 0.0, 1.2, 0.05, 'Transição física por altura entre camadas naturais'],
                  ['slopeDistributionStrength', 'Distribuição por Inclinação', 0.0, 1.2, 0.05, 'Exposição de rocha/cascalho em encostas'],
                  ['altitudeDistributionStrength', 'Distribuição por Altitude', 0.0, 1.2, 0.05, 'Transição de sedimentos e afloramentos por altitude'],
                  ['mediumDetailStrength', 'Força de Detalhe Médio', 0.0, 1.2, 0.05, 'Nitidez e contraste na faixa de 5 a 50 metros'],
                  ['mesoAlbedoAmplitude', 'Amplitude Banda Meso', 0.0, 0.35, 0.01, 'Amplitude paramétrica neutra da banda meso (3–35m)'],
                  ['regionalAlbedoAmplitude', 'Amplitude Banda Regional', 0.0, 0.35, 0.01, 'Amplitude paramétrica neutra da banda regional (35–400m)'],
                  ['distanceContrastPreservation', 'Preservação Contraste Distância', 0.0, 1.2, 0.05, 'Preserva contraste na transição Near -> Medium -> Macro'],
                  ['macroMaterialStrength', 'Força do Macro Material', 0.0, 1.2, 0.05, 'Variações hierárquicas de 3-15m, 15-60m e 60-250m'],
                  ['macroColorContrast', 'Contraste Cor Macro', 0.5, 2.0, 0.05, 'Amplitude tonal da variação em longa distância'],
                  ['macroNormalStrength', 'Macro Normal Mapping', 0.0, 1.5, 0.05, 'Relevo procedural de baixa frequência via RNM'],
                  ['sedimentVariation', 'Variação de Sedimentos', 0.0, 1.2, 0.05, 'Acúmulo natural em áreas planas e vales'],
                  ['erosionVariation', 'Variação de Erosão/Drenagem', 0.0, 1.2, 0.05, 'Padrões naturais de drenagem e desgaste em encostas'],
                  ['macroVariationStrength', 'Variação Macro Base', 0.0, 1.0, 0.02, 'Modulação tonal e de roughness em longa distância'],
                  ['domainWarpStrength', 'Domain Warping', 0.0, 1.0, 0.05, 'Distorção orgânica do ruído macro'],
                  ['slopeVariationStrength', 'Variação por Declive', 0.0, 1.0, 0.05, 'Diferencia solo em encostas íngremes'],
                ] as const
              ).map(([key, label, min, max, step, tip]) => (
                <div key={key} title={tip}>
                  <div className="flex justify-between text-[#CBD5E1]">
                    <span>{label}</span>
                    <span className="tabular-nums">{Number(paintState?.tuning?.[key] ?? 0.5).toFixed(2)}</span>
                  </div>
                  <input
                    type="range"
                    min={min}
                    max={max}
                    step={step}
                    value={Number(paintState?.tuning?.[key] ?? 0.5)}
                    onChange={(e) => void updateTuning({ [key]: Number(e.target.value) })}
                    className="w-full accent-[#3B82F6]"
                  />
                </div>
              ))}
            </div>
          </CollapsibleCard>

          <CollapsibleCard title="Relevo (Detail Normal & POM)" defaultOpen={false}>
            <div className="space-y-2 text-[10.5px]">
              <div title="Qualidade do Parallax Occlusion Mapping (0=Off, 1=Baixo 12, 2=Médio 24, 3=Alto 64)">
                <div className="flex justify-between text-[#CBD5E1] mb-1">
                  <span>Qualidade POM</span>
                  <span className="tabular-nums">{['Off', 'Baixo', 'Médio', 'Alto'][Number(paintState?.tuning?.pomQuality ?? 2)] ?? 'Médio'}</span>
                </div>
                <div className="grid grid-cols-4 gap-1">
                  {[
                    [0, 'Off'],
                    [1, 'Baixo'],
                    [2, 'Médio'],
                    [3, 'Alto']
                  ].map(([q, lbl]) => (
                    <button
                      key={q}
                      type="button"
                      onClick={() => void updateTuning({ pomQuality: Number(q) })}
                      className={`h-6 rounded text-[9.5px] border cursor-pointer ${
                        Number(paintState?.tuning?.pomQuality ?? 2) === Number(q)
                          ? 'bg-[#3B82F6] border-[#60A5FA] text-white font-semibold'
                          : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1]'
                      }`}
                    >
                      {lbl}
                    </button>
                  ))}
                </div>
              </div>
              <label className="flex items-center justify-between text-[#CBD5E1] cursor-pointer">
                <span>Auto-Sombra POM (Self-Shadow)</span>
                <input
                  type="checkbox"
                  checked={Boolean(paintState?.tuning?.pomSelfShadow ?? true)}
                  onChange={(e) => void updateTuning({ pomSelfShadow: e.target.checked })}
                />
              </label>
              {(
                [
                  ['detailNormalStrength', 'Detail Normal (RNM)', 0.0, 1.5, 0.05, 'Micro-normais reorientadas perto da câmera'],
                  ['heightStrength', 'Contraste Height Blend', 0.0, 1.5, 0.05, 'Transição física nas bordas da pintura'],
                  ['parallaxStrength', 'Profundidade POM', 0.0, 0.08, 0.002, 'Altura do Parallax Occlusion Mapping'],
                  ['pomSamples', 'Amostras POM (8..64)', 0, 64, 2, 'Passos de raymarching adaptativo'],
                  ['pomMaxDistanceMeters', 'Distância Máx. POM (m)', 4, 80, 2, 'Alcance de fade do POM'],
                ] as const
              ).map(([key, label, min, max, step, tip]) => (
                <div key={key} title={tip}>
                  <div className="flex justify-between text-[#CBD5E1]">
                    <span>{label}</span>
                    <span className="tabular-nums">{Number(paintState?.tuning?.[key] ?? 0)}</span>
                  </div>
                  <input
                    type="range"
                    min={min}
                    max={max}
                    step={step}
                    value={Number(paintState?.tuning?.[key] ?? 0)}
                    onChange={(e) => void updateTuning({ [key]: Number(e.target.value) })}
                    className="w-full accent-[#3B82F6]"
                  />
                </div>
              ))}
            </div>
          </CollapsibleCard>
        </div>
      )}

      {/* Pincel (quando em modo Esculpir) */}
      {brush && mode === 'sculpt' && (
        <>
          <CollapsibleCard title="Presets de Escultura" defaultOpen={true}>
            <div className="grid grid-cols-2 gap-1.5">
              {(landscape?.presets ?? []).map((p) => {
                const active = (brush.activePresetId || '').toLowerCase() === p.id.toLowerCase()
                return (
                  <button
                    key={p.id}
                    type="button"
                    onClick={() => applyLandscapePreset(p.id)}
                    className={`px-2 py-1.5 rounded text-left text-[10.5px] border cursor-pointer transition-colors ${
                      active
                        ? 'bg-[#3B82F6]/20 border-[#3B82F6] text-white'
                        : 'bg-[#0D0F13] border-white/[0.08] text-[#CBD5E1] hover:bg-[#1E222B]'
                    }`}
                  >
                    <div className="font-medium truncate">{p.name}</div>
                    <div className="text-[9.5px] text-[#98A2B3] tabular-nums">
                      R: {p.radiusMeters}m • {Math.round(p.strength * 100)}% • Q: {Math.round(p.falloff * 100)}%
                    </div>
                  </button>
                )
              })}
            </div>
            <div className="flex items-center gap-1.5 pt-1">
              <input
                type="text"
                placeholder="Nome do novo preset..."
                value={customPresetName}
                onChange={(e) => setCustomPresetName(e.target.value)}
                className="flex-1 h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] focus:outline-none focus:border-[#3B82F6]"
              />
              <button
                type="button"
                onClick={() => {
                  const n = customPresetName.trim() || `Preset ${(landscape?.presets?.length ?? 0) + 1}`
                  saveLandscapePreset(n)
                  setCustomPresetName('')
                }}
                className="h-7 px-2.5 rounded bg-[#1E293B] hover:bg-[#3B82F6] border border-white/[0.1] text-[11px] text-white cursor-pointer"
              >
                Salvar
              </button>
            </div>
            {landscape?.resolutionWarning && (
              <div className="px-2 py-1.5 rounded bg-[#78350F]/45 border border-[#F59E0B]/40 text-[10.5px] text-[#FDE68A] leading-snug">
                {landscape.resolutionWarning}
              </div>
            )}
          </CollapsibleCard>

          <CollapsibleCard title="Pincel de Escultura" defaultOpen={true} badge={`${brush.radiusMeters.toFixed(0)} m`}>
            <BrushShapePreview shape={brush.shape} radiusMeters={brush.radiusMeters} />

            <div className="grid grid-cols-2 gap-2">
              <div>
                <label className="block text-[10.5px] text-[#98A2B3] mb-1">Formato</label>
                <select
                  value={brush.shape}
                  onChange={(e) => updateBrush({ shape: e.target.value as TerrainBrushShape })}
                  className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2]"
                >
                  <option value="circle">Circular</option>
                  <option value="square">Quadrado</option>
                  <option value="ellipse">Elipse</option>
                  <option value="alphaBrush">Máscara Alpha PNG</option>
                  <option value="patternBrush">Padrão</option>
                </select>
              </div>
              <div>
                <label className="block text-[10.5px] text-[#98A2B3] mb-1">Perfil de Queda</label>
                <select
                  value={brush.falloffProfile}
                  onChange={(e) => updateBrush({ falloffProfile: e.target.value as TerrainBrushFalloffProfile })}
                  className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2]"
                >
                  <option value="smooth">Smooth (Quíntico)</option>
                  <option value="gaussian">Gaussian (Colina)</option>
                  <option value="broadHill">Broad Hill (Ampla)</option>
                  <option value="mountain">Mountain (Montanha)</option>
                  <option value="plateau">Plateau (Platô Suave)</option>
                  <option value="linear">Linear</option>
                  <option value="hard">Hard (Borda Rígida)</option>
                  <option value="spherical">Esférico</option>
                  <option value="tip">Ponta Aguda</option>
                  <option value="customCurve">Curva Personalizada</option>
                </select>
              </div>
            </div>

            <FalloffCurvePreview profile={brush.falloffProfile} falloff={brush.falloff} />

            <div className="flex items-center justify-between gap-2">
              <button
                type="button"
                onClick={() => importLandscapeAlphaMask()}
                className="flex-1 h-7 px-2 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.1] text-[11px] flex items-center justify-center gap-1.5 cursor-pointer"
              >
                <FolderInput className="w-3.5 h-3.5 text-[#93C5FD]" />
                <span>Máscara PNG ({brush.activeAlphaMaskName})</span>
              </button>
              <label className="flex items-center gap-1 text-[10.5px] text-[#CBD5E1] cursor-pointer">
                <input
                  type="checkbox"
                  checked={brush.invertMask}
                  onChange={(e) => updateBrush({ invertMask: e.target.checked })}
                  className="accent-[#3B82F6]"
                />
                <span>Inverter</span>
              </label>
            </div>

            <BrushSlider label="Raio do Pincel" value={brush.radiusMeters} min={1} max={300} step={0.5} unit="m" onChange={(radiusMeters) => updateBrush({ radiusMeters })} />
            <BrushSlider label="Intensidade" value={brush.strength} min={0.02} max={1.5} step={0.02} onChange={(strength) => updateBrush({ strength })} />
            <BrushSlider label="Velocidade Vertical" value={brush.raiseSpeedMps} min={1} max={120} step={1} unit="m/s" onChange={(raiseSpeedMps) => updateBrush({ raiseSpeedMps })} />
            <BrushSlider label="Queda (Falloff)" value={brush.falloff} min={0.02} max={1} step={0.02} onChange={(falloff) => updateBrush({ falloff })} />
            <BrushSlider label="Espaçamento do Traço" value={brush.spacing} min={0.05} max={1} step={0.02} onChange={(spacing) => updateBrush({ spacing })} />
            <BrushSlider label="Rotação do Pincel" value={brush.rotationDegrees} min={0} max={360} step={1} unit="°" onChange={(rotationDegrees) => updateBrush({ rotationDegrees })} />
            <div className="grid grid-cols-2 gap-2">
              <BrushSlider label="Escala X" value={brush.horizontalScale} min={0.2} max={3} step={0.05} onChange={(horizontalScale) => updateBrush({ horizontalScale })} />
              <BrushSlider label="Escala Z" value={brush.verticalScale} min={0.2} max={3} step={0.05} onChange={(verticalScale) => updateBrush({ verticalScale })} />
            </div>
          </CollapsibleCard>

          <CollapsibleCard
            title="Suavização Automática"
            defaultOpen={false}
            badge={brush.autoSmoothEnabled ? 'Ativa' : 'Inativa'}
          >
            <label className="flex items-center justify-between text-[11px] text-[#CBD5E1] cursor-pointer">
              <span>Suavizar bordas após elevar/rebaixar</span>
              <input
                type="checkbox"
                checked={brush.autoSmoothEnabled}
                onChange={(e) => updateBrush({ autoSmoothEnabled: e.target.checked })}
                className="accent-[#3B82F6]"
              />
            </label>
            <BrushSlider label="Intensidade da Suavização" value={brush.autoSmoothStrength} min={0.02} max={0.85} step={0.02} onChange={(autoSmoothStrength) => updateBrush({ autoSmoothStrength })} />
            <BrushSlider label="Raio de Suavização (×)" value={brush.autoSmoothRadiusScale} min={0.8} max={2.0} step={0.05} onChange={(autoSmoothRadiusScale) => updateBrush({ autoSmoothRadiusScale })} />
            <BrushSlider label="Preservação de Altura" value={brush.autoSmoothHeightPreservation} min={0} max={1} step={0.05} onChange={(autoSmoothHeightPreservation) => updateBrush({ autoSmoothHeightPreservation })} />
            <BrushSlider label="Preservação de Detalhes" value={brush.autoSmoothDetailPreservation} min={0} max={0.9} step={0.05} onChange={(autoSmoothDetailPreservation) => updateBrush({ autoSmoothDetailPreservation })} />
            <BrushSlider label="Iterações" value={brush.autoSmoothIterations} min={1} max={4} step={1} onChange={(autoSmoothIterations) => updateBrush({ autoSmoothIterations })} />
          </CollapsibleCard>

          <CollapsibleCard title="Diagnóstico de Raycast" defaultOpen={false} badge={brush.showRaycastDebug ? 'Ativo' : 'Off'}>
            <label className="flex items-center justify-between text-[11px] text-[#CBD5E1] cursor-pointer">
              <span>Exibir Raio e Ponto na Viewport</span>
              <input
                type="checkbox"
                checked={brush.showRaycastDebug}
                onChange={(e) => updateBrush({ showRaycastDebug: e.target.checked })}
                className="accent-[#3B82F6]"
              />
            </label>
            {landscape?.lastHit?.isValid && (
              <div className="p-2 rounded bg-[#0D0F13] border border-white/[0.06] text-[10px] text-[#98A2B3] space-y-0.5 tabular-nums">
                <div>Mouse Viewport: <strong className="text-[#E6EAF2]">{landscape.lastHit.mouseLocalX.toFixed(1)}, {landscape.lastHit.mouseLocalY.toFixed(1)} px</strong></div>
                <div>NDC: <strong className="text-[#E6EAF2]">({landscape.lastHit.ndcX.toFixed(4)}, {landscape.lastHit.ndcY.toFixed(4)})</strong></div>
                <div>Heightmap: <strong className="text-[#93C5FD]">({landscape.lastHit.gridX.toFixed(2)}, {landscape.lastHit.gridZ.toFixed(2)})</strong></div>
                <div>Chunk Atingido: <strong className="text-[#4ADE80]">({landscape.lastHit.chunkX}, {landscape.lastHit.chunkZ})</strong> • Dist: {landscape.lastHit.distance.toFixed(1)}m</div>
                <div>Erro Reprojeção: <strong className={landscape.lastHit.reprojectionErrorPx < 1 ? 'text-[#22C55E]' : 'text-[#FACC15]'}>{landscape.lastHit.reprojectionErrorPx.toFixed(3)} px</strong></div>
              </div>
            )}
          </CollapsibleCard>

          {/* Parâmetros Condicionais da Ferramenta Ativa */}
          <CollapsibleCard title={`Ferramenta: ${SCULPT_TOOLS.find((t) => t.id.toLowerCase() === activeTool)?.shortLabel ?? activeTool}`} defaultOpen={true}>
            {activeTool === 'sculpt' && (
              <div className="text-[11px] text-[#98A2B3] leading-relaxed">
                Botão <strong className="text-[#60A5FA]">Esquerdo</strong>: eleva suavemente. Pressione <strong className="text-[#F87171]">Esquerdo + Direito</strong> juntos para rebaixar imediatamente sem girar a câmera. <strong className="text-[#4ADE80]">Shift + Esquerdo</strong> suaviza.
              </div>
            )}

            {activeTool === 'lower' && (
              <div className="text-[11px] text-[#98A2B3] leading-relaxed">
                Botão Esquerdo escava depressões, vales e leitos abaixo do nível zero (até {terrain.minHeightMeters ?? -500} m).
              </div>
            )}

            {activeTool === 'smooth' && (
              <>
                <BrushSlider label="Iterações" value={brush.smoothIterations} min={1} max={5} step={1} onChange={(smoothIterations) => updateBrush({ smoothIterations })} />
                <div>
                  <label className="block text-[10.5px] text-[#98A2B3] mb-1">Kernel Espacial</label>
                  <select
                    value={brush.smoothKernelSize}
                    onChange={(e) => updateBrush({ smoothKernelSize: Number(e.target.value) })}
                    className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                  >
                    <option value={3}>3 × 3 (Detalhe fino)</option>
                    <option value={5}>5 × 5 (Balanceado)</option>
                    <option value={7}>7 × 7 (Suavização ampla)</option>
                  </select>
                </div>
                <BrushSlider label="Preservação de Detalhes" value={brush.smoothDetailPreservation} min={0} max={0.85} step={0.05} onChange={(smoothDetailPreservation) => updateBrush({ smoothDetailPreservation })} />
                <BrushSlider label="Preservação de Encostas" value={brush.smoothEdgePreservation} min={0} max={1} step={0.05} onChange={(smoothEdgePreservation) => updateBrush({ smoothEdgePreservation })} />
              </>
            )}

            {activeTool === 'flatten' && (
              <>
                <div className="grid grid-cols-2 gap-2">
                  <div>
                    <label className="block text-[10.5px] text-[#98A2B3] mb-1">Modo</label>
                    <select
                      value={brush.flattenMode}
                      onChange={(e) => updateBrush({ flattenMode: e.target.value as TerrainFlattenMode })}
                      className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                    >
                      <option value="both">Ambos</option>
                      <option value="raiseOnly">Apenas Elevar</option>
                      <option value="lowerOnly">Apenas Rebaixar</option>
                    </select>
                  </div>
                  <div>
                    <label className="block text-[10.5px] text-[#98A2B3] mb-1">Alvo de Altura</label>
                    <select
                      value={brush.flattenTarget}
                      onChange={(e) => updateBrush({ flattenTarget: e.target.value as TerrainFlattenTarget })}
                      className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                    >
                      <option value="firstClick">Primeiro Clique</option>
                      <option value="regionAverage">Média da Região</option>
                      <option value="manualHeight">Altura Manual</option>
                      <option value="eyedropper">Conta-Gotas no Clique</option>
                    </select>
                  </div>
                </div>
                <BrushSlider label="Altura Alvo Manual" value={brush.flattenHeightMeters} min={-500} max={1000} step={0.5} unit="m" onChange={(flattenHeightMeters) => updateBrush({ flattenHeightMeters })} />
                <BrushSlider label="Suavidade nas Bordas" value={brush.flattenSoftness} min={0} max={1} step={0.05} onChange={(flattenSoftness) => updateBrush({ flattenSoftness })} />
              </>
            )}

            {activeTool === 'ramp' && (
              <>
                <BrushSlider label="Largura da Rampa" value={brush.rampWidthMeters} min={2} max={150} step={1} unit="m" onChange={(rampWidthMeters) => updateBrush({ rampWidthMeters })} />
                <BrushSlider label="Suavização Lateral" value={brush.rampSoftness} min={0.05} max={1} step={0.05} onChange={(rampSoftness) => updateBrush({ rampSoftness })} />
              </>
            )}

            {activeTool === 'noise' && (
              <>
                <div>
                  <label className="block text-[10.5px] text-[#98A2B3] mb-1">Tipo de Ruído (FastNoiseLite MIT)</label>
                  <select
                    value={brush.noiseKind}
                    onChange={(e) => updateBrush({ noiseKind: e.target.value as TerrainNoiseKind })}
                    className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                  >
                    <option value="fbm">Fractal Brownian Motion (FBM)</option>
                    <option value="ridged">Montanhas com Cristas (Ridged)</option>
                    <option value="perlin">Perlin Clássico</option>
                    <option value="simplex">Simplex 2D</option>
                    <option value="cellular">Rochoso Celular (Voronoi)</option>
                    <option value="domainWarp">Distorção de Domínio (Warp)</option>
                  </select>
                </div>
                <BrushSlider label="Amplitude" value={brush.noiseAmplitude} min={1} max={250} step={1} unit="m" onChange={(noiseAmplitude) => updateBrush({ noiseAmplitude })} />
                <BrushSlider label="Frequência" value={brush.noiseFrequency} min={0.001} max={0.08} step={0.001} onChange={(noiseFrequency) => updateBrush({ noiseFrequency })} />
                <BrushSlider label="Oitavas" value={brush.noiseOctaves} min={1} max={8} step={1} onChange={(noiseOctaves) => updateBrush({ noiseOctaves })} />
                <BrushSlider label="Semente (Seed)" value={brush.noiseSeed} min={1} max={99999} step={1} onChange={(noiseSeed) => updateBrush({ noiseSeed })} />
              </>
            )}

            {(activeTool === 'thermalerosion' || activeTool === 'hydraulicerosion') && (
              <>
                <BrushSlider label="Ângulo Crítico de Repouso" value={brush.erosionCriticalSlopeDeg} min={15} max={70} step={1} unit="°" onChange={(erosionCriticalSlopeDeg) => updateBrush({ erosionCriticalSlopeDeg })} />
                <BrushSlider label="Dureza do Solo" value={brush.erosionHardness} min={0} max={1} step={0.05} onChange={(erosionHardness) => updateBrush({ erosionHardness })} />
                {activeTool === 'hydraulicerosion' && (
                  <>
                    <BrushSlider label="Gotas (Simulação Global)" value={brush.erosionIterations} min={1000} max={80000} step={1000} onChange={(erosionIterations) => updateBrush({ erosionIterations })} />
                    <BrushSlider label="Chuva / Volume Inicial" value={brush.erosionRain} min={0.2} max={3} step={0.1} onChange={(erosionRain) => updateBrush({ erosionRain })} />
                    <BrushSlider label="Evaporação" value={brush.erosionEvaporation} min={0.005} max={0.2} step={0.005} onChange={(erosionEvaporation) => updateBrush({ erosionEvaporation })} />
                    <BrushSlider label="Capacidade de Sedimento" value={brush.erosionSedimentCapacity} min={1} max={12} step={0.25} onChange={(erosionSedimentCapacity) => updateBrush({ erosionSedimentCapacity })} />
                    <BrushSlider label="Taxa de Deposição" value={brush.erosionDeposition} min={0.05} max={0.85} step={0.05} onChange={(erosionDeposition) => updateBrush({ erosionDeposition })} />

                    {landscape?.erosionRunning ? (
                      <div className="space-y-1.5 pt-1">
                        <div className="w-full h-2 rounded bg-[#0D0F13] overflow-hidden border border-white/[0.08]">
                          <div className="h-full bg-[#3B82F6] transition-all" style={{ width: `${Math.round((landscape.erosionProgress || 0) * 100)}%` }} />
                        </div>
                        <button
                          type="button"
                          onClick={() => cancelLandscapeErosion()}
                          className="w-full h-7 rounded bg-[#EF4444]/85 hover:bg-[#DC2626] text-white text-[11px] font-medium cursor-pointer"
                        >
                          Cancelar Erosão ({Math.round((landscape.erosionProgress || 0) * 100)}%)
                        </button>
                      </div>
                    ) : (
                      <div className="grid grid-cols-2 gap-1.5 pt-1">
                        <button
                          type="button"
                          onClick={() => startLandscapeErosion(false)}
                          className="h-7 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[11px] font-medium cursor-pointer"
                        >
                          Erosão Global
                        </button>
                        <button
                          type="button"
                          onClick={() => startLandscapeErosion(true)}
                          className="h-7 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.1] text-[#CBD5E1] text-[11px] cursor-pointer"
                        >
                          Só Seleção
                        </button>
                      </div>
                    )}
                  </>
                )}
              </>
            )}

            {activeTool === 'terrace' && (
              <>
                <BrushSlider label="Altura do Degrau" value={brush.terraceStepHeightMeters} min={1} max={60} step={0.5} unit="m" onChange={(terraceStepHeightMeters) => updateBrush({ terraceStepHeightMeters })} />
                <BrushSlider label="Suavização da Borda" value={brush.terraceSoftness} min={0} max={1} step={0.05} onChange={(terraceSoftness) => updateBrush({ terraceSoftness })} />
                <BrushSlider label="Inclinação do Degrau" value={brush.terraceSlope} min={0} max={1} step={0.05} onChange={(terraceSlope) => updateBrush({ terraceSlope })} />
              </>
            )}

            {activeTool === 'restore' && (
              <>
                <div>
                  <label className="block text-[10.5px] text-[#98A2B3] mb-1">Referência de Restauração</label>
                  <select
                    value={brush.restoreMode}
                    onChange={(e) => updateBrush({ restoreMode: e.target.value as TerrainRestoreMode })}
                    className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                  >
                    <option value="original">Altura Original Capturada</option>
                    <option value="zero">Plano Zero (0 m)</option>
                    <option value="customHeight">Cota Personalizada</option>
                  </select>
                </div>
                {brush.restoreMode === 'customHeight' && (
                  <BrushSlider label="Cota Personalizada" value={brush.restoreCustomHeightMeters} min={-500} max={1000} step={1} unit="m" onChange={(restoreCustomHeightMeters) => updateBrush({ restoreCustomHeightMeters })} />
                )}
              </>
            )}

            {activeTool === 'stamp' && (
              <div>
                <label className="block text-[10.5px] text-[#98A2B3] mb-1">Forma do Carimbo Geológico</label>
                <select
                  value={brush.stampType}
                  onChange={(e) => updateBrush({ stampType: e.target.value as TerrainStampType })}
                  className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                >
                  <option value="mountainPeak">Pico Montanhoso</option>
                  <option value="ridge">Crista / Cordilheira</option>
                  <option value="crater">Cratera</option>
                  <option value="mesa">Planalto / Mesa</option>
                  <option value="dune">Duna</option>
                  <option value="canyon">Cânion</option>
                </select>
              </div>
            )}

            {activeTool === 'select' && (
              <div>
                <label className="block text-[10.5px] text-[#98A2B3] mb-1">Modo de Seleção</label>
                <select
                  value={brush.selectionMode}
                  onChange={(e) => updateBrush({ selectionMode: e.target.value as TerrainSelectionMode })}
                  className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
                >
                  <option value="brush">Pintar Seleção com Pincel</option>
                  <option value="rectangle">Retângulo por Arrasto</option>
                  <option value="circle">Círculo por Arrasto</option>
                </select>
              </div>
            )}
          </CollapsibleCard>

          {/* Seleção de Região */}
          <CollapsibleCard title="Seleção de Região" defaultOpen={false} badge={stats && stats.selectedSamples > 0 ? `${stats.selectedSamples} pts` : 'Vazia'}>
            {stats && stats.selectedSamples > 0 && (
              <div className="grid grid-cols-2 gap-1.5 text-[10.5px] text-[#CBD5E1] tabular-nums bg-[#0D0F13] p-2 rounded border border-white/[0.06]">
                <div>Área: <strong>{stats.selectionAreaSqM.toFixed(0)} m²</strong></div>
                <div>Média: <strong>{stats.selectionAvgY.toFixed(1)} m</strong></div>
                <div>Mín: <strong>{stats.selectionMinY.toFixed(1)} m</strong></div>
                <div>Máx: <strong>{stats.selectionMaxY.toFixed(1)} m</strong></div>
              </div>
            )}
            <div className="grid grid-cols-3 gap-1">
              <button type="button" onClick={() => landscapeSelectionAction('invert')} className="h-6.5 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10.5px] cursor-pointer">
                Inverter
              </button>
              <button type="button" onClick={() => landscapeSelectionAction('clear')} className="h-6.5 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10.5px] flex items-center justify-center gap-1 cursor-pointer">
                <Eraser className="w-3 h-3" /> Limpar
              </button>
              <button type="button" onClick={() => landscapeSelectionAction('restore')} className="h-6.5 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10.5px] cursor-pointer">
                Restaurar
              </button>
              <button type="button" onClick={() => landscapeSelectionAction('copy')} className="h-6.5 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10.5px] flex items-center justify-center gap-1 cursor-pointer">
                <Copy className="w-3 h-3" /> Copiar
              </button>
              <button type="button" onClick={() => landscapeSelectionAction('paste')} className="h-6.5 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10.5px] flex items-center justify-center gap-1 cursor-pointer">
                <Scissors className="w-3 h-3" /> Colar
              </button>
              <div className="flex gap-1">
                <button type="button" title="Elevar seleção +5 m" onClick={() => landscapeSelectionAction('raise', 5)} className="flex-1 h-6.5 rounded bg-[#3B82F6]/25 border border-[#3B82F6]/40 text-[10.5px] cursor-pointer">
                  +5m
                </button>
                <button type="button" title="Rebaixar seleção -5 m" onClick={() => landscapeSelectionAction('lower', 5)} className="flex-1 h-6.5 rounded bg-[#EF4444]/25 border border-[#EF4444]/40 text-[10.5px] cursor-pointer">
                  -5m
                </button>
              </div>
            </div>
          </CollapsibleCard>
        </>
      )}

      {/* Gerador de Relevo Procedural + Importação / Exportação */}
      <CollapsibleCard title="Ações e Relevo Procedural" defaultOpen={mode === 'sculpt' || mode === 'settings'}>
        <div className="space-y-2">
          <div className="grid grid-cols-2 gap-1.5">
            <div>
              <label className="block text-[10.5px] text-[#98A2B3] mb-1">Predefinição de Relevo</label>
              <select
                value={reliefPreset}
                onChange={(e) => setReliefPreset(e.target.value as TerrainProceduralPreset)}
                className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
              >
                <option value="mountains">Montanhas</option>
                <option value="hills">Colinas</option>
                <option value="plains">Planícies</option>
                <option value="valleys">Vales</option>
                <option value="island">Ilha</option>
                <option value="rocky">Rochoso</option>
              </select>
            </div>
            <div>
              <label className="block text-[10.5px] text-[#98A2B3] mb-1">Semente (Seed)</label>
              <input
                type="number"
                value={reliefSeed}
                onChange={(e) => setReliefSeed(Number(e.target.value) || 1)}
                className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] tabular-nums"
              />
            </div>
          </div>

          <BrushSlider label="Amplitude Máxima" value={reliefAmp} min={10} max={800} step={5} unit="m" onChange={setReliefAmp} />
          <BrushSlider label="Frequência Base" value={reliefFreq} min={0.0005} max={0.025} step={0.0005} onChange={setReliefFreq} />
          <div className="grid grid-cols-2 gap-2">
            <BrushSlider label="Oitavas" value={reliefOctaves} min={1} max={8} step={1} onChange={setReliefOctaves} />
            <BrushSlider label="Rugosidade" value={reliefRoughness} min={0.1} max={1} step={0.05} onChange={setReliefRoughness} />
          </div>

          <div className="flex flex-wrap gap-3 text-[10.5px] text-[#CBD5E1]">
            <label className="flex items-center gap-1 cursor-pointer">
              <input type="checkbox" checked={reliefAdd} onChange={(e) => setReliefAdd(e.target.checked)} className="accent-[#3B82F6]" />
              <span>Somar ao atual</span>
            </label>
            <label className="flex items-center gap-1 cursor-pointer">
              <input type="checkbox" checked={reliefThermal} onChange={(e) => setReliefThermal(e.target.checked)} className="accent-[#3B82F6]" />
              <span>Suavização térmica</span>
            </label>
            <label className="flex items-center gap-1 cursor-pointer">
              <input type="checkbox" checked={reliefCaptureOrig} onChange={(e) => setReliefCaptureOrig(e.target.checked)} className="accent-[#3B82F6]" />
              <span>Definir como base</span>
            </label>
          </div>

          <button
            type="button"
            onClick={() =>
              generateLandscapeRelief({
                preset: reliefPreset,
                amplitudeMeters: reliefAmp,
                frequency: reliefFreq,
                seed: reliefSeed,
                octaves: reliefOctaves,
                roughness: reliefRoughness,
                addToExisting: reliefAdd,
                applyThermalPass: reliefThermal,
                captureAsOriginal: reliefCaptureOrig,
              })
            }
            className="w-full h-7 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[11px] font-medium flex items-center justify-center gap-1.5 cursor-pointer"
          >
            <Sparkles className="w-3.5 h-3.5" />
            <span>Gerar Relevo Procedural</span>
          </button>

          <div className="grid grid-cols-3 gap-1 pt-1 border-t border-white/[0.06]">
            <button
              type="button"
              onClick={() => importLandscapeHeightmap()}
              className="h-7 px-1 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10px] flex items-center justify-center gap-1 cursor-pointer"
            >
              <FolderInput className="w-3 h-3 text-[#93C5FD]" /> Importar
            </button>
            <button
              type="button"
              onClick={() => exportLandscapeHeightmap('png')}
              className="h-7 px-1 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10px] flex items-center justify-center gap-1 cursor-pointer"
            >
              <FolderOutput className="w-3 h-3 text-[#4ADE80]" /> PNG 16b
            </button>
            <button
              type="button"
              onClick={() => exportLandscapeHeightmap('raw')}
              className="h-7 px-1 rounded bg-[#191C22] hover:bg-[#232833] border border-white/[0.08] text-[10px] flex items-center justify-center gap-1 cursor-pointer"
            >
              <FolderOutput className="w-3 h-3 text-[#FACC15]" /> RAW 16b
            </button>
          </div>
        </div>
      </CollapsibleCard>

      {/* Histórico do Terreno (Patches Reversíveis) */}
      <CollapsibleCard
        title="Histórico do Terreno"
        defaultOpen={false}
        badge={landscape ? `${landscape.history.length} ops` : undefined}
      >
        <div className="flex items-center gap-1.5">
          <button
            type="button"
            disabled={!landscape?.canUndo}
            onClick={() => landscapeUndo()}
            className="flex-1 h-7 rounded bg-[#191C22] hover:bg-[#232833] disabled:opacity-35 border border-white/[0.08] text-[11px] flex items-center justify-center gap-1 cursor-pointer"
          >
            <Undo2 className="w-3.5 h-3.5" /> Desfazer
          </button>
          <button
            type="button"
            disabled={!landscape?.canRedo}
            onClick={() => landscapeRedo()}
            className="flex-1 h-7 rounded bg-[#191C22] hover:bg-[#232833] disabled:opacity-35 border border-white/[0.08] text-[11px] flex items-center justify-center gap-1 cursor-pointer"
          >
            <Redo2 className="w-3.5 h-3.5" /> Refazer
          </button>
        </div>

        <div className="max-h-36 overflow-y-auto space-y-1">
          {!landscape || landscape.history.length === 0 ? (
            <div className="text-[10.5px] text-[#667085] text-center py-2">Nenhuma escultura registrada.</div>
          ) : (
            landscape.history.map((h) => (
              <button
                key={h.id}
                type="button"
                onClick={() => jumpLandscapeHistory(h.id)}
                className={`w-full px-2 py-1 rounded text-[10.5px] flex items-center justify-between cursor-pointer border ${
                  h.isCurrentOrApplied
                    ? 'bg-[#3B82F6]/12 border-[#3B82F6]/30 text-[#E6EAF2]'
                    : 'bg-[#0D0F13] border-white/[0.05] text-[#667085] line-through'
                }`}
              >
                <span className="truncate">{h.operationName}</span>
                <span className="text-[9.5px] text-[#98A2B3] tabular-nums shrink-0">
                  {h.patchWidth}×{h.patchHeight} ({(h.memoryBytes / 1024).toFixed(0)} KB)
                </span>
              </button>
            ))
          )}
        </div>
      </CollapsibleCard>

      {/* Configurações do Terreno & Material Quadriculado */}
      <CollapsibleCard title="Terreno e Material" defaultOpen={mode === 'select' || mode === 'settings'}>
        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Largura (m)</label>
            <input
              type="number"
              min={10}
              max={16000}
              value={terrain.widthMeters}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, widthMeters: Number(e.target.value) || 100 },
                })
              }
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
            />
          </div>
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Comprimento (m)</label>
            <input
              type="number"
              min={10}
              max={16000}
              value={terrain.lengthMeters}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, lengthMeters: Number(e.target.value) || 100 },
                })
              }
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
            />
          </div>
        </div>

        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Resolução</label>
            <select
              value={terrain.resolution}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, resolution: Number(e.target.value) },
                })
              }
              className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] tabular-nums"
            >
              {[33, 65, 129, 257, 513, 1025, 2049, 4097].map((r) => (
                <option key={r} value={r}>
                  {r} × {r}
                </option>
              ))}
            </select>
          </div>
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Escala LOD</label>
            <input
              type="number"
              min={0.25}
              max={4}
              step={0.1}
              value={terrain.lodScreenErrorScale ?? 1}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, lodScreenErrorScale: Number(e.target.value) || 1 },
                })
              }
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums"
            />
          </div>
        </div>

        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Altura Mín. (m)</label>
            <input
              type="number"
              min={-2000}
              max={0}
              value={terrain.minHeightMeters ?? -500}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, minHeightMeters: Number(e.target.value) || -500 },
                })
              }
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums"
            />
          </div>
          <div>
            <label className="block text-[10.5px] text-[#98A2B3] mb-1">Altura Máx. (m)</label>
            <input
              type="number"
              min={10}
              max={4000}
              value={terrain.maxHeightMeters ?? 400}
              onChange={(e) =>
                updateEntity(entity.id, {
                  terrain: { ...terrain, maxHeightMeters: Number(e.target.value) || 400 },
                })
              }
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums"
            />
          </div>
        </div>

        <div className="pt-2 border-t border-white/[0.06] space-y-2">
          <div className="grid grid-cols-3 gap-2">
            <div>
              <label className="block text-[10px] text-[#98A2B3] mb-1">Cor A</label>
              <input
                type="color"
                value={terrain.primaryColorHex}
                onChange={(e) => updateEntity(entity.id, { terrain: { ...terrain, primaryColorHex: e.target.value } })}
                className="w-full h-7 rounded bg-[#0D0F13] border border-white/[0.08] cursor-pointer"
              />
            </div>
            <div>
              <label className="block text-[10px] text-[#98A2B3] mb-1">Cor B</label>
              <input
                type="color"
                value={terrain.secondaryColorHex}
                onChange={(e) => updateEntity(entity.id, { terrain: { ...terrain, secondaryColorHex: e.target.value } })}
                className="w-full h-7 rounded bg-[#0D0F13] border border-white/[0.08] cursor-pointer"
              />
            </div>
            <div>
              <label className="block text-[10px] text-[#98A2B3] mb-1">Grade (m)</label>
              <input
                type="number"
                min={0.5}
                max={128}
                step={0.5}
                value={terrain.tileSizeMeters}
                onChange={(e) => updateEntity(entity.id, { terrain: { ...terrain, tileSizeMeters: Number(e.target.value) || 1 } })}
                className="w-full h-7 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] tabular-nums"
              />
            </div>
          </div>
          <label className="flex items-center justify-between pt-1 text-[11px] text-[#CBD5E1] cursor-pointer">
            <span>Quadriculado Triplanar (sem esticar encostas)</span>
            <input
              type="checkbox"
              checked={terrain.triplanarCheckerboard ?? true}
              onChange={(e) => updateEntity(entity.id, { terrain: { ...terrain, triplanarCheckerboard: e.target.checked } })}
              className="accent-[#3B82F6]"
            />
          </label>
        </div>
      </CollapsibleCard>

      {/* Performance do Terreno */}
      {stats && (
        <CollapsibleCard title="Performance do Terreno" defaultOpen={false} badge={`${stats.visibleChunks}/${stats.totalChunks} chunks`}>
          <div className="grid grid-cols-2 gap-1.5 text-[10.5px] text-[#CBD5E1] tabular-nums">
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              Visíveis: <strong className="text-white">{stats.visibleChunks}/{stats.totalChunks}</strong>
            </div>
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              Triângulos: <strong className="text-white">{stats.renderedTriangles.toLocaleString('pt-BR')}</strong>
            </div>
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              LOD 0/1/2/3: <strong className="text-[#93C5FD]">{stats.activeLod0Chunks}/{stats.activeLod1Chunks}/{stats.activeLod2Chunks}/{stats.activeLod3Chunks}</strong>
            </div>
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              Atualização: <strong className="text-[#4ADE80]">{stats.lastUpdateMs.toFixed(2)} ms</strong>
            </div>
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              RAM: <strong>{(stats.ramBytes / (1024 * 1024)).toFixed(1)} MB</strong>
            </div>
            <div className="px-2 py-1 rounded bg-[#0D0F13] border border-white/[0.05]">
              VRAM Est.: <strong>{(stats.estimatedVramBytes / (1024 * 1024)).toFixed(1)} MB</strong>
            </div>
          </div>
        </CollapsibleCard>
      )}
    </div>
  )
}
