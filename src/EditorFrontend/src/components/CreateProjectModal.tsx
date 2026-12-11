import { useEffect, useState } from 'react'
import * as Dialog from '@radix-ui/react-dialog'
import { motion } from 'motion/react'
import { FolderSearch, X, AlertCircle, CheckCircle2 } from 'lucide-react'
import { engineBridge } from '../bridge/engineBridge'
import { useEngineStore } from '../store/useEngineStore'
import type { ProjectValidationResult } from '../types/engine'

export function CreateProjectModal() {
  const { modal, setModal, defaultProjectsDir, createProject } = useEngineStore()
  const isOpen = modal === 'createProject'

  const [name, setName] = useState('')
  const [location, setLocation] = useState('')
  const [validation, setValidation] = useState<ProjectValidationResult | null>(null)
  const [submitting, setSubmitting] = useState(false)
  const [submitError, setSubmitError] = useState<string | null>(null)

  useEffect(() => {
    if (isOpen) {
      setName('')
      setLocation(defaultProjectsDir)
      setValidation(null)
      setSubmitError(null)
    }
  }, [isOpen, defaultProjectsDir])

  useEffect(() => {
    if (!isOpen) return
    let cancelled = false
    const timer = window.setTimeout(async () => {
      try {
        const res = await engineBridge.sendRequest<ProjectValidationResult>('projects.validate', {
          name,
          location,
        })
        if (!cancelled) setValidation(res)
      } catch {
        // Ignore transient validation errors
      }
    }, 100)
    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [isOpen, name, location])

  const handleBrowse = async () => {
    try {
      const res = await engineBridge.sendRequest<{ path: string | null }>('projects.pickFolder', {
        initialPath: location || defaultProjectsDir,
      })
      if (res.path) {
        setLocation(res.path)
      }
    } catch {
      // cancelled
    }
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!validation?.isValid || submitting) return
    setSubmitting(true)
    setSubmitError(null)
    try {
      await createProject(name.trim(), location.trim())
    } catch (err) {
      setSubmitError((err as Error).message)
    } finally {
      setSubmitting(false)
    }
  }

  const finalPathPreview =
    validation?.finalDirectory ||
    (location && name.trim() ? `${location.replace(/[\\/]$/, '')}\\${name.trim()}` : location || '—')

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
              className="w-full max-w-[520px] rounded-lg bg-[#191C22] border border-white/[0.12] shadow-2xl overflow-hidden text-[#E6EAF2]"
            >
              <div className="px-5 py-3.5 border-b border-white/[0.08] flex items-center justify-between bg-[#161920]">
                <Dialog.Title className="text-[14px] font-semibold">
                  Criar novo jogo
                </Dialog.Title>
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
                <div>
                  <label className="block text-[12px] font-medium text-[#98A2B3] mb-1.5">
                    Nome do jogo
                  </label>
                  <input
                    type="text"
                    autoFocus
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    placeholder="Ex: Teste Engine"
                    className="w-full h-8.5 px-3 rounded bg-[#0D0F13] border border-white/[0.1] text-[13px] text-[#E6EAF2] placeholder:text-[#667085] focus:outline-none focus:border-[#3B82F6]"
                  />
                </div>

                <div>
                  <label className="block text-[12px] font-medium text-[#98A2B3] mb-1.5">
                    Localização do projeto
                  </label>
                  <div className="flex gap-2">
                    <input
                      type="text"
                      value={location}
                      onChange={(e) => setLocation(e.target.value)}
                      className="flex-1 h-8.5 px-3 rounded bg-[#0D0F13] border border-white/[0.1] text-[12px] text-[#E6EAF2] focus:outline-none focus:border-[#3B82F6]"
                    />
                    <button
                      type="button"
                      onClick={handleBrowse}
                      className="h-8.5 px-3 rounded bg-[#232833] hover:bg-[#2C3340] border border-white/[0.08] text-[12px] font-medium flex items-center gap-1.5 cursor-pointer shrink-0 transition-colors"
                    >
                      <FolderSearch className="w-3.5 h-3.5 text-[#60A5FA]" />
                      <span>Procurar pasta</span>
                    </button>
                  </div>
                </div>

                {/* Final path preview */}
                <div className="p-3 rounded bg-[#111318] border border-white/[0.07] space-y-1">
                  <div className="text-[11px] font-medium text-[#98A2B3]">
                    Caminho final do projeto
                  </div>
                  <div className="text-[12px] text-[#E6EAF2] break-all font-mono">
                    {finalPathPreview}
                  </div>
                </div>

                {/* Validation feedback */}
                {(submitError || (validation && name.length > 0)) && (
                  <div
                    className={`flex items-start gap-2 text-[12px] px-3 py-2 rounded border ${
                      submitError || !validation?.isValid
                        ? 'bg-[#EF4444]/10 border-[#EF4444]/30 text-[#FCA5A5]'
                        : 'bg-[#22C55E]/10 border-[#22C55E]/25 text-[#86EFAC]'
                    }`}
                  >
                    {submitError || !validation?.isValid ? (
                      <>
                        <AlertCircle className="w-4 h-4 shrink-0 mt-0.5 text-[#EF4444]" />
                        <span>{submitError || validation?.errorMessage}</span>
                      </>
                    ) : (
                      <>
                        <CheckCircle2 className="w-4 h-4 shrink-0 mt-0.5 text-[#22C55E]" />
                        <span>Pronto para criar estrutura do projeto.</span>
                      </>
                    )}
                  </div>
                )}

                <div className="pt-2 flex items-center justify-end gap-2 border-t border-white/[0.08]">
                  <button
                    type="button"
                    onClick={() => setModal('none')}
                    className="h-8 px-3.5 rounded bg-transparent hover:bg-white/[0.06] border border-white/[0.1] text-[12px] font-medium text-[#E6EAF2] cursor-pointer"
                  >
                    Cancelar
                  </button>
                  <button
                    type="submit"
                    disabled={!validation?.isValid || submitting}
                    className="h-8 px-4 rounded bg-[#3B82F6] hover:bg-[#2563EB] disabled:opacity-45 disabled:pointer-events-none text-[12px] font-medium text-white cursor-pointer transition-colors"
                  >
                    {submitting ? 'Criando...' : 'Criar Jogo'}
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
