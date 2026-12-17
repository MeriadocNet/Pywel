// Construct a new, detached SVG. Neither the source document nor its markup is
// inserted into the editor. Only the reconstructed geometry reaches Image.
const ns = 'http://www.w3.org/2000/svg'
const xlink = 'http://www.w3.org/1999/xlink'
const names = s => new Set(s.split(/\s+/))
const elements = names('svg g defs symbol use path rect circle ellipse polygon polyline line clipPath mask linearGradient radialGradient stop style')
const geometry = names(`x y width height x1 y1 x2 y2 cx cy r rx ry fx fy fr d points pathLength
  viewBox preserveAspectRatio clipPathUnits maskUnits maskContentUnits gradientUnits
  gradientTransform spreadMethod offset`)
const properties = names(`fill fill-opacity fill-rule color opacity stroke stroke-opacity stroke-width
  stroke-linecap stroke-linejoin stroke-miterlimit stroke-dasharray stroke-dashoffset
  clip-path clip-rule mask mask-type display visibility transform transform-origin transform-box
  vector-effect paint-order shape-rendering stop-color stop-opacity color-interpolation overflow`)
const fail = message => { throw new Error(message) }

function lengthPx(value) {
  const m = /^([+]?(?:\d*\.\d+|\d+\.?\d*)(?:e[+-]?\d+)?)\s*(px|mm|cm|in|pt|pc|q)?$/i.exec(value?.trim() || '')
  if (!m) return 0
  return Number(m[1]) * ({ px: 1, mm: 96/25.4, cm: 96/2.54, in: 96, pt: 96/72, pc: 16, q: 96/101.6 }[m[2]?.toLowerCase()] || 1)
}

function viewport(root,t) {
  const box = root.getAttribute('viewBox')
  const style = root.getAttribute('style') || ''
  const size = name => lengthPx(new RegExp('(?:^|;)\\s*' + name + '\\s*:\\s*([^;]+)', 'i').exec(style)?.[1]) ||
    lengthPx(root.getAttribute(name))
  const dims = box ? box.trim().split(/[\s,]+/).map(Number) :
    [0, 0, size('width'), size('height')]
  const [,,w,h] = dims
  if (dims.length !== 4 || !dims.every(Number.isFinite) || !(w > 0 && h > 0))
    fail(t('SVG 需要有效的 viewBox，或明确的宽度和高度。','The SVG needs a valid viewBox or explicit width and height.'))
  const aspect = w / h
  if (aspect < 1/4096 || aspect > 4096) fail(t('SVG 长宽比过大，请裁切画布后再导入。','The aspect ratio is out of range. Crop the SVG canvas and try again.'))
  return { box: dims.join(' '), aspect }
}

function cleanSvg(source,t) {
  const blocked = t('SVG 包含不支持的外部资源或动态内容，请导出为静态矢量路径。','This SVG contains external resources or dynamic content. Export it as static vector paths.')
  if (typeof source !== 'string' || !source.trim()) fail(t('SVG 文件为空。','The SVG file is empty.'))
  if (source.length > 6 * 1024 * 1024 || new TextEncoder().encode(source).length > 6 * 1024 * 1024)
    fail(t('SVG 大于 6 MB，请简化路径后再导入。','The SVG exceeds 6 MiB. Simplify the paths and try again.'))
  // Potrace and Illustrator often include the W3C SVG 1.x declaration.
  const xml = source.replace(/^\uFEFF/, '').trimStart()
    .replace(/^<\?xml\s[^?]*\?>/i, '')
    .replace(/<\?xpacket\s[^?]*\?>/gi, '')
    .replace(/<!DOCTYPE\s+svg\s+PUBLIC\s+["']-\/\/W3C\/\/DTD SVG 1\.[01]\/\/EN["']\s+["']https?:\/\/www\.w3\.org\/[^"'<>\[\]]+["']\s*>/i, '')
  if (/<!\s*(?:DOCTYPE|ENTITY)\b|<\?/i.test(xml)) fail(t('SVG 含有实体声明或外部指令，请另存为纯 SVG。','This SVG contains entity declarations or external instructions. Save it as plain SVG.'))
  const parsed = new DOMParser().parseFromString(xml, 'image/svg+xml')
  const root = parsed.documentElement
  if (root.localName !== 'svg' || (root.namespaceURI && root.namespaceURI !== ns) ||
      parsed.getElementsByTagName('parsererror').length) fail(t('无法解析 SVG，请检查文件格式与标签。','Could not parse this SVG. Check the file format and tags.'))
  const { box, aspect } = viewport(root,t)
  const doc = document.implementation.createDocument(ns, 'svg', null)
  const ids = new Map(), references = new Map(), linkedRules = []
  let count = 0, shapes = 0, links = 0

  function ref(node, id) {
    if (!node || !/^[\w.:-]+$/.test(id)) fail(blocked)
    if (++links > 60000) fail(t('SVG 引用过多，请展开对象后再导入。','Too many SVG references. Expand the objects before importing.'))
    if (!references.has(node)) references.set(node, new Set())
    references.get(node).add(id)
    return '#' + id
  }

  function presentation(name, text, node) {
    const value = text.trim()
    if (/url\s*\(/i.test(value)) {
      const m = /^url\(\s*(['"]?)#([\w.:-]+)\1\s*\)$/i.exec(value)
      if (!m || !['fill','stroke','clip-path','mask'].includes(name)) fail(blocked)
      return 'url(' + ref(node, m[2]) + ')'
    }
    // No CSS escapes, nested rules, variables, resource functions or comments.
    if (!/^[\w\s.,%#+()!\/-]*$/.test(value) || value.includes('/*')) fail(blocked)
    return value
  }

  function declarations(text, node) {
    const out = []
    for (const pair of text.replace(/\/\*[\s\S]*?\*\//g, '').split(';')) {
      const split = pair.indexOf(':')
      if (split < 0) continue
      const name = pair.slice(0,split).trim().toLowerCase()
      if (name === 'filter' && pair.slice(split+1).trim() !== 'none')
        fail(t('请先展开或移除 SVG 的滤镜效果。','Expand or remove SVG filter effects before importing.'))
      if (!properties.has(name)) continue
      out.push(name + ':' + presentation(name, pair.slice(split+1), node))
    }
    return out.join(';')
  }

  function stylesheet(text) {
    const css = text.replace(/\/\*[\s\S]*?\*\//g, '')
    if (css.length > 100000 || /[@\\]/.test(css)) fail(blocked)
    let out = ''
    for (const rule of css.split('}')) {
      if (!rule.trim()) continue
      const parts = rule.split('{')
      if (parts.length !== 2 || !/^[\w\s.#*,>+-]+$/.test(parts[0]))
        fail(t('SVG 样式过于复杂，请转为内联样式后再导入。','The SVG styles are too complex. Convert them to inline styles.'))
      const ruleId = {}
      out += parts[0] + '{' + declarations(parts[1], ruleId) + '}'
      if (references.has(ruleId)) linkedRules.push([parts[0], references.get(ruleId)])
    }
    return out
  }

  function copy(input, parent, depth) {
    if (++count > 30000 || depth > 64) fail(t('SVG 图层或路径过多，请简化后再导入。','Too many SVG layers or paths. Simplify the image and try again.'))
    const tag = input.localName
    if (input.namespaceURI && input.namespaceURI !== ns) return // editor metadata
    if (['title','desc','metadata'].includes(tag)) return
    if (!elements.has(tag)) {
      if (tag === 'text') fail(t('请先将 SVG 中的文字转换为路径。','Convert SVG text to paths before importing.'))
      if (tag === 'image') fail(t('SVG 内嵌了位图，请先将图像描摹成矢量路径。','This SVG contains a bitmap. Trace it into vector paths before importing.'))
      fail(blocked)
    }
    const out = parent ? parent.appendChild(doc.createElementNS(ns,tag)) : doc.documentElement
    if (tag === 'style') {
      out.textContent = stylesheet(input.textContent)
      return
    }
    if (['path','rect','circle','ellipse','polygon','polyline','line'].includes(tag)) shapes++
    for (const attr of input.attributes) {
      const name = attr.localName, value = attr.value
      if (/^on/i.test(name)) fail(blocked)
      if (attr.namespaceURI && attr.namespaceURI !== xlink) continue
      if (name === 'href') {
        if (!['use','linearGradient','radialGradient'].includes(tag) || value[0] !== '#') fail(blocked)
        out.setAttribute('href', ref(out, value.slice(1)))
      } else if (name === 'id') {
        if (ids.has(value)) fail(t('SVG 中存在重复的图形编号，请重新导出。','Duplicate SVG IDs found. Export again with unique IDs.'))
        ids.set(value, out)
        out.setAttribute('id', value)
      } else if (name === 'class' || geometry.has(name)) out.setAttribute(name,value)
      else if (name === 'style') out.setAttribute('style', declarations(value, out))
      else if (properties.has(name)) out.setAttribute(name, presentation(name, value, out))
      else if (name === 'filter' && value !== 'none') fail(t('请先展开或移除 SVG 的滤镜效果。','Expand or remove SVG filter effects before importing.'))
    }
    for (const child of input.children) copy(child, out, depth + 1)
  }
  copy(root, null, 0)
  if (!shapes) fail(t('SVG 内没有可用图形，请检查导出的路径。','No usable shapes found in the SVG. Check the exported paths.'))
  // Resolve simple class-based paint references only against the detached tree.
  if (linkedRules.length > 256) fail(t('SVG 引用样式过多，请展开对象后再导入。','Too many SVG style references. Expand the objects before importing.'))
  for (const [selector, targets] of linkedRules) {
    let matches
    try { matches = doc.querySelectorAll(selector) }
    catch { fail(t('SVG 样式选择器无效，请转换为内联样式。','Invalid SVG style selector. Convert to inline styles.')) }
    for (const match of matches) for (const target of targets) ref(match, target)
  }

  // Bound recursive uses of groups, clip paths and masks before decoding.
  const visiting = new Set()
  let work = 0
  function check(node, depth) {
    if (!node) fail(t('SVG 引用了不存在的图形。','The SVG references a missing shape.'))
    if (visiting.has(node) || depth > 80 || ++work > 120000) fail(t('SVG 引用循环或层级过多，请展开对象后再导入。','SVG references are circular or nested too deeply. Expand the objects before importing.'))
    visiting.add(node)
    for (const child of node.children) check(child, depth + 1)
    for (const id of references.get(node) || []) check(ids.get(id), depth + 1)
    visiting.delete(node)
  }
  check(doc.documentElement, 0)
  const svg = doc.documentElement
  svg.setAttribute('viewBox', box)
  // Keep native SVG geometry for later canvas draws at different scales.
  svg.setAttribute('width', String(2400 * Math.min(1, aspect)))
  svg.setAttribute('height', String(2400 / Math.max(1, aspect)))
  const bytes = new TextEncoder().encode(new XMLSerializer().serializeToString(doc))
  let binary = ''
  for (let i=0; i<bytes.length; i+=16384) binary += String.fromCharCode(...bytes.subarray(i,i+16384))
  return { aspect, src: 'data:image/svg+xml;base64,' + btoa(binary) }
}

function suggest(image, aspect) {
  const canvas = document.createElement('canvas')
  const w = canvas.width = Math.max(1, Math.round(256 * Math.min(1,aspect)))
  const h = canvas.height = Math.max(1, Math.round(256 / Math.max(1,aspect)))
  const ctx = canvas.getContext('2d', { willReadFrequently: true })
  ctx.drawImage(image, 0, 0, w, h)
  const pixels = ctx.getImageData(0, 0, w, h).data
  let opaque = 0, dark = 0, edge = 0, edgeDark = 0, edgeClear = 0
  for (let y=0,p=0; y<h; y++) for (let x=0; x<w; x++,p+=4) {
    const border = !x || !y || x===w-1 || y===h-1
    const black = pixels[p]*.2126 + pixels[p+1]*.7152 + pixels[p+2]*.0722 < 128
    if (pixels[p+3] < 240) {
      if (border) edgeClear++
      continue
    }
    opaque++
    if (black) dark++
    if (border) { edge++; if (black) edgeDark++ }
  }
  if (edgeClear > edge || !opaque || !dark || dark === opaque) return 'alpha'
  return edgeDark > edge / 2 ? 'light' : 'dark'
}

export async function loadMaskSvg(source,t = zh => zh) {
  const { src, aspect } = cleanSvg(source,t)
  const image = new Image()
  image.src = src
  try { await image.decode() }
  catch { fail(t('SVG 无法解码，请检查路径或另存为纯 SVG。','Could not decode this SVG. Check the paths or save as plain SVG.')) }
  return { image, aspect, channel: suggest(image, aspect) }
}
