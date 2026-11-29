<template>
    <span
        v-if="percentage !== undefined"
        class="cursor-help"
        :title="`${percentage.toFixed(1)}% (${changedLines} of ${checkedLines})`">
        {{ percentage.toFixed() }}%
    </span>
    <span v-else>-</span>
</template>

<script setup lang="ts">
import { computed } from 'vue'

const { changedLines, checkedLines } = defineProps<{
    changedLines?: number
    checkedLines?: number
}>()

const percentage = computed(() => {
    if (!checkedLines || changedLines === undefined) {
        return undefined
    }
    return 100 - (changedLines * 100) / checkedLines
})
</script>
