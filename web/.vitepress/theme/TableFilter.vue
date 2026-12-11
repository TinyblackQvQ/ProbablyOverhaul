<script setup>
import { onMounted, ref, watch } from 'vue'

defineProps({
  placeholder: {
    type: String,
    default: '输入关键词筛选表格（空格分隔多关键词）...'
  }
})

const hostEl = ref(null)
const query = ref('')
const totalCount = ref(0)
const matchCount = ref(0)

let rows = []

function indexRows() {
  const el = hostEl.value
  if (!el) return
  const trList = Array.from(el.querySelectorAll('tbody tr'))
  rows = trList.map((tr) => ({
    el: tr,
    hay: (tr.textContent || '').toLowerCase()
  }))
  totalCount.value = rows.length
  matchCount.value = rows.length
}

function applyFilter() {
  const tokens = query.value.trim().toLowerCase().split(/\s+/).filter(Boolean)
  let shown = 0
  for (const row of rows) {
    let ok = true
    for (const token of tokens) {
      if (!row.hay.includes(token)) {
        ok = false
        break
      }
    }
    row.el.hidden = !ok
    if (ok) shown++
  }
  matchCount.value = shown
}

onMounted(() => {
  indexRows()
  if (query.value) applyFilter()
})

watch(query, applyFilter)
</script>

<template>
  <div class="po-table-filter">
    <div class="po-filter-bar">
      <input
        v-model="query"
        class="po-filter-input"
        type="search"
        :placeholder="placeholder"
        aria-label="筛选表格"
      />
      <button
        v-if="query"
        type="button"
        class="po-filter-btn po-filter-btn--ghost"
        @click="query = ''"
      >
        清除
      </button>
      <span v-if="totalCount > 0" class="po-filter-count">{{ matchCount }} / {{ totalCount }}</span>
    </div>
    <div ref="hostEl" class="po-wide-table">
      <slot />
    </div>
    <p v-if="totalCount > 0 && matchCount === 0" class="po-empty-note">
      没有匹配的记录。
    </p>
  </div>
</template>
