import { $, esc, icon, api, json, change, dialog, confirmBox, raw, state, toast, openTab } from './app.js'
import { recover } from './recovery.js'
import { wardrobe } from './npc-outfits.js'
import { riskReason, confirmRisk } from './item-risk.js'
import { watchItemPages } from './bag-paging.js'
import { itemImageUrl, previewItem } from './item-image.js'
import { gearSummary, customize } from './gear.js'
import { t, locale, english } from './i18n.js'
import { itemIndex, itemQuery, inGroup, rewards } from './item-search.js'

// Keep the picker short. Every localized group can also be typed in search.
const commonGroups = new Set(['武器','单手武器','双手武器','远程武器','单手剑','双手剑','弓箭','臂铠','装备',
  '所有防具','损坏的装备','饰品','特殊装备','特殊防具','特殊武器','马匹装备','材料','摄取物','文件','神秘'])
const places = {
  1:['钱袋','Coin Pouch','coins'], 2:['随身背包','Inventory','backpack'], 3:['特殊货币','Special currency','coins'],
  4:['特殊物品','Special Items','star'], 5:['任务物品','Quest Items','book-open'],
  6:['马车货舱','Wagon Cargo','boxes'], 21:['船只货舱','Ship Cargo','waves'],
  11:['饲料桶','Feed Bin','package'], 17:['纪念品仓库','Keepsake Storage','archive'],
  22:['沙马卡岛仓库','Xamaca Island Storage','archive'], 23:['斯帕诺拉海岛仓库','Spagnola Island Storage','archive'],
  24:['德朗加岛仓库','Drangar Island Storage','archive'],
  8:['个人仓库','Personal Storage','archive'], 9:['贸易仓库','Trade Storage','boxes'],
  10:['银行','Bank','coins'], 13:['嘟嘟鸟铁锅','Kuku Pot','flask-conical'],
  14:['默认装备','Default Gear','shield'], 15:['衣橱','Wardrobe','shirt'],
  16:['嘟嘟鸟冰箱','Kuku Cooler','apple'], 18:['收藏品仓库','Collectibles','box'],
  19:['采集仓库','Materials','package'], 20:['喂鸟器','Bird Feeder','apple'],
  Equipment:['已装备','Equipped','swords'], Vendor:['商店回购','Buyback','store'],
  Mercenary:['伙伴与载具','Party & Cargo','shield'], all:['全部持有物品','All owned items','layers']
}
const location = i => i.source === 'Inventory' ? String(i.bag) : i.source
const place = k => {
  const [zh,en,glyph] = places[k] || ['容器 ' + k, 'Container ' + k, 'box']
  return [t(zh,en),glyph]
}
const id = i => i.source ? [location(i),i.number,i.key,i.ownerCharacter,i.slot].join('/') : String(i.key)
const num = v => BigInt(v).toLocaleString(locale())
let file, mode, list, pick, pending, leftScroll = 0
const view = () => ({ place:'2', query:'', group:'', category:'', selected:'', scroll:0, detail:0, dlcOnly:false })

async function editCapacity() {
  const {capacity,used,capacityMin:min,capacityMax:max,capacityBase:base} = state.doc
  if (min > max) return dialog(t('背包容量','Inventory Capacity'), `<p>${t('现有物品占用超出可调范围，请先整理背包。','Your items take up more slots than the maximum capacity. Free up some space first.')}</p>`,undefined,'backpack')
  const choice = dialog(t('调整随身背包容量','Adjust Inventory Capacity'),`
    <p>${t(`目前已用 ${used} 格，共 ${capacity} 格。基础容量为 ${base} 格。`,`You use ${used} of ${capacity} slots. Base capacity is ${base} slots.`)}</p>
    <div class="bag-size">
      <label for="bag-size-number">${t('总容量（格）','Total slots')}</label>
      <input id="bag-size-number" type="number" min="${min}" max="${max}" value="${capacity}" step="1" required aria-describedby="bag-size-hint">
      <button type="button" class="bag-size-max">${t('设为最大','Set to max')}</button>
      <input type="range" aria-label="${t('背包总容量','Inventory capacity')}" min="${min}" max="${max}" value="${capacity}" step="1">
      <div class="bag-size-preview"><span>${min}</span><output aria-live="polite"></output><span>${max}</span></div>
    </div>
    <p id="bag-size-hint">${t(`为保留现有物品和格位，当前至少需要 ${min} 格。调整只影响随身背包。`,
      `You need at least ${min} slots to keep all items in their current positions. This only affects your inventory.`)}</p>`,
    [['',t('取消','Cancel')],['apply',t('应用容量','Apply capacity'),'primary']],'backpack')
  const field = $('#bag-size-number'), range = $('.bag-size input[type=range]')
  const apply = $('#modal [data-close="apply"]'), preview = $('.bag-size output')
  function refresh() {
    const v = field.valueAsNumber
    const valid = Number.isInteger(v) && v >= min && v <= max
    if (valid) range.value = String(v)
    field.setAttribute('aria-invalid', String(!valid))
    preview.textContent = valid ? t(`调整后剩余 ${v - used} 格`,`${v - used} free after change`) :
      t(`请输入 ${min}–${max} 之间的整数`,`Enter a whole number from ${min} to ${max}`)
    preview.classList.toggle('invalid',!valid)
    apply.disabled = !valid || v === capacity
  }
  field.oninput = refresh
  field.onkeydown = e => { if (e.key === 'Enter') { e.preventDefault(); apply.click() } }
  range.oninput = () => { field.value = range.value; refresh() }
  $('.bag-size-max').onclick = () => { field.value = String(max); refresh() }
  refresh()
  field.focus()
  field.select()
  if (await choice === 'apply' && !apply.disabled)
    await change('capacity',{value:field.valueAsNumber},`${t('随身背包容量','Inventory capacity')} · ${capacity} → ${field.valueAsNumber}${t(' 格',' slots')}`)
}

export async function bag(root) {
  const [inventory, local] = await Promise.all([api('inventory'), json('items')])
  const {catalog,options,byKey,repeated} = itemIndex(local, state.config, english())
  const kinds = {
    normal:t('常规添加','Direct add'), experimental:t('实验性 · 含废案','Experimental / unused'),
    collection:t('收藏箱','Collection box'), restricted:t('原只读 · 高风险','Formerly read-only / high risk'),
    archived:t('旧版条目 · 高风险','Archived / high risk')
  }
  const filters = {
    '':t('全部条目','All entries'),reward:t('全部特典与活动','All bonuses & events'),
    preorder:t('预购奖励','Pre-order bonuses'),deluxe:t('豪华版','Deluxe Edition'),
    collector:t('典藏版（含豪华版）','Collector’s incl. Deluxe'),ultimate:t('终极组合包','Ultimate Pack'),
    ps5:t('PS5 特典','PS5 bonus'), event:t('活动奖励','Event rewards'),story:t('剧情与任务物品','Story & quest items'), ...kinds
  }
  const badge = row => row?.reward ? t(...rewards[row.reward]) :
    ({experimental:t('实验','Test'), collection:t('收藏','Box'),restricted:t('风险','Risk'),archived:t('旧版','Old')})[row?.kind]
  const dlc = new Set(state.config.dlcItems)
  if (file !== state.doc.file.path) {
    file = state.doc.file.path
    list = view()
    pick = view()
    mode = 'owned'
    pending = null
    leftScroll = 0
  }
  const el = s => $(s, root)
  const name = k => catalog[k]?.name || t('物品 #','Item #') + k
  const categoryName = info => info?.category || t('其他','Other')
  const categoryId = key => byKey.get(key)?.kind === 'archived' ? 'archived' :
    catalog[key]?.zhCategory || catalog[key]?.category || '其他'
  const categoryNameFor = key => categoryId(key) === 'archived' ? t('旧版','Archived') : categoryName(catalog[key])
  const inCategory = (key,category) => category === categoryId(key) ||
    (category !== '其他' && catalog[key]?.groups?.some(([zh]) => zh === category))
  const art = (key, size = 36) => {
    const url = itemImageUrl(catalog[key]?.icon)
    return url
      ? '<img alt="" loading="lazy" draggable="false" src="' + url + '">'
      : icon('package',size)
  }
  const counts = {all: inventory.length}
  inventory.forEach(i => counts[location(i)] = (counts[location(i)] || 0) + 1)
  if (pending) {
    const target = inventory.findLast(i => i.key === pending.key && location(i) === pending.place)
    if (target) {
      list = {...view(), place:pending.place, selected:id(target)}
      mode = 'owned'
    }
    pending = null
  }
  const bind = (node, type, fn) => node.addEventListener(type, async e => {
    try { await fn(e) } catch (err) { toast(err.message || String(err)) }
  })
  const click = (s, fn) => bind(el(s),'click',fn)
  const {used,capacity,storageUsed,storageCapacity,storageAvailable} = state.doc
  const potKeys = new Set(state.config.kukuPotItems)
  const potCatalog = options.filter(r=>potKeys.has(r.key))
  const potOpen = state.doc.kukuPotAvailable
  const groups = [...new Set(['Equipment','1','5','14',...Object.keys(counts).filter(k => /^\d+$/.test(k) && k !== '2' && k !== '8' && k !== '13'),'Mercenary','Vendor','all'])]
  const destination = () => mode==='add' ? pick.place : ['8','13'].includes(list.place) ? list.place : '2'
  const unavailable = () => destination() === '8' && !storageAvailable
  const capacityButton = (key, taken, total) => {
    const [label, glyph] = place(key)
    const hint = key === '13' ? t('铁锅物品占用格数，不含铁锅本身。','Slots used by stored items, excluding the pot itself.') : key === '8' ? t(`仓库实际容量随营地扩建变化。进度条按最高 ${num(total)} 格显示。`,
      `Storage grows as you upgrade your camp. This bar shows usage against the maximum of ${num(total)} slots.`) : t('随身背包已用格数','Inventory slots used')
    const space = key === '8' ? t(`已用 <b>${taken}</b> 格`,`<b>${taken}</b> used`) : `<b>${taken}</b> / ${total}`
    return `<button class="bag-cap" data-place="${key}" title="${total ? hint : t('此存档暂无可用的' + label,label + ' is unavailable in this save')}">
      <span>${icon(glyph,18)}${label}<small>${total ? space : t('未启用','Locked')}</small></span>
      <progress value="${taken}" max="${total || 1}" aria-label="${label}${t('已用格数',' slots used')}"></progress></button>`
  }
  root.innerHTML = `<div class="bag-shell">
    <aside class="bag-rail">
      <div class="bag-main-places">
        ${capacityButton('2',used,capacity)}
        ${capacityButton('8',storageUsed,storageCapacity)}
        ${potOpen || counts[13] ? capacityButton('13',state.doc.kukuPotUsed,state.doc.kukuPotCapacity) : ''}
      </div>
      <div class="bag-label">${t('其他位置','Other locations')}</div>
      <div class="bag-places">${groups.filter(k => counts[k]).map(k =>
        `<button data-place="${esc(k)}">${icon(place(k)[1])}${esc(place(k)[0])}<small>${counts[k] || 0}</small></button>`).join('')}</div>
      <div class="bag-rail-bottom">
        <button class="bag-recover">${icon('history',16)}${t('找回物品','Recover items')}</button>
        <button class="bag-stores">${icon('archive',16)}${t('管理仓库与货舱','Storage & cargo')}</button><button class="primary bag-add">${icon('plus')}<span></span></button></div>
    </aside>
    <section class="bag-center">
      <header class="bag-head">
        <h2></h2><span></span>
        <button class="bag-resize" title="${t('调整随身背包总格数','Adjust inventory capacity')}">${icon('settings-2',16)}${t('调整容量','Adjust capacity')}</button>
        <button class="ghost bag-back">${icon('chevron-left',16)}${t('返回','Back')}</button>
      </header>
      <div class="bag-filters">
        <label>${icon('search',17)}<input type="search" aria-label="${t('搜索物品','Search items')}" placeholder="${t('搜索名称或物品编号','Search by name or item ID')}"></label>
        <select aria-label="${t('按类别筛选','Filter by category')}"></select>
        ${state.config.dlc?`<button class="content-filter" title="${t('仅看未知征途物品','Show DLC items only')}">${icon('waves',15)}DLC</button>`:''}
      </div>
      <div class="bag-scope">
        <button class="bag-wardrobe">${icon('shirt',15)}${t('NPC 服装','NPC outfits')}</button>
        <button class="ghost bag-find-all">${icon('search',14)}<span></span><b></b></button>
        <select class="bag-kind" aria-label="${t('按来源或添加方式筛选','Filter by source or action')}">
          ${Object.entries(filters).map(([k,v])=>`<option value="${k}">${esc(v)}</option>`).join('')}
        </select>
        <button class="ghost bag-clear">${icon('x',14)}${t('重置筛选','Reset filters')}</button>
      </div>
      <div class="bag-scroll"><div class="bag-grid"></div></div>
    </section>
    <section class="bag-details"></section>
  </div>`
  const scroll = el('.bag-scroll'), grid = el('.bag-grid'), details = el('.bag-details')
  const search = el('.bag-filters input'), category = el('.bag-filters select'), rail = el('.bag-places')
  let current, source, filtered, drawn
  rail.scrollTop = leftScroll
  rail.addEventListener('scroll', () => { leftScroll = rail.scrollTop })
  const placeButtons = root.querySelectorAll('[data-place]')
  placeButtons.forEach(b => bind(b,'click', () => {
    if (mode === 'add' || list.place !== b.dataset.place) list = {...view(), place:b.dataset.place, query:current.query}
    mode = 'owned'
    setup()
  }))
  const kindSelect = el('.bag-kind'), fullCatalog = el('.bag-find-all')
  kindSelect.onchange = () => { current.group = kindSelect.value; draw(true) }
  function openPicker(global=false) {
    // A previous category or DLC-only filter must not silently narrow a new lookup.
    pick = {...view(), place:global && destination()==='13' ? '2' : destination(), query:current.query}
    mode = 'add'
    setup()
    search.focus()
  }
  click('.bag-recover', async () => {
    const selection = await recover({byKey,name,art})
    if (!selection) return
    const {data,label} = selection
    if (data.bag) pending = {key:data.key,place:String(data.bag)}
    try { await change('recoverItem',data,label) }
    finally { pending = null }
  })
  click('.bag-stores', () => {
    state.freightTarget = 'b'+(places[list.place] && +list.place >= 8 ? list.place : 8)
    return openTab('freight')
  })
  click('.bag-wardrobe',async () => {
    const key=await wardrobe(catalog,byKey,art)
    if (!key) return
    pick={...view(),place:destination()==='13' && !potKeys.has(key)?'2':destination(),query:'#'+key}
    mode='add'
    setup()
  })
  click('.bag-add', () => openPicker())
  click('.bag-find-all', () => openPicker(true))
  click('.bag-clear', () => {
    Object.assign(current,view(),{place:current.place})
    setup()
    search.focus()
  })
  click('.bag-back', () => { mode = 'owned'; setup() })
  click('.bag-resize', editCapacity)
  search.addEventListener('input', () => { current.query = search.value; draw(true) })
  category.addEventListener('change', () => { current.category = category.value; draw(true) })
  if (state.config.dlc) click('.content-filter',()=>{ current.dlcOnly=!current.dlcOnly;draw(true) })
  const fillList = watchItemPages(scroll, () => drawn < filtered.length, () => append())
  scroll.addEventListener('scroll', () => { current.scroll = scroll.scrollTop })
  details.addEventListener('scroll', () => { current.detail = details.scrollTop })
  const imageHint = t('右键查看大图','Right-click to enlarge')
  const preview = key => previewItem(key,name(key),categoryNameFor(key),catalog[key])
  bind(grid,'contextmenu', e => {
    const tile = e.target.closest('button[data-index]')
    const item = tile && filtered[Number(tile.dataset.index)]
    if (!item) return
    e.preventDefault()
    return preview(item.key)
  })
  for (const type of ['contextmenu','click']) bind(details,type,e => {
    const art = e.target.closest('[data-preview-item]')
    if (!art) return
    e.preventDefault()
    return preview(Number(art.dataset.previewItem))
  })
  bind(grid,'click', e => {
    const tile = e.target.closest('button[data-index]')
    if (!tile) return
    const item = filtered[Number(tile.dataset.index)]
    current.selected = id(item)
    current.detail = 0
    grid.querySelector('.is-selected')?.classList.remove('is-selected')
    tile.classList.add('is-selected')
    detail(item)
  })

  function setup() {
    current = mode === 'add' ? pick : list
    source = mode === 'add' ? (destination()==='13' ? potCatalog : options) : inventory.filter(i => current.place === 'all' || location(i) === current.place)
    const active = mode === 'add' ? destination() : list.place
    placeButtons.forEach(b => {
      b.classList.toggle('is-active',b.dataset.place === active)
      b.setAttribute('aria-pressed', String(b.dataset.place === active))
    })
    const addLabel = t('添加到','Add to ') + place(destination())[0]
    el('.bag-head h2').textContent = mode === 'add' ? addLabel : place(list.place)[0]
    el('.bag-resize').hidden = mode === 'add' || list.place !== '2'
    el('.bag-resize').disabled = !capacity
    el('.bag-back').hidden = mode !== 'add'
    el('.bag-add span').textContent = addLabel
    el('.bag-add').disabled = mode === 'add' || destination()==='13' && !potOpen
    kindSelect.hidden = mode !== 'add' || destination()==='13'
    kindSelect.value = current.group
    search.placeholder = mode === 'add' ? t('名称、分组、编号或物品链接','Name, group, ID or item link') : t('搜索当前位置的物品','Search this location')
    search.title = t('可搜索中英文物品组或粘贴 gaming.tools 物品详情页链接','Search item groups in either language or paste a gaming.tools item link')
    search.value = current.query
    const cats = new Map(source.map(i => [categoryId(i.key), categoryNameFor(i.key)]))
    const cross = new Map()
    for (const item of source) {
      for (const [zh,en] of catalog[item.key]?.groups || []) {
        if (commonGroups.has(zh) && !cats.has(zh)) cross.set(zh,english() && en || zh)
      }
    }
    const choices = (map,label) => !map.size ? '' : `<optgroup label="${label}">` +
      [...map].sort((a,b) => a[1].localeCompare(b[1],locale())).map(([k,v]) => `<option value="${esc(k)}">${esc(v)}</option>`).join('') + '</optgroup>'
    category.innerHTML = `<option value="">${t('全部类别','All categories')}</option>` +
      choices(cross,t('常用物品组','Common item groups')) + choices(cats,t('物品类别','Item categories'))
    if (!cats.has(current.category) && !cross.has(current.category)) current.category = ''
    category.value = current.category
    draw(false)
  }
  function draw(reset) {
    if (reset) current.selected = ''
    const matches = itemQuery(current.query)
    el('.content-filter')?.setAttribute('aria-pressed',String(current.dlcOnly))
    el('.bag-clear').disabled = !(current.query || current.category || current.dlcOnly || current.group)
    filtered = source.filter(i => {
      if (current.dlcOnly && !dlc.has(i.key)) return false
      if (current.category && !inCategory(i.key,current.category)) return false
      const row = byKey.get(i.key)
      return (!current.group || inGroup(row,current.group)) && matches(i,row)
    })
    // Keep the current location and its editing controls separate from catalog
    // results. Carry the search text, never stale location filters, into the picker.
    const searching = !!current.query.trim()
    const narrowed = current.dlcOnly || current.category || current.group
    const pot = destination()==='13'
    const catalogCount = !searching ? options.length : mode === 'add' && !narrowed && !pot ? filtered.length :
      options.reduce((n,row) => n + Number(matches(row,row)),0)
    const broader = mode === 'add' && catalogCount > filtered.length
    fullCatalog.hidden = mode === 'add' && !broader
    $('span',fullCatalog).textContent = pot ? t('查看背包全目录','Full inventory catalog') : broader ? t('取消筛选并查看','Clear filters and view') :
      searching ? t('查看目录匹配','Catalog matches') : t('在全部目录中查找','Search full catalog')
    $('b',fullCatalog).textContent = num(catalogCount)
    fullCatalog.classList.toggle('has-results',searching && catalogCount > 0)
    // An exact numeric key goes first, without hiding other partial matches.
    const number = Number(current.query.normalize('NFKC'))
    if (Number.isSafeInteger(number) && number > 0) filtered.sort((a,b) => (b.key === number) - (a.key === number))
    el('.bag-head span').textContent = num(filtered.length) + (mode === 'add' ? t(' 条目录记录',' entries') :
      t(' 条记录',filtered.length === 1 ? ' item' : ' items')) +
      (list.place === '8' && storageAvailable && mode !== 'add' ? t(' · 容量随营地扩建变化',' · Capacity depends on camp upgrades') : '')
    if (reset) current.scroll = current.detail = 0
    const index = Math.max(0,filtered.findIndex(i => id(i) === current.selected))
    const item = filtered[index]
    current.selected = item ? id(item) : ''
    grid.replaceChildren()
    drawn = 0
    if (!item) {
      const empty = unavailable() ? t('此存档暂无个人仓库。可前往「仓储」登记。','Personal Storage is missing. Register it under Storage.')
        : list.place === '13' ? t('铁锅为空，点击「添加到嘟嘟鸟铁锅」选择可放入的物品。','The pot is empty. Select “Add to Kuku Pot” to browse compatible items.')
        : list.place === '8' ? t('仓库为空，可点击左下角「添加到个人仓库」。','Storage is empty. Choose “Add to Personal Storage” below.') : t('此处还没有物品','No items here yet')
      const showMatches = searching && catalogCount > 0
      const message = showMatches ? (broader ? t('筛选条件隐藏了匹配的物品','The active filters hide matching items') :
        t('当前位置没有匹配的物品','No matching items in this location')) :
        searching || narrowed || source.length ? t('没有符合条件的物品','No matching items') : empty
      grid.innerHTML = `<div class="bag-empty">${icon(searching || source.length ? 'search' : place(list.place)[1],26)}<p>${message}</p>
        ${showMatches ? `<button type="button" class="bag-view-results">${t(`查看全目录的 ${num(catalogCount)} 条匹配`,`View ${num(catalogCount)} catalog ${catalogCount===1?'match':'matches'}`)}${icon('chevron-right',15)}</button>` : ''}</div>`
      if (showMatches) click('.bag-view-results',()=>openPicker(true))
      details.innerHTML = ''
      return
    }
    append(Math.max(120,index + 60,current.scroll ? current.loaded || 0 : 0))
    scroll.scrollTop = current.scroll
    if (!current.scroll && index > 0) grid.querySelector('.is-selected')?.scrollIntoView({block:'nearest'})
    detail(item)
    fillList()
  }
  function append(amount = 100) {
    if (drawn >= filtered.length) return
    const chunk = filtered.slice(drawn,drawn + amount)
    const tag = i => {
      const row = byKey.get(i.key)
      if (mode !== 'add') return ''
      const label = row?.reward ? t('特典','Bonus') : badge(row)
      return label ? `<small class="bag-tag ${row.kind}">${esc(label)}</small>` : ''
    }
    grid.insertAdjacentHTML('beforeend',chunk.map((i,n) => `
      <button class="bag-tile ${id(i) === current.selected ? 'is-selected' : ''}" data-index="${drawn+n}" title="${esc(name(i.key))} · #${i.key} · ${imageHint}">
        <span class="bag-art">${art(i.key)}
          ${tag(i)}
          ${repeated.has(name(i.key)) && mode === 'add' ? `<b class="bag-key">#${i.key}</b>` : ''}
          ${i.enchantLevel ? `<em>+${i.enchantLevel}</em>` : ''}
          ${i.quantity > 1 ? `<b>${num(i.quantity)}</b>` : ''}
        </span>
        <span class="bag-title">${esc(name(i.key))}</span>
      </button>`).join(''))
    drawn += chunk.length
    current.loaded = drawn
  }

  function detail(i) {
    const info = catalog[i.key] || {}, title = name(i.key), add = mode === 'add'
    const row = byKey.get(i.key)
    const groups = [...new Set((info.groups || []).filter(([zh]) =>
      zh !== categoryId(i.key) && !['道具','其他','装备'].includes(zh)).map(([zh,en]) => english() && en || zh || en))]
    const box = add && row?.kind === 'collection'
    const pot = (add ? destination() : location(i)) === '13'
    const potShortcut = add && !pot && potOpen && potKeys.has(i.key)
    const potNote = [state.doc.kukuPotOwned ? '' : t('背包中未检测到普通或强化铁锅。游戏可能无法显示其中的物品。','No standard or enhanced pot detected in Inventory. Its contents may be inaccessible.'),
      t('只添加铁锅内的物品，不会解锁铁锅或更新相关任务。','Adds contents only. This does not unlock the pot or change quest progress.'),
      row?.access==='bag13' ? '' : riskReason(row)].filter(Boolean).join('\n')
    const experimental = add && !pot && row?.kind === 'experimental'
    const risk = add && (pot ? potNote : riskReason(row))
    const collected = box && inventory.some(entry => entry.key === i.key)
    const single = row?.kind === 'collection' && row.questBag
    const duplicate = collected && row.questBag
    const writable = add && row.access !== 'unknown' && !duplicate
    const target = add ? destination() : location(i)
    const held = add && inventory.filter(entry => location(entry) === target && entry.key === i.key)
      .reduce((sum,entry) => sum + BigInt(entry.quantity), 0n)
    const questBag = writable && row.questBag && state.doc.hasQuestBag
    const note = !add || pot ? '' : duplicate ? t('已持有这份任务收藏品，无法重复添加。','This quest collectible is already held. Only one copy is allowed.') : !writable ? t('未找到可识别的物品记录格式。','No recognized item layout.') :
      box ? (collected ? t('已持有，无法重复放入收藏箱。','Already held. Cannot add to collection again.') :
      t('放入收藏箱会登记该物品，不会自动习得知识。','Adding to the collection registers the item without granting knowledge.')) :
      row.access.startsWith('bag') ? t('原容器为','Usual destination is ')+place(row.access.slice(3))[0] : ''
    const confirmTrial = value => confirmRisk(row,title,value,place(target)[0],pot ? potNote : riskReason(row))
    const potCount = inventory.filter(r=>r.key===i.key && location(r)==='13').reduce((v,r)=>v+Number(r.quantity),0)
    const stack = info.maxStack || 1
    const room = Math.max(0,(state.doc.kukuPotCapacity-state.doc.kukuPotUsed)*stack + (stack-potCount%stack)%stack)
    const custom = i.customizable && !(add && pot)
    const consent = risk ? {riskAccepted:true} : {}
    const controls = []
    function edit(op,label,value,min,max) {
      controls.push({op,label,value,min,max})
    }
    if (writable && (!pot || room>0)) edit('add',t('添加数量','Quantity to add'),1,1,pot ? room : box ? 1 : 999999999)
    if (!add) {
      if (i.canEditQuantity && !single && !(pot && stack===1)) edit('quantity',t('持有数量','Quantity'),i.quantity,1,pot ? Number(i.quantity)+room : 999999999)
      if (!i.customizable && (i.source === 'Equipment' || (i.endurance > 0 && i.endurance < 65535)))
        edit('durability',t('耐久度','Durability'),i.endurance,0,65535)
    }
    details.innerHTML = `<div class="bag-label">${add ? t('物品预览','Item preview') : t('物品详情','Item details')}<span>#${i.key}</span></div>
      <div class="bag-hero">
        <button type="button" class="bag-art" data-preview-item="${i.key}" title="${imageHint}" aria-label="${t('查看大图','Enlarge image')}">
          ${art(i.key,45)}<span>${icon('zoom-in',13)}</span>
        </button>
        <div><h3>${esc(title)}</h3><span>${dlc.has(i.key)?'DLC · ':''}${row?.reward ? esc(badge(row))+' · ' : ''}${esc(categoryNameFor(i.key))}</span>
        ${i.enchantLevel ? `<strong> +${i.enchantLevel}</strong>` : ''}</div>
      </div>
      ${groups.length ? `<p class="bag-related">${esc(groups.join(' · '))}</p>` : ''}
      ${info.code ? `<div class="bag-code">${esc(info.code)}</div>` : ''}
      ${risk ? `<p class="bag-note bag-warning">${esc(risk)}</p>` : ''}
      ${note ? `<p class="bag-note ${box ? '' : 'bag-warning'}">${esc(note)}</p>` : ''}
      ${questBag && !(box && collected) ? `<button class="bag-quest">${icon('scroll-text',16)}${t('添加到任务物品','Add to Quest Items')}</button>` : ''}
      ${box && !collected ? `<button class="primary bag-collect">${icon('archive',16)}${t('放入收藏箱','Add to collection box')}</button>` : ''}
      ${custom ? gearSummary(i,info,art,name) : ''}
      ${pot && add && !room ? `<p class="bag-note">${t('铁锅剩余格数不足。','Not enough free slots in the Kuku Pot.')}</p>` : ''}
      ${info.description ? `<p class="bag-desc">${esc(info.description)}</p>` : ''}
      <div class="bag-meta">${add && !writable ? kinds[row.kind] : add ?
        place(target)[0] + t(` · 已有 ${num(held)} 件`,` · ${num(held)} owned`) + (info.maxStack === 1 ? t(' · 每件占一格',' · One slot each') : '') :
        esc([place(location(i))[0], i.ownerName || (i.storeKey ? t('商店 #','Shop #') + i.storeKey : ''), '× ' + num(i.quantity)].filter(Boolean).join(' · '))}</div>
      ${!add && single ? `<p class="bag-note">${t('任务收藏品只允许持有一份。','Only one copy of this quest collectible is allowed.')}</p>` : ''}
      ${!add && !i.canEditQuantity ? `<p class="bag-note">${t('佣兵物品不支持修改数量或删除。','You cannot delete mercenary items or change their quantity.')}</p>` : ''}
      ${writable && target === '8' ? `<p class="bag-note">${t('请核对游戏中已解锁的仓库格数，编辑器仅检查最高容量。','Check how many slots you have unlocked in the game. The editor only checks the maximum storage capacity.')}</p>` : ''}
      ${controls.map(c => `<form class="bag-edit" data-op="${c.op}">
        <div class="bag-edit-label">${c.label}${c.max < 999999999 ? `<small>${t('上限','Max')} ${num(c.max)}</small>` : ''}</div>
        <div class="bag-line">
          <button type="button" data-step="-1" aria-label="${t('减少','Decrease ')}${c.label.toLowerCase()}">${icon('minus',15)}</button>
          <input type="number" required step="1" min="${c.min}" max="${c.max}" value="${esc(String(c.value))}" aria-label="${c.label}">
          <button type="button" data-step="1" aria-label="${t('增加','Increase ')}${c.label.toLowerCase()}">${icon('plus',15)}</button>
          <button type="submit" class="primary">${risk ? t('试加','Try add') : add ? t('添加','Add') : t('应用','Apply')}</button>
        </div></form>`).join('')}
      ${potShortcut ? `<button class="bag-pot" ${!room?'disabled':''}>${icon('flask-conical',16)}${t('添加到嘟嘟鸟铁锅','Add to Kuku Pot')} · ≤ ${num(room)}</button>` : ''}
      ${add ? '' : `<div class="bag-actions">
        <button class="ghost bag-raw">${icon('database',16)}${t('查看字段','View fields')}</button>
        ${i.canEditQuantity ? `<button class="ghost bag-delete">${icon('trash-2',16)}${t('删除','Delete')}</button>` : ''}
      </div>`}`
    if(!state.config.dlc && dlc.has(i.key)){
      details.querySelectorAll('button:not([data-preview-item]),input').forEach(e=>e.disabled=true)
      details.insertAdjacentHTML('afterbegin',`<p class="bag-note">${t('该物品属于未知征途，在本体模式下只读。','This DLC item is read-only in base game mode.')}</p>`)
      return
    }
    if (questBag && !(box && collected)) click('.bag-quest',async () => {
      const value = el('[data-op=add] input').valueAsNumber
      if (!Number.isInteger(value) || value<1 || value>(box?1:999999999) || !await confirmRisk(row,title,value,place('5')[0])) return
      pending = {key:i.key,place:'5'}
      try { await change('add',{key:i.key,bag:5,value,riskAccepted:true},t('添加到任务物品','Add to Quest Items')+' · '+title) }
      finally { pending = null }
    })
    if (box && !collected) click('.bag-collect',async () => {
      if (!await confirmRisk(row,title,1,place('18')[0],note + '\n' +
        t('任务文件可能影响后续剧情。','Quest documents may affect story progression.'))) return
      pending = {key:i.key, place:'18'}
      try { await change('add',{key:i.key,bag:18,value:1,riskAccepted:true},t('放入收藏箱','Add to collection box')+' · '+title) }
      finally { pending = null }
    })
    if (potShortcut) click('.bag-pot',async () => {
      const value=el('[data-op=add] input').valueAsNumber
      if(!Number.isInteger(value) || value<1 || value>room) return toast(t(`铁锅可再放入 ${room} 件。`,`Room for ${room} more in the Kuku Pot.`))
      if(!await confirmRisk(row,title,value,place('13')[0],potNote)) return
      pending={key:i.key,place:'13'}
      try { await change('add',{key:i.key,bag:13,value,riskAccepted:true},t('添加到嘟嘟鸟铁锅','Add to Kuku Pot')+' · '+title+' × '+value) }
      finally { pending=null }
    })
    if (writable && unavailable()) {
      details.querySelectorAll('button:not([data-preview-item]):not(.bag-collect):not(.bag-quest):not(.bag-pot),input').forEach(e=>e.disabled=true)
      details.insertAdjacentHTML('afterbegin',`<p class="bag-note">${t('请先在「仓储」登记个人仓库，或切换至随身背包。','Register Personal Storage under Storage or switch to Inventory.')}</p>`)
      return
    }
    if (custom) click('.gear-open',async () => {
      const available = target === '8' ? storageCapacity - storageUsed : capacity - used
      const settings = await customize({i,info,art,name,catalog,place:place(target)[0],storage:target === '8',
        quantity:add ? el('[data-op=add] input').valueAsNumber : 1, available})
      if (!settings || (risk && !await confirmTrial(settings.value))) return
      const {value,attributes} = settings
      if (add) pending = {key:i.key,place:target}
      try {
        if (add) await change('add',{key:i.key,value,bag:Number(target),attributes,experimental,...consent},
          `${place(target)[0]} · ${t('添加定制装备','Add custom equipment')} · ${title} × ${value}`)
        else await change('customize',{index:i.index,attributes},`${place(target)[0]} · ${t('编辑属性','Edit attributes')} · ${title}`)
      } finally { pending = null }
    })
    for (const c of controls) {
      const form = el(`[data-op="${c.op}"]`), field = $('input',form), apply = $('[type="submit"]',form)
      const sync = () => {
        apply.disabled = add ? unavailable() : field.valueAsNumber === Number(c.value)
        $('[data-step="-1"]',form).disabled = field.valueAsNumber <= c.min
        $('[data-step="1"]',form).disabled = field.valueAsNumber >= c.max
      }
      field.addEventListener('input',sync)
      form.querySelectorAll('[data-step]').forEach(btn => bind(btn,'click', () => {
        if (btn.dataset.step === '1') field.stepUp()
        else field.stepDown()
        sync()
      }))
      bind(form,'submit',async event => {
        event.preventDefault()
        const value = field.valueAsNumber
        if (!Number.isInteger(value) || value < c.min || value > c.max) return
        if (c.op === 'quantity' && !riskReason(row) && info.maxStack === 1 && value > 1 && i.bag !== 10 &&
            !await confirmBox(t('复制物品','Duplicate item'), t(`此物品无法堆叠，将额外创建 ${num(value - 1)} 件。`,
              `This item does not stack. This will create ${num(value - 1)} extra ${value === 2 ? 'copy' : 'copies'}.`),t('确认复制','Duplicate'))) return
        if (risk && !await confirmTrial(value)) return
        if (c.op === 'quantity' && value > Number(i.quantity) && (pot || riskReason(row)) &&
            !await confirmTrial(value - Number(i.quantity))) return
        if (add) pending = {key:i.key, place:target}
        apply.disabled = true
        const label = add ? t('添加到','Add to ') + place(target)[0] : place(target)[0] + t(' · 修改',' · Edit ') + c.label.toLowerCase()
        try { await change(c.op,add ? {key:i.key,value,bag:Number(target),...(experimental?{experimental:true}:{}),...consent} : {index:i.index,value},label + ' · ' + title) }
        finally { pending = null; sync() }
      })
      sync()
    }
    if (!add) {
      click('.bag-raw', async () => raw(await api('itemPath',{index:i.index})))
      if (i.canEditQuantity) click('.bag-delete', async () => {
        if (await confirmBox(t('删除物品','Delete item'),t(`将从${place(target)[0]}中删除「${title}」× ${num(i.quantity)}。删除任务物品可能影响剧情。`,
          `Delete “${title}” × ${num(i.quantity)} from ${place(target)[0]}? Deleting quest items may affect story progression.`),t('确认删除','Delete')))
          await change('delete',{index:i.index},place(target)[0] + ' · ' + t('删除物品','Delete item') + ' · ' + title)
      })
    }
    details.scrollTop = current.detail
  }

  setup()
}
