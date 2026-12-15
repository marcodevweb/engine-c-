import React, { useEffect, useMemo, useState } from 'react';
import {
  Search, X, Maximize2, Minimize2, Heart, Download, CheckCircle2,
  Trash2, Layers, Sparkles, ArrowUpDown, FolderOpen, Box, Image as ImageIcon
} from 'lucide-react';

export interface AssetMapInfo {
  mapType: string;
  fileName: string;
  resolution: string;
  sizeBytes: number;
  colorSpace: string;
}

export interface AssetCatalogEntry {
  id: string;
  name: string;
  category: string;
  subCategory: string;
  resourceType: string;
  resolution: string;
  format: string;
  sizeBytes: number;
  license: string;
  source: string;
  addedAtUtc: string;
  description: string;
  tags: string[];
  maps: AssetMapInfo[];
  missingMaps: string[];
  thumbnailDataUrl: string;
  galleryDataUrls: string[];
  isInstalled: boolean;
  installedResolution?: string;
  isFavorite: boolean;
}

interface AssetStoreModalProps {
  open: boolean;
  initialTab?: 'descobrir' | 'explorar' | 'biblioteca' | 'instalados' | 'favoritos' | 'instalacoes';
  onClose: () => void;
  sendBridge: <T = any>(type: string, payload?: any) => Promise<T>;
  onPaintTerrain?: (id:string)=>Promise<void>;
  onMaterialInstalled?: () => void;
}

const CATEGORIES = [
  'Todos os recursos',
  'Materiais PBR',
  'Texturas',
  'Superfícies',
  'Modelos 3D',
  'Vegetação',
  'Árvores',
  'Gramas',
  'Plantas',
  'Rochas',
  'Montanhas',
  'Construções',
  'Casas',
  'Prédios',
  'Veículos',
  'Estradas',
  'Decalques',
  'HDRI',
  'Áudio',
  'Efeitos visuais',
  'Pincéis',
  'Heightmaps',
  'Pacotes de recursos',
];

function normalizeEntry(raw: any): AssetCatalogEntry {
  const mapsObj = raw?.maps ?? {};
  const maps: AssetMapInfo[] = Array.isArray(mapsObj)
    ? mapsObj
    : Object.values(mapsObj).map((m: any) => ({
        mapType: m.mapType ?? '',
        fileName: m.fileName ?? '',
        resolution: m.widthPx ? `${m.widthPx}×${m.heightPx}` : '—',
        sizeBytes: m.sizeBytes ?? 0,
        colorSpace: m.colorSpace ?? 'Linear',
      }))
  const knownMaps = ['Color', 'Normal', 'Roughness', 'AmbientOcclusion', 'Displacement', 'Metallic', 'Opacity']
  const present = maps.map((m) => m.mapType.toLowerCase())
  const cat: string = raw?.category ?? ''
  const parts = cat.split('/').map((s: string) => s.trim())
  return {
    id: raw?.id ?? '',
    name: raw?.name ?? '',
    category: parts[0] ?? cat,
    subCategory: parts.slice(1).join(' / '),
    resourceType: raw?.type === 'PBRMaterial' ? 'Material PBR' : raw?.type ?? raw?.resourceType ?? '',
    resolution: raw?.resolution ?? '',
    format: raw?.id?.startsWith("flora.") ? "USD → DX12" : (raw?.formats ?? []).join(', ') || raw?.format || 'JPG',
    sizeBytes: raw?.packageSizeBytes ?? raw?.sizeBytes ?? 0,
    license: raw?.license ?? '',
    source: raw?.source ?? '',
    addedAtUtc: raw?.importedUtc ?? raw?.addedAtUtc ?? '',
    description: raw?.description ?? '',
    tags: raw?.tags ?? [],
    maps,
    missingMaps: raw?.missingMaps ?? knownMaps.filter((k) => !present.some((p) => p.includes(k.toLowerCase()))),
    thumbnailDataUrl: raw?.thumbnailDataUrl ?? '',
    galleryDataUrls: raw?.galleryDataUrls ?? (raw?.previews ?? []).map((p: any) => p.dataUrl).filter(Boolean),
    isInstalled: raw?.isInstalledInActiveProject ?? raw?.isInstalled ?? false,
    installedResolution: raw?.installedResolution,
    isFavorite: raw?.isFavorite ?? false,
  }
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export const AssetStoreModal: React.FC<AssetStoreModalProps> = ({
  open,
  initialTab = 'descobrir',
  onClose,
  sendBridge,
  onPaintTerrain,
  onMaterialInstalled,
}) => {
  const [tab, setTab] = useState(initialTab);
  const [maximized, setMaximized] = useState(true);
  const [category, setCategory] = useState('Todos os recursos');
  const [search, setSearch] = useState('');
  const [sortBy, setSortBy] = useState<'name' | 'size' | 'date'>('name');
  const [entries, setEntries] = useState<AssetCatalogEntry[]>([]);
  const [loading, setLoading] = useState(false);
  const [selected, setSelected] = useState<AssetCatalogEntry | null>(null);
  const [galleryIndex, setGalleryIndex] = useState(0);
  const [installRes, setInstallRes] = useState<'1K' | '2K' | '4K'>('2K');
  const [installing, setInstalling] = useState(false);
  const [statusMsg, setStatusMsg] = useState<string | null>(null);

  useEffect(() => {
    setTab(initialTab);
  }, [initialTab]);

  const loadCatalog = async () => {
    setLoading(true);
    try {
      const res = await sendBridge<any>('assetStore.getCatalog', {});
      const rawList: any[] = Array.isArray(res) ? res : res?.entries ?? res?.assets ?? [];
      const list = rawList.map(normalizeEntry);
      setEntries(list);
      if (selected) {
        const updated = list.find((e) => e.id === selected.id);
        if (updated) setSelected(updated);
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (open) loadCatalog();
  }, [open]);

  const filtered = useMemo(() => {
    let list = [...entries];
    if (tab === 'instalados') list = list.filter((e) => e.isInstalled);
    if (tab === 'favoritos') list = list.filter((e) => e.isFavorite);
    if (category !== 'Todos os recursos') {
      list = list.filter(
        (e) =>
          e.category.toLowerCase().includes(category.toLowerCase()) ||
          e.subCategory.toLowerCase().includes(category.toLowerCase()) ||
          e.tags.some((t) => t.toLowerCase().includes(category.toLowerCase()))
      );
    }
    if (search.trim()) {
      const q = search.trim().toLowerCase();
      list = list.filter(
        (e) =>
          e.name.toLowerCase().includes(q) ||
          e.description.toLowerCase().includes(q) ||
          e.tags.some((t) => t.toLowerCase().includes(q))
      );
    }
    list.sort((a, b) => {
      if (sortBy === 'size') return b.sizeBytes - a.sizeBytes;
      if (sortBy === 'date') return b.addedAtUtc.localeCompare(a.addedAtUtc);
      return a.name.localeCompare(b.name, 'pt-BR');
    });
    return list;
  }, [entries, tab, category, search, sortBy]);

  if (!open) return null;

  const handleToggleFavorite = async (id: string, e?: React.MouseEvent) => {
    e?.stopPropagation();
    await sendBridge('assetStore.toggleFavorite', { assetId: id });
    await loadCatalog();
  };

  const handleInstall = async (applyToTerrain: boolean, paintWithBrush=false) => {
    if (!selected) return;
    setInstalling(true);
    setStatusMsg(`Instalando ${selected.name} (${installRes})...`);
    try {
      const res = await sendBridge<{ success: boolean; message?: string; terrainId?: string }>('assetStore.install', {
        assetId: selected.id,
        resolution: installRes,
        applyToTerrain, paintWithBrush,
      });
      if (res?.success) {
        if(paintWithBrush && res.terrainId && onPaintTerrain){await onPaintTerrain(res.terrainId);onClose();return}
        setStatusMsg(
          applyToTerrain
            ? `${selected.name} (${installRes}) instalado e aplicado ao terreno!`
            : `${selected.name} (${installRes}) instalado no projeto!`
        );
        await loadCatalog();
        onMaterialInstalled?.();
      } else {
        setStatusMsg(res?.message ?? 'Falha ao instalar recurso.');
      }
    } catch (err: any) {
      setStatusMsg(err?.message ?? 'Erro inesperado ao instalar recurso.');
    } finally {
      setInstalling(false);
    }
  };

  const selectEntry = (entry: AssetCatalogEntry) => {
    setSelected(entry);
    const sourceResolution = entry.resolution.toUpperCase();
    setInstallRes(sourceResolution.includes('4K') ? '4K' : sourceResolution.includes('1K') ? '1K' : '2K');
  };

  const handleUninstall = async (id: string) => {
    await sendBridge('assetStore.uninstall', { assetId: id });
    setStatusMsg('Recurso removido do projeto.');
    await loadCatalog();
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 backdrop-blur-sm">
      <div
        className={`flex flex-col bg-[#111318] border border-[#2a2f3a] text-[#e5e7eb] shadow-2xl overflow-hidden transition-all ${
          maximized ? 'w-[98vw] h-[95vh] rounded-md' : 'w-[1160px] h-[760px] rounded-lg'
        }`}
      >
        {/* Top Bar */}
        <div className="flex items-center justify-between px-4 h-12 bg-[#161920] border-b border-[#252a34] shrink-0">
          <div className="flex items-center gap-5">
            <div className="flex items-center gap-2 font-semibold text-sm text-white">
              <Sparkles className="w-4 h-4 text-[#3b82f6]" />
              <span>Loja de Assets</span>
            </div>
            <nav className="flex items-center gap-1 text-xs">
              {(
                [
                  ['descobrir', 'Descobrir'],
                  ['explorar', 'Explorar'],
                  ['biblioteca', 'Minha Biblioteca'],
                  ['instalados', 'Instalados'],
                  ['favoritos', 'Favoritos'],
                  ['instalacoes', 'Gerenciador de Instalações'],
                ] as const
              ).map(([key, label]) => (
                <button
                  key={key}
                  onClick={() => {
                    setTab(key);
                    setSelected(null);
                  }}
                  className={`px-2.5 py-1.5 rounded transition-colors ${
                    tab === key
                      ? 'bg-[#2563eb]/20 text-[#60a5fa] font-medium'
                      : 'text-[#9ca3af] hover:text-white hover:bg-[#1f242d]'
                  }`}
                >
                  {label}
                </button>
              ))}
            </nav>
          </div>

          <div className="flex items-center gap-2">
            <div className="relative w-64">
              <Search className="w-3.5 h-3.5 text-[#6b7280] absolute left-2.5 top-1/2 -translate-y-1/2" />
              <input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Pesquisar recursos, tags..."
                className="w-full pl-8 pr-3 py-1 text-xs bg-[#0d0f13] border border-[#2a2f3a] rounded text-white placeholder-[#6b7280] focus:outline-none focus:border-[#3b82f6]"
              />
            </div>
            <button
              onClick={() => setMaximized((v) => !v)}
              className="p-1.5 rounded hover:bg-[#232832] text-[#9ca3af] hover:text-white"
              title={maximized ? 'Restaurar' : 'Maximizar'}
            >
              {maximized ? <Minimize2 className="w-4 h-4" /> : <Maximize2 className="w-4 h-4" />}
            </button>
            <button
              onClick={onClose}
              className="p-1.5 rounded hover:bg-[#dc2626]/20 text-[#9ca3af] hover:text-[#f87171]"
              title="Fechar e voltar ao Editor"
            >
              <X className="w-4 h-4" />
            </button>
          </div>
        </div>

        {/* Body */}
        <div className="flex flex-1 min-h-0">
          {/* Sidebar */}
          <aside className="w-56 bg-[#14171d] border-r border-[#252a34] overflow-y-auto p-2 shrink-0">
            <div className="text-[11px] uppercase tracking-wider text-[#6b7280] px-2 py-1.5 font-semibold">
              Categorias
            </div>
            <div className="space-y-0.5">
              {CATEGORIES.map((cat) => (
                <button
                  key={cat}
                  onClick={() => {
                    setCategory(cat);
                    setSelected(null);
                  }}
                  className={`w-full text-left px-2.5 py-1.5 rounded text-xs transition-colors ${
                    category === cat
                      ? 'bg-[#2563eb]/20 text-[#60a5fa] font-medium'
                      : 'text-[#9ca3af] hover:text-white hover:bg-[#1c2029]'
                  }`}
                >
                  {cat}
                </button>
              ))}
            </div>
          </aside>

          {/* Main Content */}
          <main className="flex-1 overflow-y-auto p-5 bg-[#111318]">
            {statusMsg && (
              <div className="mb-4 px-3 py-2 rounded bg-[#1e293b] border border-[#3b82f6]/40 text-xs text-[#93c5fd] flex items-center justify-between">
                <span>{statusMsg}</span>
                <button onClick={() => setStatusMsg(null)} className="text-[#93c5fd] hover:text-white">
                  <X className="w-3.5 h-3.5" />
                </button>
              </div>
            )}

            {selected ? (
              /* Details Page */
              <div className="space-y-5">
                <div className="flex items-center justify-between">
                  <button
                    onClick={() => setSelected(null)}
                    className="text-xs text-[#60a5fa] hover:underline"
                  >
                    ← Voltar para {category}
                  </button>
                  <button
                    onClick={(e) => handleToggleFavorite(selected.id, e)}
                    className={`flex items-center gap-1.5 px-3 py-1 rounded text-xs border ${
                      selected.isFavorite
                        ? 'border-[#ec4899]/50 bg-[#ec4899]/10 text-[#f472b6]'
                        : 'border-[#2a2f3a] bg-[#191c22] text-[#9ca3af]'
                    }`}
                  >
                    <Heart className="w-3.5 h-3.5" />
                    {selected.isFavorite ? 'Favoritado' : 'Favoritar'}
                  </button>
                </div>

                <div className="grid grid-cols-12 gap-6">
                  {/* Left: 3D Sphere / Gallery */}
                  <div className="col-span-7 space-y-3">
                    <div className="aspect-video bg-[#0b0d11] border border-[#252a34] rounded-lg overflow-hidden flex items-center justify-center relative">
                      {selected.galleryDataUrls[galleryIndex] || selected.thumbnailDataUrl ? (
                        <img
                          src={selected.galleryDataUrls[galleryIndex] || selected.thumbnailDataUrl}
                          alt={selected.name}
                          className="w-full h-full object-contain"
                        />
                      ) : (
                        <Box className="w-16 h-16 text-[#374151]" />
                      )}
                      <div className="absolute bottom-2 left-2 px-2 py-0.5 rounded bg-black/70 text-[11px] text-[#9ca3af]">
                        {(selected.id.startsWith("flora.") || selected.id==="model.hercilio")?selected.id==="model.hercilio"?"Modelo 3D":"MegaPlants":"Visualização PBR"} ({galleryIndex + 1}/{Math.max(1, selected.galleryDataUrls.length)})
                      </div>
                    </div>

                    {selected.galleryDataUrls.length > 1 && (
                      <div className="grid grid-cols-8 gap-2">
                        {selected.galleryDataUrls.map((url, idx) => (
                          <button
                            key={idx}
                            onClick={() => setGalleryIndex(idx)}
                            className={`aspect-square rounded overflow-hidden border ${
                              galleryIndex === idx ? 'border-[#3b82f6]' : 'border-[#252a34]'
                            } bg-[#0b0d11]`}
                          >
                            <img src={url} alt={`Vista ${idx + 1}`} className="w-full h-full object-cover" />
                          </button>
                        ))}
                      </div>
                    )}

{!(selected.id.startsWith("flora.") || selected.id==="model.hercilio") && (                    <div className="bg-[#161920] border border-[#252a34] rounded-lg p-4 space-y-2">
                      <h3 className="text-xs font-semibold uppercase tracking-wider text-[#9ca3af]">
                        Mapas PBR Detectados
                      </h3>
                      <div className="grid grid-cols-2 gap-2 text-xs">
                        {selected.maps.map((m) => (
                          <div
                            key={m.fileName}
                            className="flex items-center justify-between px-2.5 py-1.5 rounded bg-[#111318] border border-[#222630]"
                          >
                            <span className="font-medium text-white">{m.mapType}</span>
                            <span className="text-[#9ca3af]">
                              {m.resolution} · {formatBytes(m.sizeBytes)}
                            </span>
                          </div>
                        ))}
                      </div>
                      {selected.missingMaps.length > 0 && (
                        <p className="text-[11px] text-[#6b7280] pt-1">
                          Mapas ausentes (valores físicos padrão): {selected.missingMaps.join(', ')}
                        </p>
                      )}
                    </div>)}
                  </div>

                  {/* Right: Metadata & Install */}
                  <div className="col-span-5 space-y-4">
                    <div className="bg-[#161920] border border-[#252a34] rounded-lg p-5 space-y-4">
                      <div>
                        <div className="text-xs text-[#60a5fa] font-medium">
                          {selected.category} / {selected.subCategory}
                        </div>
                        <h1 className="text-2xl font-bold text-white mt-1">{selected.name}</h1>
                        <p className="text-xs text-[#9ca3af] mt-2 leading-relaxed">{selected.description}</p>
                      </div>

                      <div className="grid grid-cols-2 gap-2 text-xs border-y border-[#252a34] py-3">
                        <div>
                          <span className="text-[#6b7280]">Resolução:</span>{' '}
                          <span className="text-white font-medium">{selected.resolution}</span>
                        </div>
                        <div>
                          <span className="text-[#6b7280]">Formato:</span>{' '}
                          <span className="text-white font-medium">{selected.format}</span>
                        </div>
                        <div>
                          <span className="text-[#6b7280]">Tamanho:</span>{' '}
                          <span className="text-white font-medium">{formatBytes(selected.sizeBytes)}</span>
                        </div>
                        <div>
                          <span className="text-[#6b7280]">Licença:</span>{' '}
                          <span className="text-white font-medium">{selected.license}</span>
                        </div>
                      </div>

{!(selected.id.startsWith("flora.") || selected.id==="model.hercilio") && (                      <div className="space-y-2">
                        <label className="text-xs text-[#9ca3af] block">Qualidade de Instalação</label>
                        <div className="grid grid-cols-3 gap-2">
                          {(['1K', '2K', '4K'] as const).map((r) => (
                            <button
                              key={r}
                              onClick={() => setInstallRes(r)}
                              className={`py-1.5 rounded text-xs font-medium border ${
                                installRes === r
                                  ? 'bg-[#2563eb]/20 border-[#3b82f6] text-[#60a5fa]'
                                  : 'bg-[#111318] border-[#2a2f3a] text-[#9ca3af] hover:text-white'
                              }`}
                            >
                              {r}
                            </button>
                          ))}
                        </div>
                      </div>)}

                      <div className="space-y-2 pt-1">
                        <button
                          disabled={installing}
                          onClick={() => handleInstall(false)}
                          className="w-full py-2.5 rounded bg-[#2563eb] hover:bg-[#1d4ed8] disabled:opacity-50 text-white text-xs font-semibold flex items-center justify-center gap-2"
                        >
                          <Download className="w-4 h-4" />
                          {(selected.id.startsWith("flora.") || selected.id==="model.hercilio") ? selected.id==="model.hercilio"?"Instalar em Models / Hercilio":"Instalar na pasta Vegetation" : selected.isInstalled ? `Reinstalar (${installRes})` : `Instalar no Projeto (${installRes})`}
                        </button>
                        {!(selected.id.startsWith("flora.") || selected.id==="model.hercilio") && onPaintTerrain && <button disabled={installing} onClick={()=>handleInstall(false,true)} className="w-full py-2 rounded bg-[#174536] border border-[#357d65] hover:bg-[#205944] text-emerald-100 text-xs font-semibold">Instalar e pintar com pincel</button>}
                        <button
                          disabled={installing}
                          hidden={(selected.id.startsWith("flora.") || selected.id==="model.hercilio")} style={(selected.id.startsWith("flora.") || selected.id==="model.hercilio")?{display:"none"}:{}} onClick={() => {if(confirm("Preencher todo o terreno com este material?"))void handleInstall(true)}}
                          className="w-full py-2 rounded bg-[#191c22] hover:bg-[#232832] border border-[#3b82f6]/50 text-[#60a5fa] text-xs font-medium flex items-center justify-center gap-2"
                        >
                          <Layers className="w-4 h-4" />
                          Instalar e preencher todo o terreno
                        </button>
                        {selected.isInstalled && !(selected.id.startsWith("flora.") || selected.id==="model.hercilio") && (
                          <button
                            onClick={() => handleUninstall(selected.id)}
                            className="w-full py-1.5 rounded bg-[#191c22] hover:bg-[#7f1d1d]/30 border border-[#2a2f3a] text-[#f87171] text-xs flex items-center justify-center gap-1.5"
                          >
                            <Trash2 className="w-3.5 h-3.5" />
                            Remover do Projeto
                          </button>
                        )}
                      </div>

                      <div className="flex flex-wrap gap-1.5 pt-2">
                        {selected.tags.map((tag) => (
                          <span
                            key={tag}
                            className="px-2 py-0.5 rounded bg-[#111318] border border-[#252a34] text-[11px] text-[#9ca3af]"
                          >
                            {tag}
                          </span>
                        ))}
                      </div>
                    </div>
                  </div>
                </div>
              </div>
            ) : (
              /* Grid View */
              <div className="space-y-4">
                <div className="flex items-center justify-between">
                  <div>
                    <h2 className="text-base font-semibold text-white">{category}</h2>
                    <p className="text-xs text-[#6b7280]">
                      {filtered.length} {filtered.length === 1 ? 'recurso encontrado' : 'recursos encontrados'}
                    </p>
                  </div>
                  <div className="flex items-center gap-2 text-xs">
                    <ArrowUpDown className="w-3.5 h-3.5 text-[#6b7280]" />
                    <select
                      value={sortBy}
                      onChange={(e) => setSortBy(e.target.value as any)}
                      className="bg-[#161920] border border-[#2a2f3a] rounded px-2 py-1 text-xs text-white"
                    >
                      <option value="name">Ordem alfabética</option>
                      <option value="size">Tamanho</option>
                      <option value="date">Data de adição</option>
                    </select>
                  </div>
                </div>

                {loading ? (
                  <div className="grid grid-cols-4 gap-4">
                    {[1, 2, 3, 4].map((i) => (
                      <div key={i} className="h-64 rounded-lg bg-[#161920] animate-pulse border border-[#252a34]" />
                    ))}
                  </div>
                ) : filtered.length === 0 ? (
                  <div className="flex flex-col items-center justify-center py-20 text-center border border-dashed border-[#252a34] rounded-lg bg-[#14171d]/50">
                    <FolderOpen className="w-10 h-10 text-[#4b5563] mb-3" />
                    <div className="text-sm font-medium text-[#d1d5db]">Nenhum recurso nesta categoria</div>
                    <p className="text-xs text-[#6b7280] mt-1 max-w-md">
                      Esta categoria ainda não possui pacotes importados na biblioteca central.
                    </p>
                  </div>
                ) : (
                  <div className="grid grid-cols-4 gap-4">
                    {filtered.map((item) => (
                      <div
                        key={item.id}
                        onClick={() => {
                          selectEntry(item);
                          setGalleryIndex(0);
                        }}
                        className="group cursor-pointer bg-[#161920] border border-[#252a34] hover:border-[#3b82f6] rounded-lg overflow-hidden transition-all hover:-translate-y-0.5 shadow-md"
                      >
                        <div className="aspect-square bg-[#0d0f13] relative overflow-hidden flex items-center justify-center">
                          {item.thumbnailDataUrl ? (
                            <img
                              src={item.thumbnailDataUrl}
                              alt={item.name}
                              className="w-full h-full object-cover group-hover:scale-105 transition-transform duration-300"
                            />
                          ) : (
                            <ImageIcon className="w-10 h-10 text-[#374151]" />
                          )}
                          <button
                            onClick={(e) => handleToggleFavorite(item.id, e)}
                            className={`absolute top-2 right-2 p-1.5 rounded-full bg-black/60 backdrop-blur-sm ${
                              item.isFavorite ? 'text-[#f472b6]' : 'text-[#9ca3af] hover:text-white'
                            }`}
                          >
                            <Heart className="w-3.5 h-3.5" />
                          </button>
                          {item.isInstalled && (
                            <div className="absolute top-2 left-2 px-2 py-0.5 rounded bg-[#16a34a]/90 text-white text-[10px] font-semibold flex items-center gap-1">
                              <CheckCircle2 className="w-3 h-3" />
                              Instalado ({item.installedResolution})
                            </div>
                          )}
                        </div>
                        <div className="p-3 space-y-1">
                          <div className="flex items-center justify-between">
                            <h3 className="text-sm font-semibold text-white truncate">{item.name}</h3>
                            <span className="text-[11px] px-1.5 py-0.5 rounded bg-[#111318] border border-[#2a2f3a] text-[#9ca3af]">
                              {item.resolution}
                            </span>
                          </div>
                          <div className="text-[11px] text-[#6b7280] truncate">
                            {item.category} · {item.resourceType}
                          </div>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            )}
          </main>
        </div>
      </div>
    </div>
  );
};
