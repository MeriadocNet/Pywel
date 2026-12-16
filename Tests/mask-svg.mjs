// Optional standalone browser test. Requires Microsoft Edge and playwright-core
// in the test environment. The editor itself has no JS package dependencies.
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'

const { chromium } = createRequire(import.meta.url)('playwright-core')
const moduleText = readFileSync(new URL('../ui/mask-svg.js', import.meta.url), 'utf8')
const browser = await chromium.launch({ channel: 'msedge', headless: true })
try {
  const context = await browser.newContext({ serviceWorkers: 'block', offline: true })
  const requests = []
  const page = await context.newPage()
  await page.route('**/*', route => {
    const url = route.request().url()
    if (url === 'https://mask.test/') return route.fulfill({
      contentType: 'text/html',
      headers: { 'Content-Security-Policy': "default-src 'none'; script-src 'self'; img-src data:; style-src 'unsafe-inline'" },
      body: '<!doctype html><title>SVG test</title>'
    })
    if (url === 'https://mask.test/mask-svg.js') return route.fulfill({ contentType: 'text/javascript', body: moduleText })
    requests.push(url)
    return route.abort()
  })
  await page.goto('https://mask.test/')
  const svg = (shapes, attrs = 'viewBox="0 0 100 100"') =>
    `<svg xmlns="http://www.w3.org/2000/svg" ${attrs}>${shapes}</svg>`
  const marks = [
    [svg('<metadata>帕卫尔</metadata><g transform="translate(10 10)"><path style="fill-rule:evenodd" d="M0 0H80V80H0ZM20 20H60V60H20Z"/></g>'), 'alpha', 1, ['clear','black','clear']],
    [svg('<style>.bg{fill:white}</style><rect class="bg" width="200" height="100"/><circle cx="100" cy="50" r="40"/>','width="200" height="100"'), 'dark', 2, ['white','white','black']],
    [svg('<rect width="100" height="100"/><line style="stroke:#fff;stroke-width:6" x1="0" y1="50" x2="100" y2="50"/>'), 'light', 1, ['black','black','white']],
    [svg('<defs><rect id="box" width="50" height="50" fill="white"/></defs><use x="30" y="30" href="#box"/>'), 'alpha', 1, ['clear','clear','white']],
    [svg('<style>.round{clip-path:url(#circle)}</style><defs><clipPath id="circle"><circle cx="50" cy="50" r="20"/></clipPath></defs><rect class="round" width="100" height="100"/>'), 'alpha', 1, ['clear','clear','black']],
    [svg('<rect width="48" height="96" fill="white"/>','style="width:25.4mm;height:2in"'), 'alpha', .5, ['white','white','clear']]
  ]
  for (const [source, channel, aspect, colors] of marks) {
    const result = await page.evaluate(async source => {
      const { loadMaskSvg } = await import('./mask-svg.js')
      const { image, channel, aspect } = await loadMaskSvg(source)
      const canvas = document.createElement('canvas')
      canvas.width = canvas.height = 100
      const ctx = canvas.getContext('2d', { willReadFrequently: true })
      ctx.scale(100,100)
      ctx.drawImage(image, 0, 0, 1, 1)
      const colors = [5,25,50].map(p => {
        const [r,,,a] = ctx.getImageData(p,p,1,1).data
        return a === 0 ? 'clear' : r === 255 ? 'white' : 'black'
      })
      return { channel, aspect, colors }
    }, source)
    assert.deepEqual(result, { channel, aspect, colors })
  }
  for (const source of ['', '<svg>', '<!DOCTYPE svg [<!ENTITY a "abc">]>' + svg('<path/>'),
    svg('<script/>'), svg('<image href="https://external.invalid/picture"/>'), svg('<foreignObject/>'),
    svg('<rect onload="1"/>'), svg('<style>@import "external";</style>'), svg('<use href="external.svg#p"/>'),
    svg('<rect style="fill:url(https://external.invalid/paint)"/>'), svg('<rect/><g id="a"><use href="#a"/></g>')]) {
    const message = await page.evaluate(async source => {
      const { loadMaskSvg } = await import('./mask-svg.js')
      try { await loadMaskSvg(source); return '' } catch (e) { return e.message }
    }, source)
    assert.match(message, /[\u4e00-\u9fff]/)
  }
  assert.deepEqual(requests, [])
  console.log('SVG import tests passed')
} finally { await browser.close() }
