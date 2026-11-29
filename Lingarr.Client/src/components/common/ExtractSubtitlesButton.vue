<template>
    <ButtonComponent
        v-if="extractionEnabled === 'true'"
        size="xs"
        variant="ghost"
        :loading="requesting || activeCount > 0"
        :disabled="requesting || activeCount > 0 || mediaIds.length === 0"
        :title="title"
        @click.stop="extract">
        {{ label }}
    </ButtonComponent>
</template>

<script setup lang="ts">
import { computed, ComputedRef, onMounted, ref, watch } from 'vue'
import {
    EXTRACTION_OUTCOME,
    EXTRACTION_STATE,
    IExtractionQueueItem,
    MediaType,
    SETTINGS
} from '@/ts'
import { useSettingStore } from '@/store/setting'
import { useExtractionStore } from '@/store/extraction'
import { extractionDescription, extractionLabel, isExtractionActive } from '@/utils/extraction'
import useDebounce from '@/composables/useDebounce'
import ButtonComponent from '@/components/common/ButtonComponent.vue'

const props = withDefaults(
    defineProps<{
        mediaIds: number[]
        mediaType: MediaType
        text?: string
    }>(),
    { text: 'Extract' }
)
const emit = defineEmits<{
    extracted: []
}>()

const settingStore = useSettingStore()
const extractionStore = useExtractionStore()
const extractionEnabled: ComputedRef<string> = computed(
    () => settingStore.getSetting(SETTINGS.SUBTITLE_EXTRACTION_ENABLED) as string
)

const requesting = ref(false)
const failedRequest = ref(false)

const items: ComputedRef<IExtractionQueueItem[]> = computed(() =>
    props.mediaIds
        .map((id) => extractionStore.item(props.mediaType, id))
        .filter((item): item is IExtractionQueueItem => !!item)
)
const activeCount = computed(() => items.value.filter(isExtractionActive).length)
const single = computed(() => (props.mediaIds.length === 1 ? items.value[0] : undefined))

const label = computed(() => {
    if (failedRequest.value) return 'Failed'
    if (single.value) return extractionLabel(single.value)
    if (activeCount.value > 0) return `Extracting… (${activeCount.value} left)`
    return props.text
})
const title = computed(() => {
    if (single.value) return extractionDescription(single.value)
    if (activeCount.value > 0) return 'Cancel extractions from Settings, Tasks'
    return 'Extract embedded text subtitles from the video file'
})

// Only results that arrive while the button is shown trigger a refresh: the ones already known
// when it appears, or when the selection changes, are part of the subtitles the page loaded.
const reported = new Set<string>()
const ready = ref(false)
const finishedKey = (item: IExtractionQueueItem) => `${item.mediaId}:${item.finishedAt}`
const markSeen = () =>
    items.value
        .filter((item) => item.state === EXTRACTION_STATE.FINISHED)
        .forEach((item) => reported.add(finishedKey(item)))

// Several items can finish close together, so the subtitle list refreshes once for them.
const emitExtracted = useDebounce(() => emit('extracted'), 1000)
watch(
    () =>
        [
            props.mediaIds.join(','),
            items.value.map((item) => `${item.mediaId}:${item.state}:${item.finishedAt}`).join('|')
        ] as const,
    ([ids], [previousIds]) => {
        if (!ready.value) return
        // A new selection brings in results that are already on the page; don't refresh for them.
        if (ids !== previousIds) {
            markSeen()
            return
        }
        const justExtracted = items.value.some(
            (item) =>
                item.state === EXTRACTION_STATE.FINISHED &&
                item.outcome === EXTRACTION_OUTCOME.EXTRACTED &&
                !reported.has(finishedKey(item))
        )
        markSeen()
        if (justExtracted) emitExtracted()
    }
)

const extract = async () => {
    requesting.value = true
    failedRequest.value = false
    try {
        await extractionStore.extract(props.mediaIds, props.mediaType)
    } catch {
        failedRequest.value = true
        setTimeout(() => (failedRequest.value = false), 4000)
    } finally {
        requesting.value = false
    }
}

onMounted(async () => {
    if (extractionEnabled.value !== 'true') return
    await extractionStore.init().catch(() => undefined)
    markSeen()
    ready.value = true
})
</script>
