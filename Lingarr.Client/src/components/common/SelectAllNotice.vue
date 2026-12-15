<template>
    <div v-if="visible" class="border-accent text-primary-content border-b px-4 py-2 text-sm">
        <template v-if="allSelected">All {{ totalCount }} {{ plural }} are selected.</template>
        <template v-else>
            All {{ pageCount }} {{ pageCount === 1 ? singular : plural }} on this page are selected.
            <button type="button" class="cursor-pointer underline" @click="emit('selectAll')">
                Select all {{ totalCount }}
            </button>
        </template>
    </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{
    pageCount: number
    totalCount: number
    selectedCount: number
    singular: string
    plural: string
    pageSelected: boolean
}>()

const emit = defineEmits<{ selectAll: [] }>()

const visible = computed(() => props.pageSelected && props.totalCount > props.pageCount)
const allSelected = computed(() => props.selectedCount >= props.totalCount)
</script>
