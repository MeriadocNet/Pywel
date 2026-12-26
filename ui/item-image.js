import { $, esc, icon, dialog } from './app.js'
import { t } from './i18n.js'

// Only load full-sized images on demand. Older catalogs have thumbnails only.
export function itemImageUrl(path) {
  return typeof path==='string' && /^catalog\/(?:icons|item-images)\/[0-9]+\.webp$/.test(path)
    ? 'https://catalog.pywel.local/' + path.slice(8) : ''
}

export async function previewItem(key,name,category,info) {
  const sources = [...new Set([info?.image,info?.icon].map(itemImageUrl).filter(Boolean))]
  const action = (id,glyph,label) =>
    `<button data-zoom="${id}" aria-label="${label}" title="${label}">${icon(glyph,18)}</button>`
  const answer = dialog(name,`<section class="item-viewer">
    <div class="item-caption"><span>#${key} · ${esc(category)}</span><output></output></div>
    <div class="item-canvas"><img alt="${esc(name)}" hidden draggable="false">
      <div role="status">${t('加载中…','Loading…')}</div>
    </div>
    <div class="item-zoom" hidden>
      ${action('out','zoom-out',t('缩小','Zoom out'))}
      <button data-zoom="fit" title="${t('恢复初始大小','Reset view')}">100%</button>
      ${action('in','zoom-in',t('放大','Zoom in'))}
      <small>${t('滚轮缩放 · 拖动查看 · 双击复位','Scroll to zoom · Drag to pan · Double-click to reset')}</small>
    </div></section>`,[['ok',t('关闭','Close')]],'zoom-in')
  const box = $('#modal .item-viewer'), canvas = $('.item-canvas',box)
  const img = $('img',canvas), status = $('[role=status]',canvas), toolbar = $('.item-zoom',box)
  const plus = $('[data-zoom=in]',box), minus = $('[data-zoom=out]',box), fit = $('[data-zoom=fit]',box)
  let scale = 1, x = 0, y = 0, drag
  const bound = (v,d) => Math.min(d,Math.max(-d,v))
  function paint() {
    x = bound(x, Math.max(0, (img.clientWidth * scale - canvas.clientWidth) / 2))
    y = bound(y, Math.max(0, (img.clientHeight * scale - canvas.clientHeight) / 2))
    img.style.transform = `translate(${x}px,${y}px) scale(${scale})`
    canvas.classList.toggle('can-pan',scale > 1)
    fit.textContent = Math.round(scale * 100) + '%'
    minus.disabled = scale <= 1
    plus.disabled = scale >= 5
  }
  function zoom(factor,px=0,py=0) {
    const next = Math.min(5,Math.max(1,scale * factor))
    x = px + (x-px) * next / scale
    y = py + (y-py) * next / scale
    scale = next
    paint()
  }
  canvas.onwheel = e => {
    e.preventDefault()
    if (img.hidden || !e.deltaY) return
    const r = canvas.getBoundingClientRect()
    zoom(e.deltaY < 0 ? 1.25 : 0.8,e.clientX-r.left-r.width/2,e.clientY-r.top-r.height/2)
  }
  canvas.onpointerdown = e => {
    if (e.button !== 0 || scale <= 1) return
    canvas.setPointerCapture(e.pointerId)
    drag = {id:e.pointerId,x:e.clientX-x,y:e.clientY-y}
  }
  canvas.onpointermove = e => {
    if (drag && e.pointerId === drag.id) {
      x = e.clientX-drag.x
      y = e.clientY-drag.y
      paint()
    }
  }
  canvas.onlostpointercapture = () => { drag = null }
  plus.onclick = () => zoom(1.25)
  minus.onclick = () => zoom(0.8)
  fit.onclick = canvas.ondblclick = () => { x = y = 0; scale = 1; paint() }
  img.onload = () => {
    $('output',box).textContent = img.naturalWidth + ' × ' + img.naturalHeight
    status.hidden = true
    img.hidden = toolbar.hidden = false
    paint()
  }
  const loadNext = () => {
    if (sources.length) img.src = sources.shift()
    else status.textContent = t('此物品暂无可用图片。','No image available for this item.')
  }
  img.onerror = loadNext
  loadNext()
  await answer
  img.onload = img.onerror = null
}
