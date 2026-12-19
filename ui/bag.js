import { $, esc, icon, api, json, change, dialog, confirmBox, raw, state, toast } from './app.js'
import { gearSummary, customize } from './gear.js'
import { t, locale } from './i18n.js'

const places = {
  1:['钱袋','Coin Pouch','coins'], 2:['随身背包','Inventory','backpack'],
  4:['特殊物品','Special Items','star'], 5:['任务物品','Quest Items','book-open'],
  8:['个人仓库','Personal Storage','archive'], 9:['贸易仓库','Trade Storage','boxes'],
  10:['银行','Bank','coins'], 13:['嘟嘟鸟铁锅','Kuku Pot','flask-conical'],
  14:['默认装备','Default Gear','shield'], 15:['衣橱','Wardrobe','shirt'],
  16:['食物仓库','Food Storage','apple'], 18:['收藏品仓库','Collectibles','box'],
  19:['采集仓库','Materials','package'], 20:['喂鸟器','Bird Feeder','apple'],
  Equipment:['已装备','Equipped','swords'], Vendor:['商店回购','Buyback','store'],
  Mercenary:['佣兵携带','Mercenaries','shield'], all:['全部物品','All Items','layers']
}
const location = i => i.source === 'Inventory' ? String(i.bag) : i.source
const place = k => {
  const [zh,en,glyph] = places[k] || ['容器 ' + k, 'Container ' + k, 'box']
  return [t(zh,en),glyph]
}
const id = i => i.source ? [location(i),i.number,i.key,i.ownerCharacter,i.slot].join('/') : String(i.key)
const num = v => BigInt(v).toLocaleString(locale())
let file, mode, list, pick, pending, leftScroll = 0
const view = () => ({ place:'2', query:'', category:'', selected:'', scroll:0, detail:0, dlcOnly:false })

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
  const [inventory, catalog] = await Promise.all([api('inventory'), json('items')])
  const preorder = new Set(state.config.preorderItems)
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
  const categoryId = info => info?.zhCategory || info?.category || '其他'
  const art = (key, size = 36) => {
    const path = catalog[key]?.icon
    return /^catalog\/icons\/\d+\.webp$/.test(path)
      ? '<img alt="" loading="lazy" draggable="false" src="https://catalog.pywel.local/' + path.slice(8) + '">'
      : icon('package',size)
  }
  const equipment = new Set(state.config.customizable)
  const options = state.config.addable.map(key => ({key,customizable:equipment.has(key)}))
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
  const groups = [...new Set(['Equipment','1','5','14',...Object.keys(counts).filter(k => /^\d+$/.test(k) && k !== '2' && k !== '8'),'Mercenary','Vendor','all'])]
  const destination = () => list.place === '8' ? '8' : '2'
  const unavailable = () => destination() === '8' && !storageAvailable
  const capacityButton = (key, taken, total) => {
    const [label, glyph] = place(key)
    const hint = key === '8' ? t(`仓库实际容量随营地扩建变化。进度条按最高 ${num(total)} 格显示。`,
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
      </div>
      <div class="bag-label">${t('其他位置','Other locations')}</div>
      <div class="bag-places">${groups.filter(k => counts[k]).map(k =>
        `<button data-place="${esc(k)}">${icon(place(k)[1])}${esc(place(k)[0])}<small>${counts[k] || 0}</small></button>`).join('')}</div>
      <div class="bag-rail-bottom"><button class="primary bag-add">${icon('plus')}<span></span></button></div>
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
    if (list.place !== b.dataset.place) list = {...view(), place:b.dataset.place}
    mode = 'owned'
    setup()
  }))
  click('.bag-add', () => { mode = 'add'; setup(); search.focus() })
  click('.bag-back', () => { mode = 'owned'; setup() })
  click('.bag-resize', editCapacity)
  search.addEventListener('input', () => { current.query = search.value; draw(true) })
  category.addEventListener('change', () => { current.category = category.value; draw(true) })
  if (state.config.dlc) click('.content-filter',()=>{ current.dlcOnly=!current.dlcOnly;draw(true) })
  scroll.addEventListener('scroll', () => {
    current.scroll = scroll.scrollTop
    if (scroll.scrollHeight - scroll.scrollTop - scroll.clientHeight < 400) append()
  })
  details.addEventListener('scroll', () => { current.detail = details.scrollTop })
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
    source = mode === 'add' ? options : inventory.filter(i => current.place === 'all' || location(i) === current.place)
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
    el('.bag-add').disabled = mode === 'add' || unavailable()
    search.value = current.query
    const cats = new Map(source.map(i => [categoryId(catalog[i.key]), categoryName(catalog[i.key])]))
    category.innerHTML = `<option value="">${t('全部类别','All categories')}</option>` +
      [...cats].sort((a,b) => a[1].localeCompare(b[1],locale())).map(([k,label]) => `<option value="${esc(k)}">${esc(label)}</option>`).join('')
    if (!cats.has(current.category)) current.category = ''
    category.value = current.category
    draw(false)
  }
  function draw(reset) {
    const query = current.query.trim().toLowerCase()
    el('.content-filter')?.setAttribute('aria-pressed',String(current.dlcOnly))
    filtered = source.filter(i => {
      if(current.dlcOnly && !dlc.has(i.key))return false
      const info = catalog[i.key] || {}
      return (!current.category || current.category === categoryId(info)) &&
        (!query || [i.key,info.name,info.zh,info.en,info.code,info.category,i.ownerName,preorder.has(i.key) ? '预购奖励 预购特典 预订奖励 预售奖励 pre-order bonus preorder bonus pre-order reward preorder reward' : ''].join(' ').toLowerCase().includes(query))
    })
    el('.bag-head span').textContent = num(filtered.length) + (mode === 'add' ? t(' 种可添加物品',' available') :
      t(' 条记录',filtered.length === 1 ? ' item' : ' items')) +
      (list.place === '8' && storageAvailable && mode !== 'add' ? t(' · 容量随营地扩建变化',' · Capacity depends on camp upgrades') : '')
    if (reset) current.scroll = current.detail = 0
    const index = Math.max(0,filtered.findIndex(i => id(i) === current.selected))
    const item = filtered[index]
    current.selected = item ? id(item) : ''
    grid.replaceChildren()
    drawn = 0
    if (!item) {
      const empty = unavailable() ? t('此存档暂无可用的个人仓库，请先在游戏中启用并存档。','Unlock Personal Storage in the game and save first.')
        : list.place === '8' ? t('仓库为空，可点击左下角「添加到个人仓库」。','Storage is empty. Choose “Add to Personal Storage” below.') : t('此处还没有物品','No items here yet')
      grid.innerHTML = `<div class="bag-empty">${icon(source.length ? 'search' : place(list.place)[1],26)}<p>${source.length ? t('没有符合条件的物品','No matching items') : empty}</p></div>`
      details.innerHTML = ''
      return
    }
    append(Math.max(120,index + 60))
    scroll.scrollTop = current.scroll
    if (!current.scroll && index > 0) grid.querySelector('.is-selected')?.scrollIntoView({block:'nearest'})
    detail(item)
  }
  function append(amount = 100) {
    if (drawn >= filtered.length) return
    const chunk = filtered.slice(drawn,drawn + amount)
    grid.insertAdjacentHTML('beforeend',chunk.map((i,n) => `
      <button class="bag-tile ${id(i) === current.selected ? 'is-selected' : ''}" data-index="${drawn+n}" title="${esc(name(i.key))} · #${i.key}">
        <span class="bag-art">${art(i.key)}
          ${i.enchantLevel ? `<em>+${i.enchantLevel}</em>` : ''}
          ${i.quantity > 1 ? `<b>${num(i.quantity)}</b>` : ''}
        </span>
        <span class="bag-title">${esc(name(i.key))}</span>
      </button>`).join(''))
    drawn += chunk.length
  }

  function detail(i) {
    const info = catalog[i.key] || {}, title = name(i.key), add = mode === 'add'
    const target = add ? destination() : location(i)
    const held = add && inventory.filter(row => location(row) === target && row.key === i.key)
      .reduce((sum,row) => sum + BigInt(row.quantity), 0n)
    const controls = []
    function edit(op,label,value,min,max) {
      controls.push({op,label,value,min,max})
    }
    if (add) edit('add',t('添加数量','Quantity to add'),1,1,999999999)
    else {
      if (i.canEditQuantity) edit('quantity',t('持有数量','Quantity'),i.quantity,1,999999999)
      if (!i.customizable && (i.source === 'Equipment' || (i.endurance > 0 && i.endurance < 65535)))
        edit('durability',t('耐久度','Durability'),i.endurance,0,65535)
    }
    details.innerHTML = `<div class="bag-label">${add ? t('物品预览','Item preview') : t('物品详情','Item details')}<span>#${i.key}</span></div>
      <div class="bag-hero">
        <div class="bag-art">${art(i.key,45)}</div>
        <div><h3>${esc(title)}</h3><span>${dlc.has(i.key)?'DLC · ':''}${preorder.has(i.key)?t('预购奖励 · ','Pre-order bonus · '):''}${esc(categoryName(info))}</span>
        ${i.enchantLevel ? `<strong> +${i.enchantLevel}</strong>` : ''}</div>
      </div>
      ${i.customizable ? gearSummary(i,info,art,name) : ''}
      ${info.description ? `<p class="bag-desc">${esc(info.description)}</p>` : ''}
      <div class="bag-meta">${add ?
        place(target)[0] + t(` · 已有 ${num(held)} 件`,` · ${num(held)} owned`) + (info.maxStack === 1 ? t(' · 每件占一格',' · One slot each') : '') :
        esc([place(location(i))[0], i.ownerName || (i.storeKey ? t('商店 #','Shop #') + i.storeKey : ''), '× ' + num(i.quantity)].filter(Boolean).join(' · '))}</div>
      ${!add && !i.canEditQuantity ? `<p class="bag-note">${t('佣兵物品不支持修改数量或删除。','You cannot delete mercenary items or change their quantity.')}</p>` : ''}
      ${add && target === '8' ? `<p class="bag-note">${t('请核对游戏中已解锁的仓库格数，编辑器仅检查最高容量。','Check how many slots you have unlocked in the game. The editor only checks the maximum storage capacity.')}</p>` : ''}
      ${controls.map(c => `<form class="bag-edit" data-op="${c.op}">
        <div class="bag-edit-label">${c.label}${c.max < 999999999 ? `<small>${t('上限','Max')} ${num(c.max)}</small>` : ''}</div>
        <div class="bag-line">
          <button type="button" data-step="-1" aria-label="${t('减少','Decrease ')}${c.label.toLowerCase()}">${icon('minus',15)}</button>
          <input type="number" required step="1" min="${c.min}" max="${c.max}" value="${esc(String(c.value))}" aria-label="${c.label}">
          <button type="button" data-step="1" aria-label="${t('增加','Increase ')}${c.label.toLowerCase()}">${icon('plus',15)}</button>
          <button type="submit" class="primary">${add ? t('添加','Add') : t('应用','Apply')}</button>
        </div></form>`).join('')}
      ${add ? '' : `<div class="bag-actions">
        <button class="ghost bag-raw">${icon('database',16)}${t('查看字段','View fields')}</button>
        ${i.canEditQuantity ? `<button class="ghost bag-delete">${icon('trash-2',16)}${t('删除','Delete')}</button>` : ''}
      </div>`}`
    if(!state.config.dlc && dlc.has(i.key)){
      details.querySelectorAll('button,input').forEach(e=>e.disabled=true)
      details.insertAdjacentHTML('afterbegin',`<p class="bag-note">${t('该物品属于未知征途，在本体模式下只读。','This DLC item is read-only in base game mode.')}</p>`)
      return
    }
    if (i.customizable) click('.gear-open',async () => {
      const available = target === '8' ? storageCapacity - storageUsed : capacity - used
      const settings = await customize({i,info,art,name,catalog,place:place(target)[0],storage:target === '8',
        quantity:add ? el('[data-op=add] input').valueAsNumber : 1, available})
      if (!settings) return
      const {value,attributes} = settings
      if (add) pending = {key:i.key,place:target}
      try {
        if (add) await change('add',{key:i.key,value,bag:Number(target),attributes},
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
        if (c.op === 'quantity' && info.maxStack === 1 && value > 1 && i.bag !== 10 &&
            !await confirmBox(t('复制物品','Duplicate item'), t(`此物品无法堆叠，将额外创建 ${num(value - 1)} 件。`,
              `This item does not stack. This will create ${num(value - 1)} extra ${value === 2 ? 'copy' : 'copies'}.`),t('确认复制','Duplicate'))) return
        if (add) pending = {key:i.key, place:target}
        apply.disabled = true
        const label = add ? t('添加到','Add to ') + place(target)[0] : place(target)[0] + t(' · 修改',' · Edit ') + c.label.toLowerCase()
        try { await change(c.op,add ? {key:i.key,value,bag:Number(target)} : {index:i.index,value},label + ' · ' + title) }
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
