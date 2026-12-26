function materials(recipe,copies,inventory,config) {
  if (!Number.isInteger(copies) || copies < 1 || copies > 100) throw new RangeError('Invalid batch count')
  const inputs = recipe.inputs.map(({quantity,choices}) => {
    const required = quantity * copies
    if (!Number.isSafeInteger(quantity) || quantity < 1 || !Number.isSafeInteger(required) ||
        !choices.length || choices.some(key => !Number.isSafeInteger(key) || key < 1))
      throw new RangeError('Invalid recipe input')
    return {required,choices}
  })
  const story = new Set(config.storyItems)
  const safe = key => config.itemAccess?.[key] === 'normal' && !story.has(key) && !config.rewards?.[key]
  // Inventory quantities arrive as decimal strings and can exceed JS integer precision.
  const stock = new Map()
  for (const {source,bag,key,quantity} of inventory) {
    if (source === 'Inventory' && bag === 2) stock.set(key,(stock.get(key) ?? 0n) + BigInt(quantity))
  }
  return {inputs,stock,safe}
}

export function planMaterials(recipe,choices,copies,inventory,config) {
  const {inputs,stock,safe} = materials(recipe,copies,inventory,config)
  if (!Array.isArray(choices) || choices.length !== inputs.length) throw new RangeError('Invalid material count')
  const totals = new Map()
  inputs.forEach((input,i) => {
    const key = choices[i]
    if (!input.choices.includes(key)) throw new RangeError('Invalid material choice')
    totals.set(key,(totals.get(key) ?? 0) + input.required)
  })
  const rows = Array.from(totals,([key,required]) => {
    const count = stock.get(key) ?? 0n
    const held = count <= Number.MAX_SAFE_INTEGER ? Number(count) : count
    const missing = count >= required ? 0 : required - Number(count)
    return {key,required,held,missing,blocked:missing > 0 && !safe(key)}
  })
  return {rows,missing:rows.reduce((sum,row) => sum + row.missing,0),blocked:rows.some(row => row.blocked)}
}

export function defaultMaterials(recipe,copies,inventory,config) {
  const {inputs,stock,safe} = materials(recipe,copies,inventory,config)
  const selected = []
  // Reserve fixed ingredients first so optional groups cannot count the same stock twice.
  const order = inputs.map((_,i) => i).sort((a,b) => inputs[a].choices.length - inputs[b].choices.length)
  for (const i of order) {
    const {choices,required} = inputs[i]
    let bestRank = -1, bestHeld = 0n
    for (const key of choices) {
      const held = stock.get(key) ?? 0n
      // Prefer an already complete ingredient, then a safe addition, then more stock.
      const rank = (held >= required ? 2 : 0) + Number(safe(key))
      if (rank > bestRank || (rank === bestRank && held > bestHeld)) {
        selected[i] = key
        bestRank = rank
        bestHeld = held
      }
    }
    stock.set(selected[i],bestHeld > required ? bestHeld - BigInt(required) : 0n)
  }
  return selected
}
