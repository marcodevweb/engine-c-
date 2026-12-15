interface BridgeResponse<T = unknown> {
  id: string
  type: string
  ok: boolean
  data?: T
  error?: string
}

interface BridgeEvent<T = unknown> {
  event: string
  data: T
}

interface PendingRequest {
  resolve: (value: unknown) => void
  reject: (err: Error) => void
  timer: number
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (message: unknown) => void
        addEventListener: (type: 'message', listener: (event: { data: unknown }) => void) => void
      }
    }
  }
}

class EngineBridgeClient {
  private pending = new Map<string, PendingRequest>()
  private listeners = new Map<string, Set<(data: unknown) => void>>()
  private initialized = false

  public get isNativeHost(): boolean {
    return Boolean(window.chrome?.webview)
  }

  public init(): void {
    if (this.initialized) return
    this.initialized = true

    if (window.chrome?.webview) {
      window.chrome.webview.addEventListener('message', (event) => {
        const msg = event.data as Partial<BridgeResponse & BridgeEvent>
        if (!msg || typeof msg !== 'object') return

        if (typeof msg.id === 'string' && msg.id.length > 0) {
          const req = this.pending.get(msg.id)
          if (!req) return
          window.clearTimeout(req.timer)
          this.pending.delete(msg.id)
          if (msg.ok) {
            req.resolve(msg.data)
          } else {
            req.reject(new Error(msg.error || 'Erro desconhecido na engine.'))
          }
          return
        }

        if (typeof msg.event === 'string') {
          const handlers = this.listeners.get(msg.event)
          if (handlers) {
            handlers.forEach((fn) => fn(msg.data))
          }
        }
      })
    }

    // Prevent WASD/QE/F from moving the camera while typing in any input field
    document.addEventListener('focusin', (e) => {
      const target = e.target as HTMLElement | null
      if (!target) return
      const tag = target.tagName
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable) {
        this.sendRequest('input.setTextActive', { active: true }).catch(() => {})
      }
    })

    document.addEventListener('focusout', (e) => {
      const target = e.target as HTMLElement | null
      if (!target) return
      const tag = target.tagName
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable) {
        this.sendRequest('input.setTextActive', { active: false }).catch(() => {})
      }
    })
  }

  public onEvent<T>(eventName: string, handler: (data: T) => void): () => void {
    let set = this.listeners.get(eventName)
    if (!set) {
      set = new Set()
      this.listeners.set(eventName, set)
    }
    const wrapped = (d: unknown) => handler(d as T)
    set.add(wrapped)
    return () => {
      set?.delete(wrapped)
    }
  }

  public sendRequest<T = unknown>(type: string, payload?: unknown, timeoutMs?: number): Promise<T> {
    this.init()

    if (!window.chrome?.webview) {
      return Promise.reject(new Error('WebView2 bridge indisponível fora do aplicativo nativo.'))
    }

    const id = crypto.randomUUID ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`
    return new Promise<T>((resolve, reject) => {
      const timeout = timeoutMs ?? (type === 'terrainLibrary.download' || type === 'terrain.importCreate' || type === 'paint.applyAutoLandscape' || type === 'assetStore.install' ? 30 * 60_000 : type === 'terrainLibrary.preview' ? 90_000 : 15_000)
      const timer = window.setTimeout(() => {
        this.pending.delete(id)
        reject(new Error(`Timeout aguardando resposta para '${type}'.`))
      }, timeout)

      this.pending.set(id, {
        resolve: resolve as (v: unknown) => void,
        reject,
        timer,
      })

      window.chrome!.webview!.postMessage(
        JSON.stringify({
          id,
          type,
          payload: payload ?? {},
        }),
      )
    })
  }
}

export const engineBridge = new EngineBridgeClient()
