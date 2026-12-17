import { useSyncExternalStore } from 'react'

export type Choice = { id: string; name: string }
export type Action = Choice & { icon: string; category: string }
export type Tile = {
  index: number; label: string; name: string; symbol: string | null; image: string | null
  iconColor: string | null; iconSize: number; selected: boolean; canRun: boolean; hasContent: boolean; background: string | null; foreground: string | null
}
export type Deck = {
  parentId: string; needsDiscord: boolean; folderIds: string[]; infoSlots: number[]; songSlots: number[]; folderSlots: number[]
  profiles: Choice[]; pages: Choice[]; profileId: string; pageId: string; screens: number[]
  columns: number; tilesPerScreen: number; tileCount: number; maxTiles: number
  selectedScreen: number; tileCountLabel: string; tiles: Tile[]; index: number; keyTitle: string
  iconColor: string | null; iconSize: number; discordChannel: boolean; label: string; icon: string; color: string; argument: string; argumentHint: string
  hasArgument: boolean; multiline: boolean; hasObsOptions: boolean; canBrowseFile: boolean
  canBrowseFolder: boolean; canClear: boolean; canApply: boolean; canOpenFolder: boolean
  navigationTargets: Choice[]; hasNavigationTarget: boolean; navigationTargetLabel: string
  editStatus: string; canDeletePage: boolean
}
export type Pair = {
  addresses: string[]; address: string | null; expiry: string; hasLink: boolean
  qr: string | null; devices: (Choice & { added: number; connected: number | null; lastPress: number | null })[]; message: string
}
export type Preferences = {
  reduceMotion: boolean; alwaysShowScrollbars: boolean; checkUpdates: boolean; version: string
  light: boolean; accentHex: string; autostart: boolean; automaticObs: boolean
  port: string; hasPassword: boolean; obsMessage: string
}
export type Song = { title: string; artist: string; cover: string | null; playing: boolean }
export type Status = {
  reduceMotion: boolean; alwaysShowScrollbars: boolean
  download: { bytes: number; total: number; bytesPerSecond: number } | null
  discord: { linked: boolean; account: string | null; message: string | null }; discordBusy: boolean
  light: boolean; accent: string; ink: string; serverReady: boolean; serverStatus: string; connectedCount: number
  status: string; hasUpdate: boolean; isBusy: boolean
}
export type Display = {
  width: number; height: number; portrait: boolean; position: string; metrics: string[]
  bars: boolean; artwork: boolean; light: boolean; accent: string
}
export type PhonePreview = { phones: (Choice & {display: Display})[]; hardware: Record<string, number | null> }
type State = {
  preview?: PhonePreview
  song: Song | null
  strings: Record<string, string>; actions: Action[]; icons: Choice[]; defaultAccent: string
  status: Status; error?: string; deck?: Deck; prefs?: Preferences; pair?: Pair
}
type Request = { command: string; value?: unknown; slot?: number; from?: number }
interface WebView {
  postMessage(message: Request): void
  addEventListener(type: 'message', handler: (event: MessageEvent<Partial<State> & {done?:boolean}>) => void): void
}
declare global { interface Window { chrome: { webview: WebView } } }
const host = window.chrome.webview
let state = {} as State
const listeners = new Set<() => void>()
const subscribe = (listener: () => void) => {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}
export const useEditor = () => useSyncExternalStore(subscribe, () => state)
export const t = (key: string) => state.strings[key] ?? key

// Keep edits ordered across asynchronous system dialogs. Only the newest unsent
// value of a continuous input (e.g. the color picker) needs to cross the bridge.
const queue: Request[] = []
let commitTimer: number | undefined
function dispatch() {
  if (queue.length) host.postMessage(queue[0])
}
export function send(command: string, value?: unknown, slot?: number, from?: number) {
  if (command === 'tab') clearTimeout(commitTimer)
  if (['label','color','iconSize','iconColor'].includes(command)) {
    clearTimeout(commitTimer)
    commitTimer = window.setTimeout(() => send('commit'), 280)
  }
  if (command === 'tick' && queue.length) return
  const last = queue.at(-1)
  if (queue.length > 1 && command === 'setting' && last?.command === command &&
      (value as {field:string}).field === (last.value as {field:string}).field) {
    last.value = value
    return
  }
  if (queue.length > 1 && last?.command === command && ['label','color','argument','iconSize','iconColor'].includes(command)) {
    last.value = value
    return
  }
  queue.push({command, value, slot, from})
  if (queue.length === 1) dispatch()
}

host.addEventListener('message', ({data}) => {
  if (data.done) {
    queue.shift()
    state = {...state, error: undefined}
    if (data.deck || data.pair || data.prefs) state = {...state, deck: undefined, pair: undefined, prefs: undefined}
  }
  state = {...state, ...data}
  if (state.deck) {
    for (const {command, value} of queue) {
      if (['label','argument','color','iconSize','iconColor'].includes(command)) state.deck = {...state.deck, [command]: value}
    }
  }
  listeners.forEach(listener => listener())
  if (data.done) dispatch()
})

export function edit(field: 'label' | 'argument' | 'color', value: string) {
  if (!state.deck) return
  state = {...state, deck: {...state.deck, [field]: value, canApply: true}}
  listeners.forEach(listener => listener())
  send(field, value)
}
