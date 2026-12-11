<script setup>
import { computed, onMounted } from 'vue'
import { useRoute } from 'vitepress'
import { apiStyle, hydrateApiStyle, setApiStyle } from './apiStyle.js'

const route = useRoute()

const visible = computed(() => {
  const path = route.path || ''
  return !path.startsWith('/reference/') && !path.startsWith('/advanced/') && !path.startsWith('/contributing')
})

onMounted(hydrateApiStyle)
</script>

<template>
  <div v-if="visible" class="po-style-switcher" role="group" aria-label="代码注册风格切换">
    <div class="po-style-switcher__head">
      <span class="po-style-switcher__label">注册风格</span>
      <span
        class="po-tip po-style-switcher__help"
        tabindex="0"
        data-tip="手动注册在 ContentMod 中集中调用 plan.OnRegister；特性生成通过 [ContentEntry] 分散声明并在编译期生成绑定代码。两种方式可在同一模组混用。"
      >区别</span>
    </div>
    <div class="po-style-switcher__track">
      <button
        type="button"
        class="po-style-switcher__btn"
        :class="{ 'is-active': apiStyle === 'manual' }"
        :aria-pressed="apiStyle === 'manual'"
        @click="setApiStyle('manual')"
      >
        手动注册
      </button>
      <button
        type="button"
        class="po-style-switcher__btn"
        :class="{ 'is-active': apiStyle === 'entry' }"
        :aria-pressed="apiStyle === 'entry'"
        @click="setApiStyle('entry')"
      >
        特性生成
      </button>
    </div>
  </div>
</template>
