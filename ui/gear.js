import { $, api, dialog, esc, icon, json, state } from './app.js'

const stats = ['攻击力','防御力','暴击率等级','攻击速度等级','移动速度等级']
const sign = n => n > 0 ? '+' + n : String(n)

export function gearSummary(i,info,art,name) {
  const add = !i.source, slots = add ? info.sockets : i.sockets
  const lines = add ? [info.maxEnchant > 0 ? '可强化至 +' + info.maxEnchant : '', slots ? slots + ' 个插槽' : ''] :
    ['耐久 ' + i.endurance, '锋利度 ' + i.sharpness, i.locked ? '已锁定' : '']
  return `<section class="gear-summary">
    <div>${lines.filter(Boolean).join('　')}</div>
    ${!add && slots ? `<div class="gear-mini">插槽 ${i.unlocked} / ${slots}
      ${Array.from({length:slots},(_,n) => {
        const k = i.gems[n]
        return `<span title="${k ? esc(name(k)) : n < i.unlocked ? '空插槽' : '未开启'}">
          ${k ? art(k,15) : icon(n < i.unlocked ? 'diamond' : 'lock',13)}</span>`
      }).join('')}</div>` : ''}
    <button class="gear-open">${icon('hammer',16)}${add ? '定制属性并添加' : '编辑装备属性'}</button>
  </section>`
}

// These values belong to the equipment table. Only the level and the gear IDs go back into the save.
function preview(table,key,level,gems) {
  const base = table[key]?.[level] ?? {}
  const totals = {...base}
  for (const gem of gems) {
    const bonus = table[gem]?.[0]
    for (const label of stats) if (bonus?.[label]) totals[label] = (totals[label] || 0) + bonus[label]
  }
  return totals
}

export async function customize({i,info,art,name,catalog,place,quantity,available}) {
  const add = !i.source, key = i.key
  const maxLevel = Math.max(0, (add ? info.maxEnchant : i.maxEnchant) ?? 0)
  const limit = add ? info.sockets : i.sockets
  const revision = state.doc.revision
  const [table,options] = await Promise.all([
    json('equipment').catch(() => ({})), limit ? api('gemKeys',{key}) : []
  ])
  if (state.doc.revision !== revision || state.tab !== 'bag' || $('#modal').open) return
  const original = {enchant:i.enchantLevel ?? 0, endurance:i.endurance ?? 65535, sharpness:i.sharpness ?? 0,
    locked:i.locked ?? false, unlocked:i.unlocked ?? 0}
  const gems = Array.from({length:limit},(_,n) => i.gems?.[n] || 0)
  let unlocked = original.unlocked, selected = 0
  const base = preview(table,key,original.enchant,i.gems || [])
  const number = (id,label,value,min,max) => `<input type="number" id="gear-${id}" required aria-label="${label}"
    value="${value}" min="${min}" max="${max}" step="1">`
  const skill = k => {
    const description = catalog[k]?.description?.split(/\r?\n\s*\r?\n/).slice(1).join(' ') || ''
    return description.startsWith(name(k)+'：') ? description.slice(name(k).length+1) : description
  }
  const bonus = k => Object.entries(table[k]?.[0] || {}).map(([label,n]) => `${label} ${sign(n)}`).join(' · ')
  const order = options.sort((a,b) => Number(!!bonus(b)) - Number(!!bonus(a)) || name(a).localeCompare(name(b),'zh'))
  const answer = dialog(add ? '定制装备' : '编辑装备属性',`
    <div class="gear-panel ${limit ? 'has-slots' : ''}">
      <div class="gear-fields">
        <div class="gear-heading">
          <div class="bag-art">${art(key,48)}</div>
          <div><small>${esc(place)}　/　${esc(info.category)}　·　#${key}</small>
            <strong>${esc(name(key))} <em></em></strong></div>
        </div>
        <div class="gear-preview" aria-live="polite"></div>
        ${maxLevel ? `<div class="gear-row">
          <label for="gear-enchant">强化等级</label>${number('enchant','强化等级',original.enchant,0,maxLevel)}
          <button data-preset="enchant" data-value="${maxLevel}">满级 +${maxLevel}</button></div>
          <input class="gear-range" type="range" min="0" max="${maxLevel}" value="${original.enchant}" aria-label="调整强化等级">` : ''}
        <div class="gear-row">
          <label for="gear-endurance">耐久度</label>${number('endurance','耐久度',original.endurance,0,65535)}
          <button data-preset="endurance" data-value="65535">默认值</button>
        </div>
        <div class="gear-row">
          <label for="gear-sharpness">锋利度</label>${number('sharpness','锋利度',original.sharpness,0,65535)}
          <button data-preset="sharpness" data-value="100">设为 100</button>
        </div>
        <label class="gear-lock"><input id="gear-locked" type="checkbox" ${original.locked ? 'checked' : ''}>锁定物品</label>
        <small class="gear-tip">耐久度和锋利度为存档原值，范围 0–65535。不同装备的有效范围可能不同。</small>
        ${add ? `<div class="gear-row gear-quantity">
          <label for="gear-quantity">添加数量</label>${number('quantity','定制数量',Number.isInteger(quantity) ? quantity : 1,1,Math.max(0,available))}
          <small>可用 ${Math.max(0,available)} 格</small></div>
          <small class="gear-tip">每件占一格，共用本次配置。${place === '个人仓库' ? '仓库按最高容量计算。' : ''}</small>` : ''}
      </div>
      ${limit ? `<section class="gear-inlay">
        <div class="gear-tools"><strong>${icon('gem',17)} 阿比斯齿轮</strong>
          <label>已开插槽 <select id="gear-unlocked" aria-label="已开插槽">${Array.from({length:limit+1},(_,n) =>
            `<option value="${n}">${n} / ${limit}</option>`).join('')}</select></label>
          <button class="gear-all">全开</button>
        </div>
        <div class="gear-slots"></div>
        <div class="gear-current"><span></span><button class="gear-remove">卸下</button></div>
        <div class="gear-search">${icon('search',16)}<input type="search" placeholder="搜索齿轮名称、加成或编号" aria-label="搜索兼容齿轮"><small></small></div>
        <div class="gear-options"></div>
        <small class="gear-tip">选择插槽，再点击齿轮镶嵌。仅列出兼容项，不消耗背包物品。</small>
      </section>` : ''}
    </div>
    <div class="gear-status" role="status"></div>`,
    [['','取消'],['apply',add ? '添加到' + place : '应用属性','primary']],'hammer')

  const el = s => $(s,$('#modal'))
  const apply = el('[data-close=apply]'), unlockedField = el('#gear-unlocked'), range = el('.gear-range')
  const field = key => el('#gear-'+key)
  const level = () => field('enchant')?.valueAsNumber ?? 0
  const values = () => {
    const changes = {}
    for (const k of ['enchant','endurance','sharpness']) {
      const input = field(k)
      if (input && input.valueAsNumber !== original[k]) changes[k] = input.valueAsNumber
    }
    if (field('locked').checked !== original.locked) changes.locked = !original.locked
    if (unlocked !== original.unlocked) changes.unlocked = unlocked
    if (gems.some((k,n) => k !== (i.gems?.[n] || 0))) changes.gems = gems.slice(0,unlocked)
    return changes
  }
  function refresh() {
    const invalid = el('input[type=number]:invalid')
    const changed = Object.keys(values()).length > 0
    apply.disabled = !!invalid || (!add && !changed)
    const status = el('.gear-status')
    status.classList.toggle('error',!!invalid)
    status.textContent = invalid ? (invalid.id === 'gear-quantity' && available < 1 ? '所选物品栏没有可用格位。' :
      `${invalid.getAttribute('aria-label')}须为 ${invalid.min}–${invalid.max} 的整数。`) :
      '本次调整将合并为一条操作记录，可整体撤销。'
    if (invalid) return
    if (range) range.value = level()
    el('.gear-heading em').textContent = level() ? '+' + level() : ''
    const current = preview(table,key,level(),gems.slice(0,unlocked))
    const rows = stats.filter(s => base[s] || current[s]).map(s => {
      const was = base[s] || 0, now = current[s] || 0
      return `<div><span>${s}</span><b>${now}</b>
        <small class="${now < was ? 'loss' : ''}">${now !== was ? sign(now-was) : ''}</small></div>`
    })
    el('.gear-preview').innerHTML = rows.length ?
      rows.join('') + '<small>仅预览装备与齿轮的固定加成，不含被动效果。</small>' :
      '<small>此装备暂无可预览的固定数值。</small>'
  }
  function drawSlots() {
    unlockedField.value = unlocked
    el('.gear-all').disabled = unlocked === limit
    const occupied = gems.findLastIndex(Boolean)
    for (const option of unlockedField.options) {
      option.disabled = Number(option.value) <= occupied
      option.title = option.disabled ? '请先卸下对应齿轮' : ''
    }
    el('.gear-slots').innerHTML = gems.map((k,n) => {
      const title = k ? name(k) : n < unlocked ? '空插槽' : '点击开启'
      return `<button data-socket="${n}" aria-pressed="${n===selected}" title="${esc(title)}" aria-label="插槽 ${n+1} · ${esc(title)}">
        <span class="bag-art">${k ? art(k,25) : icon(n < unlocked ? 'plus' : 'lock',19)}</span>
        <small>${esc(k ? name(k) : n < unlocked ? '插槽 '+(n+1) : '开启 '+(n+1))}</small></button>`
    }).join('')
    const k = gems[selected]
    el('.gear-current span').textContent = k ? [name(k),bonus(k) || skill(k)].filter(Boolean).join(' · ') :
      unlocked ? `插槽 ${selected+1} · 选择下方齿轮镶嵌` : '选择齿轮将自动开启第一个插槽'
    el('.gear-current span').title = k ? bonus(k) || skill(k) || name(k) : ''
    el('.gear-remove').disabled = !k
    for (const b of el('.gear-options').querySelectorAll('button')) b.setAttribute('aria-pressed',String(+b.dataset.gem === k))
    refresh()
  }
  function drawOptions() {
    const query = el('.gear-search input').value.trim().toLowerCase()
    const result = order.filter(k => [k,name(k),catalog[k]?.en,bonus(k),skill(k)].join(' ').toLowerCase().includes(query))
    el('.gear-search small').textContent = result.length + ' 种'
    el('.gear-options').innerHTML = result.map(k => {
      const effect = bonus(k) || skill(k)
      return `<button data-gem="${k}" title="${esc(name(k)+' · #'+k+(effect ? '\n'+effect : ''))}" aria-pressed="${gems[selected] === k}">
        <span class="bag-art">${art(k,22)}</span>
        <span>${esc(name(k))}<small>${esc(effect || '#'+k)}</small></span>${icon('check',15)}</button>`
    }).join('') || '<div class="gear-empty">没有匹配的兼容齿轮</div>'
    el('.gear-options').scrollTop = 0
  }
  el('.gear-fields').oninput = event => {
    if (event.target === range) field('enchant').value = range.value
    refresh()
  }
  for (const b of el('.gear-fields').querySelectorAll('[data-preset]')) b.onclick = () => {
    field(b.dataset.preset).value = b.dataset.value
    refresh()
  }
  if (limit) {
    el('.gear-all').onclick = () => { unlocked = limit; drawSlots() }
    unlockedField.onchange = () => {
      unlocked = Number(unlockedField.value)
      selected = Math.max(0,Math.min(unlocked-1,selected))
      drawSlots()
    }
    el('.gear-slots').onclick = event => {
      const slot = event.target.closest('[data-socket]')
      if (!slot) return
      selected = Number(slot.dataset.socket)
      unlocked = Math.max(selected+1,unlocked)
      drawSlots()
    }
    el('.gear-remove').onclick = () => { gems[selected] = 0; drawSlots() }
    el('.gear-options').onclick = event => {
      const button = event.target.closest('[data-gem]')
      if (!button) return
      unlocked = Math.max(selected+1,unlocked)
      gems[selected] = Number(button.dataset.gem)
      drawSlots()
    }
    el('.gear-search input').oninput = drawOptions
    drawOptions()
    drawSlots()
  } else refresh()
  if (await answer !== 'apply' || apply.disabled || revision !== state.doc.revision) return
  return {value:field('quantity')?.valueAsNumber ?? 1,attributes:values()}
}
