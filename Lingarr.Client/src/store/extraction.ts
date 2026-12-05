import { acceptHMRUpdate, defineStore } from 'pinia'
import { HubConnectionState } from '@microsoft/signalr'
import {
    EXTRACTION_STATE,
    IExtractionEnqueueResult,
    IExtractionQueueItem,
    IExtractionQueueSnapshot,
    IUseExtractionStore,
    MediaType
} from '@/ts'
import { useSignalR } from '@/composables/useSignalR'
import services from '@/services'

const HUB_NAME = 'JobProgress'
const HUB_GROUP = 'Extraction'
const RESTART_DELAY_MS = 5000

const keyOf = (mediaType: MediaType, mediaId: number) => `${mediaType}:${mediaId}`

let initPromise: Promise<void> | null = null
let listening = false
let restartTimer: ReturnType<typeof setTimeout> | null = null

export const useExtractionStore = defineStore('extraction', {
    state: (): IUseExtractionStore => ({
        items: {},
        initialized: false
    }),
    getters: {
        list: (state: IUseExtractionStore): IExtractionQueueItem[] =>
            Object.values(state.items).sort((a, b) => a.queuedAt.localeCompare(b.queuedAt)),
        activeCount: (state: IUseExtractionStore): number =>
            Object.values(state.items).filter((item) => item.state !== EXTRACTION_STATE.FINISHED)
                .length
    },
    actions: {
        item(mediaType: MediaType, mediaId: number): IExtractionQueueItem | undefined {
            return this.items[keyOf(mediaType, mediaId)]
        },
        /** Keeps whichever copy is newer, as live updates and fetched lists can arrive out of order. */
        upsert(item: IExtractionQueueItem): void {
            const key = keyOf(item.mediaType, item.mediaId)
            const current = this.items[key]
            if (!current || item.version >= current.version) {
                this.items[key] = item
            }
        },
        applySnapshot(snapshot: IExtractionQueueSnapshot): void {
            const keys = new Set(snapshot.items.map((item) => keyOf(item.mediaType, item.mediaId)))
            for (const [key, item] of Object.entries(this.items)) {
                // Gone from the server (pruned), unless it changed after the list was taken.
                if (!keys.has(key) && item.version <= snapshot.version) {
                    delete this.items[key]
                }
            }
            snapshot.items.forEach((item) => this.upsert(item))
        },
        async fetch(): Promise<void> {
            this.applySnapshot(await services.subtitle.getExtractionQueue())
        },
        /** Loads the queue once and follows live updates; safe to call from every component. */
        async init(): Promise<void> {
            if (!initPromise) {
                initPromise = this.connect().catch((error) => {
                    initPromise = null
                    throw error
                })
            }
            await initPromise
        },
        async connect(): Promise<void> {
            const signalR = useSignalR()
            const hub = await signalR.connect(HUB_NAME, '/signalr/JobProgress')
            const connection = signalR.state.hubs[HUB_NAME]?.connection
            const resync = async () => {
                await hub.joinGroup({ group: HUB_GROUP })
                await this.fetch()
            }

            if (!listening && connection) {
                listening = true
                hub.on('ExtractionUpdated', (item: IExtractionQueueItem) => this.upsert(item))
                // Group membership is lost on reconnect, and updates may have been missed meanwhile.
                connection.onreconnected(() => resync().catch(() => undefined))
                // Automatic reconnect gives up after about 40 seconds, which a restart of Lingarr can
                // take; keep trying so live updates come back on their own.
                connection.onclose(() => this.scheduleRestart(resync))
            }

            if (connection?.state === HubConnectionState.Connected) {
                await resync()
            } else {
                await this.fetch()
                this.scheduleRestart(resync)
            }
            this.initialized = true
        },
        scheduleRestart(resync: () => Promise<void>): void {
            if (restartTimer) return
            restartTimer = setTimeout(async () => {
                restartTimer = null
                const signalR = useSignalR()
                const hubState = signalR.state.hubs[HUB_NAME]
                if (!hubState) return
                try {
                    if (hubState.connection.state === HubConnectionState.Disconnected) {
                        await hubState.connection.start()
                        hubState.isConnected = true
                        hubState.lastError = null
                    }
                    if (hubState.connection.state === HubConnectionState.Connected) {
                        await resync()
                    }
                } catch {
                    this.scheduleRestart(resync)
                }
            }, RESTART_DELAY_MS)
        },
        async extract(mediaIds: number[], mediaType: MediaType): Promise<IExtractionEnqueueResult> {
            const result = await services.subtitle.extractSubtitles(mediaIds, mediaType)
            // The items are queued even when this refresh fails; live updates fill them in.
            await this.fetch().catch(() => undefined)
            return result
        },
        async cancel(mediaType: MediaType, mediaId: number): Promise<void> {
            try {
                await services.subtitle.cancelExtraction(mediaType, mediaId)
            } finally {
                // A 404 means it finished meanwhile; either way show the server's view.
                await this.fetch().catch(() => undefined)
            }
        }
    }
})

if (import.meta.hot) {
    import.meta.hot.accept(acceptHMRUpdate(useExtractionStore, import.meta.hot))
}
