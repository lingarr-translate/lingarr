<template>
    <ButtonComponent
        v-if="extractionEnabled === 'true'"
        size="xs"
        variant="ghost"
        :loading="loading"
        :disabled="loading || mediaIds.length === 0"
        title="Extract embedded text subtitles from the video file"
        @click.stop="extract">
        {{ label }}
    </ButtonComponent>
</template>

<script setup lang="ts">
import { computed, ComputedRef, ref } from 'vue'
import { IExtractSubtitlesResponse, MediaType, SETTINGS } from '@/ts'
import { useSettingStore } from '@/store/setting'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import services from '@/services'

const props = withDefaults(
    defineProps<{
        mediaIds: number[]
        mediaType: MediaType
        text?: string
    }>(),
    { text: 'Extract' }
)
const emit = defineEmits<{
    extracted: [response: IExtractSubtitlesResponse]
}>()

const settingStore = useSettingStore()
const extractionEnabled: ComputedRef<string> = computed(
    () => settingStore.getSetting(SETTINGS.SUBTITLE_EXTRACTION_ENABLED) as string
)

const loading = ref(false)
const result = ref<string | null>(null)
const label = computed(() => result.value ?? props.text)

const showResult = (message: string) => {
    result.value = message
    setTimeout(() => (result.value = null), 4000)
}

const extract = async () => {
    loading.value = true
    try {
        const response = await services.subtitle.extractSubtitles<IExtractSubtitlesResponse>(
            props.mediaIds,
            props.mediaType
        )
        showResult(response.extracted > 0 ? `Extracted (${response.extracted})` : 'Nothing new')
        emit('extracted', response)
    } catch {
        showResult('Failed')
    } finally {
        loading.value = false
    }
}
</script>
