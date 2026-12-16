import { $, esc, icon, api, json, change, dialog, confirmBox, raw, state, toast } from './app.js'

const places = {
  1:['钱袋','coins'], 2:['随身背包','backpack'], 4:['特殊物品','star'], 5:['任务物品','book-open'],
  8:['个人仓库','archive'], 9:['贸易仓库','boxes'], 10:['银行','coins'], 13:['嘟嘟鸟铁锅','flask-conical'],
  14:['默认装备','shield'], 15:['衣橱','shirt'], 16:['食物仓库','apple'], 18:['收藏品仓库','box'],
  19:['采集仓库','package'], 20:['喂鸟器','apple'], Equipment:['已装备','swords'],
  Vendor:['商店回购','store'], Mercenary:['佣兵携带','shield'], all:['全部物品','layers']
}
const location = i => i.source === 'Inventory' ? String(i.bag) : i.source
const place = k => places[k] || ['容器 ' + k, 'box']
const id = i => i.source ? [location(i),i.number,i.key,i.ownerCharacter,i.slot].join('/') : String(i.key)
const num = v => BigInt(v).toLocaleString('zh-CN')
let file, mode, list, pick, pending, leftScroll = 0
const view = () => ({ place:'2', query:'', category:'', selected:'', scroll:0, detail:0 })

async function editCapacity() {
  const {capacity,used,capacityMin:min,capacityMax:max,capacityBase:base} = state.doc
  if (min > max) return dialog('背包容量', '<p>现有物品占用超出可调范围，请先整理背包。</p>',undefined,'backpack')
  const choice = dialog('调整随身背包容量',`
    <p>目前已用 ${used} 格，共 ${capacity} 格。基础容量为 ${base} 格。</p>
    <div class="bag-size">
      <label for="bag-size-number">总容量（格）</label>
      <input id="bag-size-number" type="number" min="${min}" max="${max}" value="${capacity}" step="1" required aria-describedby="bag-size-hint">
      <button type="button" class="bag-size-max">设为最大</button>
      <input type="range" aria-label="背包总容量" min="${min}" max="${max}" value="${capacity}" step="1">
      <div class="bag-size-preview"><span>${min}</span><output aria-live="polite"></output><span>${max}</span></div>
    </div>
    <p id="bag-size-hint">为保留现有物品和格位，当前至少需要 ${min} 格。调整只影响随身背包。</p>`,
    [['','取消'],['apply','应用容量','primary']],'backpack')
  const field = $('#bag-size-number'), range = $('.bag-size input[type=range]')
  const apply = $('#modal [data-close="apply"]'), preview = $('.bag-size output')
  function refresh() {
    const v = field.valueAsNumber
    const valid = Number.isInteger(v) && v >= min && v <= max
    if (valid) range.value = String(v)
    field.setAttribute('aria-invalid', String(!valid))
    preview.textContent = valid ? `调整后剩余 ${v - used} 格` : `请输入 ${min}–${max} 之间的整数`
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
    await change('capacity',{value:field.valueAsNumber},`随身背包容量 · ${capacity} → ${field.valueAsNumber} 格`)
}

export async function bag(root) {
  const [inventory, catalog] = await Promise.all([api('inventory'), json('items')])
  if (file !== state.doc.file.path) {
    file = state.doc.file.path
    list = view()
    pick = view()
    mode = 'owned'
    pending = null
    leftScroll = 0
  }
  const el = s => $(s, root)
  const name = k => catalog[k]?.name || '物品 #' + k
  const art = (key, size = 36) => {
    const path = catalog[key]?.icon
    return /^catalog\/icons\/\d+\.webp$/.test(path)
      ? '<img alt="" loading="lazy" draggable="false" src="https://catalog.pywel.local/' + path.slice(8) + '">'
      : icon('package',size)
  }
  const options = state.config.addable.map(key => ({key}))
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
    const hint = key === '8' ? `仓库实际容量随营地扩建变化。进度条按最高 ${num(total)} 格显示。` : '随身背包已用格数'
    const space = key === '8' ? `已用 <b>${taken}</b> 格` : `<b>${taken}</b> / ${total}`
    return `<button class="bag-cap" data-place="${key}" title="${total ? hint : '此存档暂无可用的' + label}">
      <span>${icon(glyph,18)}${label}<small>${total ? space : '未启用'}</small></span>
      <progress value="${taken}" max="${total || 1}" aria-label="${label}已用格数"></progress></button>`
  }
  root.innerHTML = `<div class="bag-shell">
    <aside class="bag-rail">
      <div class="bag-main-places">
        ${capacityButton('2',used,capacity)}
        ${capacityButton('8',storageUsed,storageCapacity)}
      </div>
      <div class="bag-label">其他位置</div>
      <div class="bag-places">${groups.filter(k => counts[k]).map(k =>
        `<button data-place="${esc(k)}">${icon(place(k)[1])}${esc(place(k)[0])}<small>${counts[k] || 0}</small></button>`).join('')}</div>
      <div class="bag-rail-bottom"><button class="primary bag-add">${icon('plus')}<span></span></button></div>
    </aside>
    <section class="bag-center">
      <header class="bag-head">
        <h2></h2><span></span>
        <button class="bag-resize" title="调整随身背包总格数">${icon('settings-2',16)}调整容量</button>
        <button class="ghost bag-back">${icon('chevron-left',16)}返回</button>
      </header>
      <div class="bag-filters">
        <label>${icon('search',17)}<input type="search" aria-label="搜索物品" placeholder="搜索名称或物品编号"></label>
        <select aria-label="按类别筛选"></select>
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
    const addLabel = '添加到' + place(destination())[0]
    el('.bag-head h2').textContent = mode === 'add' ? addLabel : place(list.place)[0]
    el('.bag-resize').hidden = mode === 'add' || list.place !== '2'
    el('.bag-resize').disabled = !capacity
    el('.bag-back').hidden = mode !== 'add'
    el('.bag-add span').textContent = addLabel
    el('.bag-add').disabled = mode === 'add' || unavailable()
    search.value = current.query
    const cats = [...new Set(source.map(i => catalog[i.key]?.category || '其他'))].sort((a,b) => a.localeCompare(b,'zh'))
    category.innerHTML = '<option value="">全部类别</option>' + cats.map(k => `<option>${esc(k)}</option>`).join('')
    if (!cats.includes(current.category)) current.category = ''
    category.value = current.category
    draw(false)
  }
  function draw(reset) {
    const query = current.query.trim().toLowerCase()
    filtered = source.filter(i => {
      const info = catalog[i.key] || {}
      return (!current.category || current.category === (info.category || '其他')) &&
        (!query || [i.key,info.name,info.en,info.code,info.category,i.ownerName].join(' ').toLowerCase().includes(query))
    })
    el('.bag-head span').textContent = num(filtered.length) + (mode === 'add' ? ' 种可添加物品' : ' 条记录') +
      (list.place === '8' && storageAvailable && mode !== 'add' ? ' · 容量随营地扩建变化' : '')
    if (reset) current.scroll = current.detail = 0
    const index = Math.max(0,filtered.findIndex(i => id(i) === current.selected))
    const item = filtered[index]
    current.selected = item ? id(item) : ''
    grid.replaceChildren()
    drawn = 0
    if (!item) {
      const empty = unavailable() ? '此存档暂无可用的个人仓库，请先在游戏中启用并存档。'
        : list.place === '8' ? '仓库为空，可点击左下角「添加到个人仓库」。' : '此处还没有物品'
      grid.innerHTML = `<div class="bag-empty">${icon(source.length ? 'search' : place(list.place)[1],26)}<p>${source.length ? '没有符合条件的物品' : empty}</p></div>`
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
    if (add) edit('add','添加数量',1,1,999999999)
    else {
      if (i.canEditQuantity) edit('quantity','持有数量',i.quantity,1,999999999)
      if (i.maxEnchant > 0) edit('enchant','强化等级',i.enchantLevel ?? 0,0,i.maxEnchant)
      if (i.maxEnchant > 0 || i.source === 'Equipment' || (i.endurance > 0 && i.endurance < 65535))
        edit('durability','耐久度',i.endurance,0,65535)
      if (i.sockets > 0) edit('sockets','已开插槽',i.unlocked,0,i.sockets)
    }
    details.innerHTML = `<div class="bag-label">${add?'物品预览':'物品详情'}<span>#${i.key}</span></div>
      <div class="bag-hero">
        <div class="bag-art">${art(i.key,45)}</div>
        <div><h3>${esc(title)}</h3><span>${esc(info.category || '其他')}</span>
        ${i.enchantLevel ? `<strong> +${i.enchantLevel}</strong>` : ''}</div>
      </div>
      ${info.description ? `<p class="bag-desc">${esc(info.description)}</p>` : ''}
      <div class="bag-meta">${add ?
        place(target)[0] + ' · 已有 ' + num(held) + ' 件' + (info.maxStack === 1 ? ' · 每件占一格' : '') :
        esc([place(location(i))[0], i.ownerName || (i.storeKey ? '商店 #' + i.storeKey : ''), '× ' + num(i.quantity)].filter(Boolean).join(' · '))}</div>
      ${!add && !i.canEditQuantity ? '<p class="bag-note">佣兵物品不支持修改数量或删除。</p>' : ''}
      ${add && target === '8' ? '<p class="bag-note">请核对游戏中已解锁的仓库格数，编辑器仅检查最高容量。</p>' : ''}
      ${controls.map(c => `<form class="bag-edit" data-op="${c.op}">
        <div class="bag-edit-label">${c.label}${c.max < 999999999 ? `<small>上限 ${num(c.max)}</small>` : ''}</div>
        <div class="bag-line">
          <button type="button" data-step="-1" aria-label="减少${c.label}">${icon('minus',15)}</button>
          <input type="number" required step="1" min="${c.min}" max="${c.max}" value="${esc(String(c.value))}" aria-label="${c.label}">
          <button type="button" data-step="1" aria-label="增加${c.label}">${icon('plus',15)}</button>
          <button type="submit" class="primary">${add?'添加':'应用'}</button>
        </div></form>`).join('')}
      <div class="bag-gems"></div>
      ${add ? '' : `<div class="bag-actions">
        <button class="ghost bag-raw">${icon('database',16)}查看字段</button>
        ${i.canEditQuantity ? `<button class="ghost bag-delete">${icon('trash-2',16)}删除</button>` : ''}
      </div>`}`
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
        if (c.op === 'sockets' && i.gems.slice(value).some(Boolean)) return toast('请先移除即将关闭的插槽中的齿轮。')
        if (c.op === 'quantity' && info.maxStack === 1 && value > 1 && i.bag !== 10 &&
            !await confirmBox('复制物品', '此物品无法堆叠，将额外创建 ' + num(value - 1) + ' 件。','确认复制')) return
        if (add) pending = {key:i.key, place:target}
        apply.disabled = true
        const label = add ? '添加到' + place(target)[0] : place(target)[0] + ' · 修改' + c.label
        try { await change(c.op,add ? {key:i.key,value,bag:Number(target)} : {index:i.index,value},label + ' · ' + title) }
        finally { pending = null; sync() }
      })
      sync()
    }
    if (!add) {
      click('.bag-raw', async () => raw(await api('itemPath',{index:i.index})))
      if (i.canEditQuantity) click('.bag-delete', async () => {
        if (await confirmBox('删除物品',`将从${place(location(i))[0]}中删除「${title}」× ${num(i.quantity)}。删除任务物品可能影响剧情。`,'确认删除'))
          await change('delete',{index:i.index},place(target)[0] + ' · 删除物品 · ' + title)
      })
      if (i.unlocked > 0 && i.sockets > 0) gems(i,el('.bag-gems')).catch(err => toast(err.message))
    }
    details.scrollTop = current.detail
  }

  async function gems(i,host) {
    const position = current.detail
    const fits = await api('gemKeys',{key:i.key})
    if (!host.isConnected) return
    const options = fits.filter(k => catalog[k]?.category === '阿比斯齿轮').sort((a,b) => name(a).localeCompare(name(b),'zh'))
    host.innerHTML = `<div class="bag-edit-label">${icon('gem',15)}阿比斯齿轮</div>
      ${i.gems.map((key,n) => `<label><span>${key ? art(key) : n + 1}</span>
      <select aria-label="插槽 ${n+1}"><option value="0">空插槽</option>${[...new Set([key,...options])].filter(Boolean).map(k =>
        `<option value="${k}" ${key === k?'selected':''}>${esc(name(k))} · ${k}</option>`).join('')}</select></label>`).join('')}
      <button disabled>应用齿轮</button>`
    const selects = [...host.querySelectorAll('select')], apply = $('button',host)
    const values = () => selects.map(s => Number(s.value))
    selects.forEach((s,n) => s.addEventListener('change', () => {
      s.previousElementSibling.innerHTML = Number(s.value) ? art(s.value) : n+1
      apply.disabled = values().every((v,j) => v === i.gems[j])
    }))
    bind(apply,'click',() => change('gems',{index:i.index,gems:values()},place(location(i))[0] + ' · 修改齿轮 · ' + name(i.key)))
    if (position > details.scrollTop) details.scrollTop = position
  }
  setup()
}
