<template>
    <div class="bg-secondary p-4">
        <div
            class="grid grid-cols-12 border-b-2 border-secondary bg-primary font-bold text-secondary-content">
            <div class="col-span-6 px-4 py-2 md:col-span-3">Season</div>
            <div class="col-span-6 flex justify-between px-4 py-2 md:col-span-8">
                <span>Episodes</span>
                <span class="hidden md:block">Include</span>
                <span class="block md:hidden">✓</span>
            </div>
        </div>
        <!-- Seasons -->
        <div
            v-for="season in seasons"
            :key="season.id"
            class="bg-primary text-sm text-accent-content md:text-base">
            <div
                class="grid grid-cols-12 transition-colors"
                :class="{ 'cursor-pointer hover:bg-accent/5': season.episodes.length }"
                @click="toggleSeason(season)">
                <div class="col-span-6 flex select-none items-center px-4 py-2 md:col-span-3">
                    <CaretButton
                        v-if="season.episodes.length"
                        :is-expanded="expandedSeason?.id !== season.id"
                        class="pr-2" />
                    <div v-else class="w-7" />
                    <span v-if="season.seasonNumber == 0">Specials</span>
                    <span v-else>Season {{ season.seasonNumber }}</span>
                </div>
                <div class="col-span-6 flex select-none justify-between px-4 py-2 md:col-span-8">
                    <span>
                        {{ season.episodes.length }}
                        episodes
                    </span>
                    <span class="flex items-center gap-2" @click.stop>
                        <ExtractSubtitlesButton
                            :media-ids="season.episodes.filter((e) => e.fileName).map((e) => e.id)"
                            :media-type="MEDIA_TYPE.EPISODE"
                            text="Extract all"
                            @extracted="expandedSeason?.id === season.id && collectSubtitles()" />
                        <ToggleButton
                            v-model="season.includeInTranslation"
                            size="small"
                            @toggle:update="
                                () =>
                                    showStore.include(
                                        MEDIA_TYPE.SEASON,
                                        season.id,
                                        season.includeInTranslation
                                    )
                            " />
                    </span>
                </div>
            </div>
            <EpisodeTable
                v-if="expandedSeason?.id === season.id"
                :subtitles="subtitles"
                :episodes="season.episodes"
                @extracted="collectSubtitles" />
        </div>
    </div>
</template>

<script setup lang="ts">
import { ref, Ref } from 'vue'
import { ISeason, ISubtitle, MEDIA_TYPE } from '@/ts'
import EpisodeTable from '@/components/features/show/EpisodeTable.vue'
import CaretButton from '@/components/common/CaretButton.vue'
import ToggleButton from '@/components/common/ToggleButton.vue'
import ExtractSubtitlesButton from '@/components/common/ExtractSubtitlesButton.vue'
import services from '@/services'
import { useShowStore } from '@/store/show'

defineProps<{
    seasons: ISeason[]
}>()

const showStore = useShowStore()
const subtitles: Ref<ISubtitle[]> = ref([])
const expandedSeason: Ref<ISeason | null> = ref(null)

async function toggleSeason(season: ISeason) {
    if (!season.episodes.length) return
    if (expandedSeason.value?.id === season.id) {
        expandedSeason.value = null
        return
    }
    expandedSeason.value = season
    await collectSubtitles()
}

async function collectSubtitles() {
    if (expandedSeason.value?.path) {
        subtitles.value = await services.subtitle.getSeasonSubtitles(expandedSeason.value.id)
    }
}
</script>
