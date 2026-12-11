<script setup>
import { nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRouter, withBase } from 'vitepress'
import glossary from '../glossary.json'

const termMap = new Map(glossary.map((item) => [item.id, item]))
const router = useRouter()

const visible = ref(false)
const title = ref('')
const summary = ref('')
const link = ref('')
const cardEl = ref(null)
const coords = ref({ top: 0, left: 0, placement: 'bottom' })

let activeTrigger = null
let hideTimer = null

function clearHideTimer() {
  if (hideTimer !== null) {
    window.clearTimeout(hideTimer)
    hideTimer = null
  }
}

function scheduleHide() {
  clearHideTimer()
  hideTimer = window.setTimeout(() => {
    visible.value = false
    activeTrigger = null
  }, 150)
}

function hideNow() {
  clearHideTimer()
  visible.value = false
  activeTrigger = null
}

function resolvePayload(el) {
  const termId = el.getAttribute('data-term')
  if (termId) {
    const entry = termMap.get(termId)
    if (!entry) return null
    return {
      title: entry.title || '',
      summary: entry.summary || '',
      link: entry.link || ''
    }
  }
  const tip = el.getAttribute('data-tip')
  if (tip) {
    return { title: '', summary: tip, link: '' }
  }
  return null
}

async function positionCard(trigger) {
  await nextTick()
  const el = cardEl.value
  if (!el || !trigger) return
  const rect = trigger.getBoundingClientRect()
  const cardRect = el.getBoundingClientRect()
  const margin = 12
  const gap = 8

  let placement = 'bottom'
  let top = rect.bottom + gap
  if (top + cardRect.height + margin > window.innerHeight && rect.top - cardRect.height - gap >= margin) {
    placement = 'top'
    top = rect.top - cardRect.height - gap
  } else {
    top = Math.min(top, Math.max(margin, window.innerHeight - cardRect.height - margin))
  }

  let left = rect.left + rect.width / 2 - cardRect.width / 2
  left = Math.max(margin, Math.min(left, window.innerWidth - cardRect.width - margin))

  coords.value = { top: Math.round(top), left: Math.round(left), placement }
}

function showFor(trigger) {
  const payload = resolvePayload(trigger)
  if (!payload) return
  clearHideTimer()
  activeTrigger = trigger
  title.value = payload.title
  summary.value = payload.summary
  link.value = payload.link
  visible.value = true
  positionCard(trigger)
}

function findTrigger(node) {
  if (!(node instanceof Element)) return null
  return node.closest('.po-term[data-term], .po-tip[data-tip]')
}

function onPointerOver(event) {
  if (event.pointerType === 'touch') return
  const trigger = findTrigger(event.target)
  if (trigger) {
    showFor(trigger)
  }
}

function onPointerOut(event) {
  if (event.pointerType === 'touch') return
  const trigger = findTrigger(event.target)
  if (!trigger || trigger !== activeTrigger) return
  const next = event.relatedTarget
  if (next instanceof Node && (trigger.contains(next) || cardEl.value?.contains(next))) return
  scheduleHide()
}

function onFocusIn(event) {
  const trigger = findTrigger(event.target)
  if (trigger) showFor(trigger)
}

function onFocusOut(event) {
  const next = event.relatedTarget
  if (next instanceof Node && (activeTrigger?.contains(next) || cardEl.value?.contains(next))) return
  scheduleHide()
}

function onClick(event) {
  const target = event.target
  if (target instanceof Node && cardEl.value?.contains(target)) return
  const trigger = findTrigger(target)
  if (!trigger) {
    if (visible.value) hideNow()
    return
  }
  if (visible.value && activeTrigger === trigger) {
    hideNow()
  } else {
    showFor(trigger)
  }
}

function onKeyDown(event) {
  if (event.key === 'Escape' && visible.value) hideNow()
}

function onScroll() {
  if (visible.value && activeTrigger) positionCard(activeTrigger)
}

function openDetail(event) {
  if (!link.value) return
  event.preventDefault()
  const target = withBase(link.value)
  hideNow()
  router.go(target)
}

onMounted(() => {
  document.addEventListener('pointerover', onPointerOver)
  document.addEventListener('pointerout', onPointerOut)
  document.addEventListener('focusin', onFocusIn)
  document.addEventListener('focusout', onFocusOut)
  document.addEventListener('click', onClick)
  document.addEventListener('keydown', onKeyDown)
  window.addEventListener('scroll', onScroll, { passive: true })
  window.addEventListener('resize', onScroll, { passive: true })
})

onBeforeUnmount(() => {
  clearHideTimer()
  document.removeEventListener('pointerover', onPointerOver)
  document.removeEventListener('pointerout', onPointerOut)
  document.removeEventListener('focusin', onFocusIn)
  document.removeEventListener('focusout', onFocusOut)
  document.removeEventListener('click', onClick)
  document.removeEventListener('keydown', onKeyDown)
  window.removeEventListener('scroll', onScroll)
  window.removeEventListener('resize', onScroll)
})
</script>

<template>
  <Transition name="po-hover-fade">
    <div
      v-if="visible"
      ref="cardEl"
      class="po-hover-card"
      :data-placement="coords.placement"
      role="tooltip"
      :style="{ top: coords.top + 'px', left: coords.left + 'px' }"
      @pointerenter="clearHideTimer"
      @pointerleave="scheduleHide"
    >
      <div v-if="title" class="po-hover-card__title">{{ title }}</div>
      <div class="po-hover-card__body">{{ summary }}</div>
      <a
        v-if="link"
        class="po-hover-card__link"
        :href="withBase(link)"
        @click="openDetail"
      >查看详情</a>
    </div>
  </Transition>
</template>
