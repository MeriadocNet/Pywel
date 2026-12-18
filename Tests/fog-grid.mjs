import assert from 'node:assert/strict'
import { test } from 'node:test'
import { blank, combine, composite, encodeDelta, originalGrid, stroke, setMapExtent, WEST, NORTH, WORLD } from '../ui/fog-grid.js'

const size = 1200 * 1200
function bitmap(...indices) {
  const bits = new Uint8Array(size / 8)
  for (const i of indices) bits[i >> 3] |= 1 << (i & 7)
  return bits
}

// Report one differing cell instead of printing two 180,000-byte arrays on failure.
function sameBits(actual, expected) {
  assert.equal(actual.length, expected.length)
  const i = actual.findIndex((byte, index) => byte !== expected[index])
  if (i < 0) return
  const bit = Math.log2((actual[i] ^ expected[i]) & -(actual[i] ^ expected[i]))
  const at = i * 8 + bit
  assert.fail(`cell (${at % 1200}, ${Math.floor(at / 1200)}) differs, byte ${actual[i]} expected ${expected[i]}`)
}

test('extract the four corners and unaligned bytes from Fog.Overlay, ignoring its halo', () => {
  const overlay = Buffer.alloc(1224 * 1224 / 8)
  for (const [col, row] of [
    [1003, 1212], [2202, 1212], [1003, 2411], [2202, 2411],
    [1007, 1213], [1008, 1213], [1010, 1213], [1011, 1213],
    [1002, 1212], [2203, 1212], [1003, 1211], [2202, 2412]
  ]) {
    const pos = (row - 1200) * 1224 + col - 992
    overlay[pos >> 3] |= 1 << (pos & 7)
  }
  sameBits(originalGrid(overlay.toString('base64')),
    bitmap(0, 1199, size - 1200, size - 1, 1204, 1205, 1207, 1208))
  assert.throws(() => originalGrid(overlay.subarray(1).toString('base64')))
})

// Independent reference in world X/Z. Enumerate all in-bounds save-grid centres
// without the UI's local offsets, bounding box or per-stroke coverage cache.
function worldCoverage(path, radius) {
  const expected = bitmap()
  for (let i = 0; i < path.length; i++) {
    const [x0, z0] = path[Math.max(0, i - 1)]
    const [x1, z1] = path[i]
    const dx = x1 - x0, dz = z1 - z0, length = Math.hypot(dx, dz)
    const cos = length ? dx / length : 1, sin = length ? dz / length : 0
    let index = 0
    for (let row = 1212; row <= 2411; row++) {
      const z = 16416 - 10 * row - 5
      for (let col = 1003; col <= 2202; col++, index++) {
        const x = -23584 + 10 * col + 5
        const along = (x - x0) * cos + (z - z0) * sin
        const normal = (z - z0) * cos - (x - x0) * sin
        const beyond = Math.max(0, -along, along - length)
        if (normal ** 2 + beyond ** 2 <= radius ** 2 + 1e-7) expected[index >> 3] |= 1 << (index & 7)
      }
    }
  }
  return expected
}

function sweep(path, radius, points = null, mode = 'invert', bits = blank()) {
  const local = ([x, z]) => ({ x: x + 13550, y: 4300 - z })
  const travel = new Set(), unknown = new Set()
  const extend = stroke(bits, mode, radius, local(path[0]), points, travel, unknown)
  for (const point of path.slice(1)) extend(local(point))
  return { bits, travel, unknown }
}

test('a click clips at the map edges and add/remove fog have opposite visibility semantics', () => {
  const path = [[-13550, 4300]]
  const covered = worldCoverage(path, 50)
  sameBits(sweep(path, 50, null, 'remove').bits, covered)
  sameBits(sweep(path, 50, null, 'add', blank().fill(255)).bits, covered.map(byte => ~byte))
})

test('long sparse sweeps, retracing and self-crossing invert each covered cell once', () => {
  const a = [-13499, 4241], b = [-1659, -7669]
  const path = [a, b, a, [-13519, -7509], [-1709, 4201]]
  const expected = worldCoverage(path, 75)
  sameBits(sweep(path, 75).bits, expected)
  sameBits(sweep([...path].reverse(), 75).bits, expected)
})

test('exact radius boundary cells survive a diagonal sweep in both directions', () => {
  // At local (911, 1139), the nearest point is (871, 1169), exactly 50 m away.
  const path = [[-13549, 4291], [-10549, 291]]
  const expected = worldCoverage(path, 50)
  sameBits(sweep(path, 50).bits, expected)
  sameBits(sweep([...path].reverse(), 50).bits, expected)
})

test('travel is optional and follows the entire segment including end caps and unknown points', () => {
  const a = [-13450, 3800], b = [-1650, 3800]
  const points = [
    { x: 5000, y: 500, key: 11 }, { x: 7500, y: 500, key: 11 },
    { x: 6000, y: 540, key: 12 }, { x: 11940, y: 500, key: 13 },
    { x: 4200, y: 541, key: 14 }, { x: 11941, y: 500, key: 15 },
    { x: 6500, y: 500, key: 16, done: true },
    { x: 60, y: 500, id: 'unmapped' }, { x: 240, y: 500, id: 'done', done: true }
  ]
  const enabled = sweep([a, b, a], 40, points, 'remove')
  assert.deepEqual(enabled.travel, new Set([11, 12, 13]))
  assert.deepEqual(enabled.unknown, new Set(['unmapped']))
  const disabled = sweep([a, b, a], 40, null, 'remove')
  assert.equal(disabled.travel.size + disabled.unknown.size, 0)
  sameBits(disabled.bits, enabled.bits)
})

test('layer union, subtraction, intersection and XOR preserve the input layer', () => {
  const layer = bitmap(1, 2, 6, 8, 29)
  for (const [mode, result] of [
    ['union', [0, 1, 2, 6, 7, 8, 29, size - 1]],
    ['subtract', [0, 7, size - 1]], ['intersect', [1, 6, 8]],
    ['xor', [0, 2, 7, 29, size - 1]]
  ]) {
    const dest = bitmap(0, 1, 6, 7, 8, size - 1)
    combine(dest, layer, mode)
    sameBits(dest, bitmap(...result))
    sameBits(layer, bitmap(1, 2, 6, 8, 29))
  }
})

test('invert an overlapping union once, count net fog changes against the original', () => {
  const original = bitmap(0, 1, 4, 7, 9), painted = bitmap(0, 1, 2, 7, 11)
  const union = bitmap(0, 1, 6)
  combine(union, bitmap(1, 2, 6, 8), 'union')
  for (const [operation, mask, visible, counts] of [
    ['invert', union, [6, 7, 8, 11], [4, 3, 5]],
    ['add', union, [7, 11], [4, 1, 5]],
    ['remove', union, [0, 1, 2, 6, 7, 8, 11], [2, 4, 5]],
    ['invert', null, [0, 1, 2, 7, 11], [2, 2, 0]]
  ]) {
    const { result, added, removed, footprint } = composite(original, painted, mask, operation)
    sameBits(result, bitmap(...visible))
    assert.deepEqual([added, removed, footprint], counts)
  }
  sameBits(original, bitmap(0, 1, 4, 7, 9))
  sameBits(painted, bitmap(0, 1, 2, 7, 11))
})

test('encoded delta matches the save writer across row, chunk and map boundaries', () => {
  const before = bitmap(0, 1199, 96000, size - 1)
  const after = bitmap(7, 8, 1199, 1200, 95999, 96000, 192007)
  const delta = Buffer.from(encodeDelta(before, after), 'base64')
  sameBits(delta, bitmap(0, 7, 8, 1200, 95999, 192007, size - 1))
  sameBits(Buffer.from(encodeDelta(before, before), 'base64'), bitmap())
})

test('DLC crop aligns with the main grid and preserves the last partial encoding chunk', () => {
  setMapExtent(true)
  try {
    assert.deepEqual([WEST, NORTH, WORLD], [-14830, 4940, 21600])
    const overlay = Buffer.alloc(2184 * 273)
    const first = 12 * 2184 + 11, last = first + 2159 * 2184 + 2159
    for (const bit of [first - 1, first, last, last + 1]) overlay[bit >> 3] |= 1 << (bit & 7)
    const cells = originalGrid(overlay.toString('base64'))
    assert.equal(cells.length, 583200)
    assert.equal(cells[0], 1)
    assert.equal(cells.at(-1), 128)
    assert.equal(cells.filter(Boolean).length, 2)
    const painted = blank()
    stroke(painted, 'remove', 2, {x: 21591, y: 21599})
    assert.equal(painted.at(-1), 128)
    const delta = Buffer.from(encodeDelta(painted, cells), 'base64')
    assert.equal(delta.length, 583200)
    assert.equal(delta[0], 1)
    assert.equal(delta.at(-1), 0)
  } finally { setMapExtent(false) }
  assert.equal(blank().length, 180000)
})
