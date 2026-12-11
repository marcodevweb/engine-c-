import { useMemo, useState, type ReactNode } from 'react'
import {
  ChevronDown,
  ChevronRight,
  CloudFog,
  ClipboardCopy,
  ClipboardPaste,
  Copy,
  Maximize2,
  Palette,
  RotateCcw,
} from 'lucide-react'
import { useEngineStore } from '../store/useEngineStore'
import { AdvancedVolumetricQualitySection } from './EnvironmentInspectors'
import type {
  FogBlendMode,
  FogCoverageMode,
  FogMovementMode,
  FogPreset,
  FogQualityPreset,
  FogVolumeComponentData,
  FogVolumeKind,
  FogVolumeShape,
  SceneEntity,
  TransformData,
  Vec3,
} from '../types/engine'

function CollapsibleSection({
  title,
  defaultOpen = true,
  children,
}: {
  title: string
  defaultOpen?: boolean
  children: ReactNode
}) {
  const [open, setOpen] = useState(defaultOpen)
  return (
    <div className="rounded bg-[#111318]/65 border border-white/[0.06] overflow-hidden">
      <button
        type="button"
        onClick={() => setOpen((o) => !o)}
        className="w-full px-2.5 py-1.5 flex items-center justify-between text-[11px] font-semibold uppercase tracking-wider text-[#CBD5E1] bg-[#161920]/90 hover:bg-[#1E222B] cursor-pointer"
      >
        <span>{title}</span>
        {open ? <ChevronDown className="w-3.5 h-3.5 text-[#98A2B3]" /> : <ChevronRight className="w-3.5 h-3.5 text-[#98A2B3]" />}
      </button>
      {open && <div className="p-2.5 space-y-2.5">{children}</div>}
    </div>
  )
}

function SliderField({
  label,
  tooltip,
  value,
  min,
  max,
  step,
  unit = '',
  defaultValue,
  onChange,
}: {
  label: string
  tooltip?: string
  value: number
  min: number
  max: number
  step: number
  unit?: string
  defaultValue?: number
  onChange: (next: number) => void
}) {
  const safeVal = Number.isFinite(value) ? value : 0
  const canReset = defaultValue !== undefined && Math.abs(safeVal - defaultValue) > 1e-4
  return (
    <div title={tooltip} className="space-y-1">
      <div className="flex items-center justify-between gap-2 text-[11px]">
        <span className="text-[#98A2B3] truncate">{label}</span>
        <div className="flex items-center gap-1 shrink-0">
          {canReset && (
            <button
              type="button"
              onClick={() => onChange(defaultValue!)}
              title={`Restaurar valor padrão (${defaultValue})`}
              className="w-4.5 h-4.5 rounded hover:bg-white/[0.08] flex items-center justify-center text-[#93C5FD] cursor-pointer"
            >
              <RotateCcw className="w-2.5 h-2.5" />
            </button>
          )}
          <input
            type="number"
            min={min}
            max={max}
            step={step}
            value={Number(safeVal.toFixed(4))}
            onChange={(e) => {
              const n = Number(e.target.value)
              if (!Number.isNaN(n)) onChange(n)
            }}
            className="w-18 h-5.5 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-right text-[#E6EAF2] tabular-nums focus:outline-none focus:border-[#3B82F6]"
          />
          {unit && <span className="text-[10px] text-[#667085] w-5">{unit}</span>}
        </div>
      </div>
      <input
        type="range"
        min={min}
        max={max}
        step={step}
        value={Math.min(max, Math.max(min, safeVal))}
        onChange={(e) => onChange(Number(e.target.value))}
        className="w-full h-1.5 accent-[#3B82F6] cursor-pointer"
      />
    </div>
  )
}

function ToggleField({
  label,
  checked,
  tooltip,
  onChange,
}: {
  label: string
  checked: boolean
  tooltip?: string
  onChange: (next: boolean) => void
}) {
  return (
    <label title={tooltip} className="flex items-center justify-between gap-2 text-[11px] text-[#CBD5E1] cursor-pointer">
      <span>{label}</span>
      <input
        type="checkbox"
        checked={Boolean(checked)}
        onChange={(e) => onChange(e.target.checked)}
        className="accent-[#3B82F6]"
      />
    </label>
  )
}

function SelectField<T extends string>({
  label,
  value,
  options,
  onChange,
}: {
  label: string
  value: T
  options: { value: T; label: string }[]
  onChange: (next: T) => void
}) {
  return (
    <div className="space-y-1">
      <div className="text-[11px] text-[#98A2B3]">{label}</div>
      <select
        value={value}
        onChange={(e) => onChange(e.target.value as T)}
        className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] text-[#E6EAF2] focus:outline-none focus:border-[#3B82F6]"
      >
        {options.map((opt) => (
          <option key={opt.value} value={opt.value}>
            {opt.label}
          </option>
        ))}
      </select>
    </div>
  )
}

function clamp01(v: number) {
  return Math.max(0, Math.min(1, v))
}

function vec3ToHex(c: Vec3): string {
  const r = Math.round(clamp01(c.x) * 255)
    .toString(16)
    .padStart(2, '0')
  const g = Math.round(clamp01(c.y) * 255)
    .toString(16)
    .padStart(2, '0')
  const b = Math.round(clamp01(c.z) * 255)
    .toString(16)
    .padStart(2, '0')
  return `#${r}${g}${b}`.toUpperCase()
}

function hexToVec3(hex: string): Vec3 | null {
  const clean = (hex ?? '').trim().replace(/^#/, '')
  if (!/^[0-9a-fA-F]{6}$/.test(clean)) return null
  return {
    x: parseInt(clean.slice(0, 2), 16) / 255,
    y: parseInt(clean.slice(2, 4), 16) / 255,
    z: parseInt(clean.slice(4, 6), 16) / 255,
  }
}

function rgbToHsv(c: Vec3): { h: number; s: number; v: number } {
  const r = clamp01(c.x)
  const g = clamp01(c.y)
  const b = clamp01(c.z)
  const max = Math.max(r, g, b)
  const min = Math.min(r, g, b)
  const d = max - min
  let h = 0
  if (d > 1e-5) {
    if (max === r) h = ((g - b) / d) % 6
    else if (max === g) h = (b - r) / d + 2
    else h = (r - g) / d + 4
    h *= 60
    if (h < 0) h += 360
  }
  const s = max === 0 ? 0 : d / max
  return { h, s, v: max }
}

function hsvToRgb(h: number, s: number, v: number): Vec3 {
  const c = clamp01(v) * clamp01(s)
  const hh = (((h % 360) + 360) % 360) / 60
  const x = c * (1 - Math.abs((hh % 2) - 1))
  const m = clamp01(v) - c
  let r = 0
  let g = 0
  let b = 0
  if (hh < 1) {
    r = c
    g = x
  } else if (hh < 2) {
    r = x
    g = c
  } else if (hh < 3) {
    g = c
    b = x
  } else if (hh < 4) {
    g = x
    b = c
  } else if (hh < 5) {
    r = x
    b = c
  } else {
    r = c
    b = x
  }
  return { x: r + m, y: g + m, z: b + m }
}

function ColorPickerPanel({
  label,
  colorHex,
  recentColors,
  onChangeHex,
  onCommitRecent,
  onResetWhite,
}: {
  label: string
  colorHex: string
  recentColors: string[]
  onChangeHex: (nextHex: string) => void
  onCommitRecent: (hex: string) => void
  onResetWhite?: () => void
}) {
  const [hexDraft, setHexDraft] = useState<string | null>(null)
  const colorVec = useMemo(() => hexToVec3(colorHex) ?? { x: 1, y: 1, z: 1 }, [colorHex])
  const normalizedHex = hexDraft ?? vec3ToHex(colorVec)
  const hsv = useMemo(() => rgbToHsv(colorVec), [colorVec])

  return (
    <div className="rounded bg-[#0D0F13]/80 border border-white/[0.06] p-2 space-y-2">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-1.5 text-[11px] font-medium text-[#CBD5E1]">
          <Palette className="w-3.5 h-3.5 text-[#60A5FA]" />
          <span>{label}</span>
        </div>

        <div className="flex items-center gap-1.5">
          <input
            type="color"
            value={vec3ToHex(colorVec)}
            onChange={(e) => {
              const nextHex = e.target.value.toUpperCase()
              setHexDraft(null)
              onChangeHex(nextHex)
              onCommitRecent(nextHex)
            }}
            className="w-7 h-5.5 p-0 border border-white/[0.14] rounded bg-transparent cursor-pointer"
            title="Seletor visual de cor"
          />
          {onResetWhite && (
            <button
              type="button"
              onClick={onResetWhite}
              title="Resetar para branco natural (#FFFFFF)"
              className="px-1.5 h-5.5 rounded bg-[#161920] hover:bg-[#232833] border border-white/[0.08] text-[10px] text-[#98A2B3] hover:text-white cursor-pointer"
            >
              Branco
            </button>
          )}
        </div>
      </div>

      {/* HEX */}
      <div className="grid grid-cols-4 gap-1 items-center">
        <span className="text-[10px] text-[#98A2B3]">HEX</span>
        <input
          type="text"
          value={normalizedHex}
          onChange={(e) => {
            setHexDraft(e.target.value)
            const parsed = hexToVec3(e.target.value)
            if (parsed) onChangeHex(vec3ToHex(parsed))
          }}
          onBlur={() => {
            const parsed = hexToVec3(normalizedHex)
            if (parsed) onCommitRecent(vec3ToHex(parsed))
            setHexDraft(null)
          }}
          className="col-span-3 h-6 px-2 rounded bg-[#111318] border border-white/[0.08] text-[11px] font-mono text-[#E6EAF2] focus:outline-none focus:border-[#3B82F6]"
        />
      </div>

      {/* RGB 0..255 */}
      <div className="grid grid-cols-3 gap-1.5">
        {(['x', 'y', 'z'] as const).map((axis, idx) => {
          const chLabel = ['R', 'G', 'B'][idx]
          const val255 = Math.round(clamp01(colorVec[axis]) * 255)
          return (
            <label key={axis} className="space-y-0.5">
              <span className="text-[10px] text-[#98A2B3] block">{chLabel}</span>
              <input
                type="number"
                min={0}
                max={255}
                value={val255}
                onChange={(e) => {
                  const n = Math.max(0, Math.min(255, Number(e.target.value) || 0))
                  const nextVec = { ...colorVec, [axis]: n / 255 }
                  onChangeHex(vec3ToHex(nextVec))
                }}
                onBlur={() => onCommitRecent(vec3ToHex(colorVec))}
                className="w-full h-5.5 px-1.5 rounded bg-[#111318] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
              />
            </label>
          )
        })}
      </div>

      {/* HSV */}
      <div className="grid grid-cols-3 gap-1.5">
        <label className="space-y-0.5">
          <span className="text-[10px] text-[#98A2B3] block">H (°)</span>
          <input
            type="number"
            min={0}
            max={360}
            value={Math.round(hsv.h)}
            onChange={(e) => onChangeHex(vec3ToHex(hsvToRgb(Number(e.target.value) || 0, hsv.s, hsv.v)))}
            className="w-full h-5.5 px-1.5 rounded bg-[#111318] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
          />
        </label>
        <label className="space-y-0.5">
          <span className="text-[10px] text-[#98A2B3] block">S (%)</span>
          <input
            type="number"
            min={0}
            max={100}
            value={Math.round(hsv.s * 100)}
            onChange={(e) => onChangeHex(vec3ToHex(hsvToRgb(hsv.h, (Number(e.target.value) || 0) / 100, hsv.v)))}
            className="w-full h-5.5 px-1.5 rounded bg-[#111318] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
          />
        </label>
        <label className="space-y-0.5">
          <span className="text-[10px] text-[#98A2B3] block">V (%)</span>
          <input
            type="number"
            min={0}
            max={100}
            value={Math.round(hsv.v * 100)}
            onChange={(e) => onChangeHex(vec3ToHex(hsvToRgb(hsv.h, hsv.s, (Number(e.target.value) || 0) / 100)))}
            className="w-full h-5.5 px-1.5 rounded bg-[#111318] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
          />
        </label>
      </div>

      {/* Paleta de cores recentes */}
      {recentColors.length > 0 && (
        <div className="space-y-1">
          <div className="text-[10px] text-[#667085]">Cores Recentes</div>
          <div className="flex flex-wrap gap-1">
            {recentColors.map((rcHex, i) => (
              <button
                key={`${rcHex}-${i}`}
                type="button"
                onClick={() => onChangeHex(rcHex)}
                title={rcHex}
                style={{ backgroundColor: rcHex }}
                className="w-4.5 h-4.5 rounded-sm border border-white/25 hover:scale-110 transition-transform cursor-pointer"
              />
            ))}
          </div>
        </div>
      )}
    </div>
  )
}

const FOG_PRESET_OPTIONS: { value: FogPreset; label: string }[] = [
  { value: 'softGroundFog', label: 'Névoa Rasteira Cinematográfica' },
  { value: 'morningMist', label: 'Névoa Matinal Realista' },
  { value: 'forestFog', label: 'Névoa de Floresta' },
  { value: 'riverFog', label: 'Névoa de Rio' },
  { value: 'mountainFog', label: 'Névoa de Montanha' },
  { value: 'denseFog', label: 'Névoa Densa' },
  { value: 'roadFog', label: 'Névoa de Estrada' },
  { value: 'nightFog', label: 'Névoa Noturna' },
  { value: 'coloredFog', label: 'Névoa Colorida' },
  { value: 'custom', label: 'Névoa Personalizada' },
]

export function FogVolumeInspector({ entity }: { entity: SceneEntity }) {
  const {
    scene,
    selectedEntityIds,
    hasCopiedFog,
    recentFogColors,
    updateEntity,
    updateEntitiesBatch,
    duplicateFogVolume,
    applyFogPreset,
    coverTerrainWithFog,
    copyFogProperties,
    pasteFogProperties,
    resetFogDefaults,
    addRecentFogColor,
  } = useEngineStore()

  const fog = entity.fogVolume
  if (!fog || !scene) return null

  const selectedFogIds = selectedEntityIds.filter((id) =>
    scene.entities.some((e) => e.id === id && e.kind === 'fogVolume' && e.fogVolume)
  )
  const batchIds = selectedFogIds.length > 1 && selectedFogIds.includes(entity.id)
    ? selectedFogIds
    : [entity.id]
  const isBatch = batchIds.length > 1

  const terrains = scene.entities.filter((e) => e.kind === 'terrain')

  const patchEntity = (patch: Partial<Pick<SceneEntity, 'name' | 'visible'>>) => {
    if (isBatch && patch.visible !== undefined) {
      batchIds.forEach((id) => updateEntity(id, { visible: patch.visible }))
      return
    }
    updateEntity(entity.id, patch)
  }

  const patchTransform = (patch: Partial<TransformData>) => {
    if (isBatch) {
      batchIds.forEach((id) => {
        const target = scene.entities.find((e) => e.id === id)
        if (target) updateEntity(id, { transform: { ...target.transform, ...patch } })
      })
      return
    }
    updateEntity(entity.id, {
      transform: { ...entity.transform, ...patch },
    })
  }

  const patchFog = (patch: Partial<FogVolumeComponentData>) => {
    if (isBatch) {
      updateEntitiesBatch(batchIds, patch)
      return
    }
    updateEntity(entity.id, {
      fogVolume: { ...fog, ...patch },
    })
  }

  const updateVec3Axis = (current: Vec3, axis: 'x' | 'y' | 'z', val: number): Vec3 => ({
    ...current,
    [axis]: Number.isFinite(val) ? val : 0,
  })

  return (
    <div className="space-y-3 text-[12px]">
      {/* Cabeçalho e Ações Rápidas */}
      <div className="rounded bg-[#111318]/80 border border-white/[0.08] p-2.5 space-y-2">
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-1.5 min-w-0">
            <CloudFog className="w-4 h-4 text-[#60A5FA] shrink-0" />
            <span className="font-semibold text-[#E6EAF2] truncate">
              {isBatch ? `${batchIds.length} Volumes Selecionados` : entity.name}
            </span>
          </div>
          <div className="flex items-center gap-1 shrink-0">
            <button
              type="button"
              onClick={() => duplicateFogVolume(entity.id)}
              title="Duplicar volume"
              className="w-6 h-6 rounded bg-[#161920] hover:bg-[#232833] border border-white/[0.08] flex items-center justify-center text-[#CBD5E1] cursor-pointer"
            >
              <Copy className="w-3 h-3" />
            </button>
            <button
              type="button"
              onClick={() => copyFogProperties(entity.id)}
              title="Copiar propriedades de névoa"
              className="w-6 h-6 rounded bg-[#161920] hover:bg-[#232833] border border-white/[0.08] flex items-center justify-center text-[#CBD5E1] cursor-pointer"
            >
              <ClipboardCopy className="w-3 h-3" />
            </button>
            <button
              type="button"
              disabled={!hasCopiedFog}
              onClick={() => batchIds.forEach((id) => pasteFogProperties(id))}
              title="Colar propriedades de névoa"
              className="w-6 h-6 rounded bg-[#161920] hover:bg-[#232833] disabled:opacity-40 border border-white/[0.08] flex items-center justify-center text-[#CBD5E1] cursor-pointer disabled:cursor-not-allowed"
            >
              <ClipboardPaste className="w-3 h-3" />
            </button>
            <button
              type="button"
              onClick={() => batchIds.forEach((id) => resetFogDefaults(id))}
              title="Restaurar padrões"
              className="w-6 h-6 rounded bg-[#161920] hover:bg-[#232833] border border-white/[0.08] flex items-center justify-center text-[#93C5FD] cursor-pointer"
            >
              <RotateCcw className="w-3 h-3" />
            </button>
          </div>
        </div>

        <SelectField
          label="Predefinição Rápida (Preset)"
          value={fog.preset}
          options={FOG_PRESET_OPTIONS}
          onChange={(preset) => {
            if (preset !== 'custom') {
              batchIds.forEach((id) => applyFogPreset(id, preset))
            } else {
              patchFog({ preset })
            }
          }}
        />
      </div>

      {/* 1. Geral */}
      <CollapsibleSection title="Geral" defaultOpen>
        {!isBatch && (
          <div className="space-y-1">
            <div className="text-[11px] text-[#98A2B3]">Nome</div>
            <input
              type="text"
              value={entity.name}
              onChange={(e) => patchEntity({ name: e.target.value })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] text-[#E6EAF2] focus:outline-none focus:border-[#3B82F6]"
            />
          </div>
        )}

        <div className="grid grid-cols-2 gap-2">
          <ToggleField
            label="Visível"
            checked={entity.visible}
            onChange={(visible) => patchEntity({ visible })}
          />
          <ToggleField
            label="Ativada"
            checked={fog.enabled}
            onChange={(enabled) => patchFog({ enabled })}
          />
        </div>

        <ToggleField
          label="Exibir Limites na Viewport"
          checked={fog.showBounds}
          onChange={(showBounds) => patchFog({ showBounds })}
        />

        <SelectField<FogVolumeKind>
          label="Tipo de Névoa"
          value={fog.kind}
          options={[
            { value: 'global', label: 'Névoa Global' },
            { value: 'ground', label: 'Névoa Rasteira' },
            { value: 'local', label: 'Volume Local' },
            { value: 'height', label: 'Névoa por Altura' },
            { value: 'layered', label: 'Névoa em Camadas' },
          ]}
          onChange={(kind) => patchFog({ kind, preset: 'custom' })}
        />

        <div className="grid grid-cols-2 gap-2">
          <SelectField<FogBlendMode>
            label="Mesclagem"
            value={fog.blendMode}
            options={[
              { value: 'additive', label: 'Aditivo' },
              { value: 'maximum', label: 'Máximo' },
              { value: 'override', label: 'Sobrescrever' },
            ]}
            onChange={(blendMode) => patchFog({ blendMode })}
          />
          <SliderField
            label="Prioridade"
            value={fog.priority}
            min={-10}
            max={100}
            step={1}
            onChange={(priority) => patchFog({ priority: Math.round(priority) })}
          />
        </div>
      </CollapsibleSection>

      {/* 2. Transformação */}
      <CollapsibleSection title="Transformação e Dimensões" defaultOpen>
        <div className="space-y-1.5">
          <div className="text-[11px] text-[#98A2B3]">Posição (m)</div>
          <div className="grid grid-cols-3 gap-1.5">
            {(['x', 'y', 'z'] as const).map((axis) => (
              <label key={axis} className="space-y-0.5">
                <span className="text-[10px] text-[#667085] uppercase">{axis}</span>
                <input
                  type="number"
                  step={0.5}
                  value={Number(entity.transform.position[axis].toFixed(2))}
                  onChange={(e) =>
                    patchTransform({
                      position: updateVec3Axis(entity.transform.position, axis, Number(e.target.value)),
                    })
                  }
                  className="w-full h-6 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
                />
              </label>
            ))}
          </div>
        </div>

        <div className="space-y-1.5">
          <div className="text-[11px] text-[#98A2B3]">Rotação (°)</div>
          <div className="grid grid-cols-3 gap-1.5">
            {(['x', 'y', 'z'] as const).map((axis) => (
              <label key={axis} className="space-y-0.5">
                <span className="text-[10px] text-[#667085] uppercase">{axis}</span>
                <input
                  type="number"
                  step={1}
                  value={Number(entity.transform.rotation[axis].toFixed(1))}
                  onChange={(e) =>
                    patchTransform({
                      rotation: updateVec3Axis(entity.transform.rotation, axis, Number(e.target.value)),
                    })
                  }
                  className="w-full h-6 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
                />
              </label>
            ))}
          </div>
        </div>

        <div className="space-y-1.5">
          <div className="text-[11px] text-[#98A2B3]">Dimensões do Volume (m)</div>
          <div className="grid grid-cols-3 gap-1.5">
            <label className="space-y-0.5">
              <span className="text-[10px] text-[#667085]">Largura (X)</span>
              <input
                type="number"
                min={0.5}
                step={1}
                value={Number(fog.widthMeters.toFixed(1))}
                onChange={(e) => patchFog({ widthMeters: Math.max(0.5, Number(e.target.value) || 0.5) })}
                className="w-full h-6 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
              />
            </label>
            <label className="space-y-0.5">
              <span className="text-[10px] text-[#667085]">Altura (Y)</span>
              <input
                type="number"
                min={0.5}
                step={0.5}
                value={Number(fog.heightMeters.toFixed(1))}
                onChange={(e) => patchFog({ heightMeters: Math.max(0.5, Number(e.target.value) || 0.5) })}
                className="w-full h-6 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
              />
            </label>
            <label className="space-y-0.5">
              <span className="text-[10px] text-[#667085]">Compr. (Z)</span>
              <input
                type="number"
                min={0.5}
                step={1}
                value={Number(fog.lengthMeters.toFixed(1))}
                onChange={(e) => patchFog({ lengthMeters: Math.max(0.5, Number(e.target.value) || 0.5) })}
                className="w-full h-6 px-1.5 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#E6EAF2] tabular-nums"
              />
            </label>
          </div>
        </div>
      </CollapsibleSection>

      {/* 3. Aparência e Cor */}
      <CollapsibleSection title="Aparência, Transparência e Cor" defaultOpen>
        <ColorPickerPanel
          label="Cor da Névoa"
          colorHex={fog.colorHex}
          recentColors={recentFogColors}
          onChangeHex={(colorHex) => patchFog({ colorHex, preset: 'custom' })}
          onCommitRecent={(hex) => addRecentFogColor(hex)}
          onResetWhite={() => patchFog({ colorHex: '#FFFFFF', preset: 'custom' })}
        />

        <SliderField
          label="Densidade"
          tooltip="Concentração física do meio participante em world space."
          value={fog.density}
          defaultValue={0.036}
          min={0}
          max={0.25}
          step={0.001}
          onChange={(density) => patchFog({ density, preset: 'custom' })}
        />

        <SliderField
          label="Transparência (%)"
          tooltip="0% = densidade plena; 100% = volume completamente invisível."
          value={fog.transparencyPercent}
          defaultValue={18}
          min={0}
          max={100}
          step={1}
          unit="%"
          onChange={(transparencyPercent) => patchFog({ transparencyPercent, preset: 'custom' })}
        />

        <SliderField
          label="Extinção"
          tooltip="Taxa física de atenuação Beer-Lambert da luz transmitida através do volume."
          value={fog.extinction}
          defaultValue={1.0}
          min={0}
          max={3}
          step={0.02}
          onChange={(extinction) => patchFog({ extinction })}
        />

        <SliderField
          label="Intensidade"
          tooltip="Multiplicador de espalhamento luminoso direto e indireto."
          value={fog.intensity}
          defaultValue={1.15}
          min={0}
          max={4}
          step={0.05}
          onChange={(intensity) => patchFog({ intensity })}
        />

        <SliderField
          label="Absorção"
          tooltip="Parcela da energia luminosa absorvida pelo meio (reduz albedo efetivo sem clarear o fundo)."
          value={fog.absorption}
          defaultValue={0.04}
          min={0}
          max={1}
          step={0.01}
          onChange={(absorption) => patchFog({ absorption })}
        />

        <div className="pt-1 border-t border-white/[0.06] space-y-2">
          <div className="text-[11px] font-medium text-[#CBD5E1]">Emissão Artística (Opcional)</div>
          <SliderField
            label="Intensidade Emissiva"
            tooltip="0 = desativada (padrão físico; a névoa normal não emite luz própria)."
            value={fog.emissiveIntensity}
            min={0}
            max={3}
            step={0.05}
            onChange={(emissiveIntensity) => patchFog({ emissiveIntensity })}
          />
          {fog.emissiveIntensity > 0 && (
            <ColorPickerPanel
              label="Cor Emissiva"
              colorHex={fog.emissiveColorHex}
              recentColors={recentFogColors}
              onChangeHex={(emissiveColorHex) => patchFog({ emissiveColorHex })}
              onCommitRecent={(hex) => addRecentFogColor(hex)}
            />
          )}
        </div>
      </CollapsibleSection>

      {/* 4. Altura e Terreno */}
      <CollapsibleSection title="Altura e Terreno" defaultOpen={false}>
        <SelectField<FogCoverageMode>
          label="Modo de Cobertura"
          value={fog.coverageMode}
          options={[
            { value: 'wholeWorld', label: 'Mundo Inteiro' },
            { value: 'selectedTerrain', label: 'Terreno Selecionado' },
            { value: 'customRegion', label: 'Região Personalizada' },
          ]}
          onChange={(coverageMode) => patchFog({ coverageMode })}
        />

        {terrains.length > 0 && (
          <div className="space-y-1">
            <div className="text-[11px] text-[#98A2B3]">Terreno Alvo</div>
            <select
              value={fog.targetTerrainId ?? ''}
              onChange={(e) => patchFog({ targetTerrainId: e.target.value || null })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] text-[#E6EAF2]"
            >
              <option value="">Terreno Principal Automático</option>
              {terrains.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.name}
                </option>
              ))}
            </select>
          </div>
        )}

        <SliderField
          label="Margem Externa"
          value={fog.coverageMarginMeters}
          min={0}
          max={250}
          step={1}
          unit="m"
          onChange={(coverageMarginMeters) => patchFog({ coverageMarginMeters })}
        />

        <button
          type="button"
          onClick={() =>
            batchIds.forEach((id) =>
              coverTerrainWithFog(
                id,
                fog.coverageMode === 'wholeWorld' ? 'wholeWorld' : 'selectedTerrain',
                fog.coverageMarginMeters,
                fog.targetTerrainId
              )
            )
          }
          className="w-full h-7 rounded bg-[#2563EB] hover:bg-[#1D4ED8] text-white text-[11px] font-medium flex items-center justify-center gap-1.5 cursor-pointer transition-colors"
        >
          <Maximize2 className="w-3.5 h-3.5" />
          <span>Cobrir todo o terreno</span>
        </button>

        <SliderField
          label="Altura Base"
          value={fog.baseHeightMeters}
          min={-50}
          max={500}
          step={0.5}
          unit="m"
          onChange={(baseHeightMeters) => patchFog({ baseHeightMeters })}
        />
        <SliderField
          label="Deslocamento Vertical"
          value={fog.heightOffsetMeters}
          min={-20}
          max={100}
          step={0.1}
          unit="m"
          onChange={(heightOffsetMeters) => patchFog({ heightOffsetMeters })}
        />
        <SliderField
          label="Espessura da Camada"
          value={fog.layerThicknessMeters}
          min={0.5}
          max={300}
          step={0.5}
          unit="m"
          onChange={(layerThicknessMeters) => patchFog({ layerThicknessMeters })}
        />
        <div className="grid grid-cols-2 gap-2">
          <SliderField
            label="Alt. Mínima"
            value={fog.minAltitudeMeters}
            min={-200}
            max={500}
            step={1}
            unit="m"
            onChange={(minAltitudeMeters) => patchFog({ minAltitudeMeters })}
          />
          <SliderField
            label="Alt. Máxima"
            value={fog.maxAltitudeMeters}
            min={10}
            max={2000}
            step={5}
            unit="m"
            onChange={(maxAltitudeMeters) => patchFog({ maxAltitudeMeters })}
          />
        </div>
        <SliderField
          label="Decaimento Vertical (Falloff)"
          value={fog.heightFalloff}
          min={0.01}
          max={2}
          step={0.01}
          onChange={(heightFalloff) => patchFog({ heightFalloff })}
        />

        <div className="pt-1 border-t border-white/[0.06] space-y-2">
          <ToggleField
            label="Acompanhar Terreno (Terrain Following)"
            checked={fog.terrainFollowing}
            onChange={(terrainFollowing) => patchFog({ terrainFollowing })}
          />
          {fog.terrainFollowing && (
            <>
              <SliderField
                label="Influência do Relevo"
                value={fog.terrainReliefInfluence}
                min={0}
                max={2}
                step={0.05}
                onChange={(terrainReliefInfluence) => patchFog({ terrainReliefInfluence })}
              />
              <SliderField
                label="Concentração em Depressões"
                value={fog.depressionConcentration}
                min={0}
                max={2}
                step={0.05}
                onChange={(depressionConcentration) => patchFog({ depressionConcentration })}
              />
              <SliderField
                label="Dissipação em Elevações"
                value={fog.elevationDissipation}
                min={0}
                max={2}
                step={0.05}
                onChange={(elevationDissipation) => patchFog({ elevationDissipation })}
              />
            </>
          )}
        </div>
      </CollapsibleSection>

      {/* 5. Formato e Dissipação */}
      <CollapsibleSection title="Formato e Dissipação" defaultOpen={false}>
        <SelectField<FogVolumeShape>
          label="Formato Geométrico"
          value={fog.shape}
          options={[
            { value: 'box', label: 'Caixa (Box)' },
            { value: 'sphere', label: 'Esfera' },
            { value: 'ellipsoid', label: 'Elipsoide' },
            { value: 'cylinder', label: 'Cilindro' },
            { value: 'capsule', label: 'Cápsula' },
          ]}
          onChange={(shape) => patchFog({ shape })}
        />
        <SliderField
          label="Suavidade das Bordas"
          value={fog.edgeSoftness}
          min={0.02}
          max={1}
          step={0.01}
          onChange={(edgeSoftness) => patchFog({ edgeSoftness })}
        />
        <SliderField
          label="Decaimento Horizontal"
          value={fog.horizontalFalloff}
          min={0}
          max={1}
          step={0.01}
          onChange={(horizontalFalloff) => patchFog({ horizontalFalloff })}
        />
        <SliderField
          label="Decaimento Vertical"
          value={fog.verticalFalloff}
          min={0}
          max={1}
          step={0.01}
          onChange={(verticalFalloff) => patchFog({ verticalFalloff })}
        />
        <SliderField
          label="Decaimento Radial"
          value={fog.radialFalloff}
          min={0}
          max={1}
          step={0.01}
          onChange={(radialFalloff) => patchFog({ radialFalloff })}
        />
        <SliderField
          label="Fade Inferior"
          value={fog.bottomFade}
          min={0}
          max={1}
          step={0.01}
          onChange={(bottomFade) => patchFog({ bottomFade })}
        />
        <SliderField
          label="Fade Superior"
          value={fog.topFade}
          min={0}
          max={1}
          step={0.01}
          onChange={(topFade) => patchFog({ topFade })}
        />
        <SliderField
          label="Distância de Fade"
          value={fog.fadeDistanceMeters}
          min={0.5}
          max={100}
          step={0.5}
          unit="m"
          onChange={(fadeDistanceMeters) => patchFog({ fadeDistanceMeters })}
        />
        <SliderField
          label="Distância Máx. Renderização"
          value={fog.maxRenderDistanceMeters}
          min={50}
          max={5000}
          step={25}
          unit="m"
          onChange={(maxRenderDistanceMeters) => patchFog({ maxRenderDistanceMeters })}
        />
      </CollapsibleSection>

      {/* 6. Ruído Procedural 3D */}
      <CollapsibleSection title="Ruído Procedural 3D" defaultOpen={false}>
        <ToggleField
          label="Ruído 3D Ativado"
          checked={fog.noiseEnabled}
          onChange={(noiseEnabled) => patchFog({ noiseEnabled })}
        />
        {fog.noiseEnabled && (
          <>
            <SliderField
              label="Escala do Ruído"
              value={fog.noiseScale}
              min={0.005}
              max={0.5}
              step={0.002}
              onChange={(noiseScale) => patchFog({ noiseScale })}
            />
            <SliderField
              label="Força do Ruído"
              value={fog.noiseStrength}
              min={0}
              max={1}
              step={0.02}
              onChange={(noiseStrength) => patchFog({ noiseStrength })}
            />
            <SliderField
              label="Contraste do Ruído"
              value={fog.noiseContrast}
              min={0.5}
              max={3}
              step={0.05}
              onChange={(noiseContrast) => patchFog({ noiseContrast })}
            />
            <SliderField
              label="Escala dos Detalhes"
              value={fog.detailScale}
              min={0.01}
              max={0.5}
              step={0.005}
              onChange={(detailScale) => patchFog({ detailScale })}
            />
            <SliderField
              label="Força dos Detalhes"
              value={fog.detailStrength}
              min={0}
              max={1}
              step={0.02}
              onChange={(detailStrength) => patchFog({ detailStrength })}
            />
            <SliderField
              label="Turbulência"
              value={fog.turbulence}
              min={0}
              max={1.5}
              step={0.02}
              onChange={(turbulence) => patchFog({ turbulence })}
            />
            <SliderField
              label="Oitavas"
              value={fog.octaves}
              min={1}
              max={5}
              step={1}
              onChange={(octaves) => patchFog({ octaves: Math.round(octaves) })}
            />
            <SliderField
              label="Semente (Seed)"
              value={fog.noiseSeed}
              min={1}
              max={9999}
              step={1}
              onChange={(noiseSeed) => patchFog({ noiseSeed: Math.round(noiseSeed) })}
            />
          </>
        )}
      </CollapsibleSection>

      {/* 7. Movimento e Vento */}
      <CollapsibleSection title="Movimento e Vento" defaultOpen={false}>
        <div className="grid grid-cols-2 gap-2">
          <ToggleField
            label="Animação Ativada"
            checked={fog.animationEnabled}
            onChange={(animationEnabled) => patchFog({ animationEnabled })}
          />
          <ToggleField
            label="Pausar Movimento"
            checked={fog.animationPaused}
            onChange={(animationPaused) => patchFog({ animationPaused })}
          />
        </div>
        {fog.animationEnabled && (
          <>
            <SelectField<FogMovementMode>
              label="Modo de Movimento"
              value={fog.movementMode}
              options={[
                { value: 'internalFlow', label: 'Fluxo Interno (Mantém Área)' },
                { value: 'volumeDrift', label: 'Deslocamento do Volume' },
                { value: 'combined', label: 'Combinado (Fluxo + Deriva)' },
              ]}
              onChange={(movementMode) => patchFog({ movementMode })}
            />
            <SliderField
              label="Velocidade do Vento"
              value={fog.windSpeedMps}
              min={0}
              max={25}
              step={0.1}
              unit="m/s"
              onChange={(windSpeedMps) => patchFog({ windSpeedMps })}
            />
            <SliderField
              label="Ângulo do Vento"
              value={fog.windDirectionDegrees}
              min={0}
              max={360}
              step={1}
              unit="°"
              onChange={(deg) => {
                const rad = (deg * Math.PI) / 180
                patchFog({
                  windDirectionDegrees: deg,
                  windDirectionX: Math.cos(rad),
                  windDirectionZ: Math.sin(rad),
                })
              }}
            />
            <SliderField
              label="Movimento Vertical"
              value={fog.verticalMovement}
              min={-5}
              max={5}
              step={0.02}
              unit="m/s"
              onChange={(verticalMovement) => patchFog({ verticalMovement })}
            />
            <SliderField
              label="Velocidade da Turbulência"
              value={fog.turbulenceSpeed}
              min={0}
              max={5}
              step={0.05}
              onChange={(turbulenceSpeed) => patchFog({ turbulenceSpeed })}
            />
            <SliderField
              label="Velocidade dos Detalhes"
              value={fog.detailAnimationSpeed}
              min={0}
              max={5}
              step={0.05}
              onChange={(detailAnimationSpeed) => patchFog({ detailAnimationSpeed })}
            />
            <SliderField
              label="Escala de Tempo"
              value={fog.animationTimeScale}
              min={0}
              max={3}
              step={0.05}
              onChange={(animationTimeScale) => patchFog({ animationTimeScale })}
            />
          </>
        )}
      </CollapsibleSection>

      {/* 8. Iluminação e God Rays */}
      <CollapsibleSection title="Iluminação e God Rays" defaultOpen={false}>
        <div className="grid grid-cols-2 gap-2">
          <ToggleField
            label="Luz Solar Direta"
            checked={fog.receiveSunLight}
            onChange={(receiveSunLight) => patchFog({ receiveSunLight })}
          />
          <ToggleField
            label="Luz Indireta do Céu"
            checked={fog.receiveSkyLight}
            onChange={(receiveSkyLight) => patchFog({ receiveSkyLight })}
          />
        </div>
        <div className="grid grid-cols-2 gap-2">
          <ToggleField
            label="Sombras de Objetos"
            checked={fog.receiveObjectShadows}
            onChange={(receiveObjectShadows) => patchFog({ receiveObjectShadows })}
          />
          <ToggleField
            label="Sombras das Nuvens"
            checked={fog.receiveCloudShadows}
            onChange={(receiveCloudShadows) => patchFog({ receiveCloudShadows })}
          />
        </div>
        <ToggleField
          label="Interagir com God Rays"
          checked={fog.affectGodRays}
          onChange={(affectGodRays) => patchFog({ affectGodRays })}
        />
        <SliderField
          label="Espalhamento (Scattering)"
          value={fog.scattering}
          min={0}
          max={3}
          step={0.05}
          onChange={(scattering) => patchFog({ scattering })}
        />
        <SliderField
          label="Anisotropia (Fase g)"
          tooltip="Espalhamento direcional à frente em direção ao Sol."
          value={fog.anisotropy}
          min={-0.3}
          max={0.92}
          step={0.01}
          onChange={(anisotropy) => patchFog({ anisotropy })}
        />
        <SliderField
          label="Múltiplo Espalhamento"
          value={fog.multipleScattering}
          min={0}
          max={1.5}
          step={0.02}
          onChange={(multipleScattering) => patchFog({ multipleScattering })}
        />
      </CollapsibleSection>

      {/* 9. Desempenho */}
      <CollapsibleSection title="Desempenho" defaultOpen={false}>
        <SelectField<FogQualityPreset>
          label="Qualidade do Volume"
          value={fog.qualityPreset}
          options={[
            { value: 'low', label: 'Baixo' },
            { value: 'medium', label: 'Médio' },
            { value: 'high', label: 'Alto' },
            { value: 'ultra', label: 'Ultra' },
            { value: 'gtx1650Optimized', label: 'GTX 1650 Otimizado' },
          ]}
          onChange={(qualityPreset) => patchFog({ qualityPreset })}
        />
        <ToggleField
          label="Reprojeção Temporal (TAA Froxel)"
          checked={fog.temporalReprojection}
          onChange={(temporalReprojection) => patchFog({ temporalReprojection })}
        />
      </CollapsibleSection>

      {/* 10. Qualidade Volumétrica Avançada (Compartilhada) */}
      <AdvancedVolumetricQualitySection defaultOpen={false} />
    </div>
  )
}
