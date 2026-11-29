<template>
    <div v-if="extractionEnabled === 'true'" class="w-full px-4 pt-8">
        <div class="flex items-center justify-between gap-2 pb-2">
            <h2 class="text-lg font-bold">Subtitle extraction queue</h2>
            <span class="text-primary-content/50 text-sm">
                Runs one video at a time. Finished items are kept for an hour.
            </span>
        </div>
        <div class="border-accent hidden border-b font-bold md:grid md:grid-cols-12">
            <div class="col-span-6 px-4 py-2">Title</div>
            <div class="col-span-3 px-4 py-2">State</div>
            <div class="col-span-2 px-4 py-2">Queued</div>
            <div class="col-span-1 px-4 py-2">Actions</div>
        </div>
        <div v-if="items.length === 0" class="text-primary-content/50 px-4 py-3 text-sm">
            Nothing queued, and no extractions in the last hour.
        </div>
        <div
            v-for="item in items"
            :key="`${item.mediaType}-${item.mediaId}`"
            class="border-accent flex flex-wrap items-center gap-x-3 gap-y-2 border-b py-3 md:grid md:grid-cols-12 md:gap-0 md:py-0">
            <div class="flex w-full items-center gap-2 md:col-span-6 md:w-auto md:px-4 md:py-2">
                <span class="min-w-0 flex-1">{{ item.title }}</span>
                <span class="text-primary-content/50 text-xs uppercase">{{ item.mediaType }}</span>
            </div>
            <div
                class="flex items-center gap-2 md:col-span-3 md:px-4 md:py-2"
                :title="extractionDescription(item)">
                <LoaderCircleIcon
                    v-if="item.state === EXTRACTION_STATE.RUNNING"
                    class="h-4 w-4 animate-spin" />
                {{ extractionLabel(item) }}
            </div>
            <div
                class="text-primary-content/70 flex items-center text-sm md:col-span-2 md:px-4 md:py-2">
                {{ formatDateTime(item.queuedAt) }}
            </div>
            <div class="ml-auto flex items-center md:col-span-1 md:ml-0 md:px-4 md:py-2">
                <ButtonComponent
                    v-if="isExtractionActive(item) && !item.cancelRequested"
                    size="xs"
                    variant="ghost"
                    :loading="cancelling.has(keyOf(item))"
                    :disabled="cancelling.has(keyOf(item))"
                    @click="cancel(item)">
                    Cancel
                </ButtonComponent>
            </div>
        </div>
    </div>
</template>

<script setup lang="ts">
import { computed, ComputedRef, onMounted, reactive } from 'vue'
import { EXTRACTION_STATE, IExtractionQueueItem, SETTINGS } from '@/ts'
import { formatDateTime } from '@/utils/date'
import { extractionDescription, extractionLabel, isExtractionActive } from '@/utils/extraction'
import { useExtractionStore } from '@/store/extraction'
import { useSettingStore } from '@/store/setting'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import LoaderCircleIcon from '@/components/icons/LoaderCircleIcon.vue'

const extractionStore = useExtractionStore()
const settingStore = useSettingStore()
const extractionEnabled: ComputedRef<string> = computed(
    () => settingStore.getSetting(SETTINGS.SUBTITLE_EXTRACTION_ENABLED) as string
)
const items = computed(() => extractionStore.list)

const cancelling = reactive(new Set<string>())
const keyOf = (item: IExtractionQueueItem) => `${item.mediaType}:${item.mediaId}`
const cancel = async (item: IExtractionQueueItem) => {
    cancelling.add(keyOf(item))
    try {
        await extractionStore.cancel(item.mediaType, item.mediaId)
    } catch {
        // It finished before the cancel arrived; the refreshed list shows how it ended.
    } finally {
        cancelling.delete(keyOf(item))
    }
}

onMounted(async () => {
    await extractionStore.init().catch(() => undefined)
    // The page may have been open a while: fetch so finished items older than an hour drop off.
    await extractionStore.fetch().catch(() => undefined)
})
</script>
