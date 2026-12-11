<script setup>
import { onBeforeUnmount, onMounted, watch } from 'vue'
import { useRoute } from 'vitepress'

const MIN_SCALE = 0.2
const MAX_SCALE = 3.0
const STEP_FACTOR = 1.2

const route = useRoute()
let observer = null
const cleanups = new Set()

function readNaturalSize(svg) {
  const vb = svg.viewBox?.baseVal
  if (vb && vb.width > 0 && vb.height > 0) {
    return { width: vb.width, height: vb.height }
  }
  const attrW = parseFloat(svg.getAttribute('width') || '0')
  const attrH = parseFloat(svg.getAttribute('height') || '0')
  if (attrW > 0 && attrH > 0) {
    return { width: attrW, height: attrH }
  }
  const rect = svg.getBoundingClientRect()
  return { width: Math.max(1, rect.width), height: Math.max(1, rect.height) }
}

function enhanceMermaid(container) {
  if (container.dataset.poMermaidBound === '1') return
  const svg = container.querySelector('svg')
  if (!svg) return
  container.dataset.poMermaidBound = '1'

  const { width: natW, height: natH } = readNaturalSize(svg)
  svg.style.maxWidth = 'none'
  svg.style.width = `${natW}px`
  svg.style.height = `${natH}px`
  svg.style.display = 'block'

  const frame = document.createElement('div')
  frame.className = 'po-mermaid-frame'
  frame.setAttribute('aria-label', '可拖拽和缩放的流程图')

  const stage = document.createElement('div')
  stage.className = 'po-mermaid-stage'

  const toolbar = document.createElement('div')
  toolbar.className = 'po-mermaid-toolbar'
  toolbar.innerHTML =
    '<button type="button" data-act="out" title="缩小">−</button>' +
    '<button type="button" data-act="reset" class="po-mermaid-pct" title="重置为 100%">100%</button>' +
    '<button type="button" data-act="in" title="放大">+</button>' +
    '<button type="button" data-act="fit" title="适应画面">适应</button>'

  const hint = document.createElement('span')
  hint.className = 'po-mermaid-hint'
  hint.textContent = '拖拽移动 · 滚轮缩放'

  const pctBtn = toolbar.querySelector('.po-mermaid-pct')

  const idealHeight = Math.round(Math.min(540, Math.max(240, natH + 48)))
  frame.style.height = `${idealHeight}px`

  container.parentNode.insertBefore(frame, container)
  stage.appendChild(container)
  frame.appendChild(stage)
  frame.appendChild(toolbar)
  frame.appendChild(hint)

  let scale = 1
  let tx = 0
  let ty = 0

  function apply() {
    stage.style.transform = `translate(${tx}px, ${ty}px) scale(${scale})`
    if (pctBtn) pctBtn.textContent = `${Math.round(scale * 100)}%`
  }

  function resetTo100() {
    const fw = frame.clientWidth || 800
    const fh = frame.clientHeight || idealHeight
    scale = 1
    tx = natW < fw ? Math.round((fw - natW) / 2) : 24
    ty = natH < fh ? Math.round((fh - natH) / 2) : 24
    apply()
  }

  function fitToFrame() {
    const fw = Math.max(120, (frame.clientWidth || 800) - 32)
    const fh = Math.max(120, (frame.clientHeight || idealHeight) - 32)
    scale = Math.max(MIN_SCALE, Math.min(1, Math.min(fw / natW, fh / natH)))
    tx = Math.round(((frame.clientWidth || 800) - natW * scale) / 2)
    ty = Math.round(((frame.clientHeight || idealHeight) - natH * scale) / 2)
    apply()
  }

  function zoomAt(nextScale, clientX, clientY) {
    const clamped = Math.max(MIN_SCALE, Math.min(MAX_SCALE, nextScale))
    const rect = frame.getBoundingClientRect()
    const px = clientX - rect.left
    const py = clientY - rect.top
    const ratio = clamped / scale
    tx = px - (px - tx) * ratio
    ty = py - (py - ty) * ratio
    scale = clamped
    apply()
  }

  let dragging = false
  let pointerId = null
  let startX = 0
  let startY = 0
  let originX = 0
  let originY = 0

  const onPointerDown = (e) => {
    if (e.button !== 0 || toolbar.contains(e.target)) return
    dragging = true
    pointerId = e.pointerId
    startX = e.clientX
    startY = e.clientY
    originX = tx
    originY = ty
    frame.classList.add('is-dragging')
    frame.setPointerCapture(pointerId)
    e.preventDefault()
  }

  const onPointerMove = (e) => {
    if (!dragging || e.pointerId !== pointerId) return
    tx = originX + (e.clientX - startX)
    ty = originY + (e.clientY - startY)
    apply()
  }

  const endDrag = (e) => {
    if (!dragging || (pointerId !== null && e.pointerId !== pointerId)) return
    dragging = false
    frame.classList.remove('is-dragging')
    if (frame.hasPointerCapture(pointerId)) frame.releasePointerCapture(pointerId)
    pointerId = null
  }

  const onWheel = (e) => {
    e.preventDefault()
    const factor = e.deltaY < 0 ? STEP_FACTOR : 1 / STEP_FACTOR
    zoomAt(scale * factor, e.clientX, e.clientY)
  }

  const onDblClick = (e) => {
    if (toolbar.contains(e.target)) return
    if (Math.abs(scale - 1) < 0.02) fitToFrame()
    else resetTo100()
  }

  const onToolbarClick = (e) => {
    const btn = e.target instanceof Element ? e.target.closest('button[data-act]') : null
    if (!btn) return
    const rect = frame.getBoundingClientRect()
    const cx = rect.left + rect.width / 2
    const cy = rect.top + rect.height / 2
    const act = btn.getAttribute('data-act')
    if (act === 'in') zoomAt(scale * STEP_FACTOR, cx, cy)
    else if (act === 'out') zoomAt(scale / STEP_FACTOR, cx, cy)
    else if (act === 'reset') resetTo100()
    else if (act === 'fit') fitToFrame()
  }

  frame.addEventListener('pointerdown', onPointerDown)
  frame.addEventListener('pointermove', onPointerMove)
  frame.addEventListener('pointerup', endDrag)
  frame.addEventListener('pointercancel', endDrag)
  frame.addEventListener('wheel', onWheel, { passive: false })
  frame.addEventListener('dblclick', onDblClick)
  toolbar.addEventListener('click', onToolbarClick)

  cleanups.add(() => {
    frame.removeEventListener('pointerdown', onPointerDown)
    frame.removeEventListener('pointermove', onPointerMove)
    frame.removeEventListener('pointerup', endDrag)
    frame.removeEventListener('pointercancel', endDrag)
    frame.removeEventListener('wheel', onWheel)
    frame.removeEventListener('dblclick', onDblClick)
    toolbar.removeEventListener('click', onToolbarClick)
  })

  requestAnimationFrame(resetTo100)
}

function scanAll() {
  const nodes = document.querySelectorAll('.vp-doc .mermaid')
  for (const node of nodes) {
    enhanceMermaid(node)
  }
}

function attachObserver() {
  if (observer) observer.disconnect()
  const root = document.querySelector('.vp-doc') || document.body
  observer = new MutationObserver(() => scanAll())
  observer.observe(root, { childList: true, subtree: true })
  scanAll()
}

onMounted(() => {
  attachObserver()
})

watch(
  () => route.path,
  () => {
    requestAnimationFrame(() => attachObserver())
  }
)

onBeforeUnmount(() => {
  if (observer) observer.disconnect()
  for (const fn of cleanups) fn()
  cleanups.clear()
})
</script>

<template></template>
