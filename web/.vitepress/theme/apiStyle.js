import { ref } from 'vue'

const STORAGE_KEY = 'po-docs-reg-style'

export const apiStyle = ref('manual')

let hydrated = false

export function hydrateApiStyle() {
  if (hydrated || typeof window === 'undefined') return
  hydrated = true
  try {
    const saved = window.localStorage.getItem(STORAGE_KEY)
    if (saved === 'manual' || saved === 'entry') {
      apiStyle.value = saved
    }
  } catch {
    // Ignore storage access restrictions.
  }
}

export function setApiStyle(next) {
  if (next !== 'manual' && next !== 'entry') return
  apiStyle.value = next
  if (typeof window === 'undefined') return
  try {
    window.localStorage.setItem(STORAGE_KEY, next)
  } catch {
    // Ignore storage access restrictions.
  }
}
