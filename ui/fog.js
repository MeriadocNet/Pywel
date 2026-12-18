import { SIDE } from './fog-grid.js'
// Fog.Overlay returns the current map and a halo for the blur.
// Each bit is a 10-unit square. A set bit means the area is already visible.
export function fogImage(base64, cover=false) {
  if (!base64) return null
  const side = SIDE + 24
  const bytes = atob(base64)
  if (bytes.length !== side * side / 8) return null
  function canvas(size) {
    const el = document.createElement('canvas')
    el.width = el.height = size
    return el
  }
  const source = canvas(side)
  const ctx = source.getContext('2d')
  const image = ctx.createImageData(side, side)
  // Low-frequency, deterministic shading keeps the texture stable during zoom.
  const wave = Float32Array.from({ length: side * 2 }, (_, i) =>
    Math.sin(i * 0.041) * 3 + Math.sin(i * 0.106) * 1.7)
  let p = 0
  for (let y = 0; y < side; y++) {
    for (let x = 0; x < side; x += 8) {
      const mask = bytes.charCodeAt(p >> 5)
      if (mask === 255) {
        p += 32
        continue
      }
      for (let bit = 0; bit < 8; bit++, p += 4) {
        if (mask & (1 << bit)) continue
        const grain = wave[x + bit + y] + wave[x + bit + ((side - y) >> 1)] + wave[y]
        image.data[p] = cover?118:17 + grain
        image.data[p + 1] = cover?118:26 + grain
        image.data[p + 2] = cover?118:38 + grain
        image.data[p + 3] = cover?255:183 + grain
      }
    }
  }
  ctx.putImageData(image, 0, 0)
  if(cover)return source
  const result = canvas(SIDE)
  const out = result.getContext('2d')
  out.filter = 'blur(1.8px)'
  // Both crops share this fractional offset within the halo.
  out.drawImage(source, -11.4, -11.6)
  return result
}
