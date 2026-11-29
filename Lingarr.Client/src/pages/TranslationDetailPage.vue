<template>
    <div class="w-full">
        <div class="bg-tertiary flex items-center p-4">
            <ButtonComponent
                variant="ghost"
                size="xs"
                @click="router.push({ name: 'translations' })">
                <ArrowLeft class="ml-1 h-3.5 w-3.5" />
            </ButtonComponent>
        </div>

        <div v-if="loading" class="flex justify-center py-12">
            <LoaderCircleIcon class="text-primary-content/50 h-8 w-8 animate-spin" />
        </div>

        <div v-else-if="detail" class="grid grid-flow-row auto-rows-max grid-cols-1 gap-4 p-4">
            <CardComponent :title="detail.title">
                <template #content>
                    <div class="grid grid-cols-2 gap-x-6 gap-y-3 md:grid-cols-4">
                        <div>
                            <span class="font-semibold">Status</span>
                            <div class="mt-1">
                                <TranslationStatus :translation-status="detail.status" />
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Source</span>
                            <div class="mt-1">
                                <BadgeComponent
                                    classes="text-primary-content border-accent bg-secondary">
                                    {{ detail.sourceLanguage.toUpperCase() }}
                                </BadgeComponent>
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Target</span>
                            <div class="mt-1">
                                <BadgeComponent
                                    classes="text-primary-content border-accent bg-secondary">
                                    {{ detail.targetLanguage.toUpperCase() }}
                                </BadgeComponent>
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Media Type</span>
                            <div class="mt-1 text-sm">{{ detail.mediaType }}</div>
                        </div>
                        <div v-if="detail.createdAt">
                            <span class="font-semibold">Created At</span>
                            <div class="mt-1 text-sm">
                                {{ formatDateTime(detail.createdAt) }}
                            </div>
                        </div>
                        <div v-if="detail.completedAt">
                            <span class="font-semibold">Completed</span>
                            <div class="mt-1 text-sm">
                                {{ formatDateTime(detail.completedAt) }}
                            </div>
                        </div>
                        <div v-if="detail.subtitleToTranslate" class="col-span-2">
                            <span class="font-semibold">Subtitle Path</span>
                            <div class="mt-1 text-sm break-all">
                                {{ detail.subtitleToTranslate }}
                            </div>
                        </div>
                    </div>
                    <div
                        v-if="detail.errorMessage"
                        class="rounded-md border border-red-700/50 bg-red-900/20 p-4">
                        <div class="text-sm text-red-400">{{ detail.errorMessage }}</div>
                        <details v-if="detail.stackTrace" class="mt-3">
                            <summary
                                class="cursor-pointer text-sm text-red-400/70 hover:text-red-400">
                                StackTrace
                            </summary>
                            <pre
                                class="mt-2 rounded bg-black/30 p-3 text-xs break-all whitespace-pre-wrap text-red-300/80"
                                >{{ detail.stackTrace }}</pre>
                        </details>
                    </div>
                    <div v-if="showProgress" class="flex items-center gap-3">
                        <TranslationProgress :progress="displayProgress" />
                        <span class="text-primary-content shrink-0 text-sm font-medium">
                            {{ displayProgress }}%
                        </span>
                    </div>
                </template>
            </CardComponent>

            <CardComponent v-if="reversedLines.length > 0" title="Translated Lines">
                <template #content>
                    <div class="mb-2 flex justify-end">
                        <ToggleButton v-model="onlyChangedLines" size="small">
                            <span class="text-sm">Only changed lines</span>
                        </ToggleButton>
                    </div>
                    <div class="border-accent hidden border-b font-bold md:grid md:grid-cols-12">
                        <div class="col-span-1 px-4 py-2 text-sm">#</div>
                        <div class="col-span-4 px-4 py-2 text-sm">Source</div>
                        <div class="col-span-5 px-4 py-2 text-sm">Target</div>
                        <div class="col-span-2 px-4 py-2 text-sm">Service</div>
                    </div>
                    <div class="max-h-96 overflow-y-auto">
                        <div
                            v-for="line in visibleLines"
                            :key="line.position"
                            class="border-accent/30 grid grid-cols-1 gap-1 border-b transition-colors duration-500 last:border-b-0 md:grid-cols-12 md:gap-0"
                            :class="
                                line.position === latestPosition
                                    ? 'bg-accent/10'
                                    : line.position === latestPosition - 1
                                      ? 'bg-accent/5'
                                      : ''
                            ">
                            <div class="text-primary-content px-4 py-2 text-xs md:col-span-1">
                                {{ line.position }}
                            </div>
                            <div class="text-primary-content px-4 py-2 text-sm md:col-span-4">
                                {{ line.source }}
                            </div>
                            <div class="text-primary-content px-4 py-2 text-sm md:col-span-5">
                                {{ line.target }}
                            </div>
                            <div
                                class="text-primary-content/70 flex items-center justify-between gap-2 px-4 py-2 text-xs md:col-span-2">
                                <span class="truncate">{{ line.service ?? 'unknown' }}</span>
                                <div class="flex shrink-0 items-center gap-2">
                                    <button
                                        v-if="editable"
                                        title="Edit this line"
                                        class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                                        @click="startEdit(line)">
                                        <PenIcon class="h-4 w-4" />
                                    </button>
                                    <button
                                        v-if="proofreadable"
                                        :disabled="proofreadState[line.position]?.loading"
                                        title="Proofread this line"
                                        class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                                        @click="requestProofread(line)">
                                        <LoaderCircleIcon
                                            v-if="proofreadState[line.position]?.loading"
                                            class="h-4 w-4 animate-spin" />
                                        <SearchIcon v-else class="h-4 w-4" />
                                    </button>
                                </div>
                            </div>
                            <div
                                v-if="showProofreadPanel(line.position)"
                                class="bg-accent/5 px-4 py-2 text-sm md:col-span-12">
                                <div class="flex flex-col gap-2 md:ml-auto md:w-1/2">
                                    <template
                                        v-if="proofreadState[line.position].draft !== undefined">
                                        <span class="font-semibold">Edit translation</span>
                                        <TextAreaComponent
                                            class="w-full"
                                            :model-value="proofreadState[line.position].draft ?? ''"
                                            :rows="2"
                                            @update:model-value="
                                                (value: string) => updateDraft(line, value)
                                            " />
                                        <div class="flex items-center justify-end gap-3">
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="
                                                    applyLine(
                                                        line,
                                                        proofreadState[line.position].draft,
                                                        PROOFREAD_LINE_ORIGIN.MANUAL
                                                    )
                                                ">
                                                <CheckMarkIcon class="mr-1 h-4 w-4" />
                                                Accept
                                            </ButtonComponent>
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="dismissProofread(line)">
                                                <TimesCircleIcon class="mr-1 h-4 w-4" />
                                                Cancel
                                            </ButtonComponent>
                                        </div>
                                    </template>
                                    <template v-else-if="proofreadState[line.position].suggestion">
                                        <span class="font-semibold">Proofread suggestion</span>
                                        <span>{{ proofreadState[line.position].suggestion }}</span>
                                        <div class="flex items-center justify-end gap-3">
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="
                                                    applyLine(
                                                        line,
                                                        proofreadState[line.position].suggestion,
                                                        PROOFREAD_LINE_ORIGIN.PROOFREAD
                                                    )
                                                ">
                                                <CheckMarkIcon class="mr-1 h-4 w-4" />
                                                Apply
                                            </ButtonComponent>
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="dismissProofread(line)">
                                                <TimesCircleIcon class="mr-1 h-4 w-4" />
                                                Dismiss
                                            </ButtonComponent>
                                        </div>
                                    </template>
                                    <span
                                        v-else-if="proofreadState[line.position].error"
                                        class="text-red-400">
                                        {{ proofreadState[line.position].error }}
                                    </span>
                                </div>
                            </div>
                        </div>
                    </div>
                </template>
            </CardComponent>
        </div>

        <div v-else class="text-primary-content/50 py-12 text-center">Not Found</div>
    </div>
</template>

<script setup lang="ts">
import { ref, reactive, computed, onMounted, onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import {
    Hub,
    ITranslationRequestDetail,
    IRequestProgress,
    ILineTranslated,
    ILineProofread,
    ISubtitleLineComparison,
    ProofreadLineOrigin,
    PROOFREAD_LINE_ORIGIN,
    TRANSLATION_STATUS
} from '@/ts'
import { useSignalR } from '@/composables/useSignalR'
import { formatDateTime } from '@/utils/date'
import services from '@/services'
import useTranslationRequestStore from '@/store/translationRequest'
import TranslationStatus from '@/components/common/TranslationStatus.vue'
import TranslationProgress from '@/components/common/TranslationProgress.vue'
import BadgeComponent from '@/components/common/BadgeComponent.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import CardComponent from '@/components/common/CardComponent.vue'
import ToggleButton from '@/components/common/ToggleButton.vue'
import TextAreaComponent from '@/components/common/TextAreaComponent.vue'
import LoaderCircleIcon from '@/components/icons/LoaderCircleIcon.vue'
import ArrowLeft from '@/components/icons/ArrowLeft.vue'
import PenIcon from '@/components/icons/PenIcon.vue'
import SearchIcon from '@/components/icons/SearchIcon.vue'
import CheckMarkIcon from '@/components/icons/CheckMarkIcon.vue'
import TimesCircleIcon from '@/components/icons/TimesCircleIcon.vue'

const props = defineProps<{
    id: string
}>()

interface IProofreadLineState {
    loading: boolean
    suggestion?: string
    draft?: string
    error?: string
}

const router = useRouter()
const signalR = useSignalR()
const translationRequestStore = useTranslationRequestStore()

const detail = ref<ITranslationRequestDetail | null>(null)
const loading = ref(true)
const progress = ref(0)
const hubConnection = ref<Hub>()
const latestPosition = ref<number>(0)
const proofreadState = reactive<Record<number, IProofreadLineState>>({})

const onlyChangedLines = ref(false)

const reversedLines = computed(() => (detail.value ? [...detail.value.lines].reverse() : []))

const visibleLines = computed(() =>
    onlyChangedLines.value
        ? reversedLines.value.filter((line) => line.proofreadChanged)
        : reversedLines.value
)

const editable = computed(
    () =>
        detail.value?.status === TRANSLATION_STATUS.COMPLETED && !!detail.value?.translatedSubtitle
)

const proofreadable = computed(() => editable.value && translationRequestStore.proofreadSupported)

const showProgress = computed(() => {
    if (!detail.value) {
        return false
    }
    const status = detail.value.status
    return (
        (status === TRANSLATION_STATUS.INPROGRESS && progress.value > 0) ||
        status === TRANSLATION_STATUS.COMPLETED
    )
})

const displayProgress = computed(() =>
    detail.value?.status === TRANSLATION_STATUS.COMPLETED ? 100 : progress.value
)

const handleProgress = (requestProgress: IRequestProgress) => {
    if (detail.value && requestProgress.id === detail.value.id) {
        detail.value.status = requestProgress.status
        progress.value = requestProgress.progress
        if (requestProgress.completedAt) {
            detail.value.completedAt = requestProgress.completedAt
        }
        if (requestProgress.errorMessage) {
            detail.value.errorMessage = requestProgress.errorMessage
        }
        if (requestProgress.stackTrace) {
            detail.value.stackTrace = requestProgress.stackTrace
        }
    }
}

const handleLineTranslated = (line: ILineTranslated) => {
    if (detail.value && line.id === detail.value.id) {
        detail.value.lines.push({
            position: line.position,
            source: line.source,
            target: line.target,
            service: line.service ?? null
        })
        latestPosition.value = line.position
    }
}

const handleLineProofread = (line: ILineProofread) => {
    if (detail.value && line.id === detail.value.id) {
        const target = detail.value.lines.find((entry) => entry.position === line.position)
        if (target) {
            target.target = line.target
            target.proofreadChanged = line.proofreadChanged
            if (line.service) {
                target.service = line.service
            }
        }
        delete proofreadState[line.position]
    }
}

async function requestProofread(line: ISubtitleLineComparison) {
    if (!detail.value) {
        return
    }
    proofreadState[line.position] = { loading: true }
    try {
        const suggestion = await services.translate.proofreadLine<string>({
            sourceLine: line.source,
            translatedLine: line.target,
            sourceLanguage: detail.value.sourceLanguage,
            targetLanguage: detail.value.targetLanguage
        })
        proofreadState[line.position] = { loading: false, suggestion }
    } catch {
        proofreadState[line.position] = {
            loading: false,
            error: 'Proofreading is not available for this line'
        }
    }
}

function showProofreadPanel(position: number) {
    const state = proofreadState[position]
    if (!state) {
        return false
    }
    return state.draft !== undefined || !!state.suggestion || !!state.error
}

function startEdit(line: ISubtitleLineComparison) {
    proofreadState[line.position] = { loading: false, draft: line.target }
}

function updateDraft(line: ISubtitleLineComparison, value: string) {
    const state = proofreadState[line.position]
    if (state) {
        state.draft = value
    }
}

async function applyLine(
    line: ISubtitleLineComparison,
    target: string | undefined,
    origin: ProofreadLineOrigin
) {
    if (!detail.value || !target) {
        return
    }
    try {
        await translationRequestStore.applyProofreadLine({
            id: detail.value.id,
            position: line.position,
            target,
            origin
        })
    } catch {
        proofreadState[line.position] = {
            loading: false,
            error: 'Could not apply the change'
        }
        return
    }
    line.target = target
    delete proofreadState[line.position]
}

function dismissProofread(line: ISubtitleLineComparison) {
    delete proofreadState[line.position]
}

onMounted(async () => {
    try {
        detail.value = await services.translationRequest.get<ITranslationRequestDetail>(
            Number(props.id)
        )
        progress.value = detail.value.progress ?? 0
        if (!detail.value.lines) {
            detail.value.lines = []
        }
    } catch {
        detail.value = null
    } finally {
        loading.value = false
    }

    await translationRequestStore.fetchProofreadStatus()

    hubConnection.value = await signalR.connect(
        'TranslationRequests',
        '/signalr/TranslationRequests'
    )
    await hubConnection.value.joinGroup({ group: 'TranslationRequests' })
    hubConnection.value.on('RequestProgress', handleProgress)
    hubConnection.value.on('LineTranslated', handleLineTranslated)
    hubConnection.value.on('LineProofread', handleLineProofread)
})

onUnmounted(async () => {
    hubConnection.value?.off('RequestProgress', handleProgress)
    hubConnection.value?.off('LineTranslated', handleLineTranslated)
    hubConnection.value?.off('LineProofread', handleLineProofread)
})
</script>
