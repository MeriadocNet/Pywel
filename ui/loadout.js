import { $, esc, icon, api, json, change, dialog, confirmBox, state, openTab } from './app.js'
import { t, english } from './i18n.js'
import { itemIndex, itemQuery } from './item-search.js'
import { riskLabel, riskReason } from './item-risk.js'
import { gearSummary, customize } from './gear.js'
import { abilityPanel, bindAbilities, bindWorker, chooseCompanion, personMatches, personName,
  removal, removeCompanion, role, trialNotice, workerInfo } from './companions.js'

let view = {}
const mercenary = a => a.group === 'mercenary'
const trialLabel = mode => mode === 'npc' ? t('NPC 试穿','NPC trial') : t('跨角色','Cross-character')
const trialWarning = mode => mode === 'npc'
  ? t('这件服装来自 NPC。游戏可能将其标为损坏或不可穿戴，没有可用的玩家模型。','This NPC piece may be marked as damaged or non-wearable, without a player model.')
  : t('此装备不在该角色的适配名单中。','This item is outside the character’s supported gear list.')
const identity = a => a.group + '/' + a.key + '/' + a.number
const title = (name,entry) => name(entry.key) + (entry.enchantLevel ? ' +' + entry.enchantLevel : '')
const container = bag => bag === 8 ? t('个人仓库','Personal Storage') : t('随身背包','Inventory')
const short = value => `<span class="eq-text" title="${esc(value)}">${esc(value)}</span>`
const count = a => a.slots.filter(s => s.item).length + ' / ' + a.slots.length
const categories = () => [
  [t('可操作角色','Heroes'), 'swords', ['hero']],
  [t('坐骑','Mounts'), 'shield', ['horse','special','dedicated','experimental']],
  [t('宠物','Pets'), 'heart', ['pet']],
  [t('佣兵','Mercenaries'), 'user-round', ['mercenary']],
  [t('马车','Wagons'), 'boxes', ['wagon']],
  [t('船只','Ships'), 'waves', ['ship']]
]
function sections(a) {
  if (mercenary(a)) return a.slots.length ? [[t('佣兵外观','Mercenary outfit'),a.slots]] : []
  if (a.group !== 'hero') return [[t('装备栏','Equipment'),a.slots]]
  return [
    [t('武器与工具','Weapons & tools'),[0,1,2,12,13,14]],
    [t('防具与外观','Armor & attire'),[3,4,5,6,16,17,18,19]],
    [t('饰品与提灯','Accessories & lantern'),[7,8,9,10,11,15]],
    [t('特殊与备用','Special & reserve'),[20,21,22,23,24]]
  ].map(([label,ids]) => [label,ids.map(n => a.slots.find(s => s.slot === n)).filter(Boolean)])
}

async function editStats(actor, name, base) {
  const revision = state.doc.revision
  const def = t('游戏默认','Game default')
  const answer = dialog(t('编辑属性','Edit attributes') + ' · ' + name,
    `<div class="eq-fields">
      <label>${t('自定义名称','Custom name')}<input maxlength="64" name="alias" value="${esc(actor.name)}" placeholder="${esc(base)}"></label>
      ${actor.stats.map(s => `<label>${esc(s.label)}<input name="${s.id}" inputmode="numeric" maxlength="19" value="${esc(s.value)}" placeholder="${def}"></label>`).join('')}
      <small role="status"></small>
    </div><p class="eq-tip">${t('这里显示存档原值，游戏可能会重新计算。清空某一项即可恢复默认值。','These are raw save values. The game may recalculate them. Clear a field to restore its default.')}</p>`,
    [['',t('取消','Cancel')],['apply',t('应用修改','Apply changes'),'primary']], 'settings-2')
  const form = $('#modal .eq-fields'), apply = $('#modal [data-close=apply]')
  const data = {number:actor.number,key:actor.key,action:'stats'}
  function validate() {
    const alias = $('input[name=alias]',form).value.trim()
    if (alias !== actor.name) data.name = alias
    else delete data.name
    data.stats = {}
    let error = ''
    for (const s of actor.stats) {
      const field = $('input[name='+s.id+']',form)
      const value = field.value.trim()
      // Keep 64-bit fields as decimal strings across the WebView boundary.
      const bounded = actor.levels?.length && s.id==='level'
      const min = bounded ? 1 : s.min, max = bounded ? actor.levels.length : s.max
      const ok = value===s.value || !value || (/^\d+$/.test(value) && BigInt(value) >= BigInt(min) && BigInt(value) <= BigInt(max))
      field.setAttribute('aria-invalid',String(!ok))
      if (!ok) error ||= s.label + ' · ' + min + ' – ' + max
      else if (value !== s.value) data.stats[s.id] = value ? BigInt(value).toString() : ''
    }
    if (actor.levels?.length && data.stats.level!==undefined && data.stats.exp===undefined) {
      data.stats.exp = ''
    }
    $('small',form).textContent = error || (data.stats.exp==='' && data.stats.level!==undefined ?
      t('更改等级将清空当前级经验。','This level change resets current experience.') : '')
    apply.disabled = !!error || (data.name === undefined && !Object.keys(data.stats).length)
  }
  form.oninput = validate
  validate()
  if (await answer === 'apply' && !apply.disabled && revision === state.doc.revision)
    await change(mercenary(actor)?'editMercenary':'editAnimal',data,name + t(' · 编辑属性',' · Edit attributes'))
}

export async function loadout(root) {
  const [heroes,animals,inventory,local,people,rosterData,workers,abilities,knowledge] = await Promise.all([
    api('equipment'),api('animals'),api('inventory'),json('items'),json('characters'),
    api('animalRoster'),api('mercenaries'),api('animalSkills'),json('knowledge')
  ])
  const actors = [...heroes,...animals,...workers.members]
  const skillInfo = new Map(abilities.map(a=>[a.number,a]))
  const {catalog,byKey} = itemIndex(local,state.config,english())
  const name = k => catalog[k]?.name || catalog[k]?.code || '#' + k
  function art(k,size=26) {
    const path = catalog[k]?.icon
    return /^catalog\/icons\/\d+\.webp$/.test(path)
      ? `<img alt="" loading="lazy" draggable="false" src="https://catalog.pywel.local/${path.slice(8)}">`
      : icon('package',size)
  }
  const base = a => personName(people,a.key)
  const label = a => a.name || base(a)
  const path = state.doc.file.path
  if (view.path !== path) view = {path,bag:2}
  let focus = false
  if (state.vehicleTarget) {
    const a = actors.find(a=>a.number===state.vehicleTarget)
    if (a) { view={path,actor:identity(a),bag:2}; focus=true }
    delete state.vehicleTarget
  }
  if (view.adding) {
    const added = actors.find(a => a.key === view.adding.key && !view.adding.before.has(a.number))
    if (added) {
      view = {path,bag:view.bag,actor:identity(added)}
      focus = true
    } else delete view.adding
  }
  if (!actors.some(a=>identity(a)===view.actor)) {
    const replacement = actors.find(a=>a.group===view.actor?.split('/')[0]) || actors[0]
    view = {path,bag:view.bag,actor:replacement && identity(replacement)}
    focus = true
  }
  if (!state.doc.storageAvailable) view.bag = 2
  root.innerHTML = `<div class="eq-page"><aside class="eq-roster">
    <label class="cp-find">${icon('search',15)}<input type="search" value="${esc(view.search)}" placeholder="${t('搜索伙伴或编号','Find companion or ID')}"></label>
    <div class="cp-members"></div></aside><section class="eq-board"></section><aside class="eq-detail"></aside></div>`
  const roster = $('.eq-roster',root), board = $('.eq-board',root), panel = $('.eq-detail',root)
  let actor,slot
  const members = $('.cp-members',roster)
  $('.cp-find input',roster).oninput = event => {
    view.search = event.target.value
    view.scrollRoster = 0
    drawRoster()
  }
  function drawRoster() {
    members.innerHTML = categories().map(([heading,glyph,groups]) => {
      const group = actors.filter(a => groups.includes(a.group))
      if (!group.length && groups.includes('ship') && !state.config.dlc) return ''
      const counts = new Map()
      for (const a of group) counts.set(label(a),1+(counts.get(label(a))||0))
      const kind = groups[0]
      const add = ['horse','pet','mercenary','wagon','ship'].includes(kind)
      const visible = group.filter(a=>personMatches(people,a,view.search || ''))
      const action = kind==='mercenary' ? t('招募','Recruit') : t('添加','Add')
      return `<h3>${icon(glyph,16)}${heading}<small>${group.length}</small>
        ${add?`<button class="cp-add" data-add="${kind}" title="${action} ${heading}" aria-label="${action} ${heading}">${icon('plus',15)}${action}</button>`:''}</h3>` + (visible.length ? visible.map(a => {
        const level = a.stats?.find(s => s.id === 'level')?.value
        const same = counts.get(label(a)) > 1
        const sub = [a.experimental && t('实验性','Experimental'),same && '…' + a.number.slice(-6), mercenary(a) ? role(a) : a.main ? (a.group === 'hero' ? t('主控','Active') : t('当前','Main')) : '',
          a.name ? base(a) : '',level && 'Lv. ' + level,a.dead ? t('已死亡','Dead') : ''].filter(Boolean)
        return `<button data-actor="${actors.indexOf(a)}" aria-pressed="${a===actor}" title="${esc(label(a))} ${esc(a.number)}">
          <span>${short(label(a))}<small>${esc(sub.join(' · ') || t('已装备 ','Equipped ') + count(a))}</small></span>
          ${icon(a.readOnly ? 'lock' : 'chevron-right',16)}</button>`
      }).join('') : `<p>${view.search ? t('无匹配结果','No matches') : add ? t('尚未登记','None registered') : t('在游戏中取得并保存后显示。','Appears after you acquire one and save in game.')}</p>`)
    }).join('')
    roster.onscroll = () => {view.scrollRoster = roster.scrollTop}
    roster.scrollTop = view.scrollRoster || 0
    if (focus) {
      $('[data-actor][aria-pressed=true]',roster)?.scrollIntoView?.({block:'nearest'})
      focus = false
    }
  }
  function drawBoard() {
    const animal = actor.group !== 'hero'
    const worker = mercenary(actor)
    const vehicle = ['wagon','ship'].includes(actor.group)
    const record = removal(actor,rosterData)
    const skill = skillInfo.get(actor.number)
    const reset = worker && actor.slots.some(s=>s.item) && !actor.slots.some(s=>s.item && s.readOnly)
    board.innerHTML = `<div class="eq-heading">
      <div><small>${esc(animal ? base(actor) + ' · ' + actor.number : t('角色装备','Hero equipment'))}</small>
      <h2>${short(label(actor))}</h2></div>
      ${actor.slots.length?`<span>${worker ? t('外观','Looks') : t('已装备','Equipped')} <b>${count(actor)}</b></span>`:''}
      ${animal && !actor.readOnly ? `<button class="primary eq-edit">${icon('settings-2',16)}${t('编辑属性','Edit attributes')}</button>` : ''}
    </div>
    ${actor.experimental ? `<p class="cp-trial">#${actor.key} · ${esc(trialNotice(actor.group==='experimental'))}</p>` : ''}
    ${record || reset || vehicle ? `<div class="cp-actions">
      ${record?.blocked ? `<small>${icon('lock',13)} ${esc(record.blocked)}</small>` : ''}
      ${vehicle ? `<button class="cp-cargo">${icon('boxes',15)}${t('管理货舱','Manage cargo')}</button>` : ''}
      ${reset ? `<button class="cp-reset">${icon('rotate-ccw',15)}${t('复原外观','Reset outfit')}</button>` : ''}
      ${record && !actor.readOnly ? `<button class="cp-remove" ${record.blocked?'disabled':''}>${icon('trash-2',14)}${worker ? t('解雇','Dismiss') : t('删除','Remove')}</button>` : ''}
    </div>` : ''}
    ${actor.readOnly && !record ? `<p>${t('请切换到未知征途模式后编辑。','Switch to DLC mode to edit.')}</p>` : ''}
    ${animal ? `<div class="eq-stats">${actor.stats.map(s => `<div><small>${esc(s.label)}</small>${short(s.value || t('默认','Default'))}</div>`).join('')}</div>` : ''}
    ${worker ? workerInfo(actor,knowledge) : abilityPanel(actor,skill,name,art)}
    ${!actor.slots.length && !worker ? `<p>${t('此记录没有可识别的装备栏。','No recognized equipment slots for this record.')}</p>` : ''}
    ${sections(actor).map(([heading,slots]) => `<h3>${heading}</h3><div class="eq-grid">${slots.map(s =>
      `<button data-slot="${s.slot}" aria-pressed="${s===slot}">
        <span class="eq-art ${s.item?'':'vacant'}">${s.item ? art(s.item.key) : icon(s.readOnly ? 'lock' : 'plus',18)}</span>
        <span><small>${s.readOnly ? icon('lock',12) : ''}${esc(s.label)}${s.required && !s.readOnly?' *':''}${s.npcWorn || s.crossWorn ? ' · '+trialLabel(s.npcWorn?'npc':'cross'):''}</small>
        ${short(s.item ? title(name,s.item) : t('未装备','Empty'))}</span>
      </button>`).join('')}</div>`).join('')}`
    if (vehicle) $('.cp-cargo',board).onclick = () => {
      state.freightTarget = 'v'+actor.number
      return openTab('freight')
    }
    if (worker) bindWorker(board,actor,label(actor),knowledge)
    if (skill) bindAbilities(board,actor,skill,label(actor),name)
    const remove = $('.cp-remove',board), restore = $('.cp-reset',board)
    if (remove) remove.onclick = () => removeCompanion(actor,record,label(actor))
    if (restore) restore.onclick = async () => {
      const title = t('复原外观','Reset outfit')
      if (await confirmBox(title,label(actor) + t(' · 移除全部自定义外观，保留玩家装备。',' · Clear all custom looks. Your gear stays in place.')))
        await change('editMercenary',{key:actor.key,number:actor.number,action:'reset'},label(actor)+' · '+title)
    }
    const edit = $('.eq-edit',board)
    if (edit) edit.onclick = () => editStats(actor,label(actor),base(actor))
    board.onscroll = () => {view.scrollBoard = board.scrollTop}
    board.scrollTop = view.scrollBoard || 0
  }
  async function equip(next) {
    const previous = slot.item
    const mode = next && view.scope
    const risks = mode ? [trialWarning(mode),t('可能无法显示、动作异常、被移除或无法读档。请先备份，保存至新槽位测试。','The model or animations may fail. The game may remove the item or reject the save. Back up and test in a new slot.')] : []
    const flags = mode === 'npc' ? {npcTrial:true} : mode === 'cross' ? {crossHero:true} : {}
    if (mercenary(actor)) {
      const title = mode ? t('跨角色应用外观','Apply cross-character look') : next ? t('应用外观','Apply look') : t('移除外观','Clear look')
      const note = [label(actor)+' · '+slot.label,next && name(next.key),
        next?.number ? t('复制该物品的外观及染色，原件保留。','Copy the look and dyes. The original stays in place.') :
        next ? t('使用目录中的默认配色。','Use the default colors.') : '',...risks].filter(Boolean)
      if (await confirmBox(title,note.join('\n')))
        await change('editMercenary',{action:'outfit',key:actor.key,number:actor.number,slot:slot.slot,...flags,
          previous:previous?.key ?? 0,item:next?.key ?? 0,source:next?.number ?? ''},label(actor)+' · '+slot.label+' · '+title)
      return
    }
    const bag = next?.bag ?? view.bag
    const creationRisk = next && !next.number && byKey.has(next.key) && riskReason(byKey.get(next.key))
    if (creationRisk) risks.push(creationRisk, t('请先备份，并保存至新槽位。','Back up your save and test in a new slot.'))
    const action = mode ? trialLabel(mode) : !next ? t('卸下','Unequip') : next.number ? t('换装','Equip') : t('新建并装备','Create & equip')
    const note = [label(actor) + ' · ' + slot.label,
      (previous ? title(name,previous) : t('空栏','Empty')) + ' → ' + (next ? title(name,next) : t('空栏','Empty')),
      next?.number && t('取自','From ') + container(bag),
      previous && t('原装备放回','Return previous item to ') + container(bag),...risks]
    if (!await confirmBox(action,note.filter(Boolean).join('\n'),creationRisk || mode==='npc' ? riskLabel() : action)) return
    const data = {number:actor.number,key:actor.key,slot:slot.slot,previous:previous?.number ?? '',
      item:next?.key ?? 0,source:next?.number ?? '',bag,...flags}
    const text = `${label(actor)} · ${slot.label} · ${action} ${title(name,next || previous)}`
    if (actor.group === 'hero') await change('wear',data,text)
    else await change('editAnimal',{...data,action:'gear'},text)
  }

  function drawPanel() {
    const outfit = mercenary(actor)
    if (!slot) {
      panel.innerHTML = `<div class="eq-focus cp-empty">${icon(outfit?'user-round':'shield',38)}
        <h3>${esc(label(actor))}</h3><p>${outfit?t('该佣兵没有可替换的外观栏位。','No outfit slots are available for this mercenary.'):t('此个体没有装备栏位。','This companion has no gear slots.')}</p></div>`
      return
    }
    const entry = slot.item, item = entry && inventory[entry.index]
    const custom = !outfit && item?.customizable && !slot.readOnly && item.number === entry.number
    const info = catalog[entry?.key] || {}
    const note = slot.note || (slot.readOnly ? t('当前装备受保护，仅供查看。','Protected equipment is view-only.') :
      slot.required ? t('必备栏位，只能替换。','Required slot. Replace only.') : '')
    const scopes = [
      {id:'',name:t('适用装备','Compatible'),owned:slot.owned,choices:slot.choices},
      {id:'cross',name:trialLabel('cross'),owned:slot.crossOwned,choices:slot.crossChoices},
      {id:'npc',name:trialLabel('npc'),owned:slot.npcOwned,choices:slot.npcChoices}
    ].filter(s=>!s.id || s.choices?.length || s.owned?.length)
    const scope = scopes.find(s=>s.id===view.scope) || scopes[0]
    view.scope = scope.id
    if (view.create === undefined) view.create = !scope.owned.length
    panel.innerHTML = `<div class="eq-focus">
      <h3>${esc(slot.label)}${entry ? `<small>#${entry.key}</small>` : ''}</h3>
      <div class="eq-item"><span class="eq-art">${entry ? art(entry.key,38) : icon('shield',30)}</span>
        <b>${esc(entry ? title(name,entry) : t('未装备','Empty'))}</b></div>
      ${slot.npcWorn || slot.crossWorn ? `<p class="eq-trial">${trialWarning(slot.npcWorn?'npc':'cross')}</p>` : ''}
      ${custom ? gearSummary(item,info,art,name) : ''}
      ${note ? `<p>${esc(note)}</p>` : ''}
      ${entry && !slot.readOnly ? `<div class="eq-return">
        <label ${outfit?'hidden':''}><span></span><select>${[2,8].filter(k => k === 2 || state.doc.storageAvailable).map(k =>
          `<option value="${k}" ${view.bag===k?'selected':''}>${container(k)}</option>`).join('')}</select></label>
        ${slot.required ? '' : `<button class="eq-off">${outfit?t('移除外观','Clear look'):t('卸下','Unequip')}</button>`}
      </div>` : ''}</div>
      ${slot.readOnly ? '' : `<div class="eq-filter">
        ${scopes.length>1 ? `<div class="eq-scopes">${scopes.map(s=>`<button data-scope="${s.id}" aria-pressed="${s===scope}">${s.name}</button>`).join('')}</div>` : ''}
        <div class="eq-switch"><button data-create="0">${t('已持有','Owned')} · ${scope.owned.length}</button>
          <button data-create="1">${outfit?t('目录','Catalog'):t('新建装备','Create')} · ${scope.choices.length}</button></div>
        <p></p>
        <label>${icon('search',15)}<input type="search" placeholder="${t('搜索适用装备名称或编号','Filter compatible gear by name or ID')}" value="${esc(view.q)}"></label>
      </div><div class="eq-options"></div>`}`
    panel.scrollTop = 0
    if (slot.readOnly) return
    if (custom) $('.gear-open',panel).onclick = async () => {
      const result = await customize({i:item,info,art,name,catalog,place:slot.label,storage:false,quantity:1,available:0})
      if (result) await change('customize',{index:item.index,attributes:result.attributes},
        label(actor) + ' · ' + slot.label + t(' · 编辑装备属性',' · Edit equipment'))
    }
    if (entry) {
      $('select',panel).onchange = e => {view.bag = Number(e.target.value)}
      if (!slot.required) $('.eq-off',panel).onclick = () => equip(null)
    }
    for (const b of panel.querySelectorAll('[data-scope]')) b.onclick = () => {
      if (b.dataset.scope === view.scope) return
      view.scope=b.dataset.scope
      view.create=undefined
      view.scrollList=0
      drawPanel()
    }
    const options = $('.eq-options',panel)
    const search = $('.eq-filter input',panel)
    function results() {
      for (const b of panel.querySelectorAll('[data-create]'))
        b.setAttribute('aria-pressed',String(Number(b.dataset.create) === Number(view.create)))
      $('.eq-filter p',panel).textContent = outfit ?
        (view.create ? t('使用默认外观，不会生成背包物品。','Use default colors without creating items.') : t('复制已持有物品的外观和染色。','Copy the look and dyes from owned gear.')) : view.create
        ? (entry ? t('新建一件装备，旧件放入所选容器。','Create an item. Previous gear goes to the selected container.') : t('从目录生成一件新装备。','Create a new item from the catalog.'))
        : t('从背包或个人仓库取用，旧件放回原容器。','Swap with Inventory or Personal Storage. Old gear returns to the source container.')
      if (entry) {
        $('.eq-return',panel).hidden = !view.create && slot.required
        $('.eq-return label span',panel).textContent = view.create ? t('旧件去向','Return to') : t('卸下至','Unequip to')
      }
      const matches = itemQuery(view.q || '')
      if (view.scope) {
        const hint = $('.eq-filter p',panel)
        hint.classList.add('eq-trial')
        hint.textContent = trialWarning(view.scope)+' '+hint.textContent
      }
      const rows = (view.create ? scope.choices.map(key => ({key})) : scope.owned)
        .filter(row => matches(row,byKey.get(row.key)))
      options.innerHTML = rows.map((row,i) => `<button data-choice="${i}">
        <span class="eq-art">${art(row.key)}</span>
        <span>${short(title(name,row))}<small>${row.equipped ? t('主控装备','Hero gear')+' · ' : row.number ? container(row.bag) + ' · ' + t('格 ','Slot ') + (inventory[row.index].slot+1) + ' · ' : ''}#${row.key}</small></span>
        ${icon(view.create ? 'plus' : 'arrow-right',16)}</button>`).join('') ||
        `<p>${view.q ? t('未找到匹配的装备。','No matches.') : view.create ? t('没有可直接创建的适用装备。','No compatible items can be created here.') :
        t('背包和个人仓库中没有适用的装备。','No compatible items in Inventory or Personal Storage.')}</p>`
      options.scrollTop = view.scrollList || 0
      options.onscroll = () => {view.scrollList = options.scrollTop}
      options.onclick = event => {
        const button = event.target.closest('[data-choice]')
        if (button) equip(rows[Number(button.dataset.choice)])
      }
    }
    for (const b of panel.querySelectorAll('[data-create]')) b.onclick = () => {
      view.create = b.dataset.create === '1'
      view.scrollList = 0
      results()
    }
    search.oninput = () => {view.q = search.value; view.scrollList = 0; results()}
    results()
  }
  function select(a,n) {
    actor = a
    slot = a.slots.find(s => s.slot === n) || a.slots[0]
    if (view.actor !== identity(a)) view.scrollBoard = 0
    if (view.actor !== identity(a) || view.slot !== slot?.slot)
      Object.assign(view,{actor:identity(a),slot:slot?.slot,scope:'',create:undefined,q:'',scrollList:0})
    drawRoster()
    drawBoard()
    drawPanel()
  }
  roster.onclick = async event => {
    const add = event.target.closest('[data-add]')
    if (add) {
      const choice = await chooseCompanion(add.dataset.add,rosterData,workers,people,actors)
      if (!choice) return
      view.adding = {key:choice.data.key,before:new Set(actors.map(a=>a.number))}
      if (!await change(choice.op,choice.data,choice.label)) delete view.adding
      return
    }
    const button = event.target.closest('[data-actor]')
    if (button) select(actors[Number(button.dataset.actor)])
  }
  board.onclick = event => {
    const button = event.target.closest('[data-slot]')
    if (button) select(actor,Number(button.dataset.slot))
  }
  if (actors.length) select(actors.find(a => identity(a) === view.actor),view.slot)
  else {
    drawRoster()
    board.innerHTML = `<p>${t('当前存档中未找到可用的角色、坐骑或宠物。','No heroes, mounts or pets found in this save.')}</p>`
  }
}
