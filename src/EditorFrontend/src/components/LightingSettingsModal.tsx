import * as Dialog from '@radix-ui/react-dialog'
import { motion } from 'motion/react'
import {
  Activity,
  AlertTriangle,
  Cloud,
  Cpu,
  Eye,
  Flame,
  Globe,
  Layers,
  Play,
  Sliders,
  Square,
  Sun,
  SunDim,
  X,
} from 'lucide-react'
import { useEngineStore, type LightingTab } from '../store/useEngineStore'
import {
  PostProcessingInspector,
  SkyAtmosphereInspector,
  SunInspector,
  VolumetricCloudsInspector,
  VolumetricLightingInspector,
} from './EnvironmentInspectors'
import type {
  AmbientOcclusionMode,
  GlobalIlluminationMode,
  GraphicsPreset,
} from '../types/engine'

const TABS: Array<{ id: LightingTab; label: string; icon: React.ReactNode }> = [
  { id: 'ambiente', label: 'Ambiente', icon: <Globe className="w-3.5 h-3.5" /> },
  { id: 'nuvens', label: 'Nuvens e Clima', icon: <Cloud className="w-3.5 h-3.5" /> },
  { id: 'volumetricos', label: 'Volumétricos (God Rays)', icon: <SunDim className="w-3.5 h-3.5" /> },
  { id: 'tempoReal', label: 'Iluminação em Tempo Real', icon: <Sun className="w-3.5 h-3.5" /> },
  { id: 'gi', label: 'Iluminação Global', icon: <Layers className="w-3.5 h-3.5" /> },
  { id: 'baked', label: 'Iluminação Pré-Calculada', icon: <Flame className="w-3.5 h-3.5" /> },
  { id: 'ao', label: 'Oclusão Ambiental', icon: <Eye className="w-3.5 h-3.5" /> },
  { id: 'pos', label: 'Pós-Processamento', icon: <Sliders className="w-3.5 h-3.5" /> },
  { id: 'desempenho', label: 'Desempenho', icon: <Activity className="w-3.5 h-3.5" /> },
]

export function LightingSettingsModal() {
  const {
    modal,
    setModal,
    lightingTab,
    setLightingTab,
    scene,
    telemetry,
    bakeProgress,
    updateEnvironment,
    applyGraphicsPreset,
    startBake,
    cancelBake,
  } = useEngineStore()

  const isOpen = modal === 'lightingSettings'
  if (!scene) return null

  const env = scene.environment
  const gi = env.globalIllumination
  const ao = env.ambientOcclusion
  const baked = env.bakedLighting

  return (
    <Dialog.Root open={isOpen} onOpenChange={(open) => !open && setModal('none')}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-black/65" />
        <Dialog.Content asChild>
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
            <motion.div
              initial={{ opacity: 0, scale: 0.97, y: 6 }}
              animate={{ opacity: 1, scale: 1, y: 0 }}
              transition={{ duration: 0.16, ease: 'easeOut' }}
              className="w-full max-w-[820px] h-[580px] rounded-lg bg-[#191C22] border border-white/[0.12] shadow-2xl overflow-hidden flex flex-col text-[#E6EAF2]"
            >
              {/* Header */}
              <div className="px-5 py-3 border-b border-white/[0.08] flex items-center justify-between bg-[#161920] shrink-0">
                <div className="flex items-center gap-3">
                  <Dialog.Title className="text-[14px] font-semibold">
                    Configurações de Iluminação
                  </Dialog.Title>
                  <select
                    value={env.preset}
                    onChange={(e) => applyGraphicsPreset(e.target.value as GraphicsPreset)}
                    aria-label="Predefinição Gráfica"
                    className="h-7 px-2 rounded bg-[#0D0F13] border border-white/[0.1] text-[11px] text-[#93C5FD]"
                  >
                    <option value="low">Predefinição: Baixo</option>
                    <option value="medium">Predefinição: Médio</option>
                    <option value="high">Predefinição: Alto</option>
                    <option value="ultra">Predefinição: Ultra</option>
                    <option value="gtx1650Optimized">Predefinição: GTX 1650 Otimizado</option>
                  </select>
                </div>

                <Dialog.Close asChild>
                  <button
                    aria-label="Fechar"
                    className="w-6 h-6 rounded flex items-center justify-center text-[#98A2B3] hover:text-white hover:bg-white/[0.08] cursor-pointer"
                  >
                    <X className="w-4 h-4" />
                  </button>
                </Dialog.Close>
              </div>

              {/* Body */}
              <div className="flex-1 min-h-0 flex">
                {/* Tab Sidebar */}
                <nav className="w-60 border-r border-white/[0.08] bg-[#14171D] p-2 space-y-1 shrink-0">
                  {TABS.map((t) => {
                    const active = lightingTab === t.id
                    return (
                      <button
                        key={t.id}
                        onClick={() => setLightingTab(t.id)}
                        className={`w-full px-2.5 py-2 rounded text-[12px] flex items-center gap-2 text-left cursor-pointer transition-colors ${
                          active
                            ? 'bg-[#3B82F6] text-white font-medium'
                            : 'text-[#98A2B3] hover:text-[#E6EAF2] hover:bg-white/[0.05]'
                        }`}
                      >
                        {t.icon}
                        <span className="truncate">{t.label}</span>
                      </button>
                    )
                  })}
                </nav>

                {/* Tab Content */}
                <div className="flex-1 overflow-y-auto p-5">
                  {lightingTab === 'ambiente' && <SkyAtmosphereInspector />}

                  {lightingTab === 'nuvens' && <VolumetricCloudsInspector />}

                  {lightingTab === 'volumetricos' && <VolumetricLightingInspector />}

                  {lightingTab === 'tempoReal' && <SunInspector />}

                  {lightingTab === 'gi' && (
                    <div className="space-y-4 text-[12px]">
                      <div>
                        <label className="block text-[11px] text-[#98A2B3] mb-1">
                          Modo de Iluminação Global
                        </label>
                        <select
                          value={gi.mode}
                          onChange={(e) =>
                            updateEnvironment({
                              globalIllumination: {
                                ...gi,
                                mode: e.target.value as GlobalIlluminationMode,
                              },
                            })
                          }
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1]"
                        >
                          <option value="off">Desligado</option>
                          <option value="skyIrradiance">Irradiância do Céu (SH L2 + IBL)</option>
                          <option value="bakedProbes">Sondas Pré-Calculadas (Baked Probes)</option>
                          <option value="ssgi">SSGI (Iluminação em Espaço de Tela)</option>
                          <option value="hybrid">Híbrido (Céu + Sondas/Lightmaps + SSGI)</option>
                        </select>
                      </div>

                      <div className="grid grid-cols-2 gap-3">
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Intensidade da Irradiância do Céu
                          </label>
                          <input
                            type="number"
                            min={0}
                            max={3}
                            step={0.1}
                            value={gi.skyIrradianceIntensity}
                            onChange={(e) =>
                              updateEnvironment({
                                globalIllumination: {
                                  ...gi,
                                  skyIrradianceIntensity: Number(e.target.value) || 0,
                                },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Intensidade dos Rebotes Indiretos
                          </label>
                          <input
                            type="number"
                            min={0}
                            max={3}
                            step={0.1}
                            value={gi.bounceIntensity}
                            onChange={(e) =>
                              updateEnvironment({
                                globalIllumination: {
                                  ...gi,
                                  bounceIntensity: Number(e.target.value) || 0,
                                },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Intensidade SSGI
                          </label>
                          <input
                            type="number"
                            min={0}
                            max={2}
                            step={0.05}
                            value={gi.ssgiIntensity}
                            onChange={(e) =>
                              updateEnvironment({
                                globalIllumination: {
                                  ...gi,
                                  ssgiIntensity: Number(e.target.value) || 0,
                                },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Distância SSGI (m)
                          </label>
                          <input
                            type="number"
                            min={2}
                            max={40}
                            step={1}
                            value={gi.ssgiDistance}
                            onChange={(e) =>
                              updateEnvironment({
                                globalIllumination: {
                                  ...gi,
                                  ssgiDistance: Number(e.target.value) || 8,
                                },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                      </div>

                      <div>
                        <label className="block text-[11px] text-[#98A2B3] mb-1">
                          Espaçamento das Sondas de Luz (m)
                        </label>
                        <input
                          type="number"
                          min={4}
                          max={40}
                          step={1}
                          value={gi.probeSpacingMeters}
                          onChange={(e) =>
                            updateEnvironment({
                              globalIllumination: {
                                ...gi,
                                probeSpacingMeters: Number(e.target.value) || 12,
                              },
                            })
                          }
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                        />
                      </div>
                    </div>
                  )}

                  {lightingTab === 'baked' && (
                    <div className="space-y-4 text-[12px]">
                      {baked.isDirty && (
                        <div className="px-3 py-2 rounded bg-[#F59E0B]/12 border border-[#F59E0B]/35 text-[#FCD34D] flex items-center gap-2">
                          <AlertTriangle className="w-4 h-4 shrink-0" />
                          <span>
                            A posição do sol ou a geometria foi alterada. Recalcule a iluminação
                            pré-calculada para atualizar lightmaps e sondas.
                          </span>
                        </div>
                      )}

                      <div className="grid grid-cols-2 gap-3">
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Resolução do Atlas de Lightmap
                          </label>
                          <select
                            value={baked.lightmapResolution}
                            onChange={(e) =>
                              updateEnvironment({
                                bakedLighting: { ...baked, lightmapResolution: Number(e.target.value) },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          >
                            <option value={128}>128 × 128</option>
                            <option value={256}>256 × 256</option>
                            <option value={512}>512 × 512</option>
                            <option value={1024}>1024 × 1024</option>
                          </select>
                        </div>

                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Texels por Metro
                          </label>
                          <input
                            type="number"
                            min={1}
                            max={16}
                            value={baked.texelsPerMeter}
                            onChange={(e) =>
                              updateEnvironment({
                                bakedLighting: { ...baked, texelsPerMeter: Number(e.target.value) || 4 },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>

                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Amostras por Texel
                          </label>
                          <input
                            type="number"
                            min={8}
                            max={128}
                            step={8}
                            value={baked.samplesPerTexel}
                            onChange={(e) =>
                              updateEnvironment({
                                bakedLighting: { ...baked, samplesPerTexel: Number(e.target.value) || 24 },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>

                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Rebotes (Bounces)
                          </label>
                          <input
                            type="number"
                            min={1}
                            max={4}
                            value={baked.bounceCount}
                            onChange={(e) =>
                              updateEnvironment({
                                bakedLighting: { ...baked, bounceCount: Number(e.target.value) || 2 },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>

                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">
                            Distância Máxima do Raio (m)
                          </label>
                          <input
                            type="number"
                            min={10}
                            max={400}
                            value={baked.maxRayDistance}
                            onChange={(e) =>
                              updateEnvironment({
                                bakedLighting: { ...baked, maxRayDistance: Number(e.target.value) || 120 },
                              })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>

                        <div className="flex items-end pb-1.5">
                          <label className="flex items-center gap-2 cursor-pointer">
                            <input
                              type="checkbox"
                              checked={baked.denoising}
                              onChange={(e) =>
                                updateEnvironment({
                                  bakedLighting: { ...baked, denoising: e.target.checked },
                                })
                              }
                              className="accent-[#3B82F6]"
                            />
                            <span>Aplicar Denoising Espacial</span>
                          </label>
                        </div>
                      </div>

                      {bakeProgress.running && (
                        <div className="p-3 rounded bg-[#111318] border border-white/[0.08] space-y-2">
                          <div className="flex justify-between text-[11px]">
                            <span className="text-[#93C5FD]">{bakeProgress.stage}</span>
                            <span className="tabular-nums">
                              {Math.round(bakeProgress.progress01 * 100)}% • {bakeProgress.elapsedSeconds.toFixed(1)}s
                              {bakeProgress.estimatedRemainingSeconds !== null
                                ? ` (restante ~${bakeProgress.estimatedRemainingSeconds.toFixed(1)}s)`
                                : ''}
                            </span>
                          </div>
                          <div className="h-2 rounded bg-[#0D0F13] overflow-hidden">
                            <div
                              className="h-full bg-[#3B82F6] transition-all duration-150"
                              style={{ width: `${Math.round(bakeProgress.progress01 * 100)}%` }}
                            />
                          </div>
                        </div>
                      )}

                      <div className="flex items-center gap-2 pt-1">
                        {!bakeProgress.running ? (
                          <button
                            onClick={() => startBake(baked)}
                            className="h-8 px-4 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white font-medium flex items-center gap-1.5 cursor-pointer"
                          >
                            <Play className="w-3.5 h-3.5" />
                            <span>Calcular Iluminação (Bake)</span>
                          </button>
                        ) : (
                          <button
                            onClick={() => cancelBake()}
                            className="h-8 px-4 rounded bg-[#EF4444] hover:bg-[#DC2626] text-white font-medium flex items-center gap-1.5 cursor-pointer"
                          >
                            <Square className="w-3.5 h-3.5" />
                            <span>Cancelar Cálculo</span>
                          </button>
                        )}
                        {baked.hasBakedData && (
                          <span className="text-[11px] text-[#98A2B3] tabular-nums">
                            {baked.probeCount} sondas salvas em Assets/Lighting
                          </span>
                        )}
                      </div>
                    </div>
                  )}

                  {lightingTab === 'ao' && (
                    <div className="space-y-4 text-[12px]">
                      <div>
                        <label className="block text-[11px] text-[#98A2B3] mb-1">
                          Algoritmo de Oclusão Ambiental
                        </label>
                        <select
                          value={ao.mode}
                          onChange={(e) =>
                            updateEnvironment({
                              ambientOcclusion: { ...ao, mode: e.target.value as AmbientOcclusionMode },
                            })
                          }
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1]"
                        >
                          <option value="off">Desligado</option>
                          <option value="ssao">SSAO (Screen Space Ambient Occlusion)</option>
                          <option value="gtao">GTAO (Ground-Truth Ambient Occlusion / XeGTAO)</option>
                        </select>
                      </div>

                      <div className="grid grid-cols-2 gap-3">
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">Raio (m)</label>
                          <input
                            type="number"
                            min={0.2}
                            max={6}
                            step={0.1}
                            value={ao.radius}
                            onChange={(e) =>
                              updateEnvironment({ ambientOcclusion: { ...ao, radius: Number(e.target.value) || 1.5 } })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">Intensidade</label>
                          <input
                            type="number"
                            min={0}
                            max={3}
                            step={0.05}
                            value={ao.intensity}
                            onChange={(e) =>
                              updateEnvironment({ ambientOcclusion: { ...ao, intensity: Number(e.target.value) || 1 } })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">Decaimento (Falloff)</label>
                          <input
                            type="number"
                            min={0.5}
                            max={3}
                            step={0.1}
                            value={ao.falloff}
                            onChange={(e) =>
                              updateEnvironment({ ambientOcclusion: { ...ao, falloff: Number(e.target.value) || 1 } })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] text-[#98A2B3] mb-1">Viés (Bias)</label>
                          <input
                            type="number"
                            min={0.005}
                            max={0.2}
                            step={0.005}
                            value={ao.bias}
                            onChange={(e) =>
                              updateEnvironment({ ambientOcclusion: { ...ao, bias: Number(e.target.value) || 0.03 } })
                            }
                            className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] tabular-nums"
                          />
                        </div>
                      </div>

                      <label className="flex items-center gap-2 cursor-pointer">
                        <input
                          type="checkbox"
                          checked={ao.halfResolution}
                          onChange={(e) =>
                            updateEnvironment({ ambientOcclusion: { ...ao, halfResolution: e.target.checked } })
                          }
                          className="accent-[#3B82F6]"
                        />
                        <span>Renderizar em Meia Resolução (Recomendado para GTX 1650)</span>
                      </label>
                    </div>
                  )}

                  {lightingTab === 'pos' && <PostProcessingInspector />}

                  {lightingTab === 'desempenho' && (
                    <div className="space-y-4 text-[12px] tabular-nums">
                      <div className="grid grid-cols-3 gap-3">
                        <div className="p-3 rounded bg-[#111318] border border-white/[0.08]">
                          <div className="text-[11px] text-[#98A2B3]">FPS / 1% Mínimo</div>
                          <div className="mt-1 text-[16px] font-semibold text-[#22C55E]">
                            {telemetry ? `${telemetry.fps.toFixed(1)} / ${telemetry.onePercentLowFps.toFixed(1)}` : '—'}
                          </div>
                        </div>
                        <div className="p-3 rounded bg-[#111318] border border-white/[0.08]">
                          <div className="text-[11px] text-[#98A2B3]">GPU / CPU Frametime</div>
                          <div className="mt-1 text-[16px] font-semibold text-[#60A5FA]">
                            {telemetry ? `${telemetry.gpuFrameTimeMs.toFixed(2)} / ${telemetry.cpuFrameTimeMs.toFixed(2)} ms` : '—'}
                          </div>
                        </div>
                        <div className="p-3 rounded bg-[#111318] border border-white/[0.08]">
                          <div className="text-[11px] text-[#98A2B3]">RAM / VRAM</div>
                          <div className="mt-1 text-[16px] font-semibold text-[#E6EAF2]">
                            {telemetry ? `${telemetry.processRamMb} MB / ${telemetry.vramUsedMb} MB` : '—'}
                          </div>
                        </div>
                      </div>

                      <div className="rounded bg-[#111318] border border-white/[0.08] p-3 space-y-2">
                        <div className="flex items-center gap-2 text-[11px] font-semibold uppercase tracking-wider text-[#98A2B3]">
                          <Cpu className="w-3.5 h-3.5 text-[#3B82F6]" />
                          <span>Custo por Etapa de Renderização (GPU Timestamp Queries)</span>
                        </div>

                        {telemetry?.passTimings && telemetry.passTimings.length > 0 ? (
                          <div className="space-y-1.5">
                            {telemetry.passTimings.map((pt) => (
                              <div key={pt.name} className="flex items-center justify-between text-[12px]">
                                <span className="text-[#CBD5E1]">{pt.name}</span>
                                <span className="text-[#93C5FD] font-medium">{pt.gpuMs.toFixed(3)} ms</span>
                              </div>
                            ))}
                          </div>
                        ) : (
                          <div className="text-[#667085] text-[12px]">
                            Aguardando medições de GPU da viewport...
                          </div>
                        )}
                      </div>
                    </div>
                  )}
                </div>
              </div>
            </motion.div>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
