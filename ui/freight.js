import { $, esc, icon, api, json, change, dialog, confirmBox, state, openTab } from './app.js'
import { t, english, locale } from './i18n.js'
import { confirmRisk, riskReason } from './item-risk.js'
import { itemIndex, itemQuery } from './item-search.js'
import { personName } from './companions.js'

const count = n => BigInt(n).toLocaleString(locale())
const pageSize = 72
let view = {}
function select(id,mode='held') {
  view = {path:state.doc.file.path,id,mode,query:'',row:'',limit:pageSize,scroll:0}
}

export async function freight(root) {
  const [{bags},cargo,animals,items,people] = await Promise.all([
    api('warehouses'),api('vehicleCargo'),api('animals'),json('items'),json('characters')
  ])
  const {catalog,byKey} = itemIndex(items,state.config,english())
  const title = k => catalog[k]?.name || catalog[k]?.code || '#'+k
  const art = (k,size) => {
    const path = catalog[k]?.icon
    return /^catalog\/icons\/\d+\.webp$/.test(path)
      ? `<img loading="lazy" alt="" width="${size}" height="${size}" src="https://catalog.pywel.local/${path.slice(8)}">`
      : icon('package',size*.65)
  }
  const bagName = k => bags.find(b=>b.bag===k)?.label || '#'+k
  const stores = bags.filter(b=>b.present).map(b=>({...b,id:'b'+b.bag,glyph:b.bag===2?'backpack':'archive'}))
  const missing = bags.filter(b=>b.canCreate)
  const holds = cargo.vehicles.map(v=>{
    const a = animals.find(a=>a.number===v.number && a.key===v.key)
    const ship = a?.group==='ship'
    return {...v,id:'v'+v.number,vehicle:true,label:a?.name || personName(people,v.key),
      type:ship?t('船只','Ship'):t('马车','Wagon'),glyph:ship?'waves':'boxes',
      rows:v.items,total:v.capacity,choices:cargo.choices,limits:v.limits}
  })
  const all = [...stores,...holds]
  if (state.freightTarget) {
    select(state.freightTarget)
    delete state.freightTarget
  }
  if (view.path!==state.doc.file.path || !all.some(b=>b.id===view.id))
    select(stores.find(b=>b.bag===8)?.id || all[0]?.id)
  const el = s => $(s,root)
  const rail = entries => entries.map(b=>`<button data-place="${b.id}" title="${esc(b.label)}">
    ${icon(b.glyph,16)}<span>${esc(b.label)}${b.vehicle?`<small>${b.type} · #${b.number}</small>`:''}</span>
    <em>${b.readOnly? t('只读','View'): b.vehicle?b.used+'/'+b.total:b.used}</em></button>`).join('')
  root.innerHTML = `<div class="ft-layout"><aside class="ft-rail">
    <h3>${t('背包与仓库','Inventory & storage')}</h3>${rail(stores)}
    <button class="ft-create" ${missing.length?'':'disabled'}>${icon('plus',15)}${missing.length?t('添加仓库','Add storage'):t('已登记全部仓库','All stores registered')}</button>
    <h3>${t('载具货舱','Cargo holds')}</h3>${rail(holds)}
    <button class="ft-vehicles">${icon('shield',15)}${t('添加与管理载具','Manage vehicles')}</button>
  </aside><section class="ft-main"></section><aside class="ft-detail"></aside></div>`
  el('.ft-vehicles').onclick = () => openTab('loadout')
  el('.ft-create').onclick = async () => {
    const ask = dialog(t('添加仓库','Add storage'),`<p>${t('每种仓库只能登记一次。实际可用容量和访问条件仍取决于游戏进度。','Each type can be registered once. In-game capacity and access depend on progression.')}</p>
      <select id="ft-create" aria-label="${t('仓库类型','Storage type')}">${missing.map(b=>`<option value="${b.bag}">${esc(b.label)}</option>`).join('')}</select>`,
      [['',t('取消','Cancel')],['apply',t('登记仓库','Register storage'),'primary']],'archive')
    const field = $('#ft-create')
    if (await ask!=='apply') return
    const bag = Number(field.value)
    state.freightTarget = 'b'+bag
    try { await change('editWarehouse',{action:'create',bag},t('添加仓库','Register storage')+' · '+bagName(bag)) }
    finally { delete state.freightTarget }
  }
  for (const node of root.querySelectorAll('[data-place]')) node.onclick = () => {
    select(node.dataset.place)
    show()
  }
  function show() {
    const b = all.find(b=>b.id===view.id)
    if (!b) {
      el('.ft-main').innerHTML = `<div class="empty">${t('此存档没有已登记的容器。','No containers registered in this save.')}</div>`
      return
    }
    for (const node of root.querySelectorAll('[data-place]')) node.setAttribute('aria-pressed',String(node.dataset.place===b.id))
    el('[aria-pressed=true]').scrollIntoView({block:'nearest'})
    const vehicle = b.vehicle, held = view.mode==='held', load = view.mode==='load'
    const tabs = [['held',t('当前物品','Contents')]]
    if (!b.blocked) {
      tabs.push(['add',t('添加物品','Add items')])
      if (vehicle) tabs.push(['load',t('从仓库装货','Load cargo')])
    }
    const hint = b.blocked || (vehicle ? t('每次可装一叠。卸货时移出整条记录。','Load one stack at a time. Unloading moves the entire entry.') :
      b.bag===2 ? t('在背包页面调整容量或自定义装备。','Adjust capacity or customize gear in Inventory.') :
      t(`初始 ${b.initial} 格。此处显示容量上限，游戏内可用格数随进度变化。`,
        `Starts at ${b.initial} slots. The maximum is shown here. Available space depends on progress.`))
    el('.ft-main').innerHTML = `<header>
      <div><h2>${esc(b.label)}</h2>${vehicle?`<button class="ft-gear">${icon('shield',15)}${t('属性与装备','Gear & stats')}</button>`:''}
      <strong>${b.used} / ${b.total || '—'}</strong></div>
      <progress value="${b.used}" max="${b.total || 1}" aria-label="${t('已用格数','Used slots')}"></progress>
      <small>${esc(hint)}</small></header>
      <div class="ft-controls">${tabs.map(([id,text])=>`<button data-mode="${id}" aria-pressed="${id===view.mode}">${text}</button>`).join('')}</div>
      <label>${icon('search',16)}<input type="search" aria-label="${t('搜索物品','Search items')}" placeholder="${t('搜索名称、类别或 #编号','Name, category or #ID')}" value="${esc(view.query)}"><output></output></label>
      <div class="ft-scroll"></div>`
    if (vehicle) el('.ft-gear').onclick = () => {state.vehicleTarget=b.number;return openTab('loadout')}
    for (const node of root.querySelectorAll('[data-mode]')) node.onclick = () => {
      select(b.id,node.dataset.mode)
      show()
      el('input').focus()
    }
    const list = el('.ft-scroll'), detail = el('.ft-detail')
    const rows = held ? b.rows : load ? cargo.sources : b.choices.map(key=>({key}))
    const uid = r => [r.key,r.number,r.slot,r.bag].join('/')
    const qty = r => r.quantity ?? r.value
    const max = r => held ? r.max : Math.min(load?Number(r.value):Infinity,b.limits[r.key] || 0)
    let filtered
    function draw() {
      const match = itemQuery(view.query)
      filtered = rows.filter(r=>match(r,byKey.get(r.key)))
      el('output').textContent = count(filtered.length)
      const batch = filtered.slice(0,view.limit)
      const selected = batch.find(r=>uid(r)===view.row) || batch[0]
      list.innerHTML = batch.map((r,i)=>{
        const info = load ? bagName(r.bag) : catalog[r.key]?.category
        return `<button data-row="${i}">${art(r.key,38)}<span>${esc(title(r.key))}<small>${esc(info)} · #${r.key}</small></span>
          <em>${qty(r)!=null?'× '+count(qty(r)):max(r)?icon('plus',15):'—'}</em></button>`
      }).join('') || `<div class="empty">${icon('package',32)}${view.query?t('没有匹配的物品','No matches'):
        held?t('此处暂无物品','This container is empty'):t('暂无兼容的物品','No compatible items')}</div>`
      if (filtered.length>batch.length) {
        list.insertAdjacentHTML('beforeend',`<button class="ft-more">${t('显示更多','Show more')} · ${filtered.length-batch.length}</button>`)
        el('.ft-more').onclick = () => {view.limit+=pageSize;draw()}
      }
      list.scrollTop = view.scroll
      if (selected) inspect(selected)
      else detail.innerHTML = `<div class="empty">${icon('boxes',33)}${t('选择物品查看详情','Select an item')}</div>`
    }
    list.onscroll = () => { view.scroll=list.scrollTop }
    list.onclick = e => {
      const node = e.target.closest('[data-row]')
      if (node) inspect(filtered[Number(node.dataset.row)])
    }
    el('input').oninput = e => {
      Object.assign(view,{query:e.target.value,scroll:0,limit:pageSize,row:''})
      draw()
    }
    function inspect(r) {
      view.row = uid(r)
      for (const node of list.querySelectorAll('[data-row]')) node.setAttribute('aria-pressed',String(filtered[node.dataset.row]===r))
      const key = r.key, name = title(key), ceiling = max(r)
      const note = b.blocked || r.blocked || r.note || (!held && !ceiling ?
        t('空间不足或无法合并现有物品。','Not enough space or the existing stack cannot be merged.') : '')
      const edit = !note && (!held || (vehicle ? ceiling>1 : r.canEdit))
      const remove = !note && held && (vehicle || r.canDelete)
      const targets = !note && held ? r.targets : []
      const submit = held?t('修改数量','Set quantity'):load?t('装货','Load cargo'):t('添加物品','Add item')
      const move = vehicle?t('卸货至','Unload to'):t('移动至','Move to')
      const del = t('删除物品','Remove item')
      detail.innerHTML = `<div class="ft-art">${art(key,68)}</div><h2>${esc(name)}</h2>
        <small>${esc(catalog[key]?.category)} · #${key}</small>
        ${held || load ? `<p>${esc(load?bagName(r.bag):b.label)} · ${t('栏位','Slot')} ${r.slot}　× ${count(qty(r))}</p>`:''}
        ${note ? `<p class="ft-note">${esc(note)}</p>`:''}
        ${edit ? `<form><label>${t('数量','Quantity')}<small>1 – ${count(ceiling)}</small></label>
          <input aria-label="${t('数量','Quantity')}" type="number" min="1" max="${ceiling}" step="1" value="${held?qty(r):1}" required>
          <button class="primary">${submit}</button></form>`:''}
        ${targets.length?`<div class="ft-transfer"><select aria-label="${move}">${targets.map(k=>`<option value="${k}">${esc(bagName(k))}</option>`).join('')}</select>
          <button>${move} · × ${count(qty(r))}</button></div>`:''}
        ${remove?`<button class="ft-remove ghost">${del}</button>`:''}`
      const save = (action,props,label) => {
        const data = vehicle ? {key:b.key,number:b.number,item:key,...(held || load ? {source:r.number,slot:r.slot}:{})} :
          {bag:b.bag,key,...(held?{number:r.number}:{})}
        return change(vehicle?'editCargo':'editWarehouse',{...data,action,...props},`${label} · ${name} · ${b.label}`)
      }
      if (edit) {
        const input = $('input',detail)
        input.oninput = () => { $('form button',detail).disabled = !input.validity.valid || held && input.value===String(qty(r)) }
        input.oninput()
        $('form',detail).onsubmit = async e => {
          e.preventDefault()
          if ($('form button',detail).disabled) return
          const row = byKey.get(key), value = input.valueAsNumber
          const extra = held ? value-Number(qty(r)) : value
          if (!load && extra>0 && riskReason(row) && !await confirmRisk(row,name,extra,b.label)) return
          return save(held?'quantity':load?'load':'add',
            {value,...(load?{bag:r.bag}:{})},submit+' × '+value)
        }
      }
      if (targets.length) $('.ft-transfer button',detail).onclick = () => {
        const target = Number($('select',detail).value)
        return save(vehicle?'unload':'move',vehicle?{bag:target}:{target},move+' '+bagName(target))
      }
      if (remove) $('.ft-remove',detail).onclick = async () => {
        if (await confirmBox(del,`${b.label} · ${name} × ${count(qty(r))}`,del))
          await save(vehicle?'delete':'remove',{},del)
      }
    }
    draw()
  }
  show()
}
