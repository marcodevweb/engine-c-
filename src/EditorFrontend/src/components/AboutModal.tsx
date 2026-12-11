import * as Dialog from '@radix-ui/react-dialog'
import { motion } from 'motion/react'
import { X } from 'lucide-react'
import { useEngineStore } from '../store/useEngineStore'
import { BrandLogo } from './BrandLogo'

export function AboutModal() {
  const { modal, setModal, appInfo } = useEngineStore()
  const isOpen = modal === 'about'

  return (
    <Dialog.Root open={isOpen} onOpenChange={(open) => !open && setModal('none')}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-black/65" />
        <Dialog.Content asChild>
          <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
            <motion.div
              initial={{ opacity: 0, scale: 0.97 }}
              animate={{ opacity: 1, scale: 1 }}
              transition={{ duration: 0.15 }}
              className="w-full max-w-[460px] rounded-lg bg-[#191C22] border border-white/[0.12] shadow-2xl overflow-hidden text-[#E6EAF2]"
            >
              <div className="px-5 py-3.5 border-b border-white/[0.08] flex items-center justify-between bg-[#161920]">
                <div className="flex items-center gap-2">
                  <BrandLogo size={18} />
                  <Dialog.Title className="text-[14px] font-semibold">
                    Sobre o Motor Gráfico C#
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

              <div className="p-5 space-y-3 text-[12px]">
                <p className="text-[#98A2B3]">
                  Motor gráfico nativo Windows em C# (.NET 8) com renderização DirectX 12,
                  céu atmosférico fisicamente baseado, iluminação PBR, sombras em cascatas,
                  iluminação global e oclusão ambiental.
                </p>

                <div className="rounded bg-[#111318] border border-white/[0.07] p-3 space-y-1.5">
                  <div className="flex justify-between">
                    <span className="text-[#98A2B3]">Versão</span>
                    <span className="tabular-nums">{appInfo?.version ?? '0.2.0'}</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#98A2B3]">API Gráfica</span>
                    <span>DirectX 12 (Vortice.Windows)</span>
                  </div>
                  <div className="flex justify-between">
                    <span className="text-[#98A2B3]">Placa de Vídeo</span>
                    <span className="truncate max-w-[240px]">{appInfo?.gpuName ?? '—'}</span>
                  </div>
                </div>

                <div className="rounded bg-[#111318] border border-white/[0.07] p-3 space-y-1">
                  <div className="font-medium text-[#E6EAF2] mb-1">Controles da Câmera e Editor</div>
                  <div className="text-[#98A2B3] space-y-0.5">
                    <div>W A S D / Q E: Mover câmera / Descer e subir</div>
                    <div>Botão direito + Mouse: Rotacionar visão</div>
                    <div>Roda do mouse: Zoom • Shift + Roda: Velocidade base</div>
                    <div>Botão central: Deslocamento lateral • Alt + Esq.: Orbitar</div>
                    <div>F: Enquadrar selecionado • Ctrl+S: Salvar</div>
                    <div>Ctrl+Z / Ctrl+Y: Desfazer / Refazer</div>
                  </div>
                </div>

                <div className="flex justify-end pt-1">
                  <button
                    onClick={() => setModal('none')}
                    className="h-8 px-4 rounded bg-[#3B82F6] hover:bg-[#2563EB] text-white font-medium cursor-pointer"
                  >
                    Fechar
                  </button>
                </div>
              </div>
            </motion.div>
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
