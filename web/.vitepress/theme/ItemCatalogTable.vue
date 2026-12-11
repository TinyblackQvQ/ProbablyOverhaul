<script setup>
import { computed, ref, watch } from 'vue'
import { withBase } from 'vitepress'
import rawData from '../catalog-items.generated.json'

const PREVIEW_CAP_LIMIT = 3

const capabilities = rawData.capabilities || []
const categories = rawData.categories || []
const indexedItems = (rawData.items || []).map((item) => {
  const capNames = item.caps.map((i) => capabilities[i]?.name || '')
  return {
    ...item,
    hay: `${item.id}\n${item.name}\n${item.cats.join(' ')}\n${capNames.join(' ')}`.toLowerCase(),
    catSet: new Set(item.cats),
    capSet: new Set(item.caps)
  }
})

const categoryCounts = new Map()
for (const item of indexedItems) {
  for (const c of item.cats) categoryCounts.set(c, (categoryCounts.get(c) || 0) + 1)
}

const query = ref('')
const selectedCat = ref('')
const selectedCap = ref('')
const pageSize = ref(50)
const page = ref(1)
const expandAllCaps = ref(false)
const expandedIds = ref(new Set())
const copiedId = ref('')
let copyTimer = null

const filtered = computed(() => {
  const tokens = query.value.trim().toLowerCase().split(/\s+/).filter(Boolean)
  const cat = selectedCat.value
  const capIdx = selectedCap.value === '' ? -1 : Number(selectedCap.value)
  return indexedItems.filter((item) => {
    if (cat && !item.catSet.has(cat)) return false
    if (capIdx >= 0 && !item.capSet.has(capIdx)) return false
    for (const token of tokens) {
      if (!item.hay.includes(token)) return false
    }
    return true
  })
})

const totalPages = computed(() => {
  if (pageSize.value <= 0) return 1
  return Math.max(1, Math.ceil(filtered.value.length / pageSize.value))
})

const pageStart = computed(() => (pageSize.value <= 0 ? 0 : (page.value - 1) * pageSize.value))
const visibleItems = computed(() => {
  if (pageSize.value <= 0) return filtered.value
  return filtered.value.slice(pageStart.value, pageStart.value + pageSize.value)
})

const hasActiveFilter = computed(
  () => query.value.trim() !== '' || selectedCat.value !== '' || selectedCap.value !== ''
)

const rangeLabel = computed(() => {
  const total = filtered.value.length
  if (total === 0) return `0 / ${indexedItems.length}`
  const from = pageStart.value + 1
  const to = pageStart.value + visibleItems.value.length
  return `${from}–${to} / ${total}` + (total !== indexedItems.length ? `（总计 ${indexedItems.length}）` : '')
})

watch([query, selectedCat, selectedCap, pageSize], () => {
  page.value = 1
})

function resetFilters() {
  query.value = ''
  selectedCat.value = ''
  selectedCap.value = ''
  page.value = 1
}

function toggleCategory(cat) {
  selectedCat.value = selectedCat.value === cat ? '' : cat
}

function isExpanded(id) {
  return expandAllCaps.value || expandedIds.value.has(id)
}

function toggleExpand(id) {
  const next = new Set(expandedIds.value)
  if (next.has(id)) next.delete(id)
  else next.add(id)
  expandedIds.value = next
}

function displayedCaps(item) {
  return isExpanded(item.id) ? item.caps : item.caps.slice(0, PREVIEW_CAP_LIMIT)
}

async function copyRid(id) {
  try {
    await navigator.clipboard.writeText(id)
    copiedId.value = id
    if (copyTimer !== null) window.clearTimeout(copyTimer)
    copyTimer = window.setTimeout(() => {
      if (copiedId.value === id) copiedId.value = ''
    }, 1200)
  } catch {
    // Clipboard unavailable in restricted contexts.
  }
}
</script>

<template>
  <div class="po-catalog">
    <div class="po-filter-bar">
      <input
        v-model="query"
        class="po-filter-input"
        type="search"
        placeholder="搜索 RID、默认名、分类或能力（空格分隔多关键词）..."
        aria-label="筛选物品"
      />
      <select v-model="selectedCat" class="po-filter-select" aria-label="按分类筛选">
        <option value="">全部分类 ({{ categories.length }})</option>
        <option v-for="cat in categories" :key="cat" :value="cat">
          {{ cat }} ({{ categoryCounts.get(cat) || 0 }})
        </option>
      </select>
      <select v-model="selectedCap" class="po-filter-select" aria-label="按公开能力筛选">
        <option value="">全部能力 ({{ capabilities.length }})</option>
        <option v-for="(cap, idx) in capabilities" :key="cap.name" :value="String(idx)">
          {{ cap.name }}
        </option>
      </select>
      <select v-model.number="pageSize" class="po-filter-select po-filter-select--sm" aria-label="每页条数">
        <option :value="25">25 / 页</option>
        <option :value="50">50 / 页</option>
        <option :value="100">100 / 页</option>
        <option :value="0">全部</option>
      </select>
      <button
        type="button"
        class="po-filter-btn"
        @click="expandAllCaps = !expandAllCaps"
      >
        {{ expandAllCaps ? '折叠能力' : '展开能力' }}
      </button>
      <button
        v-if="hasActiveFilter"
        type="button"
        class="po-filter-btn po-filter-btn--ghost"
        @click="resetFilters"
      >
        重置
      </button>
      <span class="po-filter-count">{{ rangeLabel }}</span>
    </div>

    <div class="po-table-scroll po-dense-links">
      <table class="po-item-table">
        <thead>
          <tr>
            <th class="po-col-nowrap">简写 RID</th>
            <th>默认名</th>
            <th class="po-col-center po-col-nowrap">占格</th>
            <th class="po-col-num po-col-nowrap">基础价</th>
            <th>分类</th>
            <th class="po-col-caps">公开能力</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="item in visibleItems" :key="item.id">
            <td class="po-col-nowrap">
              <span class="po-rid-cell">
                <code>{{ item.id }}</code>
                <button
                  type="button"
                  class="po-copy-btn"
                  :title="copiedId === item.id ? '已复制' : '复制 RID'"
                  @click="copyRid(item.id)"
                >
                  {{ copiedId === item.id ? '✓' : '复制' }}
                </button>
              </span>
            </td>
            <td class="po-col-name">{{ item.name }}</td>
            <td class="po-col-center po-col-nowrap">{{ item.size }}</td>
            <td class="po-col-num po-col-nowrap">{{ item.price }}</td>
            <td class="po-col-cats">
              <template v-if="item.cats.length > 0">
                <button
                  v-for="cat in item.cats"
                  :key="cat"
                  type="button"
                  class="po-chip"
                  :class="{ 'is-active': selectedCat === cat }"
                  @click="toggleCategory(cat)"
                >
                  {{ cat }}
                </button>
              </template>
              <span v-else>—</span>
            </td>
            <td class="po-col-caps">
              <div v-if="item.caps.length > 0" class="po-cap-list">
                <template v-for="(capIdx, pos) in displayedCaps(item)" :key="capIdx">
                  <a
                    v-if="capabilities[capIdx].link"
                    :href="withBase(capabilities[capIdx].link)"
                  ><code>{{ capabilities[capIdx].name }}</code></a>
                  <code v-else>{{ capabilities[capIdx].name }}</code><span v-if="pos < displayedCaps(item).length - 1" class="po-cap-sep">, </span>
                </template>
                <button
                  v-if="!expandAllCaps && item.caps.length > PREVIEW_CAP_LIMIT"
                  type="button"
                  class="po-cap-more"
                  @click="toggleExpand(item.id)"
                >
                  {{ expandedIds.has(item.id) ? '收起' : `+${item.caps.length - PREVIEW_CAP_LIMIT}` }}
                </button>
              </div>
              <span v-else>—</span>
            </td>
          </tr>
          <tr v-if="visibleItems.length === 0">
            <td colspan="6" class="po-empty-row">没有匹配的物品，可尝试调整关键词或重置筛选条件。</td>
          </tr>
        </tbody>
      </table>
    </div>

    <div v-if="totalPages > 1" class="po-pager">
      <button type="button" class="po-filter-btn" :disabled="page <= 1" @click="page--">上一页</button>
      <span class="po-pager-info">第 {{ page }} / {{ totalPages }} 页</span>
      <button type="button" class="po-filter-btn" :disabled="page >= totalPages" @click="page++">下一页</button>
    </div>
  </div>
</template>
