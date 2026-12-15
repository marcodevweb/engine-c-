import { useEffect, useMemo, useState } from 'react'
import * as Dialog from '@radix-ui/react-dialog'
import { motion } from 'motion/react'
import { AlertCircle, FileUp, Mountain, X } from 'lucide-react'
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
const HEIGHTMAP_EXTENSIONS = new Set(['png', 'raw', 'r16', 'tif', 'tiff', 'exr'])
type Mode = 'empty' | 'import' | 'library'
type TerrainLibraryItem = { id: string; name: string; description: string; category: string; resolution: number; formats: string[]; sourceUrl: string; downloadUrl: string; thumbnailUrl: string; downloadBytes: number | null; complementaryMaps: string[]; recommendedPresets: string[]; isInstalled: boolean; installedPath: string | null }

export function CreateTerrainModal() {
  const { modal, setModal, createTerrain, importCreateTerrain } = useEngineStore()
  const isOpen = modal === 'createTerrain'
  const [mode, setMode] = useState<Mode>('empty')
  const [name, setName] = useState('Terreno')
  const [preset, setPreset] = useState('2000')
  const [widthMeters, setWidthMeters] = useState(2000)
  const [lengthMeters, setLengthMeters] = useState(2000)
  const [resolution, setResolution] = useState(257)
  const [maxHeightMeters, setMaxHeightMeters] = useState(400)
  const [minHeightMeters, setMinHeightMeters] = useState(-100)
  const [tileSizeMeters, setTileSizeMeters] = useState(8)
  const [autoLandscape, setAutoLandscape] = useState(false)
  const [autoLandscapePreset, setAutoLandscapePreset] = useState('PaisagemNatural')
  const [materialName, setMaterialName] = useState('Quadriculado Procedural')
  const [path, setPath] = useState('')
  const [sourceWidth, setSourceWidth] = useState(4097)
  const [sourceHeight, setSourceHeight] = useState(4097)
  const [byteOrder, setByteOrder] = useState<'little' | 'big'>('little')
  const [flipY, setFlipY] = useState(false)
  const [invert, setInvert] = useState(false)
  const [exrChannel, setExrChannel] = useState<'R' | 'G' | 'B' | 'A'>('R')
  const [normalize, setNormalize] = useState(true)
  const [estimate, setEstimate] = useState<TerrainEstimate | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [library, setLibrary] = useState<TerrainLibraryItem[]>([])
  const [libraryQuery, setLibraryQuery] = useState('')
  const [libraryResolution, setLibraryResolution] = useState('all')
  const [libraryCategory, setLibraryCategory] = useState('all')
  const [selectedLibrary, setSelectedLibrary] = useState<TerrainLibraryItem | null>(null)
  const [downloadId, setDownloadId] = useState<string | null>(null)
  const [downloadProgress, setDownloadProgress] = useState<{ received: number; total: number | null } | null>(null)
  const [previewingId, setPreviewingId] = useState<string | null>(null)
  const [previewImage, setPreviewImage] = useState<{ assetId: string; dataUrl: string; sourceWidth: number; sourceHeight: number; renderer: string } | null>(null)

  useEffect(() => {
    if (!isOpen) return
    setMode('empty'); setName('Terreno'); setPreset('2000'); setWidthMeters(2000); setLengthMeters(2000)
    setResolution(257); setMaxHeightMeters(400); setMinHeightMeters(-100); setTileSizeMeters(8)
    setMaterialName('Quadriculado Procedural'); setPath(''); setSourceWidth(4097); setSourceHeight(4097)
    setAutoLandscape(false); setAutoLandscapePreset('PaisagemNatural')
    setByteOrder('little'); setFlipY(false); setInvert(false); setExrChannel('R'); setNormalize(true); setError(null); setPreviewImage(null); setPreviewingId(null)
  }, [isOpen])

  useEffect(() => {
    if (!isOpen || mode !== 'library') return
    let cancelled = false
    engineBridge.sendRequest<TerrainLibraryItem[]>('terrainLibrary.list').then((items) => { if (!cancelled) setLibrary(items) }).catch((err) => { if (!cancelled) setError((err as Error).message) })
    const off = engineBridge.onEvent<{ assetId: string; bytesReceived: number; totalBytes: number | null }>('terrainLibrary.downloadProgress', (p) => {
      if (p.assetId === downloadId) setDownloadProgress({ received: p.bytesReceived, total: p.totalBytes })
    })
    return () => { cancelled = true; off() }
  }, [isOpen, mode, downloadId])

  useEffect(() => {
    if (!isOpen) return
    let cancelled = false
    engineBridge.sendRequest<TerrainEstimate>('terrain.estimate', {
      name, widthMeters, lengthMeters, resolution, maxHeightMeters, materialName, tileSizeMeters,
      allowChunkedHighResolution: true,
    }).then((res) => { if (!cancelled) setEstimate(res) }).catch(() => {})
    return () => { cancelled = true }
  }, [isOpen, name, widthMeters, lengthMeters, resolution, maxHeightMeters, materialName, tileSizeMeters])

  const extension = useMemo(() => path.split('.').pop()?.toLowerCase() ?? '', [path])
  const isRaw = extension === 'raw' || extension === 'r16'
  const hasSupportedHeightmapFile = HEIGHTMAP_EXTENSIONS.has(extension)
  const maxDim = Math.max(widthMeters, lengthMeters, 1)
  const previewW = Math.max(70, Math.round((widthMeters / maxDim) * 220))
  const previewH = Math.max(56, Math.round((lengthMeters / maxDim) * 150))

  const handlePresetChange = (id: string) => {
    setPreset(id)
    const found = SIZE_PRESETS.find((p) => p.id === id)
    if (found && found.w > 0) { setWidthMeters(found.w); setLengthMeters(found.l) }
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (estimate && !estimate.isValid) return
    if ((mode === 'import' || mode === 'library') && !hasSupportedHeightmapFile) {
      setError('Selecione o arquivo heightmap (.png, .exr, .tif, .tiff, .raw ou .r16), não a pasta Installed.')
      return
    }
    setSubmitting(true); setError(null)
    try {
      if (mode === 'empty') {
        await createTerrain({ name: name.trim() || 'Terrain', widthMeters, lengthMeters, resolution, maxHeightMeters, materialName, tileSizeMeters, autoLandscape, autoLandscapePreset })
      } else {
        await importCreateTerrain({
          path, format: 'auto', name: name.trim() || 'Terrain', widthMeters, lengthMeters, resolution,
          minHeightMeters, maxHeightMeters, materialName, tileSizeMeters, sourceWidth, sourceHeight, byteOrder, flipY, invert, exrChannel, normalize, autoLandscape, autoLandscapePreset,
        })
      }
    } catch (err) { setError((err as Error).message) }
    finally { setSubmitting(false) }
  }

  const downloadSelected = async (item: TerrainLibraryItem) => {
    setSelectedLibrary(item); setPath(''); setError(null); setDownloadId(item.id); setDownloadProgress({ received: 0, total: null })
    try {
      const result = await engineBridge.sendRequest<{ installed: boolean; heightmapPath: string }>('terrainLibrary.download', { assetId: item.id })
      if (!result.installed || !result.heightmapPath) throw new Error('Download terminou sem um heightmap válido.')
      setPath(result.heightmapPath)
      setName(item.name.replace(/ Height Map$/i, ''))
      applyArtPreset(item)
      const installedItem = { ...item, isInstalled: true, installedPath: result.heightmapPath }
      setSelectedLibrary(installedItem)
      setLibrary((items) => items.map((x) => x.id === item.id ? installedItem : x))
    } catch (err) { setError((err as Error).message) }
    finally { setDownloadId(null); setDownloadProgress(null) }
  }

  const useInstalledHeightmap = (item: TerrainLibraryItem) => {
    if (!item.installedPath) {
      setError('O pacote aparece como instalado, mas o arquivo de elevação não foi encontrado. Atualize a lista e baixe o pacote novamente.')
      return
    }
    setError(null)
    setPath(item.installedPath)
    setName(item.name.replace(/ Height Map$/i, ''))
    applyArtPreset(item)
    setSelectedLibrary(item)
    setMode('import')
  }

  const cancelDownload = async () => { await engineBridge.sendRequest('terrainLibrary.cancel').catch(() => {}); setDownloadId(null); setDownloadProgress(null) }

  const previewTerrain = async (item: TerrainLibraryItem) => {
    setSelectedLibrary(item); setPreviewImage(null); setPreviewingId(item.id); setError(null)
    try {
      const result = await engineBridge.sendRequest<{ dataUrl: string; sourceWidth: number; sourceHeight: number; renderer: string }>('terrainLibrary.preview', { assetId: item.id })
      setPreviewImage({ assetId: item.id, ...result })
    } catch (err) { setError((err as Error).message) }
    finally { setPreviewingId(null) }
  }

  const applyArtPreset = (item: TerrainLibraryItem) => {
    const profiles: Record<string, { width: number; length: number; height: number; targetResolution: number; materialScale: number }> = {
      'landscape-16k': { width: 8000, length: 8000, height: 1200, targetResolution: 2049, materialScale: 12 },
      'mountain-range-8k': { width: 8000, length: 8000, height: 1400, targetResolution: 2049, materialScale: 10 },
      'rocky-peaks-4k': { width: 4000, length: 4000, height: 900, targetResolution: 2049, materialScale: 6 },
      'rugged-rivers-4k': { width: 4000, length: 4000, height: 650, targetResolution: 2049, materialScale: 8 },
      'grand-mountain-4k': { width: 4000, length: 4000, height: 800, targetResolution: 2049, materialScale: 8 },
      'canyon-river-4k': { width: 4000, length: 4000, height: 500, targetResolution: 2049, materialScale: 7 },
      'rocky-land-rivers-2k': { width: 3000, length: 3000, height: 400, targetResolution: 1025, materialScale: 7 },
      'dark-alien-2k': { width: 3000, length: 3000, height: 600, targetResolution: 1025, materialScale: 6 },
      'great-lakes-2k': { width: 4000, length: 4000, height: 200, targetResolution: 2049, materialScale: 8 },
      'ridge-1025': { width: 2000, length: 2000, height: 250, targetResolution: 1025, materialScale: 8 },
      'rolling-hills-1025': { width: 2000, length: 2000, height: 150, targetResolution: 1025, materialScale: 8 },
    }
    const profile = profiles[item.id] ?? { width: 2000, length: 2000, height: 400, targetResolution: 1025, materialScale: 8 }
    setWidthMeters(profile.width); setLengthMeters(profile.length); setPreset('custom'); setMinHeightMeters(0); setMaxHeightMeters(profile.height)
    setResolution(profile.targetResolution)
    setTileSizeMeters(profile.materialScale)
    setName(item.name.replace(/ Height Map$/i, ''))
  }

  const categories = [...new Set(library.map((item) => item.category))].sort()
  const filteredLibrary = library.filter((item) => item.name.toLowerCase().includes(libraryQuery.toLowerCase()) && (libraryResolution === 'all' || String(item.resolution) === libraryResolution) && (libraryCategory === 'all' || item.category === libraryCategory))

  const browse = async () => {
    setError(null)
    try {
      const result = await engineBridge.sendRequest<{ path?: string }>('terrain.pickHeightmap')
      if (result.path) setPath(result.path)
    } catch (err) { setError((err as Error).message) }
  }

  const activePreview = previewImage && selectedLibrary && previewImage.assetId === selectedLibrary.id ? previewImage : null

  const label = 'mb-1 block text-[11px] font-medium text-[#AAB3C2]'
  const input = 'h-8 w-full rounded border border-white/[0.1] bg-[#0D0F13] px-2.5 text-[12px] text-[#E6EAF2] focus:border-[#77C8B2] focus:outline-none'

  return (
    <Dialog.Root open={isOpen} onOpenChange={(open) => !open && setModal('none')}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-black/70 backdrop-blur-[2px]" />
        <Dialog.Content asChild>
          <div className="fixed inset-0 z-50 flex items-center justify-center p-3 sm:p-5">
            <motion.div initial={{ opacity: 0, scale: 0.98, y: 8 }} animate={{ opacity: 1, scale: 1, y: 0 }} transition={{ duration: 0.16 }}
              className="max-h-[94vh] w-full max-w-[880px] overflow-hidden rounded-xl border border-white/[0.12] bg-[#171B20] text-[#E7ECEF] shadow-2xl">
              <header className="flex items-center justify-between border-b border-white/[0.08] bg-[#14181C] px-5 py-4">
                <div className="flex items-center gap-3"><div className="grid h-9 w-9 place-items-center rounded-lg border border-[#78BFAE]/20 bg-[#78BFAE]/10"><Mountain className="h-4 w-4 text-[#8FD0BF]" /></div>
                  <div><Dialog.Title className="text-[14px] font-semibold">Criador de Terreno</Dialog.Title><p className="mt-0.5 text-[11px] text-[#88949A]">Configure o relevo, a escala e a densidade de amostras.</p></div></div>
                <Dialog.Close asChild><button aria-label="Fechar" className="grid h-8 w-8 place-items-center rounded-md text-[#AAB3B8] hover:bg-white/[0.08] hover:text-white"><X className="h-4 w-4" /></button></Dialog.Close>
              </header>

              <div className="grid max-h-[calc(94vh-70px)] grid-cols-1 overflow-y-auto lg:grid-cols-[1fr_320px]">
                <form onSubmit={handleSubmit} className="space-y-4 p-5 lg:p-6">
                  <div className="grid grid-cols-3 gap-1 rounded-lg border border-white/[0.08] bg-[#111519] p-1" role="tablist" aria-label="Modo de criação">
                    {(['empty', 'import', 'library'] as const).map((m) => <button key={m} type="button" role="tab" aria-selected={mode === m} onClick={() => { setMode(m); setError(null) }}
                      className={`h-8 rounded-md text-[12px] font-medium transition-colors ${mode === m ? 'bg-[#263932] text-[#A6E2CF]' : 'text-[#89949A] hover:text-white'}`}>
                      {m === 'empty' ? 'Vazio' : m === 'import' ? 'Importar' : 'Biblioteca'}
                    </button>)}
                  </div>

                  {mode === 'library' && <div className="space-y-3">
                    <div className="grid grid-cols-[1fr_110px_120px] gap-2"><input value={libraryQuery} onChange={(e) => setLibraryQuery(e.target.value)} placeholder="Buscar terrenos…" className={input} /><select value={libraryResolution} onChange={(e) => setLibraryResolution(e.target.value)} className={input}><option value="all">Todas</option><option value="1025">1K</option><option value="2048">2K</option><option value="4096">4K</option><option value="8192">8K</option><option value="16384">16K</option></select><select aria-label="Filtrar categoria" value={libraryCategory} onChange={(e) => setLibraryCategory(e.target.value)} className={input}><option value="all">Categorias</option>{categories.map((category) => <option key={category}>{category}</option>)}</select></div>
                    {downloadId && <div className="rounded-lg border border-[#78BFAE]/20 bg-[#1A2422] p-3"><div className="mb-2 flex items-center justify-between text-[11px]"><span>Baixando {selectedLibrary?.name}</span><button type="button" onClick={cancelDownload} className="text-[#E7B2A5]">Cancelar</button></div><div className="h-1.5 overflow-hidden rounded bg-black/30"><div className="h-full bg-[#78BFAE] transition-all" style={{ width: `${downloadProgress?.total ? Math.min(100, downloadProgress.received / downloadProgress.total * 100) : 12}%` }}/></div><p className="mt-1.5 text-[9px] text-[#91A19B]">{downloadProgress?.received.toLocaleString('pt-BR') ?? 0} bytes{downloadProgress?.total ? ` / ${downloadProgress.total.toLocaleString('pt-BR')}` : ''}</p></div>}
                    <div className="grid max-h-[420px] grid-cols-1 gap-2 overflow-y-auto sm:grid-cols-2">
                      {filteredLibrary.map((item) => <article key={item.id} onClick={() => { setSelectedLibrary(item); setPreviewImage(null) }} className={`overflow-hidden rounded-lg border ${selectedLibrary?.id === item.id ? 'border-[#78BFAE]/60 bg-[#1C2823]' : 'border-white/[0.08] bg-[#12171A]'}`}>
                        <button type="button" className="block w-full text-left" onClick={() => setSelectedLibrary(item)}><img src={item.thumbnailUrl} alt={`Miniatura oficial: ${item.name}`} loading="lazy" className="h-28 w-full object-cover"/><div className="p-2.5"><div className="truncate text-[11px] font-semibold">{item.name}</div><div className="mt-1 flex justify-between text-[9px] text-[#8C999E]"><span>{item.resolution.toLocaleString('pt-BR')}² · {item.formats.join(', ').toUpperCase()}</span><span>{item.isInstalled ? 'Instalado' : 'Motion Forge'}</span></div></div></button>
                        <div className="flex gap-1.5 px-2.5 pb-2.5"><button type="button" disabled={Boolean(downloadId)} onClick={() => item.isInstalled ? useInstalledHeightmap(item) : void downloadSelected(item)} className="h-7 flex-1 rounded bg-[#263932] text-[10px] font-medium text-[#B7E5D7] disabled:opacity-50">{item.isInstalled ? 'Usar instalado' : 'Baixar'}</button><button type="button" disabled={!item.isInstalled || Boolean(previewingId)} onClick={() => void previewTerrain(item)} className="h-7 rounded border border-white/[0.1] px-2 text-[10px] text-[#B7E5D7] disabled:opacity-40">{previewingId === item.id ? 'Renderizando…' : 'Prévia 3D'}</button></div>
                      </article>)}
                    </div>
                    {selectedLibrary && <div className="rounded-lg border border-white/[0.08] bg-[#111619] p-3 text-[10px] text-[#9AA6AA]"><div className="font-semibold text-[#D7E0DC]">{selectedLibrary.name}</div><p className="mt-1">{selectedLibrary.resolution.toLocaleString('pt-BR')} × {selectedLibrary.resolution.toLocaleString('pt-BR')} · {selectedLibrary.downloadBytes ? `${(selectedLibrary.downloadBytes / 1048576).toFixed(1)} MB` : 'tamanho não informado'} · CC0 conforme página fonte</p><p className="mt-1">Mapas: {selectedLibrary.complementaryMaps.join(' · ') || 'heightmap'}</p><a href={selectedLibrary.sourceUrl} target="_blank" rel="noreferrer" className="mt-1 inline-block text-[#8BC7B2] underline">Abrir fonte e licença</a>{selectedLibrary.resolution >= 8192 && <p className="mt-2 text-[#E5C58D]">Fonte de alta resolução: consumo alto de RAM e armazenamento. Landscape 16K é reportado pela fonte com ~1 GB height e ~3 GB diffuse.</p>}</div>}
                  </div>}

                  <div><label className={label}>Nome</label><input value={name} onChange={(e) => setName(e.target.value)} className={input} /></div>
                  {mode === 'import' && <section className="space-y-3 rounded-lg border border-[#78BFAE]/20 bg-[#1A2422] p-3.5">
                    <div className="flex items-start gap-2.5"><FileUp className="mt-0.5 h-4 w-4 text-[#8FD0BF]" /><div><h3 className="text-[12px] font-semibold">Arquivo de elevação</h3><p className="mt-0.5 text-[10px] leading-relaxed text-[#93A29E]">PNG 8/16-bit, RAW/R16 unsigned 16-bit, TIFF 16-bit ou float32 IEEE e OpenEXR HALF/FLOAT.</p></div></div>
                    <div className="flex gap-2"><input aria-label="Caminho do heightmap" value={path} readOnly placeholder="Escolha um arquivo local…" className={`${input} min-w-0 flex-1 text-[#AAB3B8]`} /><button type="button" onClick={browse} className="h-8 shrink-0 rounded-md border border-[#78BFAE]/30 bg-[#25342F] px-3 text-[11px] font-medium text-[#B6E3D6] hover:bg-[#30463E]">Procurar</button></div>
                    {isRaw && <><p className="text-[10px] text-[#E5C58D]">RAW não contém cabeçalho: informe exatamente a grade de amostras.</p><div className="grid grid-cols-3 gap-2"><div><label className={label}>Amostras X</label><input type="number" min={2} max={8000} value={sourceWidth} onChange={(e) => setSourceWidth(Number(e.target.value))} className={input} /></div><div><label className={label}>Amostras Y</label><input type="number" min={2} max={8000} value={sourceHeight} onChange={(e) => setSourceHeight(Number(e.target.value))} className={input} /></div><div><label className={label}>Endian</label><select value={byteOrder} onChange={(e) => setByteOrder(e.target.value as 'little' | 'big')} className={input}><option value="little">Little-endian</option><option value="big">Big-endian</option></select></div></div></>}
                    {extension === 'exr' && <div><label className={label}>Canal EXR</label><select value={exrChannel} onChange={(e) => setExrChannel(e.target.value as 'R' | 'G' | 'B' | 'A')} className={input}><option>R</option><option>G</option><option>B</option><option>A</option></select></div>}
                    {(extension === 'exr' || extension === 'tif' || extension === 'tiff') && <label className="flex items-center gap-2 text-[10px] text-[#AFBBB7]"><input type="checkbox" checked={normalize} onChange={(e) => setNormalize(e.target.checked)} className="accent-[#78BFAE]"/> Remapear valores finitos para a faixa de altura informada</label>}
                    <div className="grid grid-cols-2 gap-2"><div><label className={label}>Altura mínima (m)</label><input type="number" value={minHeightMeters} onChange={(e) => setMinHeightMeters(Number(e.target.value))} className={input} /></div><div><label className={label}>Altura máxima (m)</label><input type="number" min={1} max={4000} value={maxHeightMeters} onChange={(e) => setMaxHeightMeters(Number(e.target.value))} className={input} /></div></div>
                    <div className="flex gap-4 text-[11px] text-[#AFBBB7]"><label className="flex items-center gap-2"><input type="checkbox" checked={flipY} onChange={(e) => setFlipY(e.target.checked)} className="accent-[#78BFAE]" /> Inverter eixo Y</label><label className="flex items-center gap-2"><input type="checkbox" checked={invert} onChange={(e) => setInvert(e.target.checked)} className="accent-[#78BFAE]" /> Inverter relevo</label></div>
                  </section>}

                  <div><label className={label}>Escala física</label><div className="grid grid-cols-3 gap-1.5">{SIZE_PRESETS.map((p) => <button key={p.id} type="button" onClick={() => handlePresetChange(p.id)} className={`h-8 rounded-md border text-[10px] font-medium ${preset === p.id ? 'border-[#78BFAE]/60 bg-[#24352F] text-[#A9DECf]' : 'border-white/[0.08] bg-[#111519] text-[#9AA5AA] hover:text-white'}`}>{p.label}</button>)}</div></div>
                  <div className="grid grid-cols-2 gap-2.5"><div><label className={label}>Largura (m)</label><input type="number" min={10} max={16000} value={widthMeters} onChange={(e) => { setPreset('custom'); setWidthMeters(Number(e.target.value) || 0) }} className={input} /></div><div><label className={label}>Comprimento (m)</label><input type="number" min={10} max={16000} value={lengthMeters} onChange={(e) => { setPreset('custom'); setLengthMeters(Number(e.target.value) || 0) }} className={input} /></div></div>
                  <div className="grid grid-cols-2 gap-2.5"><div><label className={label}>Resolução alvo</label><select value={resolution} onChange={(e) => setResolution(Number(e.target.value))} className={input}>{RESOLUTIONS.map((r) => <option key={r} value={r}>{r} × {r} · {(r * r).toLocaleString('pt-BR')} amostras</option>)}</select></div><div><label className={label}>Material base</label><select value={materialName} onChange={(e) => setMaterialName(e.target.value)} className={input}><option value="Quadriculado Procedural">Quadriculado Procedural</option></select></div></div>
                  <div className="grid grid-cols-2 gap-2.5"><div><label className={label}>Altura máxima (m)</label><input type="number" min={1} max={4000} value={maxHeightMeters} onChange={(e) => setMaxHeightMeters(Number(e.target.value) || 1)} className={input} /></div><div><label className={label}>Escala do material (m)</label><input type="number" min={0.5} max={128} step={0.5} value={tileSizeMeters} onChange={(e) => setTileSizeMeters(Number(e.target.value) || 1)} className={input} /></div></div>
                  <div className="rounded-lg border border-[#78BFAE]/20 bg-[#1A2422] p-3 space-y-2"><label className="flex items-center gap-2 text-[10.5px] text-[#D3DED9]"><input type="checkbox" checked={autoLandscape} onChange={(e) => setAutoLandscape(e.target.checked)} />Aplicar materiais automaticamente após criar o terreno</label>{autoLandscape && <select value={autoLandscapePreset} onChange={(e) => setAutoLandscapePreset(e.target.value)} className={input}><option value="PaisagemNatural">Paisagem Natural</option><option value="MontanhasRochosas">Montanhas Rochosas</option><option value="ColinasVerdes">Colinas Verdes</option><option value="ValeNatural">Vale Natural</option><option value="TerrenoArido">Terreno Árido</option></select>}<p className="text-[9px] text-[#93A29E]">Instala automaticamente os materiais de terra e rocha disponíveis. Este pacote não contém material de grama.</p></div>
                  {(error || (estimate && !estimate.isValid)) && <div className="flex items-start gap-2 rounded-md border border-red-400/20 bg-red-500/10 px-3 py-2 text-[11px] text-red-200"><AlertCircle className="mt-0.5 h-4 w-4 shrink-0" /><span>{error || estimate?.validationError}</span></div>}
                  <footer className="flex justify-end gap-2 border-t border-white/[0.08] pt-3"><button type="button" onClick={() => setModal('none')} className="h-8 rounded-md border border-white/[0.1] px-3 text-[11px] text-[#AAB3B8] hover:bg-white/[0.05]">Cancelar</button><button type="submit" disabled={submitting || Boolean(estimate && !estimate.isValid) || ((mode === 'import' || mode === 'library') && !hasSupportedHeightmapFile)} className="h-8 rounded-md bg-[#6EB39F] px-4 text-[11px] font-semibold text-[#10201B] hover:bg-[#82C8B1] disabled:opacity-45">{submitting ? 'Processando…' : mode === 'empty' ? 'Criar terreno' : 'Importar e criar'}</button></footer>
                </form>

                <aside className="border-t border-white/[0.08] bg-[#14191D] p-5 lg:border-l lg:border-t-0">
                  <div className="mb-3 flex items-center justify-between"><div><div className="text-[11px] font-semibold">Vista de cima</div><div className="mt-0.5 text-[10px] text-[#849097]">Proporção e área do terreno</div></div><span className="rounded border border-white/[0.08] px-1.5 py-1 text-[9px] text-[#8F9CA1]">{(widthMeters * lengthMeters / 1_000_000).toFixed(2)} km²</span></div>
                  <div className="relative grid h-[230px] place-items-center overflow-hidden rounded-lg border border-white/[0.08] bg-[#0E1315]" style={{ backgroundImage: 'radial-gradient(circle at center, rgba(130,175,158,.06), transparent 65%), repeating-linear-gradient(0deg, transparent 0px, transparent 23px, rgba(255,255,255,.025) 24px), repeating-linear-gradient(90deg, transparent 0px, transparent 23px, rgba(255,255,255,.025) 24px)' }}>
                    {activePreview
                      ? <img src={activePreview.dataUrl} alt={`Prévia 3D de ${selectedLibrary?.name ?? 'terreno'} renderizada na ${activePreview.renderer}`} className="h-full w-full object-cover" />
                      : <svg width="260" height="190" viewBox="0 0 260 190" className="max-w-full"><defs><linearGradient id="terrainFill" x1="0" x2="1" y1="0" y2="1"><stop stopColor="#6D9A83" stopOpacity=".4"/><stop offset="1" stopColor="#385A4F" stopOpacity=".24"/></linearGradient><clipPath id="terrainClip"><rect x={(260-previewW)/2} y={(190-previewH)/2} width={previewW} height={previewH} rx="7"/></clipPath></defs><rect x={(260-previewW)/2} y={(190-previewH)/2} width={previewW} height={previewH} rx="7" fill="url(#terrainFill)" stroke="#8BC2A9" strokeWidth="1.3"/><g clipPath="url(#terrainClip)" fill="none" stroke="#A1D4B8" strokeOpacity=".38" strokeWidth=".8"><path d="M30 100 C60 50 88 57 113 82 S161 131 207 75"/><path d="M27 109 C56 59 88 67 110 91 S163 142 213 84"/><path d="M28 118 C57 69 91 77 107 101 S164 153 219 93"/><path d="M38 127 C66 83 89 87 103 111 S167 163 225 104"/><path d="M45 67 C72 38 98 43 127 60 S179 81 214 49"/><path d="M45 76 C74 47 101 52 128 69 S181 91 218 59"/></g><circle cx="130" cy="95" r="3" fill="#D5E8DA"/><circle cx="130" cy="95" r="8" fill="none" stroke="#D5E8DA" strokeOpacity=".35"/></svg>}
                    <span className="absolute bottom-2 left-2 rounded bg-black/40 px-1.5 py-1 text-[9px] text-[#AAB7B1]">{widthMeters.toLocaleString('pt-BR')} × {lengthMeters.toLocaleString('pt-BR')} m</span>
                  </div>
                  <div className="mt-4 space-y-2 border-b border-white/[0.07] pb-4 text-[10px]"><Metric label="Vértices" value={estimate?.vertexCount.toLocaleString('pt-BR') ?? '—'} /><Metric label="Triângulos" value={estimate?.triangleCount.toLocaleString('pt-BR') ?? '—'} /><Metric label="Chunks" value={estimate?.chunkCount?.toLocaleString('pt-BR') ?? '—'} /><Metric label="RAM estimada" value={estimate ? `${(estimate.estimatedRamBytes! / 1048576).toFixed(1)} MB` : '—'} /></div>
                  <div className="mt-4 rounded-lg border border-[#C59A5A]/20 bg-[#2B261D] p-3 text-[10px] leading-relaxed text-[#B9AD97]">A malha final é quadrada. Um heightmap com proporção diferente será reamostrado para a resolução selecionada e ajustado à escala física informada.</div>
                  <div className="mt-4 text-[9px] leading-relaxed text-[#738087]">{activePreview ? `Prévia real: ${activePreview.sourceWidth} × ${activePreview.sourceHeight} amostras, capturada pelo renderer ${activePreview.renderer}.` : 'PNG de 8/16 bits preserva a precisão disponível na fonte. RAW/R16 exige dimensões informadas; largura e altura em amostras determinam os bytes esperados.'}</div>
                </aside>
              </div>
            </motion.div>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}

function Metric({ label, value }: { label: string; value: string }) {
  return <div className="flex justify-between"><span className="text-[#879398]">{label}</span><span className="font-medium tabular-nums text-[#CFD8D5]">{value}</span></div>
}
