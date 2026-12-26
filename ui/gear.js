import { $, api, dialog, esc, icon, json, state } from './app.js'
import { t, locale } from './i18n.js'
import { itemQuery, searchableItem } from './item-search.js'

const stats = ['攻击力','防御力','暴击率等级','攻击速度等级','移动速度等级']
// The catalog stores these labels as keys. Keep the original keys for arithmetic.
const effects = {
  攻击力:'Attack', 防御力:'Defense', 暴击率等级:'Critical Rate Lv.', 攻击速度等级:'Attack Speed Lv.', 移动速度等级:'Movement Speed Lv.',
  马匹经验加成等级:'Mount EXP Lv.', 宠物亲密度加成等级:'Pet Affinity Lv.', 亲密度加成等级:'Affinity Lv.',
  生命恢复等级:'Health Recovery Lv.', 勇气恢复等级:'Spirit Recovery Lv.', 伤害减免等级:'Damage Reduction Lv.',
  防御效率提升等级:'Guard Efficiency Lv.', 攀爬速度提升等级:'Climbing Speed Lv.', 游泳速度提升等级:'Swimming Speed Lv.',
  对机械增伤等级:'Damage vs. Machines Lv.', 对人形敌人增伤等级:'Damage vs. Humanoids Lv.', 对动物增伤等级:'Damage vs. Animals Lv.',
  银币掉落率提升等级:'Silver Drop Rate Lv.', 箭矢免消耗概率提升等级:'Arrow Conservation Lv.', 食物恢复效果提升等级:'Food Recovery Lv.',
  制作材料消耗减免等级:'Crafting Material Savings Lv.', 额外偷窃等级:'Extra Steal Lv.',
  矿石掉落率提升等级:'Ore Drop Rate Lv.', 植物掉落率提升等级:'Plant Drop Rate Lv.',
  动物材料掉落率提升等级:'Animal Material Drop Rate Lv.', 木材掉落率提升等级:'Timber Drop Rate Lv.',
  贡献度经验加成等级:'Contribution EXP Lv.', 技能经验加成等级:'Skill EXP Lv.', 装备掉落率提升等级:'Equipment Drop Rate Lv.',
  命中恢复生命等级:'Health on Hit Lv.', 命中恢复勇气等级:'Spirit on Hit Lv.', 命中恢复耐力等级:'Stamina on Hit Lv.',
  对板甲暴击率提升等级:'Critical Rate vs. Plate Lv.', 对皮甲暴击率提升等级:'Critical Rate vs. Leather Lv.',
  对布甲暴击率提升等级:'Critical Rate vs. Cloth Lv.'
}
const effectName = key => t(key, effects[key] ?? key)
const sign = n => n > 0 ? '+' + n : String(n)

export function gearSummary(i,info,art,name) {
  const add = !i.source, slots = add ? info.sockets : i.sockets
  const lines = add ? [info.maxEnchant > 0 ? t('可强化至 +','Max refinement +') + info.maxEnchant : '',
    slots ? slots + t(' 个插槽', slots === 1 ? ' socket' : ' sockets') : ''] :
    [t('耐久 ','Durability ') + i.endurance, t('锋利度 ','Sharpness ') + i.sharpness, i.locked ? t('已锁定','Locked') : '']
  return `<section class="gear-summary">
    <div>${lines.filter(Boolean).join(t('　',' · '))}</div>
    ${!add && slots ? `<div class="gear-mini">${t('插槽','Sockets')} ${i.unlocked} / ${slots}
      ${Array.from({length:slots},(_,n) => {
        const k = i.gems[n]
        return `<span title="${k ? esc(name(k)) : n < i.unlocked ? t('空插槽','Empty socket') : t('未开启','Locked')}">
          ${k ? art(k,15) : icon(n < i.unlocked ? 'diamond' : 'lock',13)}</span>`
      }).join('')}</div>` : ''}
    <button class="gear-open">${icon('hammer',16)}${add ? t('定制属性并添加','Customize and add') : t('编辑装备属性','Edit equipment')}</button>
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

export async function customize({i,info,art,name,catalog,place,storage,quantity,available}) {
  const add = !i.source, key = i.key
  const maxLevel = Math.max(0, (add ? info.maxEnchant : i.maxEnchant) ?? 0)
  const limit = add ? info.sockets : i.sockets
  const revision = state.doc.revision
  const [table,options] = await Promise.all([
    json('equipment').catch(() => ({})), limit ? api('gemKeys',{key}) : []
  ])
  if (state.doc.revision !== revision || !['bag','loadout'].includes(state.tab) || $('#modal').open) return
  const original = {enchant:i.enchantLevel ?? 0, endurance:i.endurance ?? 65535, sharpness:i.sharpness ?? 0,
    locked:i.locked ?? false, unlocked:i.unlocked ?? 0}
  const gems = Array.from({length:limit},(_,n) => i.gems?.[n] || 0)
  let unlocked = original.unlocked, selected = 0
  const base = preview(table,key,original.enchant,i.gems || [])
  const number = (id,label,value,min,max) => `<input type="number" id="gear-${id}" required aria-label="${label}"
    value="${value}" min="${min}" max="${max}" step="1">`
  const skill = k => {
    const description = catalog[k]?.description?.split(/\r?\n\s*\r?\n/).slice(1).join(' ') || ''
    const prefix = name(k)
    return description.startsWith(prefix) && /[:：]/.test(description.charAt(prefix.length))
      ? description.slice(prefix.length+1).trimStart() : description
  }
  const bonus = k => Object.entries(table[k]?.[0] || {}).map(([label,n]) => `${effectName(label)} ${sign(n)}`).join(' · ')
  const order = options.sort((a,b) => Number(!!bonus(b)) - Number(!!bonus(a)) || name(a).localeCompare(name(b),locale()))
  // The editor supplies the compatible keys. Search only within that set.
  const searchable = order.map(k => searchableItem(k,catalog[k] || {},[name(k),bonus(k),skill(k)]))
  const answer = dialog(add ? t('定制装备','Customize equipment') : t('编辑装备属性','Edit equipment'),`
    <div class="gear-panel ${limit ? 'has-slots' : ''}">
      <div class="gear-fields">
        <div class="gear-heading">
          <div class="bag-art">${art(key,48)}</div>
          <div><small>${esc(place)} / ${esc(info.category)} · #${key}</small>
            <strong>${esc(name(key))} <em></em></strong></div>
        </div>
        <div class="gear-preview" aria-live="polite"></div>
        ${maxLevel ? `<div class="gear-row">
          <label for="gear-enchant">${t('强化等级','Refinement')}</label>${number('enchant',t('强化等级','Refinement level'),original.enchant,0,maxLevel)}
          <button data-preset="enchant" data-value="${maxLevel}">${t('满级','Max')} +${maxLevel}</button></div>
          <input class="gear-range" type="range" min="0" max="${maxLevel}" value="${original.enchant}" aria-label="${t('调整强化等级','Adjust refinement level')}">` : ''}
        <div class="gear-row">
          <label for="gear-endurance">${t('耐久度','Durability')}</label>${number('endurance',t('耐久度','Durability'),original.endurance,0,65535)}
          <button data-preset="endurance" data-value="65535">${t('默认值','Default')}</button>
        </div>
        <div class="gear-row">
          <label for="gear-sharpness">${t('锋利度','Sharpness')}</label>${number('sharpness',t('锋利度','Sharpness'),original.sharpness,0,65535)}
          <button data-preset="sharpness" data-value="100">${t('设为 100','Set to 100')}</button>
        </div>
        <label class="gear-lock"><input id="gear-locked" type="checkbox" ${original.locked ? 'checked' : ''}>${t('锁定物品','Lock item')}</label>
        <small class="gear-tip">${t('耐久度和锋利度为存档原值，范围 0–65535。不同装备的有效范围可能不同。','Durability and sharpness use raw values from 0 to 65,535. Effective ranges vary by item.')}</small>
        ${add ? `<div class="gear-row gear-quantity">
          <label for="gear-quantity">${t('添加数量','Quantity')}</label>${number('quantity',t('定制数量','Quantity'),Number.isInteger(quantity) ? quantity : 1,1,Math.max(0,available))}
          <small>${t(`可用 ${Math.max(0,available)} 格`,`${Math.max(0,available)} free`)}</small></div>
          <small class="gear-tip">${t('每件占一格，共用本次配置。','Each copy takes one slot and uses these settings.')}${storage ? t('仓库按最高容量计算。',' Free slots assume maximum storage capacity.') : ''}</small>` : ''}
      </div>
      ${limit ? `<section class="gear-inlay">
        <div class="gear-tools"><strong>${icon('gem',17)} ${t('阿比斯齿轮','Abyss Gear')}</strong>
          <label>${t('已开插槽','Unlocked')} <select id="gear-unlocked" aria-label="${t('已开插槽','Unlocked sockets')}">${Array.from({length:limit+1},(_,n) =>
            `<option value="${n}">${n} / ${limit}</option>`).join('')}</select></label>
          <button class="gear-all">${t('全开','Unlock all')}</button>
        </div>
        <div class="gear-slots"></div>
        <div class="gear-current"><span></span><button class="gear-remove">${t('卸下','Remove')}</button></div>
        <div class="gear-search">${icon('search',16)}<input type="search" placeholder="${t('搜索齿轮名称、加成或编号','Search by name, bonus or ID')}" aria-label="${t('搜索兼容齿轮','Search compatible Abyss Gear')}"><small></small></div>
        <div class="gear-options"></div>
        <small class="gear-tip">${t('选择插槽，再点击齿轮镶嵌。仅列出兼容项，不消耗背包物品。','Select a socket, then choose compatible Abyss Gear. This does not consume inventory items.')}</small>
      </section>` : ''}
    </div>
    <div class="gear-status" role="status"></div>`,
    [['',t('取消','Cancel')],['apply',add ? t('添加到','Add to ') + place : t('应用属性','Apply changes'),'primary']],'hammer')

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
    status.textContent = invalid ? (invalid.id === 'gear-quantity' && available < 1 ? t('所选物品栏没有可用格位。','No free slots at this location.') :
      t(`${invalid.getAttribute('aria-label')}须为 ${invalid.min}–${invalid.max} 的整数。`,
        `${invalid.getAttribute('aria-label')} must be a whole number from ${invalid.min} to ${invalid.max}.`)) :
      t('本次调整将合并为一条操作记录，可整体撤销。','You can undo all these changes in one step.')
    if (invalid) return
    if (range) range.value = level()
    el('.gear-heading em').textContent = level() ? '+' + level() : ''
    const current = preview(table,key,level(),gems.slice(0,unlocked))
    const rows = stats.filter(s => base[s] || current[s]).map(s => {
      const was = base[s] || 0, now = current[s] || 0
      return `<div><span>${effectName(s)}</span><b>${now}</b>
        <small class="${now < was ? 'loss' : ''}">${now !== was ? sign(now-was) : ''}</small></div>`
    })
    el('.gear-preview').innerHTML = rows.length ?
      rows.join('') + `<small>${t('仅预览装备与齿轮的固定加成，不含被动效果。','Fixed bonuses only. Passive effects are excluded.')}</small>` :
      `<small>${t('此装备暂无可预览的固定数值。','No fixed stats to preview for this item.')}</small>`
  }
  function drawSlots() {
    unlockedField.value = unlocked
    el('.gear-all').disabled = unlocked === limit
    const occupied = gems.findLastIndex(Boolean)
    for (const option of unlockedField.options) {
      option.disabled = Number(option.value) <= occupied
      option.title = option.disabled ? t('请先卸下对应齿轮','Remove the gear in those sockets first') : ''
    }
    el('.gear-slots').innerHTML = gems.map((k,n) => {
      const title = k ? name(k) : n < unlocked ? t('空插槽','Empty socket') : t('点击开启','Click to unlock')
      return `<button data-socket="${n}" aria-pressed="${n===selected}" title="${esc(title)}" aria-label="${t('插槽','Socket')} ${n+1} · ${esc(title)}">
        <span class="bag-art">${k ? art(k,25) : icon(n < unlocked ? 'plus' : 'lock',19)}</span>
        <small>${esc(k ? name(k) : n < unlocked ? t('插槽 ','Socket ')+(n+1) : t('开启 ','Unlock ')+(n+1))}</small></button>`
    }).join('')
    const k = gems[selected]
    el('.gear-current span').textContent = k ? [name(k),bonus(k) || skill(k)].filter(Boolean).join(' · ') :
      unlocked ? t(`插槽 ${selected+1} · 选择下方齿轮镶嵌`,`Socket ${selected+1} · Choose gear below`) :
        t('选择齿轮将自动开启第一个插槽','Choosing gear unlocks the first socket')
    el('.gear-current span').title = k ? bonus(k) || skill(k) || name(k) : ''
    el('.gear-remove').disabled = !k
    for (const b of el('.gear-options').querySelectorAll('button')) b.setAttribute('aria-pressed',String(+b.dataset.gem === k))
    refresh()
  }
  function drawOptions() {
    const matches = itemQuery(el('.gear-search input').value)
    const result = searchable.filter(row => matches(row,row)).map(row => row.key)
    el('.gear-search small').textContent = result.length + t(' 种',result.length === 1 ? ' match' : ' matches')
    el('.gear-options').innerHTML = result.map(k => {
      const effect = bonus(k) || skill(k)
      return `<button data-gem="${k}" title="${esc(name(k)+' · #'+k+(effect ? '\n'+effect : ''))}" aria-pressed="${gems[selected] === k}">
        <span class="bag-art">${art(k,22)}</span>
        <span>${esc(name(k))}<small>${esc(effect || '#'+k)}</small></span>${icon('check',15)}</button>`
    }).join('') || `<div class="gear-empty">${t('没有匹配的兼容齿轮','No matching Abyss Gear')}</div>`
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
