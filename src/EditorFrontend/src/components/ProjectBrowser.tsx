import { useMemo, useState } from 'react'
import { motion } from 'motion/react'
import * as DropdownMenu from '@radix-ui/react-dropdown-menu'
import {
  FolderOpen,
  MoreVertical,
  Plus,
  Search,
  Trash2,
  Cpu,
  Clock,
  Folder,
  Layers,
} from 'lucide-react'
import { useEngineStore } from '../store/useEngineStore'
import { BrandLogo } from './BrandLogo'

function formatDate(iso: string): string {
  try {
    const d = new Date(iso)
    return d.toLocaleString('pt-BR', {
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    })
  } catch {
    return iso
  }
}

export function ProjectBrowser() {
  const {
    appInfo,
    projects,
    loadingProjects,
    setModal,
    openProject,
    openProjectFolder,
    removeRecentProject,
  } = useEngineStore()

  const [query, setQuery] = useState('')
  const [openingId, setOpeningId] = useState<string | null>(null)

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase()
    if (!q) return projects
    return projects.filter(
      (p) =>
        p.name.toLowerCase().includes(q) ||
        p.projectDirectory.toLowerCase().includes(q),
    )
  }, [projects, query])

  const handleOpen = async (id: string, filePath: string) => {
    setOpeningId(id)
    try {
      await openProject(filePath)
    } finally {
      setOpeningId(null)
    }
  }

  return (
    <motion.div
      initial={{ opacity: 0 }}
      animate={{ opacity: 1 }}
      exit={{ opacity: 0 }}
      transition={{ duration: 0.16 }}
      className="w-full h-full flex flex-col bg-[#111318] text-[#E6EAF2]"
    >
      {/* Top Bar */}
      <header className="h-12 px-5 flex items-center justify-between border-b border-white/[0.08] bg-[#161920] shrink-0">
        <div className="flex items-center gap-3">
          <BrandLogo size={22} />
          <div className="flex items-baseline gap-2">
            <span className="text-[14px] font-semibold tracking-tight text-[#E6EAF2]">
              {appInfo?.name ?? 'Engine C#'}
            </span>
            <span className="text-[11px] font-medium px-1.5 py-0.5 rounded bg-white/[0.06] text-[#98A2B3] tabular-nums">
              v{appInfo?.version ?? '0.1.0'}
            </span>
          </div>
        </div>

        <div className="flex items-center gap-3 text-[12px] text-[#98A2B3]">
          <button
            onClick={() => useEngineStore.getState().openValidationScene()}
            className="h-7 px-3 rounded bg-[#232833] hover:bg-[#3B82F6] border border-white/[0.08] text-[12px] font-medium text-[#E6EAF2] cursor-pointer transition-colors"
          >
            Abrir Cena de Validação
          </button>
          <div className="flex items-center gap-1.5 px-2.5 py-1 rounded bg-[#111318] border border-white/[0.06]">
            <Cpu className="w-3.5 h-3.5 text-[#3B82F6]" />
            <span className="truncate max-w-[260px]">
              {appInfo?.gpuName ?? 'GPU DirectX 12'}
            </span>
            <span className="text-[#667085]">•</span>
            <span className="text-[#60A5FA] font-medium">DirectX 12</span>
          </div>
        </div>
      </header>

      {/* Main Content */}
      <main className="flex-1 overflow-y-auto px-8 py-7">
        <div className="max-w-[1200px] mx-auto">
          {/* Header & Actions */}
          <div className="flex flex-wrap items-end justify-between gap-4 pb-6 border-b border-white/[0.08]">
            <div>
                <h1 className="text-[22px] font-semibold tracking-[-0.02em] text-[#E6EAF2]">
                Projetos
              </h1>
              <p className="mt-1 text-[13px] text-[#98A2B3]">
                Crie um novo jogo ou continue trabalhando em um projeto recente.
              </p>
            </div>

            <div className="flex items-center gap-3">
              <div className="relative w-64">
                <Search className="w-3.5 h-3.5 text-[#667085] absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                <input
                  type="text"
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                  placeholder="Buscar projetos..."
                  aria-label="Buscar projetos"
                  className="w-full h-8 pl-8 pr-3 rounded-md bg-[#0D0F13] border border-white/[0.09] text-[13px] text-[#E6EAF2] placeholder:text-[#667085] focus:outline-none focus:border-[#3B82F6] transition-colors duration-150"
                />
              </div>

              <motion.button
                whileHover={{ y: -1 }}
                whileTap={{ scale: 0.98 }}
                transition={{ duration: 0.12 }}
                onClick={() => setModal('createProject')}
                className="h-8 px-3.5 rounded-md bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[13px] font-medium flex items-center gap-1.5 cursor-pointer focus:outline-none focus:ring-2 focus:ring-[#3B82F6]/50 transition-colors duration-150"
              >
                <Plus className="w-4 h-4" />
                <span>Criar Jogo</span>
              </motion.button>
            </div>
          </div>

          {/* Section label */}
          <div className="mt-5 mb-4 flex items-center justify-between">
            <span className="text-[12px] font-medium text-[#98A2B3]">
              Projetos recentes ({filtered.length})
            </span>
          </div>

          {/* Content State */}
          {loadingProjects ? (
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
              {[1, 2, 3].map((idx) => (
                <div
                  key={idx}
                  className="rounded-lg bg-[#191C22] border border-white/[0.07] overflow-hidden animate-pulse"
                >
                  <div className="aspect-video bg-[#111318]" />
                  <div className="p-3.5 space-y-2">
                    <div className="h-4 w-36 bg-white/[0.06] rounded" />
                    <div className="h-3 w-48 bg-white/[0.04] rounded" />
                  </div>
                </div>
              ))}
            </div>
          ) : filtered.length === 0 ? (
            <div className="mt-6 rounded-lg border border-white/[0.08] bg-[#191C22] py-16 px-6 flex flex-col items-center text-center">
              <div className="w-12 h-12 rounded-lg bg-[#111318] border border-white/[0.08] flex items-center justify-center mb-4">
                <Layers className="w-5 h-5 text-[#3B82F6]" />
              </div>
              <h2 className="text-[15px] font-semibold text-[#E6EAF2]">
                {query ? 'Nenhum projeto encontrado' : 'Nenhum projeto criado ainda'}
              </h2>
              <p className="mt-1.5 max-w-md text-[13px] text-[#98A2B3]">
                {query
                  ? `Não encontramos projetos correspondentes a "${query}".`
                  : 'Crie seu primeiro projeto para iniciar o editor nativo DirectX 12 e começar a construir cenários.'}
              </p>
              {!query && (
                <motion.button
                  whileTap={{ scale: 0.98 }}
                  onClick={() => setModal('createProject')}
                  className="mt-5 h-8 px-4 rounded-md bg-[#3B82F6] hover:bg-[#2563EB] text-white text-[13px] font-medium flex items-center gap-1.5 cursor-pointer transition-colors duration-150"
                >
                  <Plus className="w-4 h-4" />
                  <span>Criar primeiro jogo</span>
                </motion.button>
              )}
            </div>
          ) : (
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4 pb-8">
              {filtered.map((project) => (
                <motion.article
                  key={project.id}
                  initial={{ opacity: 0, y: 6 }}
                  animate={{ opacity: 1, y: 0 }}
                  transition={{ duration: 0.16 }}
                  className="group rounded-lg bg-[#191C22] border border-white/[0.08] hover:border-[#3B82F6]/50 transition-colors duration-150 overflow-hidden flex flex-col"
                >
                  {/* Thumbnail */}
                  <div
                    onClick={() => handleOpen(project.id, project.projectFilePath)}
                    className="relative aspect-video bg-[#0D0F13] border-b border-white/[0.07] overflow-hidden cursor-pointer"
                  >
                    {project.hasThumbnail && project.thumbnailDataUrl ? (
                      <img
                        src={project.thumbnailDataUrl}
                        alt={`Prévia de ${project.name}`}
                        className="w-full h-full object-cover group-hover:scale-[1.02] transition-transform duration-200"
                      />
                    ) : (
                      <div className="w-full h-full flex flex-col items-center justify-center text-[#667085] gap-1.5">
                        <Layers className="w-6 h-6 text-[#3B82F6]/60" />
                        <span className="text-[11px]">Cena inicial sem captura</span>
                      </div>
                    )}
                  </div>

                  {/* Body */}
                  <div className="p-3.5 flex-1 flex flex-col justify-between gap-3">
                    <div>
                      <div className="flex items-start justify-between gap-2">
                        <h3 className="text-[14px] font-semibold text-[#E6EAF2] truncate">
                          {project.name}
                        </h3>

                        <DropdownMenu.Root>
                          <DropdownMenu.Trigger asChild>
                            <button
                              aria-label={`Opções de ${project.name}`}
                              className="w-6 h-6 rounded flex items-center justify-center text-[#98A2B3] hover:text-[#E6EAF2] hover:bg-white/[0.07] cursor-pointer focus:outline-none focus:ring-1 focus:ring-[#3B82F6]"
                            >
                              <MoreVertical className="w-3.5 h-3.5" />
                            </button>
                          </DropdownMenu.Trigger>
                          <DropdownMenu.Portal>
                            <DropdownMenu.Content
                              align="end"
                              sideOffset={4}
                              className="z-50 min-w-[190px] rounded-md bg-[#20242C] border border-white/[0.12] p-1 shadow-xl text-[12px] text-[#E6EAF2]"
                            >
                              <DropdownMenu.Item
                                onSelect={() => openProjectFolder(project.projectDirectory)}
                                className="flex items-center gap-2 px-2.5 py-1.5 rounded cursor-pointer hover:bg-white/[0.08] outline-none"
                              >
                                <Folder className="w-3.5 h-3.5 text-[#98A2B3]" />
                                <span>Abrir no Explorador</span>
                              </DropdownMenu.Item>
                              <DropdownMenu.Separator className="my-1 h-px bg-white/[0.08]" />
                              <DropdownMenu.Item
                                onSelect={() => removeRecentProject(project.id)}
                                className="flex items-center gap-2 px-2.5 py-1.5 rounded cursor-pointer text-[#F87171] hover:bg-[#EF4444]/15 outline-none"
                              >
                                <Trash2 className="w-3.5 h-3.5" />
                                <span>Remover dos recentes</span>
                              </DropdownMenu.Item>
                            </DropdownMenu.Content>
                          </DropdownMenu.Portal>
                        </DropdownMenu.Root>
                      </div>

                      <div className="mt-1 flex items-center gap-1.5 text-[11px] text-[#98A2B3] tabular-nums">
                        <Clock className="w-3 h-3 text-[#667085]" />
                        <span>{formatDate(project.lastModifiedUtc)}</span>
                      </div>

                      <p
                        title={project.projectDirectory}
                        className="mt-1.5 text-[11px] text-[#667085] truncate"
                      >
                        {project.projectDirectory}
                      </p>
                    </div>

                    <button
                      onClick={() => handleOpen(project.id, project.projectFilePath)}
                      disabled={openingId === project.id}
                      className="w-full h-7.5 rounded bg-[#232833] hover:bg-[#3B82F6] text-[#E6EAF2] hover:text-white border border-white/[0.08] hover:border-transparent text-[12px] font-medium flex items-center justify-center gap-1.5 cursor-pointer transition-colors duration-150 disabled:opacity-50"
                    >
                      <FolderOpen className="w-3.5 h-3.5" />
                      <span>{openingId === project.id ? 'Abrindo...' : 'Abrir Jogo'}</span>
                    </button>
                  </div>
                </motion.article>
              ))}
            </div>
          )}
        </div>
      </main>
    </motion.div>
  )
}
