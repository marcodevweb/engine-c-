import { useEffect } from 'react'
import { MotionConfig, AnimatePresence, motion } from 'motion/react'
import { useEngineStore } from './store/useEngineStore'
import { ProjectBrowser } from './components/ProjectBrowser'
import { EditorShell } from './components/EditorShell'
import { CreateProjectModal } from './components/CreateProjectModal'
import { CreateTerrainModal } from './components/CreateTerrainModal'
import { LightingSettingsModal } from './components/LightingSettingsModal'
import { AboutModal } from './components/AboutModal'

export default function App() {
  const { screen, initialize, toast } = useEngineStore()

  useEffect(() => {
    initialize()
  }, [initialize])

  return (
    <MotionConfig reducedMotion="user">
      <div className="w-full h-full bg-transparent relative overflow-hidden">
        <AnimatePresence mode="wait">
          {screen === 'browser' ? (
            <ProjectBrowser key="browser" />
          ) : (
            <EditorShell key="editor" />
          )}
        </AnimatePresence>

        <CreateProjectModal />
        <CreateTerrainModal />
        <LightingSettingsModal />
        <AboutModal />

        {/* Toast Notification */}
        <AnimatePresence>
          {toast && (
            <motion.div
              key={toast.id}
              initial={{ opacity: 0, y: 10 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: 8 }}
              transition={{ duration: 0.16 }}
              className={`fixed bottom-8 right-4 z-[60] px-3.5 py-2 rounded-md border shadow-xl text-[12px] font-medium ${
                toast.kind === 'error'
                  ? 'bg-[#2A1518] border-[#EF4444]/40 text-[#FCA5A5]'
                  : toast.kind === 'success'
                    ? 'bg-[#12261C] border-[#22C55E]/35 text-[#86EFAC]'
                    : 'bg-[#20242C] border-white/[0.14] text-[#E6EAF2]'
              }`}
            >
              {toast.text}
            </motion.div>
          )}
        </AnimatePresence>
      </div>
    </MotionConfig>
  )
}
