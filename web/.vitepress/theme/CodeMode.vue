<script setup>
import { onMounted } from 'vue'
import { apiStyle, hydrateApiStyle, setApiStyle } from './apiStyle.js'

onMounted(hydrateApiStyle)
</script>

<template>
  <div class="po-code-mode">
    <div class="po-code-mode__bar" role="tablist" aria-label="注册方式">
      <button
        type="button"
        role="tab"
        class="po-code-mode__tab"
        :class="{ 'is-active': apiStyle === 'manual' }"
        :aria-selected="apiStyle === 'manual'"
        @click="setApiStyle('manual')"
      >
        手动注册
      </button>
      <button
        type="button"
        role="tab"
        class="po-code-mode__tab"
        :class="{ 'is-active': apiStyle === 'entry' }"
        :aria-selected="apiStyle === 'entry'"
        @click="setApiStyle('entry')"
      >
        特性生成
      </button>
    </div>
    <div v-show="apiStyle === 'manual'" class="po-code-mode__pane">
      <slot name="manual" />
    </div>
    <div v-show="apiStyle === 'entry'" class="po-code-mode__pane">
      <slot name="entry" />
    </div>
  </div>
</template>
