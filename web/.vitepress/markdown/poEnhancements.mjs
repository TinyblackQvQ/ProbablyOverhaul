const SKIP_HTML_OPEN = /^<(a|code|kbd|pre|script|style|summary)\b[^>]*>$/i
const SKIP_HTML_CLOSE = /^<\/(a|code|kbd|pre|script|style|summary)\s*>$/i
const PO_SPAN_OPEN = /^<span\b[^>]*class="[^"]*\bpo-(?:term|tip)\b[^"]*"[^>]*>$/i
const SPAN_CLOSE = /^<\/span\s*>$/i

const VAR_RE = /\[\[([a-zA-Z_][a-zA-Z0-9_.]*)\]\]/g
const INLINE_MARKUP_RE =
  /\[\[term:([a-z0-9-]+)(?:\|([^\]]+))?\]\]|\[([^\[\]\n]+)\]\^\[([^\]\n]+)\]|([\u4e00-\u9fffA-Za-z0-9_.:/\-]+)\^\[([^\]\n]+)\]/g

function escapeRegex(value) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
}

function escapeHtml(value) {
  return String(value)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/\{/g, '&#123;')
    .replace(/\}/g, '&#125;')
}

function escapeAttr(value) {
  return escapeHtml(value).replace(/"/g, '&quot;')
}

function lookupVar(vars, path) {
  let cur = vars
  for (const part of path.split('.')) {
    if (cur == null || typeof cur !== 'object' || !(part in cur)) return undefined
    cur = cur[part]
  }
  return typeof cur === 'string' || typeof cur === 'number' || typeof cur === 'boolean'
    ? String(cur)
    : undefined
}

function expandVars(text, vars) {
  if (!text.includes('[[')) return text
  return text.replace(VAR_RE, (full, key) => {
    const resolved = lookupVar(vars, key)
    return resolved === undefined ? full : resolved
  })
}

function normalizePageUrl(env) {
  const rel = (env?.relativePath || '').replace(/\\/g, '/')
  if (!rel) return ''
  if (rel === 'index.md') return '/'
  if (rel.endsWith('/index.md')) return '/' + rel.slice(0, -'index.md'.length)
  if (rel.endsWith('.md')) return '/' + rel.slice(0, -3)
  return '/' + rel
}

function buildGlossaryIndex(glossary) {
  const byId = new Map()
  const exactAlias = new Map()
  const aliasPairs = []
  for (const entry of glossary) {
    byId.set(entry.id, entry)
    for (const alias of entry.aliases || []) {
      if (!alias) continue
      if (!exactAlias.has(alias)) exactAlias.set(alias, entry)
      aliasPairs.push([alias, entry])
    }
  }
  aliasPairs.sort((a, b) => b[0].length - a[0].length)
  const pattern = aliasPairs
    .map(([alias]) => {
      const startWord = /^[A-Za-z0-9_]/.test(alias) ? '(?<![A-Za-z0-9_])' : ''
      const endWord = /[A-Za-z0-9_]$/.test(alias) ? '(?![A-Za-z0-9_])' : ''
      return `${startWord}${escapeRegex(alias)}${endWord}`
    })
    .join('|')
  return {
    byId,
    exactAlias,
    regex: pattern ? new RegExp(pattern, 'g') : null
  }
}

function makeTextToken(Token, content) {
  const token = new Token('text', '', 0)
  token.content = content
  return token
}

function makeHtmlToken(Token, content) {
  const token = new Token('html_inline', '', 0)
  token.content = content
  return token
}

function pushAutoLinkedTerms(out, text, index, seenTerms, pageUrl, Token) {
  if (!text || !index.regex) {
    if (text) out.push(makeTextToken(Token, text))
    return
  }
  index.regex.lastIndex = 0
  let cursor = 0
  let match
  while ((match = index.regex.exec(text)) !== null) {
    const matchedText = match[0]
    const entry = index.exactAlias.get(matchedText)
    if (!entry || seenTerms.has(entry.id) || (entry.link && entry.link === pageUrl)) {
      continue
    }
    if (match.index > cursor) {
      out.push(makeTextToken(Token, text.slice(cursor, match.index)))
    }
    seenTerms.add(entry.id)
    out.push(
      makeHtmlToken(
        Token,
        `<span class="po-term" data-term="${escapeAttr(entry.id)}" tabindex="0">${escapeHtml(matchedText)}</span>`
      )
    )
    cursor = match.index + matchedText.length
  }
  if (cursor < text.length) {
    out.push(makeTextToken(Token, text.slice(cursor)))
  }
}

function transformPlainText(out, rawText, vars, index, seenTerms, pageUrl, allowAutoTerm, Token) {
  const text = expandVars(rawText, vars)
  if (!text.includes('[[term:') && !text.includes('^[')) {
    if (allowAutoTerm) {
      pushAutoLinkedTerms(out, text, index, seenTerms, pageUrl, Token)
    } else {
      out.push(makeTextToken(Token, text))
    }
    return
  }

  INLINE_MARKUP_RE.lastIndex = 0
  let cursor = 0
  let match
  while ((match = INLINE_MARKUP_RE.exec(text)) !== null) {
    if (match.index > cursor) {
      const before = text.slice(cursor, match.index)
      if (allowAutoTerm) {
        pushAutoLinkedTerms(out, before, index, seenTerms, pageUrl, Token)
      } else {
        out.push(makeTextToken(Token, before))
      }
    }
    const [, termId, termLabel, groupedLabel, groupedTip, singleLabel, singleTip] = match
    if (termId) {
      const entry = index.byId.get(termId)
      if (entry) {
        seenTerms.add(entry.id)
        const label = termLabel || entry.title
        out.push(
          makeHtmlToken(
            Token,
            `<span class="po-term" data-term="${escapeAttr(entry.id)}" tabindex="0">${escapeHtml(label)}</span>`
          )
        )
      } else {
        out.push(makeTextToken(Token, termLabel || match[0]))
      }
    } else {
      const label = groupedLabel ?? singleLabel
      const tip = groupedTip ?? singleTip
      out.push(
        makeHtmlToken(
          Token,
          `<span class="po-tip" data-tip="${escapeAttr(tip)}" tabindex="0">${escapeHtml(label)}</span>`
        )
      )
    }
    cursor = match.index + match[0].length
  }

  if (cursor < text.length) {
    const tail = text.slice(cursor)
    if (allowAutoTerm) {
      pushAutoLinkedTerms(out, tail, index, seenTerms, pageUrl, Token)
    } else {
      out.push(makeTextToken(Token, tail))
    }
  }
}

export function poEnhancementsPlugin(md, { glossary = [], vars = {} } = {}) {
  const index = buildGlossaryIndex(glossary)

  md.core.ruler.after('inline', 'po_enhancements', (state) => {
    const seenTerms = new Set()
    const pageUrl = normalizePageUrl(state.env)
    let headingDepth = 0
    let tableCellDepth = 0
    let htmlBlockSummary = 0

    for (const token of state.tokens) {
      if (token.type === 'heading_open') { headingDepth++; continue }
      if (token.type === 'heading_close') { headingDepth = Math.max(0, headingDepth - 1); continue }
      if (token.type === 'td_open' || token.type === 'th_open') { tableCellDepth++; continue }
      if (token.type === 'td_close' || token.type === 'th_close') { tableCellDepth = Math.max(0, tableCellDepth - 1); continue }
      if (token.type === 'html_block') {
        if (/<summary\b/i.test(token.content) && !/<\/summary>/i.test(token.content)) htmlBlockSummary++
        if (/<\/summary>/i.test(token.content)) htmlBlockSummary = Math.max(0, htmlBlockSummary - 1)
        continue
      }
      if (token.type !== 'inline' || !token.children || token.children.length === 0) continue

      const next = []
      let linkDepth = 0
      let htmlSkipDepth = 0
      let poSpanDepth = 0
      const allowRich = headingDepth === 0 && htmlBlockSummary === 0

      for (const child of token.children) {
        if (child.type === 'link_open') {
          linkDepth++
          next.push(child)
          continue
        }
        if (child.type === 'link_close') {
          linkDepth = Math.max(0, linkDepth - 1)
          next.push(child)
          continue
        }
        if (child.type === 'html_inline') {
          const raw = child.content.trim()
          if (PO_SPAN_OPEN.test(raw)) poSpanDepth++
          else if (poSpanDepth > 0 && SPAN_CLOSE.test(raw)) poSpanDepth--
          else if (SKIP_HTML_OPEN.test(raw) && !raw.endsWith('/>')) htmlSkipDepth++
          else if (htmlSkipDepth > 0 && SKIP_HTML_CLOSE.test(raw)) htmlSkipDepth--
          next.push(child)
          continue
        }

        const interactiveFree = allowRich && linkDepth === 0 && htmlSkipDepth === 0 && poSpanDepth === 0

        if (child.type === 'text') {
          if (interactiveFree) {
            transformPlainText(next, child.content, vars, index, seenTerms, pageUrl, true, state.Token)
          } else {
            child.content = expandVars(child.content, vars)
            next.push(child)
          }
          continue
        }

        if (child.type === 'code_inline') {
          child.content = expandVars(child.content, vars)
          if (interactiveFree && tableCellDepth === 0) {
            const entry = index.exactAlias.get(child.content.trim())
            if (entry && !seenTerms.has(entry.id) && (!entry.link || entry.link !== pageUrl)) {
              seenTerms.add(entry.id)
              next.push(
                makeHtmlToken(
                  state.Token,
                  `<span class="po-term po-term-code" data-term="${escapeAttr(entry.id)}" tabindex="0">`
                )
              )
              next.push(child)
              next.push(makeHtmlToken(state.Token, '</span>'))
              continue
            }
          }
          next.push(child)
          continue
        }

        next.push(child)
      }

      token.children = next
    }
  })
}
