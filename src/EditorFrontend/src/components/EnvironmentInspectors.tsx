import { useState, type ReactNode } from 'react'
import { ChevronDown, ChevronRight, Cloud, RotateCcw, Sliders, SunDim } from 'lucide-react'
import { useEngineStore } from '../store/useEngineStore'
import type {
  AmbientOcclusionMode,
  CloudQualityPreset,
  CloudRenderResolution,
  CloudType,
  GlobalIlluminationMode,
  LightingMode,
  PrimitiveComponentData,
  ShadowFilterMode,
  ToneMappingOperator,
  ExposureMode,
  VolumetricLightingPreset,
  VolumetricQualityPreset,
  WeatherPreset,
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
  onChange,
}: {
  label: string
  tooltip?: string
  value: number
  min: number
  max: number
  step: number
  unit?: string
  onChange: (next: number) => void
}) {
  return (
    <div title={tooltip} className="space-y-1">
      <div className="flex items-center justify-between gap-2 text-[11px]">
        <span className="text-[#98A2B3] truncate">{label}</span>
        <div className="flex items-center gap-1">
          <input
            type="number"
            min={min}
            max={max}
            step={step}
            value={Number(value.toFixed(4))}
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
        value={Math.min(max, Math.max(min, value))}
        onChange={(e) => onChange(Number(e.target.value))}
        className="w-full h-1.5 accent-[#3B82F6] cursor-pointer"
      />
    </div>
  )
}

export function SkyAtmosphereInspector() {
  const { scene, updateEnvironment, resetEarthDefaults } = useEngineStore()
  if (!scene) return null
  const atmo = scene.environment.atmosphere

  const patchAtmo = (patch: Partial<typeof atmo>) => {
    updateEnvironment({ atmosphere: { ...atmo, ...patch } })
  }

  return (
    <div className="space-y-3 text-[12px]">
      <div className="flex items-center justify-between pb-2 border-b border-white/[0.07]">
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={atmo.enabled}
            onChange={(e) => patchAtmo({ enabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span className="font-medium text-[#E6EAF2]">Atmosfera Ativada</span>
        </label>

        <button
          onClick={() => resetEarthDefaults()}
          title="Restaura os coeficientes físicos padrão da atmosfera terrestre"
          className="h-6.5 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[11px] text-[#93C5FD] flex items-center gap-1 cursor-pointer"
        >
          <RotateCcw className="w-3 h-3" />
          <span>Restaurar Padrões da Terra</span>
        </button>
      </div>

      <div className="space-y-2.5">
        <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
          Espalhamento Rayleigh e Mie
        </div>

        <SliderField
          label="Dispersão Rayleigh (Azul)"
          tooltip="Controla a intensidade do espalhamento molecular responsável pelo azul do céu."
          value={atmo.rayleighScattering.z * 1000}
          min={1}
          max={80}
          step={0.5}
          onChange={(v) =>
            patchAtmo({
              rayleighScattering: {
                x: (v / 33.1) * 5.802e-3,
                y: (v / 33.1) * 13.558e-3,
                z: v * 1e-3,
              },
            })
          }
        />

        <SliderField
          label="Densidade Rayleigh (Escala)"
          tooltip="Altura de escala exponencial da densidade do ar em quilômetros."
          value={atmo.rayleighDensityKm}
          min={2}
          max={20}
          step={0.5}
          unit="km"
          onChange={(v) => patchAtmo({ rayleighDensityKm: v })}
        />

        <SliderField
          label="Dispersão Mie (Aerossóis)"
          tooltip="Espalhamento por partículas e neblina ao redor do sol e horizonte."
          value={atmo.mieScattering * 1000}
          min={0.1}
          max={30}
          step={0.2}
          onChange={(v) => patchAtmo({ mieScattering: v * 1e-3 })}
        />

        <SliderField
          label="Absorção Mie"
          tooltip="Absorção luminosa por partículas atmosféricas."
          value={atmo.mieAbsorption * 1000}
          min={0.1}
          max={30}
          step={0.2}
          onChange={(v) => patchAtmo({ mieAbsorption: v * 1e-3 })}
        />

        <SliderField
          label="Anisotropia Mie (Fase g)"
          tooltip="Direcionalidade da dispersão Mie em direção ao disco solar (0 = isotrópico, 0,85 = halo intenso)."
          value={atmo.mieAnisotropy}
          min={0}
          max={0.95}
          step={0.01}
          onChange={(v) => patchAtmo({ mieAnisotropy: v })}
        />

        <SliderField
          label="Absorção por Ozônio (Verde)"
          tooltip="Absorção na camada de ozônio que preserva o azul profundo no zênite ao entardecer."
          value={atmo.ozoneAbsorption.y * 1000}
          min={0}
          max={10}
          step={0.1}
          onChange={(v) =>
            patchAtmo({
              ozoneAbsorption: {
                x: (v / 1.881) * 0.65e-3,
                y: v * 1e-3,
                z: (v / 1.881) * 0.085e-3,
              },
            })
          }
        />

        <SliderField
          label="Altura da Atmosfera"
          tooltip="Altitude máxima da camada atmosférica simulada acima do planeta."
          value={atmo.atmosphereHeightKm}
          min={30}
          max={160}
          step={5}
          unit="km"
          onChange={(v) => patchAtmo({ atmosphereHeightKm: v })}
        />

        <SliderField
          label="Perspectiva Aérea"
          tooltip="Intensidade do espalhamento atmosférico sobre terrenos e objetos distantes."
          value={atmo.aerialPerspective}
          min={0}
          max={2.5}
          step={0.05}
          onChange={(v) => patchAtmo({ aerialPerspective: v })}
        />

        <SliderField
          label="Intensidade do Céu"
          tooltip="Multiplicador de luminância da cúpula atmosférica."
          value={atmo.skyIntensity}
          min={0.1}
          max={3.0}
          step={0.05}
          onChange={(v) => patchAtmo({ skyIntensity: v })}
        />

        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">
            Qualidade das LUTs do Céu
          </label>
          <select
            value={atmo.skyQuality}
            onChange={(e) => patchAtmo({ skyQuality: Number(e.target.value) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] focus:outline-none focus:border-[#3B82F6]"
          >
            <option value={1}>Otimizada (16 passos)</option>
            <option value={2}>Alta (24 passos)</option>
            <option value={3}>Ultra (36 passos)</option>
          </select>
        </div>

        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">
            Albedo do Solo (Multi-Scattering)
          </label>
          <div className="grid grid-cols-3 gap-1.5 text-[11px] tabular-nums">
            {(['x', 'y', 'z'] as const).map((k, idx) => (
              <input
                key={k}
                type="number"
                min={0}
                max={1}
                step={0.05}
                value={Number(atmo.groundAlbedo[k].toFixed(2))}
                aria-label={`Albedo ${idx}`}
                onChange={(e) =>
                  patchAtmo({
                    groundAlbedo: { ...atmo.groundAlbedo, [k]: Number(e.target.value) || 0 },
                  })
                }
                className="h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08]"
              />
            ))}
          </div>
        </div>
      </div>
    </div>
  )
}

function SunDirectionGizmo({ elevation, azimuth }: { elevation: number; azimuth: number }) {
  const elRad = (elevation * Math.PI) / 180
  const azRad = (azimuth * Math.PI) / 180
  const r = 34 * Math.cos(elRad)
  const sx = 46 + r * Math.sin(azRad)
  const sy = 46 - 30 * Math.sin(elRad) + r * Math.cos(azRad) * 0.32

  return (
    <div className="rounded bg-[#111318] border border-white/[0.08] p-2.5 flex items-center gap-3">
      <svg width="92" height="92" viewBox="0 0 92 92" className="shrink-0">
        <circle cx="46" cy="46" r="36" fill="none" stroke="rgba(255,255,255,0.12)" strokeWidth="1" />
        <ellipse cx="46" cy="46" rx="36" ry="12" fill="none" stroke="rgba(255,255,255,0.15)" strokeDasharray="2 2" />
        <line x1="46" y1="46" x2={sx} y2={sy} stroke="#FBBF24" strokeWidth="1.6" />
        <circle cx="46" cy="46" r="2.5" fill="#60A5FA" />
        <circle cx={sx} cy={sy} r="5.5" fill="#FDE047" stroke="#F59E0B" strokeWidth="1.2" />
      </svg>
      <div className="text-[11px] space-y-1 text-[#98A2B3] tabular-nums">
        <div className="font-semibold text-[#E6EAF2]">Direção Solar</div>
        <div>Elevação: {elevation.toFixed(1)}°</div>
        <div>Azimute: {azimuth.toFixed(1)}°</div>
      </div>
    </div>
  )
}

export function SunInspector() {
  const { scene, updateEnvironment } = useEngineStore()
  if (!scene) return null
  const sun = scene.environment.sun
  const pp = scene.environment.postProcessing

  const patchSun = (patch: Partial<typeof sun>) => {
    updateEnvironment({ sun: { ...sun, ...patch } })
  }
  const patchPp = (patch: Partial<typeof pp>) => {
    updateEnvironment({ postProcessing: { ...pp, ...patch } })
  }

  return (
    <div className="space-y-3 text-[12px]">
      <div className="flex items-center justify-between pb-2 border-b border-white/[0.07]">
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={sun.enabled}
            onChange={(e) => patchSun({ enabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span className="font-medium text-[#E6EAF2]">Luz Solar Ativada</span>
        </label>
      </div>

      <SunDirectionGizmo elevation={sun.elevationDegrees} azimuth={sun.azimuthDegrees} />

      <SliderField
        label="Elevação Solar"
        tooltip="Ângulo do sol acima do horizonte em graus."
        value={sun.elevationDegrees}
        min={-5}
        max={90}
        step={0.5}
        unit="°"
        onChange={(v) => patchSun({ elevationDegrees: v })}
      />

      <SliderField
        label="Azimute Solar"
        tooltip="Rotação horizontal da direção solar em graus."
        value={sun.azimuthDegrees}
        min={0}
        max={360}
        step={1}
        unit="°"
        onChange={(v) => patchSun({ azimuthDegrees: v })}
      />

      <SliderField
        label="Intensidade Física (Lux)"
        tooltip="Iluminância direta solar em lux (dia claro terrestre ~95.000 lx, calibrada com EV100)."
        value={sun.intensityLux}
        min={1000}
        max={150000}
        step={1000}
        unit="lx"
        onChange={(v) => patchSun({ intensityLux: v })}
      />

      <SliderField
        label="Temperatura de Cor"
        tooltip="Temperatura física do corpo negro solar em Kelvin."
        value={sun.temperatureKelvin}
        min={2000}
        max={10000}
        step={100}
        unit="K"
        onChange={(v) => patchSun({ temperatureKelvin: v })}
      />

      <SliderField
        label="Diâmetro Angular do Sol"
        tooltip="Tamanho angular do disco solar no céu (padrão real terrestre: 0,53°)."
        value={sun.angularDiameterDegrees}
        min={0.2}
        max={3.0}
        step={0.05}
        unit="°"
        onChange={(v) => patchSun({ angularDiameterDegrees: v })}
      />

      <div className="pt-2 border-t border-white/[0.07] space-y-2.5">
        <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
          Renderização Solar e Bloom HDR
        </div>

        <SliderField
          label="Halo Atmosférico (Mie)"
          tooltip="Intensidade da auréola luminosa ao redor do sol gerada por espalhamento Mie."
          value={sun.atmosphericHalo}
          min={0}
          max={2.5}
          step={0.05}
          onChange={(v) => patchSun({ atmosphericHalo: v })}
        />

        <SliderField
          label="Escurecimento de Borda (Limb Darkening)"
          tooltip="Variação espectral natural entre o centro brilhante e a borda do disco solar."
          value={sun.limbDarkening}
          min={0}
          max={1.0}
          step={0.05}
          onChange={(v) => patchSun({ limbDarkening: v })}
        />

        <div className="flex items-center justify-between gap-2 text-[12px]">
          <label className="flex items-center gap-2 cursor-pointer">
            <input
              type="checkbox"
              checked={sun.cloudOcclusion}
              onChange={(e) => patchSun({ cloudOcclusion: e.target.checked })}
              className="accent-[#3B82F6]"
            />
            <span>Oclusão por Nuvens</span>
          </label>
          <label className="flex items-center gap-2 cursor-pointer">
            <input
              type="checkbox"
              checked={pp.bloomEnabled}
              onChange={(e) => patchPp({ bloomEnabled: e.target.checked })}
              className="accent-[#3B82F6]"
            />
            <span>Bloom HDR</span>
          </label>
        </div>

        <SliderField
          label="Intensidade do Bloom"
          tooltip="Força do brilho suave HDR conservador de energia."
          value={pp.bloomIntensity}
          min={0}
          max={1.0}
          step={0.02}
          onChange={(v) => patchPp({ bloomIntensity: v })}
        />

        <SliderField
          label="Raio do Bloom"
          tooltip="Espalhamento do filtro de bloom na cadeia HDR."
          value={pp.bloomRadius}
          min={0.25}
          max={2.5}
          step={0.05}
          onChange={(v) => patchPp({ bloomRadius: v })}
        />
      </div>

      <div className="pt-2 border-t border-white/[0.07] space-y-2.5">
        <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
          Sombras (Cascaded Shadow Maps)
        </div>

        <label className="flex items-center gap-2 cursor-pointer text-[12px]">
          <input
            type="checkbox"
            checked={sun.castShadows}
            onChange={(e) => patchSun({ castShadows: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Projetar Sombras</span>
        </label>

        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Modo de Iluminação</label>
          <select
            value={sun.lightingMode}
            onChange={(e) => patchSun({ lightingMode: e.target.value as LightingMode })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
          >
            <option value="realtime">Tempo Real</option>
            <option value="baked">Pré-Calculada (Baked)</option>
            <option value="mixed">Mista (Mixed)</option>
          </select>
        </div>

        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Filtro de Sombra</label>
            <select
              value={sun.shadowFilter}
              onChange={(e) => patchSun({ shadowFilter: e.target.value as ShadowFilterMode })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
            >
              <option value="pcf">PCF Suave</option>
              <option value="pcss">PCSS (Penumbra)</option>
            </select>
          </div>
          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Resolução/Cascata</label>
            <select
              value={sun.shadowResolution}
              onChange={(e) => patchSun({ shadowResolution: Number(e.target.value) })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px] tabular-nums"
            >
              <option value={512}>512 × 512</option>
              <option value={1024}>1024 × 1024</option>
              <option value={2048}>2048 × 2048</option>
              <option value={4096}>4096 × 4096</option>
            </select>
          </div>
        </div>

        <SliderField
          label="Número de Cascatas"
          value={sun.cascadeCount}
          min={1}
          max={4}
          step={1}
          onChange={(v) => patchSun({ cascadeCount: Math.round(v) })}
        />

        <SliderField
          label="Distância Máxima de Sombra"
          value={sun.shadowDistance}
          min={50}
          max={1500}
          step={10}
          unit="m"
          onChange={(v) => patchSun({ shadowDistance: v })}
        />

        <SliderField
          label="Intensidade da Sombra"
          value={sun.shadowStrength}
          min={0}
          max={1}
          step={0.05}
          onChange={(v) => patchSun({ shadowStrength: v })}
        />

        <SliderField
          label="Suavidade"
          value={sun.shadowSoftness}
          min={0.4}
          max={3.5}
          step={0.1}
          onChange={(v) => patchSun({ shadowSoftness: v })}
        />

        <SliderField
          label="Viés de Profundidade (Bias)"
          value={sun.shadowBias}
          min={0.0001}
          max={0.005}
          step={0.0001}
          onChange={(v) => patchSun({ shadowBias: v })}
        />

        <SliderField
          label="Viés Normal (Normal Bias)"
          value={sun.normalBias}
          min={0}
          max={0.2}
          step={0.005}
          onChange={(v) => patchSun({ normalBias: v })}
        />
      </div>
    </div>
  )
}

export function SkyLightInspector() {
  const { scene, updateEnvironment, setModal } = useEngineStore()
  if (!scene) return null
  const gi = scene.environment.globalIllumination
  const ao = scene.environment.ambientOcclusion

  return (
    <div className="space-y-3 text-[12px]">
      <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
        Iluminação Global e IBL do Céu
      </div>

      <div>
        <label className="block text-[11px] text-[#98A2B3] mb-1">Modo de Iluminação Global</label>
        <select
          value={gi.mode}
          onChange={(e) =>
            updateEnvironment({ globalIllumination: { ...gi, mode: e.target.value as GlobalIlluminationMode } })
          }
          className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
        >
          <option value="off">Desligado</option>
          <option value="skyIrradiance">Irradiância do Céu (SH + IBL)</option>
          <option value="bakedProbes">Sondas Pré-Calculadas (Probes)</option>
          <option value="ssgi">SSGI (Iluminação em Espaço de Tela)</option>
          <option value="hybrid">Híbrido (Céu + Sondas/SSGI)</option>
        </select>
      </div>

      <SliderField
        label="Intensidade da Irradiância do Céu"
        value={gi.skyIrradianceIntensity}
        min={0}
        max={3}
        step={0.05}
        onChange={(v) => updateEnvironment({ globalIllumination: { ...gi, skyIrradianceIntensity: v } })}
      />

      <SliderField
        label="Intensidade dos Rebotes"
        value={gi.bounceIntensity}
        min={0}
        max={2.5}
        step={0.05}
        onChange={(v) => updateEnvironment({ globalIllumination: { ...gi, bounceIntensity: v } })}
      />

      <div className="pt-2 border-t border-white/[0.07] space-y-2.5">
        <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
          Oclusão Ambiental (SSAO / GTAO)
        </div>
        <select
          value={ao.mode}
          onChange={(e) =>
            updateEnvironment({ ambientOcclusion: { ...ao, mode: e.target.value as AmbientOcclusionMode } })
          }
          className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
        >
          <option value="off">Desligado</option>
          <option value="ssao">SSAO (Padrão)</option>
          <option value="gtao">GTAO (Alta Qualidade XeGTAO)</option>
        </select>

        <SliderField
          label="Raio da Oclusão"
          value={ao.radius}
          min={0.3}
          max={5.0}
          step={0.1}
          unit="m"
          onChange={(v) => updateEnvironment({ ambientOcclusion: { ...ao, radius: v } })}
        />

        <SliderField
          label="Intensidade da Oclusão"
          value={ao.intensity}
          min={0}
          max={2.5}
          step={0.05}
          onChange={(v) => updateEnvironment({ ambientOcclusion: { ...ao, intensity: v } })}
        />
      </div>

      <button
        onClick={() => setModal('lightingSettings', 'gi')}
        className="w-full h-7.5 rounded bg-[#232833] hover:bg-[#3B82F6] border border-white/[0.08] text-[12px] font-medium flex items-center justify-center gap-1.5 cursor-pointer transition-colors"
      >
        <Sliders className="w-3.5 h-3.5" />
        <span>Abrir Configurações de Iluminação</span>
      </button>
    </div>
  )
}

export function PostProcessingInspector() {
  const { scene, updateEnvironment } = useEngineStore()
  if (!scene) return null
  const pp = scene.environment.postProcessing

  const patchPp = (patch: Partial<typeof pp>) => {
    updateEnvironment({ postProcessing: { ...pp, ...patch } })
  }

  return (
    <div className="space-y-3 text-[12px]">
      <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
        Exposição HDR e Tone Mapping
      </div>

      <div>
        <label className="block text-[11px] text-[#98A2B3] mb-1">Modo de Exposição</label>
        <select
          value={pp.exposureMode}
          onChange={(e) => patchPp({ exposureMode: e.target.value as ExposureMode })}
          className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
        >
          <option value="manual">Exposição Manual (EV100)</option>
          <option value="auto">Exposição Automática (Histograma)</option>
        </select>
      </div>

      {pp.exposureMode === 'manual' ? (
        <SliderField
          label="EV100 Manual"
          tooltip="Valor de exposição fotográfica EV100 (14,2 = luz do dia clara)."
          value={pp.manualEv100}
          min={6}
          max={18}
          step={0.1}
          onChange={(v) => patchPp({ manualEv100: v })}
        />
      ) : (
        <>
          <SliderField
            label="EV100 Mínimo"
            value={pp.autoExposureMinEv}
            min={4}
            max={15}
            step={0.2}
            onChange={(v) => patchPp({ autoExposureMinEv: v })}
          />
          <SliderField
            label="EV100 Máximo"
            value={pp.autoExposureMaxEv}
            min={10}
            max={20}
            step={0.2}
            onChange={(v) => patchPp({ autoExposureMaxEv: v })}
          />
          <SliderField
            label="Velocidade de Adaptação"
            value={pp.adaptationSpeed}
            min={0.2}
            max={6.0}
            step={0.2}
            onChange={(v) => patchPp({ adaptationSpeed: v })}
          />
        </>
      )}

      <div>
        <label className="block text-[11px] text-[#98A2B3] mb-1">Operador de Tone Mapping</label>
        <select
          value={pp.toneMapper}
          onChange={(e) => patchPp({ toneMapper: e.target.value as ToneMappingOperator })}
          className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[12px]"
        >
          <option value="acesFilmic">ACES Fílmico</option>
          <option value="neutralFilmic">Fílmico Neutro (Khronos PBR)</option>
        </select>
      </div>

      <SliderField
        label="Balanço de Branco (Kelvin)"
        value={pp.whiteBalanceTemperatureK}
        min={2500}
        max={10000}
        step={100}
        unit="K"
        onChange={(v) => patchPp({ whiteBalanceTemperatureK: v })}
      />

      <SliderField
        label="Matiz (Verde / Magenta)"
        value={pp.whiteBalanceTint}
        min={-1}
        max={1}
        step={0.05}
        onChange={(v) => patchPp({ whiteBalanceTint: v })}
      />

      <div className="pt-2 border-t border-white/[0.07] space-y-2.5">
        <div className="flex items-center justify-between">
          <span className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
            Bloom HDR
          </span>
          <label className="flex items-center gap-1.5 text-[11px] cursor-pointer">
            <input
              type="checkbox"
              checked={pp.bloomEnabled}
              onChange={(e) => patchPp({ bloomEnabled: e.target.checked })}
              className="accent-[#3B82F6]"
            />
            <span>Ativado</span>
          </label>
        </div>

        <SliderField
          label="Intensidade do Bloom"
          value={pp.bloomIntensity}
          min={0}
          max={1.0}
          step={0.02}
          onChange={(v) => patchPp({ bloomIntensity: v })}
        />
        <SliderField
          label="Limiar HDR (Threshold)"
          value={pp.bloomThreshold}
          min={0.2}
          max={6.0}
          step={0.1}
          onChange={(v) => patchPp({ bloomThreshold: v })}
        />
        <SliderField
          label="Raio do Bloom"
          value={pp.bloomRadius}
          min={0.25}
          max={2.5}
          step={0.05}
          onChange={(v) => patchPp({ bloomRadius: v })}
        />
      </div>
    </div>
  )
}

export function VolumetricCloudsInspector() {
  const { scene, updateEnvironment, applyWeatherPreset, applyCloudQualityPreset, resetCloudDefaults } = useEngineStore()
  if (!scene || !scene.environment.volumetricClouds) return null
  const c = scene.environment.volumetricClouds

  const patchCloud = (patch: Partial<typeof c>) => {
    updateEnvironment({ volumetricClouds: { ...c, ...patch } })
  }

  return (
    <div className="space-y-2.5 text-[12px]">
      <div className="flex items-center justify-between pb-2 border-b border-white/[0.07]">
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={c.enabled}
            onChange={(e) => patchCloud({ enabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <Cloud className="w-3.5 h-3.5 text-[#60A5FA]" />
          <span className="font-medium text-[#E6EAF2]">Nuvens Volumétricas</span>
        </label>

        <button
          onClick={() => resetCloudDefaults()}
          title="Restaura os parâmetros padrão das nuvens volumétricas"
          className="h-6.5 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[11px] text-[#93C5FD] flex items-center gap-1 cursor-pointer"
        >
          <RotateCcw className="w-3 h-3" />
          <span>Restaurar Padrões</span>
        </button>
      </div>

      <CollapsibleSection title="Geral" defaultOpen>
        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Clima (Predefinição)</label>
            <select
              value={c.weatherPreset}
              onChange={(e) => applyWeatherPreset(e.target.value as WeatherPreset)}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
            >
              <option value="clearSky">Céu Limpo</option>
              <option value="fewClouds">Poucas Nuvens</option>
              <option value="partlyCloudy">Parcialmente Nublado</option>
              <option value="mostlyCloudy">Muito Nublado</option>
              <option value="overcast">Encoberto</option>
              <option value="toweringCumulus">Cumulus Altos</option>
            </select>
          </div>

          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Tipo de Nuvem</label>
            <select
              value={c.cloudType}
              onChange={(e) => patchCloud({ cloudType: e.target.value as CloudType })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
            >
              <option value="cumulus">Cumulus</option>
              <option value="stratocumulus">Stratocumulus</option>
              <option value="stratus">Stratus</option>
              <option value="cumulonimbus">Cumulonimbus</option>
            </select>
          </div>
        </div>

        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Qualidade Volumétrica</label>
            <select
              value={c.qualityPreset}
              onChange={(e) => applyCloudQualityPreset(e.target.value as CloudQualityPreset)}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#93C5FD]"
            >
              <option value="low">Baixo</option>
              <option value="medium">Médio</option>
              <option value="high">Alto</option>
              <option value="ultra">Ultra</option>
              <option value="gtx1650Optimized">GTX 1650 Otimizado</option>
            </select>
          </div>

          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Semente (Seed)</label>
            <input
              type="number"
              value={c.seed}
              onChange={(e) => patchCloud({ seed: Math.round(Number(e.target.value) || 0) })}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] tabular-nums"
            />
          </div>
        </div>
      </CollapsibleSection>

      <CollapsibleSection title="Forma e Cobertura" defaultOpen>
        <SliderField label="Cobertura" tooltip="Porcentagem de cobertura de nuvens no céu." value={c.coverage} min={0} max={1} step={0.02} onChange={(v) => patchCloud({ coverage: v })} />
        <SliderField label="Densidade" tooltip="Coeficiente de densidade óptica das nuvens." value={c.density} min={0.005} max={0.14} step={0.002} onChange={(v) => patchCloud({ density: v })} />
        <SliderField label="Escala Forma Base" value={c.baseShapeScale} min={0.25} max={3.0} step={0.05} onChange={(v) => patchCloud({ baseShapeScale: v })} />
        <SliderField label="Escala de Detalhes" value={c.detailScale} min={0.25} max={3.0} step={0.05} onChange={(v) => patchCloud({ detailScale: v })} />
        <SliderField label="Erosão das Bordas" tooltip="Intensidade da erosão Worley 3D para bordas orgânicas." value={c.erosionStrength} min={0} max={0.75} step={0.02} onChange={(v) => patchCloud({ erosionStrength: v })} />
        <SliderField label="Turbulência (Curl)" value={c.turbulence} min={0} max={1.0} step={0.02} onChange={(v) => patchCloud({ turbulence: v })} />
        <SliderField label="Escala Weather Map" value={c.weatherMapScale} min={0.25} max={3.0} step={0.05} onChange={(v) => patchCloud({ weatherMapScale: v })} />
      </CollapsibleSection>

      <CollapsibleSection title="Atmosfera e Camada" defaultOpen={false}>
        <SliderField label="Altitude Base" unit="m" value={c.baseAltitudeMeters} min={400} max={4000} step={50} onChange={(v) => patchCloud({ baseAltitudeMeters: v })} />
        <SliderField label="Altitude Topo" unit="m" value={c.topAltitudeMeters} min={1200} max={9000} step={50} onChange={(v) => patchCloud({ topAltitudeMeters: Math.max(v, c.baseAltitudeMeters + 250) })} />
        <div className="text-[11px] text-[#98A2B3] flex justify-between">
          <span>Espessura da Camada:</span>
          <span className="tabular-nums text-[#E6EAF2]">{Math.max(250, c.topAltitudeMeters - c.baseAltitudeMeters).toFixed(0)} m</span>
        </div>
        <SliderField label="Distância Máxima" unit="m" value={c.maxRenderDistanceMeters} min={10000} max={90000} step={1000} onChange={(v) => patchCloud({ maxRenderDistanceMeters: v })} />
      </CollapsibleSection>

      <CollapsibleSection title="Iluminação Volumétrica" defaultOpen={false}>
        <SliderField label="Espalhamento (Scattering)" value={c.scattering} min={0.2} max={2.5} step={0.05} onChange={(v) => patchCloud({ scattering: v })} />
        <SliderField label="Absorção" value={c.absorption} min={0} max={0.2} step={0.005} onChange={(v) => patchCloud({ absorption: v })} />
        <SliderField label="Extinção" value={c.extinction} min={0.2} max={2.5} step={0.05} onChange={(v) => patchCloud({ extinction: v })} />
        <SliderField label="Dispersão Frontal (HG g+)" value={c.forwardScattering} min={0.1} max={0.92} step={0.02} onChange={(v) => patchCloud({ forwardScattering: v })} />
        <SliderField label="Retro-espalhamento (HG g-)" value={c.backScattering} min={-0.75} max={-0.05} step={0.02} onChange={(v) => patchCloud({ backScattering: v })} />
        <SliderField label="Múltiplo Espalhamento" value={c.multipleScattering} min={0} max={1.0} step={0.05} onChange={(v) => patchCloud({ multipleScattering: v })} />
        <SliderField label="Contribuição Ambiente (Céu)" value={c.ambientContribution} min={0} max={1.2} step={0.05} onChange={(v) => patchCloud({ ambientContribution: v })} />
        <SliderField label="Silver Lining (Bordas Solares)" value={c.silverLining} min={0} max={1.5} step={0.05} onChange={(v) => patchCloud({ silverLining: v })} />
      </CollapsibleSection>

      <CollapsibleSection title="Vento e Movimento" defaultOpen={false}>
        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input type="checkbox" checked={c.animationEnabled} onChange={(e) => patchCloud({ animationEnabled: e.target.checked })} className="accent-[#3B82F6]" />
          <span>Animação de Vento Ativada</span>
        </label>
        <SliderField label="Direção do Vento" unit="°" value={c.windDirectionDegrees} min={0} max={360} step={5} onChange={(v) => patchCloud({ windDirectionDegrees: v })} />
        <SliderField label="Velocidade do Vento" unit="m/s" value={c.windSpeedMps} min={0} max={35} step={0.5} onChange={(v) => patchCloud({ windSpeedMps: v })} />
        <SliderField label="Velocidade dos Detalhes" value={c.detailAnimationSpeed} min={0} max={3.0} step={0.1} onChange={(v) => patchCloud({ detailAnimationSpeed: v })} />
      </CollapsibleSection>

      <CollapsibleSection title="Sombras das Nuvens" defaultOpen={false}>
        <div className="flex items-center justify-between gap-2 text-[11px]">
          <label className="flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={c.selfShadowing} onChange={(e) => patchCloud({ selfShadowing: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Auto-Sombra Interna</span>
          </label>
          <label className="flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={c.cloudShadowsEnabled} onChange={(e) => patchCloud({ cloudShadowsEnabled: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Sombras no Terreno</span>
          </label>
        </div>
        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Resolução Cloud Shadow Map</label>
          <select value={c.shadowResolution} onChange={(e) => patchCloud({ shadowResolution: Number(e.target.value) })} className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] tabular-nums">
            <option value={256}>256 × 256</option>
            <option value={512}>512 × 512</option>
            <option value={1024}>1024 × 1024</option>
          </select>
        </div>
        <SliderField label="Distância das Sombras" unit="m" value={c.shadowDistanceMeters} min={400} max={6000} step={100} onChange={(v) => patchCloud({ shadowDistanceMeters: v })} />
        <SliderField label="Intensidade da Sombra" value={c.shadowIntensity} min={0} max={1.0} step={0.05} onChange={(v) => patchCloud({ shadowIntensity: v })} />
        <SliderField label="Taxa de Atualização (Frames)" value={c.shadowUpdateRate} min={1} max={8} step={1} onChange={(v) => patchCloud({ shadowUpdateRate: Math.round(v) })} />
      </CollapsibleSection>

      <CollapsibleSection title="Desempenho e Otimização" defaultOpen={false}>
        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Resolução de Renderização</label>
          <select value={c.renderResolution} onChange={(e) => patchCloud({ renderResolution: e.target.value as CloudRenderResolution })} className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]">
            <option value="quarter">Um Quarto (1/4 Res - Máx. FPS)</option>
            <option value="half">Meia Resolução (1/2 Res)</option>
            <option value="full">Resolução Completa (1/1 Res)</option>
          </select>
        </div>
        <SliderField label="Passos Primários (Raymarch)" value={c.primaryRaySteps} min={16} max={144} step={4} onChange={(v) => patchCloud({ primaryRaySteps: Math.round(v) })} />
        <SliderField label="Passos de Luz (Self-Shadow)" value={c.lightRaySteps} min={2} max={16} step={1} onChange={(v) => patchCloud({ lightRaySteps: Math.round(v) })} />
        <div className="space-y-1.5 pt-1 text-[11px]">
          <label className="flex items-center gap-2 cursor-pointer">
            <input type="checkbox" checked={c.temporalReprojection} onChange={(e) => patchCloud({ temporalReprojection: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Reprojeção Temporal (Estabilidade)</span>
          </label>
          <label className="flex items-center gap-2 cursor-pointer">
            <input type="checkbox" checked={c.emptySpaceSkipping} onChange={(e) => patchCloud({ emptySpaceSkipping: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Pulo de Espaço Vazio (Empty Space Skipping)</span>
          </label>
          <label className="flex items-center gap-2 cursor-pointer">
            <input type="checkbox" checked={c.adaptiveSampling} onChange={(e) => patchCloud({ adaptiveSampling: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Amostragem Adaptativa por Distância</span>
          </label>
        </div>
      </CollapsibleSection>
    </div>
  )
}

export function VolumetricLightingInspector() {
  const {
    scene,
    updateEnvironment,
    applyVolumetricPreset,
    applyVolumetricQualityPreset,
    resetVolumetricDefaults,
  } = useEngineStore()
  if (!scene || !scene.environment.volumetricLighting) return null
  const v = scene.environment.volumetricLighting

  const patchVol = (patch: Partial<typeof v>) => {
    updateEnvironment({ volumetricLighting: { ...v, ...patch } })
  }

  return (
    <div className="space-y-2.5 text-[12px]">
      <div className="flex items-center justify-between pb-2 border-b border-white/[0.07]">
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={v.enabled}
            onChange={(e) => patchVol({ enabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <SunDim className="w-3.5 h-3.5 text-[#FBBF24]" />
          <span className="font-medium text-[#E6EAF2]">Iluminação Volumétrica</span>
        </label>

        <button
          onClick={() => resetVolumetricDefaults()}
          title="Restaura os parâmetros padrão de God Rays e Neblina de Altura"
          className="h-6.5 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[11px] text-[#93C5FD] flex items-center gap-1 cursor-pointer"
        >
          <RotateCcw className="w-3 h-3" />
          <span>Restaurar Padrões</span>
        </button>
      </div>

      <CollapsibleSection title="Geral" defaultOpen>
        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input
            type="checkbox"
            checked={v.godRaysEnabled}
            onChange={(e) => patchVol({ godRaysEnabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>God Rays Ativados (Raios Crepusculares)</span>
        </label>

        <div className="grid grid-cols-2 gap-2">
          <div>
            <label className="block text-[11px] text-[#98A2B3] mb-1">Predefinição Atmosférica</label>
            <select
              value={v.preset}
              onChange={(e) => applyVolumetricPreset(e.target.value as VolumetricLightingPreset)}
              className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
            >
              <option value="naturalDaylight">Luz do Dia Natural</option>
              <option value="cloudBreak">Raios entre Nuvens</option>
              <option value="realisticCloudGodRays">God Rays Realistas em Nuvens</option>
              <option value="morningAtmosphere">Atmosfera Matinal</option>
              <option value="goldenHour">Hora Dourada</option>
              <option value="forestLightShafts">Raios em Floresta</option>
              <option value="denseFog">Neblina Densa</option>
            </select>
          </div>

      <div className="space-y-1.5">
        <div className="text-[11px] font-medium text-[#CBD5E1]">Qualidade dos Froxels</div>
        <select
          value={v.qualityPreset}
          onChange={(e) => applyVolumetricQualityPreset(e.target.value as VolumetricQualityPreset)}
          className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#93C5FD]"
        >
          <option value="low">Baixo (120×64×64)</option>
          <option value="medium">Médio (160×90×64)</option>
          <option value="high">Alto (160×90×96)</option>
          <option value="ultra">Ultra (240×135×96)</option>
          <option value="gtx1650Optimized">GTX 1650 Otimizado (160×90×64)</option>
        </select>
      </div>
        </div>

        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input
            type="checkbox"
            checked={v.atmosphericLightShaftsEnabled ?? true}
            onChange={(e) => patchVol({ atmosphericLightShaftsEnabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Raios Atmosféricos Longa Distância (Far-Field)</span>
        </label>

        <SliderField
          label="Distância Near-Field (Froxels)"
          unit="m"
          tooltip="Alcance da grade de froxels próxima (colunas, árvores, construções e neblina baixa)."
          value={v.nearFieldDistanceMeters ?? 300}
          min={80}
          max={800}
          step={20}
          onChange={(val) => patchVol({ nearFieldDistanceMeters: val, volumetricDistanceMeters: val })}
        />

        <SliderField
          label="Distância Far-Field (Nuvens)"
          unit="m"
          tooltip="Alcance máximo dos feixes solares atmosféricos atravessando nuvens distantes."
          value={v.farFieldDistanceMeters ?? 6000}
          min={1000}
          max={12000}
          step={250}
          onChange={(val) => patchVol({ farFieldDistanceMeters: val })}
        />
      </CollapsibleSection>

      <CollapsibleSection title="Espalhamento Físico" defaultOpen>
        <SliderField label="Intensidade de Espalhamento" value={v.scatteringIntensity} min={0.1} max={4.0} step={0.05} onChange={(val) => patchVol({ scatteringIntensity: val })} />
        <SliderField label="Anisotropia (Fase HG)" tooltip="Direcionalidade frontal da luz nos raios solares (0 = isotrópico, 0,85 = feixes intensos)." value={v.anisotropy} min={-0.3} max={0.92} step={0.02} onChange={(val) => patchVol({ anisotropy: val })} />
        <SliderField label="Absorção" value={v.absorption} min={0} max={0.5} step={0.01} onChange={(val) => patchVol({ absorption: val })} />
        <SliderField label="Extinção" value={v.extinction} min={0.2} max={3.0} step={0.05} onChange={(val) => patchVol({ extinction: val })} />
        <SliderField label="Múltiplo Espalhamento" value={v.multipleScattering} min={0} max={1.0} step={0.05} onChange={(val) => patchVol({ multipleScattering: val })} />
        <SliderField label="Contribuição Ambiente (Céu)" value={v.ambientContribution} min={0} max={1.0} step={0.02} onChange={(val) => patchVol({ ambientContribution: val })} />
        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Albedo de Espalhamento (RGB)</label>
          <div className="grid grid-cols-3 gap-1.5 text-[11px] tabular-nums">
            {(['x', 'y', 'z'] as const).map((k, idx) => (
              <input
                key={k}
                type="number"
                min={0}
                max={1}
                step={0.05}
                value={Number(v.scatteringAlbedo[k].toFixed(2))}
                aria-label={`Albedo Volumétrico ${idx}`}
                onChange={(e) =>
                  patchVol({ scatteringAlbedo: { ...v.scatteringAlbedo, [k]: Number(e.target.value) || 0 } })
                }
                className="h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08]"
              />
            ))}
          </div>
        </div>
      </CollapsibleSection>

      <CollapsibleSection title="Neblina de Altura (Height Fog)" defaultOpen>
        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input
            type="checkbox"
            checked={v.heightFogEnabled}
            onChange={(e) => patchVol({ heightFogEnabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Neblina de Altura Ativada</span>
        </label>
        <SliderField label="Densidade Atmosférica" tooltip="Densidade base do meio participante (valores baixos mantêm visibilidade limpa com raios visíveis)." value={v.fogDensity} min={0.0002} max={0.03} step={0.0002} onChange={(val) => patchVol({ fogDensity: val })} />
        <SliderField label="Altura Base" unit="m" value={v.baseHeightMeters} min={-50} max={500} step={5} onChange={(val) => patchVol({ baseHeightMeters: val })} />
        <SliderField label="Decaimento por Altura" value={v.heightFalloff} min={0.001} max={0.08} step={0.001} onChange={(val) => patchVol({ heightFalloff: val })} />
        <SliderField label="Distância Máxima da Neblina" unit="m" value={v.maxFogDistanceMeters} min={50} max={1800} step={25} onChange={(val) => patchVol({ maxFogDistanceMeters: val })} />
      </CollapsibleSection>

      <CollapsibleSection title="Sombras Volumétricas" defaultOpen={false}>
        <div className="flex items-center justify-between gap-2 text-[11px]">
          <label className="flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={v.cloudShadowsEnabled} onChange={(e) => patchVol({ cloudShadowsEnabled: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Oclusão por Nuvens</span>
          </label>
          <label className="flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={v.objectShadowsEnabled} onChange={(e) => patchVol({ objectShadowsEnabled: e.target.checked })} className="accent-[#3B82F6]" />
            <span>Sombras de Objetos (CSM)</span>
          </label>
        </div>
        <SliderField label="Força das Sombras" value={v.shadowStrength} min={0} max={1.0} step={0.05} onChange={(val) => patchVol({ shadowStrength: val })} />
        <SliderField label="Contraste Sombra das Nuvens" tooltip="Realça a diferença entre regiões sombreadas pelas nuvens e os feixes luminosos nas aberturas." value={v.cloudShadowContrast ?? 1.65} min={0.4} max={3.2} step={0.05} onChange={(val) => patchVol({ cloudShadowContrast: val })} />
        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input type="checkbox" checked={v.shadowFiltering} onChange={(e) => patchVol({ shadowFiltering: e.target.checked })} className="accent-[#3B82F6]" />
          <span>Filtragem Suave das Sombras de Nuvem</span>
        </label>
      </CollapsibleSection>

      <CollapsibleSection title="Ruído de Densidade 3D" defaultOpen={false}>
        <label className="flex items-center gap-2 cursor-pointer text-[11px]">
          <input type="checkbox" checked={v.densityNoiseEnabled} onChange={(e) => patchVol({ densityNoiseEnabled: e.target.checked })} className="accent-[#3B82F6]" />
          <span>Variação Espacial Procedural Ativada</span>
        </label>
        <SliderField label="Escala do Ruído" value={v.noiseScale} min={0.002} max={0.08} step={0.002} onChange={(val) => patchVol({ noiseScale: val })} />
        <SliderField label="Intensidade" value={v.noiseStrength} min={0} max={0.8} step={0.02} onChange={(val) => patchVol({ noiseStrength: val })} />
        <SliderField label="Velocidade" value={v.noiseSpeed} min={0} max={4.0} step={0.1} onChange={(val) => patchVol({ noiseSpeed: val })} />
      </CollapsibleSection>

      <AdvancedVolumetricQualitySection defaultOpen={false} />
    </div>
  )
}

export function AdvancedVolumetricQualitySection({ defaultOpen = false }: { defaultOpen?: boolean }) {
  const {
    scene,
    updateEnvironment,
    applyVolumetricQualityPreset,
  } = useEngineStore()
  if (!scene || !scene.environment.volumetricLighting) return null
  const v = scene.environment.volumetricLighting

  const patchVol = (patch: Partial<typeof v>) => {
    updateEnvironment({ volumetricLighting: { ...v, ...patch } })
  }

  return (
    <CollapsibleSection title="Qualidade Volumétrica Avançada" defaultOpen={defaultOpen}>
      <div className="flex items-center justify-between gap-2">
        <div className="flex-1">
          <label className="block text-[11px] text-[#98A2B3] mb-1">Predefinição de Desempenho</label>
          <select
            value={v.qualityPreset}
            onChange={(e) => applyVolumetricQualityPreset(e.target.value as VolumetricQualityPreset)}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px] text-[#93C5FD]"
          >
            <option value="low">Low (120×64×64)</option>
            <option value="medium">Medium (160×90×64)</option>
            <option value="high">High (160×90×96)</option>
            <option value="ultra">Ultra (240×135×96)</option>
            <option value="gtx1650Optimized">GTX 1650 Otimizado (160×90×64)</option>
          </select>
        </div>
        <button
          type="button"
          onClick={() => applyVolumetricQualityPreset('gtx1650Optimized')}
          title="Restaura os parâmetros padrão recomendados para GTX 1650"
          className="mt-4 h-7 px-2 rounded bg-[#111318] hover:bg-[#232833] border border-white/[0.08] text-[11px] text-[#93C5FD] flex items-center gap-1 cursor-pointer shrink-0"
        >
          <RotateCcw className="w-3 h-3" />
          <span>Restaurar Padrões</span>
        </button>
      </div>

      <div className="grid grid-cols-3 gap-1.5 text-[11px]">
        <div>
          <label className="block text-[#98A2B3] mb-1">Froxels Largura</label>
          <input
            type="number"
            min={48}
            max={320}
            step={8}
            value={v.froxelWidth}
            onChange={(e) => patchVol({ froxelWidth: Math.min(320, Math.max(48, Math.round(Number(e.target.value) || 160))) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] tabular-nums"
          />
        </div>
        <div>
          <label className="block text-[#98A2B3] mb-1">Froxels Altura</label>
          <input
            type="number"
            min={32}
            max={180}
            step={4}
            value={v.froxelHeight}
            onChange={(e) => patchVol({ froxelHeight: Math.min(180, Math.max(32, Math.round(Number(e.target.value) || 90))) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] tabular-nums"
          />
        </div>
        <div>
          <label className="block text-[#98A2B3] mb-1">Fatias Z</label>
          <input
            type="number"
            min={24}
            max={128}
            step={8}
            value={v.depthSlices}
            onChange={(e) => patchVol({ depthSlices: Math.min(128, Math.max(24, Math.round(Number(e.target.value) || 64))) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] tabular-nums"
          />
        </div>
      </div>

      <div className="grid grid-cols-2 gap-2 text-[11px]">
        <div>
          <label className="block text-[#98A2B3] mb-1">Resolução Ruído 3D</label>
          <select
            value={v.noise3DResolution ?? 128}
            onChange={(e) => patchVol({ noise3DResolution: Number(e.target.value) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
          >
            <option value={64}>64³ (Mais Rápido)</option>
            <option value={128}>128³ (Detalhado)</option>
          </select>
        </div>
        <div>
          <label className="block text-[#98A2B3] mb-1">Interpolação</label>
          <select
            value={v.interpolationQuality ?? 2}
            onChange={(e) => patchVol({ interpolationQuality: Number(e.target.value) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
          >
            <option value={0}>Trilinear Direta</option>
            <option value={1}>Bilateral 5-Tap</option>
            <option value={2}>Bilateral Depth-Aware (9-Tap)</option>
          </select>
        </div>
      </div>

      <div className="grid grid-cols-2 gap-2 text-[11px]">
        <div>
          <label className="block text-[#98A2B3] mb-1">Qualidade Upsampling</label>
          <select
            value={v.highQualityUpsampling ? 'high' : 'standard'}
            onChange={(e) => patchVol({ highQualityUpsampling: e.target.value === 'high' })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
          >
            <option value="standard">Padrão</option>
            <option value="high">Alta Qualidade</option>
          </select>
        </div>
        <div>
          <label className="block text-[#98A2B3] mb-1">Integração Volumétrica</label>
          <select
            value={v.integrationQuality ?? 1}
            onChange={(e) => patchVol({ integrationQuality: Number(e.target.value) })}
            className="w-full h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.08] text-[11px]"
          >
            <option value={0}>Direta (Sem Filtro 3D)</option>
            <option value={1}>Filtro Espacial 3D + Exponencial</option>
          </select>
        </div>
      </div>

      <SliderField
        label="Suavização Espacial 3D"
        tooltip="Suaviza descontinuidades entre froxels vizinhos antes da integração front-to-back."
        value={v.spatialSmoothing ?? 0.72}
        min={0}
        max={1}
        step={0.02}
        onChange={(val) => patchVol({ spatialSmoothing: val })}
      />

      <div className="space-y-1.5 pt-1 text-[11px]">
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={v.temporalReprojection}
            onChange={(e) => patchVol({ temporalReprojection: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Reprojeção Temporal</span>
        </label>
        <SliderField
          label="Peso do Histórico Temporal"
          value={v.temporalBlend}
          min={0}
          max={0.9}
          step={0.02}
          onChange={(val) => patchVol({ temporalBlend: val })}
        />
        <label className="flex items-center gap-2 cursor-pointer">
          <input
            type="checkbox"
            checked={v.jitterEnabled}
            onChange={(e) => patchVol({ jitterEnabled: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Blue Noise Jitter 3D (Anti-Banding / Anti-Grade)</span>
        </label>
      </div>
    </CollapsibleSection>
  )
}

export function PrimitiveMaterialInspector({
  entityId,
  primitive,
}: {
  entityId: string
  primitive: PrimitiveComponentData
}) {
  const { updateEntity } = useEngineStore()
  const m = primitive.material

  const patchMat = (patch: Partial<typeof m>) => {
    updateEntity(entityId, {
      primitive: {
        ...primitive,
        material: { ...m, ...patch },
      },
    })
  }

  return (
    <div className="space-y-3">
      <div className="text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
        Material PBR
      </div>

      <div className="grid grid-cols-2 gap-2">
        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Cor Base</label>
          <input
            type="color"
            value={m.baseColorHex}
            onChange={(e) => patchMat({ baseColorHex: e.target.value })}
            className="w-full h-7 p-0.5 rounded bg-[#0D0F13] border border-white/[0.08] cursor-pointer"
          />
        </div>
        <div>
          <label className="block text-[11px] text-[#98A2B3] mb-1">Cor Emissiva</label>
          <input
            type="color"
            value={m.emissiveHex}
            onChange={(e) => patchMat({ emissiveHex: e.target.value })}
            className="w-full h-7 p-0.5 rounded bg-[#0D0F13] border border-white/[0.08] cursor-pointer"
          />
        </div>
      </div>

      <SliderField
        label="Metalicidade"
        value={m.metallic}
        min={0}
        max={1}
        step={0.05}
        onChange={(v) => patchMat({ metallic: v })}
      />

      <SliderField
        label="Rugosidade"
        value={m.roughness}
        min={0.04}
        max={1}
        step={0.02}
        onChange={(v) => patchMat({ roughness: v })}
      />

      <SliderField
        label="Fator AO"
        value={m.aoFactor}
        min={0}
        max={1}
        step={0.05}
        onChange={(v) => patchMat({ aoFactor: v })}
      />

      <SliderField
        label="Intensidade Emissiva"
        value={m.emissiveIntensity}
        min={0}
        max={20}
        step={0.5}
        onChange={(v) => patchMat({ emissiveIntensity: v })}
      />

      <div className="flex items-center justify-between pt-1 text-[11px]">
        <label className="flex items-center gap-1.5 cursor-pointer">
          <input
            type="checkbox"
            checked={m.isStatic}
            onChange={(e) => patchMat({ isStatic: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Objeto Estático (Bake)</span>
        </label>
        <label className="flex items-center gap-1.5 cursor-pointer">
          <input
            type="checkbox"
            checked={m.castShadows}
            onChange={(e) => patchMat({ castShadows: e.target.checked })}
            className="accent-[#3B82F6]"
          />
          <span>Projetar Sombra</span>
        </label>
      </div>
    </div>
  )
}
