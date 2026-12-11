import { useEffect, useState } from 'react'
import * as Dialog from '@radix-ui/react-dialog'
import { motion } from 'motion/react'
import { X, AlertCircle, Mountain } from 'lucide-react'
import { engineBridge } from '../bridge/engineBridge'
import { useEngineStore } from '../store/useEngineStore'
import type { TerrainEstimate } from '../types/engine'

const SIZE_PRESETS = [
  { id: '100', label: '100 × 100 m', w: 100, l: 100 },
  { id: '500', label: '500 × 500 m', w: 500, l: 500 },
  { id: '1000', label: '1 × 1 km', w: 1000, l: 1000 },
  { id: '2000', label: '2 × 2 km', w: 2000, l: 2000 },
  { id: '4000', label: '4 × 4 km', w: 4000, l: 4000 },
  { id: 'custom', label: 'Personalizado', w: 0, l: 0 },
]

const RESOLUTIONS = [33, 65, 129, 257, 513, 1025, 2049, 4097]

export function CreateTerrainModal() {
  const { modal, setModal, createTerrain } = useEngineStore()
  const isOpen = modal === 'createTerrain'

  const [name, setName] = useState('Terreno')
  const [preset, setPreset] = useState('2000')
  const [widthMeters, setWidthMeters] = useState(2000)
  const [lengthMeters, setLengthMeters] = useState(2000)
  const [resolution, setResolution] = useState(257)
  const [maxHeightMeters, setMaxHeightMeters] = useState(400)
  const [tileSizeMeters, setTileSizeMeters] = useState(8)
  const [materialName, setMaterialName] = useState('Quadriculado Procedural')
  const [estimate, setEstimate] = useState<TerrainEstimate | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (isOpen) {
      setName('Terreno')
      setPreset('2000')
      setWidthMeters(2000)
      setLengthMeters(2000)
      setResolution(257)
      setMaxHeightMeters(400)
      setTileSizeMeters(8)
      setMaterialName('Quadriculado Procedural')
      setError(null)
    }
  }, [isOpen])

  useEffect(() => {
    if (!isOpen) return
    let cancelled = false
    engineBridge
      .sendRequest<TerrainEstimate>('terrain.estimate', {
        name,
        widthMeters,
        lengthMeters,
        resolution,
        maxHeightMeters,
        materialName,
        tileSizeMeters,
        allowChunkedHighResolution: true,
      })
      .then((res) => {
        if (!cancelled) setEstimate(res)
      })
      .catch(() => {})
    return () => {
      cancelled = true
    }
  }, [isOpen, name, widthMeters, lengthMeters, resolution, maxHeightMeters, materialName, tileSizeMeters])

  const handlePresetChange = (id: string) => {
    setPreset(id)
    const found = SIZE_PRESETS.find((p) => p.id === id)
    if (found && found.w > 0) {
      setWidthMeters(found.w)
      setLengthMeters(found.l)
    }
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (estimate && !estimate.isValid) return
    setSubmitting(true)
    setError(null)
    try {
      await createTerrain({
        name: name.trim() || 'Terrain',
        widthMeters,
        lengthMeters,
        resolution,
        maxHeightMeters,
        materialName,
        tileSizeMeters,
      })
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setSubmitting(false)
    }
  }

  // Schematic preview proportions
  const maxDim = Math.max(widthMeters, lengthMeters, 1)
  const boxW = Math.max(36, Math.round((widthMeters / maxDim) * 110))
  const boxH = Math.max(24, Math.round((lengthMeters / maxDim) * 72))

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
              className="w-full max-w-[580px] rounded-lg bg-[#191C22] border border-white/[0.12] shadow-2xl overflow-hidden text-[#E6EAF2]"
            >
              <div className="px-5 py-3.5 border-b border-white/[0.08] flex items-center justify-between bg-[#161920]">
                <div className="flex items-center gap-2">
                  <Mountain className="w-4 h-4 text-[#3B82F6]" />
                  <Dialog.Title className="text-[14px] font-semibold">
                    Criar Terreno
                  </Dialog.Title>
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

              <form onSubmit={handleSubmit} className="p-5 space-y-4">
                <div className="grid grid-cols-1 md:grid-cols-[1fr_180px] gap-4">
                  {/* Form fields */}
                  <div className="space-y-3">
                    <div>
                      <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                        Nome do terreno
                      </label>
                      <input
                        type="text"
                        value={name}
                        onChange={(e) => setName(e.target.value)}
                        className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] focus:outline-none focus:border-[#3B82F6]"
                      />
                    </div>

                    <div>
                      <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                        Predefinição de dimensões
                      </label>
                      <div className="grid grid-cols-3 gap-1.5">
                        {SIZE_PRESETS.map((p) => (
                          <button
                            key={p.id}
                            type="button"
                            onClick={() => handlePresetChange(p.id)}
                            className={`h-7 px-2 rounded text-[11px] font-medium border cursor-pointer transition-colors ${
                              preset === p.id
                                ? 'bg-[#3B82F6]/20 border-[#3B82F6] text-[#93C5FD]'
                                : 'bg-[#111318] border-white/[0.08] text-[#98A2B3] hover:text-[#E6EAF2]'
                            }`}
                          >
                            {p.label}
                          </button>
                        ))}
                      </div>
                    </div>

                    <div className="grid grid-cols-2 gap-2.5">
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Largura (m)
                        </label>
                        <input
                          type="number"
                          min={10}
                          max={16000}
                          value={widthMeters}
                          onChange={(e) => {
                            setPreset('custom')
                            setWidthMeters(Number(e.target.value) || 0)
                          }}
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
                        />
                      </div>
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Comprimento (m)
                        </label>
                        <input
                          type="number"
                          min={10}
                          max={16000}
                          value={lengthMeters}
                          onChange={(e) => {
                            setPreset('custom')
                            setLengthMeters(Number(e.target.value) || 0)
                          }}
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
                        />
                      </div>
                    </div>

                    <div className="grid grid-cols-2 gap-2.5">
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Resolução da malha
                        </label>
                        <select
                          value={resolution}
                          onChange={(e) => setResolution(Number(e.target.value))}
                          className="w-full h-8 px-2 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
                        >
                          {RESOLUTIONS.map((r) => (
                            <option key={r} value={r}>
                              {r} × {r}
                            </option>
                          ))}
                        </select>
                      </div>
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Altura máxima (m)
                        </label>
                        <input
                          type="number"
                          min={1}
                          max={4000}
                          value={maxHeightMeters}
                          onChange={(e) => setMaxHeightMeters(Number(e.target.value) || 1)}
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
                        />
                      </div>
                    </div>

                    <div className="grid grid-cols-2 gap-2.5">
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Material inicial
                        </label>
                        <select
                          value={materialName}
                          onChange={(e) => setMaterialName(e.target.value)}
                          className="w-full h-8 px-2 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] focus:outline-none focus:border-[#3B82F6]"
                        >
                          <option value="Quadriculado Procedural">Quadriculado Procedural</option>
                        </select>
                      </div>
                      <div>
                        <label className="block text-[11px] font-medium text-[#98A2B3] mb-1">
                          Quadriculado (m)
                        </label>
                        <input
                          type="number"
                          min={0.5}
                          max={128}
                          step={0.5}
                          value={tileSizeMeters}
                          onChange={(e) => setTileSizeMeters(Number(e.target.value) || 1)}
                          className="w-full h-8 px-2.5 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] tabular-nums focus:outline-none focus:border-[#3B82F6]"
                        />
                      </div>
                    </div>
                  </div>

                  {/* Schematic preview & estimates */}
                  <div className="rounded bg-[#111318] border border-white/[0.08] p-3 flex flex-col justify-between gap-3">
                    <div>
                      <div className="text-[11px] font-medium text-[#98A2B3] mb-2">
                        Pré-visualização esquemática
                      </div>
                      <div className="h-[108px] rounded bg-[#0D0F13] border border-white/[0.06] flex items-center justify-center">
                        <svg width="140" height="96" viewBox="0 0 140 96">
                          <rect
                            x={(140 - boxW) / 2}
                            y={(96 - boxH) / 2}
                            width={boxW}
                            height={boxH}
                            fill="rgba(59,130,246,0.14)"
                            stroke="#3B82F6"
                            strokeWidth="1.2"
                          />
                          <line
                            x1={(140 - boxW) / 2}
                            y1={48}
                            x2={(140 + boxW) / 2}
                            y2={48}
                            stroke="rgba(255,255,255,0.18)"
                            strokeDasharray="2 2"
                          />
                          <line
                            x1={70}
                            y1={(96 - boxH) / 2}
                            x2={70}
                            y2={(96 + boxH) / 2}
                            stroke="rgba(255,255,255,0.18)"
                            strokeDasharray="2 2"
                          />
                        </svg>
                      </div>
                    </div>

                    <div className="space-y-1.5 text-[11px] border-t border-white/[0.06] pt-2.5 tabular-nums">
                      <div className="flex justify-between">
                        <span className="text-[#98A2B3]">Vértices</span>
                        <span className="text-[#E6EAF2] font-medium">
                          {estimate ? estimate.vertexCount.toLocaleString('pt-BR') : '—'}
                        </span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-[#98A2B3]">Triângulos</span>
                        <span className="text-[#E6EAF2] font-medium">
                          {estimate ? estimate.triangleCount.toLocaleString('pt-BR') : '—'}
                        </span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-[#98A2B3]">Chunks / RAM</span>
                        <span className="text-[#E6EAF2] font-medium">
                          {estimate
                            ? `${estimate.chunkCount ?? 1} ch • ${((estimate.estimatedRamBytes ?? 0) / (1024 * 1024)).toFixed(1)} MB`
                            : '—'}
                        </span>
                      </div>
                      <div className="flex justify-between">
                        <span className="text-[#98A2B3]">VRAM (VB+IB)</span>
                        <span className="text-[#E6EAF2] font-medium">
                          {estimate
                            ? `${(estimate.estimatedMemoryBytes / (1024 * 1024)).toFixed(2)} MB`
                            : '—'}
                        </span>
                      </div>
                    </div>
                  </div>
                </div>

                {(error || (estimate && !estimate.isValid)) && (
                  <div className="flex items-start gap-2 text-[12px] px-3 py-2 rounded bg-[#EF4444]/10 border border-[#EF4444]/30 text-[#FCA5A5]">
                    <AlertCircle className="w-4 h-4 shrink-0 mt-0.5 text-[#EF4444]" />
                    <span>{error || estimate?.validationError}</span>
                  </div>
                )}

                <div className="pt-2 flex items-center justify-end gap-2 border-t border-white/[0.08]">
                  <button
                    type="button"
                    onClick={() => setModal('none')}
                    className="h-8 px-3.5 rounded bg-transparent hover:bg-white/[0.06] border border-white/[0.1] text-[12px] font-medium cursor-pointer"
                  >
                    Cancelar
                  </button>
                  <button
                    type="submit"
                    disabled={submitting || (estimate !== null && !estimate.isValid)}
                    className="h-8 px-4 rounded bg-[#3B82F6] hover:bg-[#2563EB] disabled:opacity-45 text-[12px] font-medium text-white cursor-pointer transition-colors"
                  >
                    {submitting ? 'Gerando malha...' : 'Criar Terreno'}
                  </button>
                </div>
              </form>
            </motion.div>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
