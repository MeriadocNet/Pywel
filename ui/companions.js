import { $, esc, icon, change, dialog, confirmBox, state } from './app.js'
import { t, english } from './i18n.js'

export function role(member) {
  const roles = {70:['近战','Melee'],71:['远程','Ranged'],72:['劳工','Worker'],73:['客座劳工','Guest worker'],74:['商店雇员','Shop staff']}
  return t(...(roles[member.type] || ['佣兵','Mercenary']))
}
export const personName = (people,key) => (english() && people[key]?.en) || people[key]?.name || people[key]?.en || '#' + key
const clean = value => String(value ?? '').normalize('NFKC').toLowerCase().replace(/[\s\p{P}\p{S}]/gu,'')
export function personMatches(people,actor,word) {
  if (!word.trim()) return true
  word = word.normalize('NFKC').trim()
  if (/^#\s*\d+$/.test(word)) return Number(word.slice(1)) === actor.key
  const p = people[actor.key]
  const text = [actor.name,p?.name,p?.en,actor.key,actor.number,actor.group==='mercenary' ? role(actor) : '',
    (actor.group==='experimental' || actor.experimental) ? '实验性坐骑 experimental mounts' : '',
    actor.key===60007 ? '黄金之星 Golden Star Goldstar Boss_Marni_GolemDragon_60007' : ''].map(clean).join('|')
  return word.split(/\s+/).every(w => text.includes(clean(w)))
}

export const trialNotice = boss => boss ?
  t('黄金之星是首领角色，没有常规坐骑登记、装备栏或骑乘技能数据。这里只能试写伙伴记录，游戏可能忽略记录或无法读档。',
    'Golden Star is a boss with no standard mount registration, gear slots or riding skills. This only adds a trial roster record. The game may ignore it or fail to load the save.') :
  t('此坐骑未列入常规登记名单。游戏可能不允许召唤或骑乘，也可能在保存时移除记录。',
    'This mount is outside the standard roster. The game may prevent summoning or riding it, or remove the entry when saving.')

export async function chooseCompanion(kind,roster,workers,people,actors) {
  const hire = kind === 'mercenary'
  const vehicle = kind==='ship' || kind==='wagon'
  const action = vehicle ? (kind==='ship'?t('添加船只','Add ship'):t('添加马车','Add wagon')) : hire ? t('招募佣兵','Recruit worker') : kind === 'pet' ? t('添加宠物','Add pet') : t('添加坐骑','Add mount')
  const groups = hire ? [{group:kind,choices:workers.recruits.map(key=>({key}))}] :
    roster.groups.filter(g => vehicle ? g.group===kind : kind === 'pet' ? g.group === 'pet' : ['horse','special','experimental'].includes(g.group))
  const all = groups.flatMap(g => g.choices.map(c => ({...c,group:g.group,blocked:g.blocked})))
  const names = {horse:t('马匹','Horses'),special:t('特殊坐骑','Special mounts'),experimental:t('实验性坐骑','Experimental mounts')}
  const trials = groups.find(g=>g.group==='experimental')?.choices.length || 0
  const note = vehicle ? t('将登记未召唤的载具。不会解锁相关剧情、车站或港口。','Register an unsummoned vehicle. Quests, stables and harbors remain unchanged.') : hire ? (state.config.dlc ?
      t(`已招募客座劳工 ${workers.count} / ${workers.limit}。灰色 0 号不占用该名额。`,`Guest workers hired ${workers.count} / ${workers.limit}. Grey-0 is exempt.`) :
      t('本体可招募灰色 0 号。节庆客座劳工需要未知征途。','Grey-0 is available in the base game. Festival recruits require the DLC.')) :
    groups.some(g => g.firstPet) ? t('首次登记的宠物将出现在主世界存档中的玩家位置。','The first pet will spawn at the saved player location in the main world.') :
    t('已拥有的唯一伙伴会从候选名单中隐藏。','Unique companions you already own are excluded.')
  if (!all.length || groups.every(g=>g.blocked)) {
    await dialog(action,`<p>${esc(groups.find(g=>g.blocked)?.blocked || t('当前存档没有可添加的伙伴。','No companions available for this save.'))}</p>`)
    return
  }
  const answer = dialog(action,`<div class="cp-pick">
    <div class="cp-query"><input type="search" placeholder="${t('搜索中文名、英文名或 #编号','Chinese or English name, or #ID')}">
    ${groups.length>1 ? `<select aria-label="${t('坐骑类型','Mount type')}"><option value="">${t('全部类型','All types')}</option>
      ${groups.map(g=>`<option value="${g.group}">${names[g.group]}${g.group==='experimental'?' ('+trials+')':''}</option>`).join('')}</select>` : ''}</div>
    <small class="cp-hint">${esc(note)}</small><div class="cp-list"></div><div class="cp-summary"></div>
    </div>`,[['',t('取消','Cancel')],['apply',action,'primary']],hire?'user-round':'plus')
  const root = $('#modal .cp-pick'), search = $('input',root), type = $('select',root), list = $('.cp-list',root)
  const apply = $('#modal [data-close=apply]')
  let selected, rows
  const refresh = () => {
    apply.disabled = !selected || !!selected.blocked
    const trial = selected?.group==='experimental'
    const hint = $('.cp-hint',root)
    hint.classList.toggle('cp-trial',trial)
    hint.textContent = trial ? trialNotice(selected.kind==='experimental') : trials ?
      t('可在类型菜单筛选实验性坐骑。已登记的唯一坐骑不重复列出。',
        'Use the type filter for experimental mounts. Unique mounts you already own are hidden.') : note
    apply.textContent = trial ? t('试加坐骑','Try adding') : action
    $('.cp-summary',root).textContent = (selected?.blocked || (selected ? personName(people,selected.key)+' · #'+selected.key :
      t('请选择要添加的个体','Select a companion'))) + '　' + rows.length + ' / ' + all.length
  }
  function draw() {
    rows = all.filter(c=>(!type?.value || c.group === type.value) && personMatches(people,c,search.value))
    if (!rows.includes(selected)) selected = undefined
    list.innerHTML = rows.map(c=>{
      const owned = actors.filter(a=>a.key===c.key).length
      const trial = c.group==='experimental'
      const details = [names[c.group], trial && (c.kind==='experimental'?t('首领角色','Boss'):names[c.kind]),
        c.noSlots && t('无装备栏','No gear slots'),c.gear?.length && t('自带装备 ','Starting gear ') + c.gear.length,c.unique && t('唯一','Unique'),owned && t('已有 ','Owned ') + owned].filter(Boolean)
      return `<button data-key="${c.key}" class="${trial?'cp-experimental':''}" aria-pressed="${selected===c}">
        ${icon(c.blocked ? 'lock' : selected===c ? 'circle-check' : 'circle',16)}
        <span>${esc(personName(people,c.key))}<small>#${c.key}　${details.join(' · ')}</small></span></button>`
    }).join('') || `<p>${t('没有匹配的记录。','No matches.')}</p>`
    refresh()
  }
  list.onclick = e => {
    const b = e.target.closest('[data-key]')
    if (!b) return
    selected = rows.find(c=>c.key===Number(b.dataset.key))
    const scroll = list.scrollTop
    draw()
    list.scrollTop = scroll
    $(`[data-key="${selected.key}"]`,list)?.focus({preventScroll:true})
  }
  search.oninput = draw
  if (type) type.onchange = draw
  draw()
  search.focus()
  if (await answer !== 'apply' || apply.disabled) return
  const trial = selected.group==='experimental'
  const name = personName(people,selected.key)
  if (trial) {
    const message = [name+' · #'+selected.key,trialNotice(selected.kind==='experimental'),
      t('请先保留备份，使用「保存至新槽位」测试，避免覆盖原档。',
        'Keep a backup and use Save to New Slot to test this entry without replacing the original save.')].join('\n')
    if (!await confirmBox(t('试加实验性坐骑','Add experimental mount'),message,t('确认试加','Add anyway'))) return
  }
  return {op:hire ? 'editMercenary':'rosterAnimal',data:{key:selected.key,action:hire?'recruit':'add',...(trial?{experimental:true}:{})},
    label:trial ? t('试加坐骑','Experimental mount')+' · '+name+' #'+selected.key : action+' · '+name}
}

export function removal(actor,roster) {
  if (actor.group === 'mercenary') return {blocked:actor.blocked,gear:0,hire:true}
  return roster.owned.find(c => c.number === actor.number && c.key === actor.key)
}
export async function removeCompanion(actor,record,label) {
  if (!record || record.blocked) return
  const action = actor.group==='ship' ? t('删除船只','Remove ship') : actor.group==='wagon' ? t('删除马车','Remove wagon') :
    record.hire ? t('解雇佣兵','Dismiss worker') : actor.group === 'pet' ? t('删除宠物','Remove pet') : t('删除坐骑','Remove mount')
  const note = [label + ' · ' + actor.number,
    record.gear && t(`已穿戴的 ${record.gear} 件装备会退回随身背包。`,`Equipped items returned to Inventory: ${record.gear}.`),
    t('将移除此个体及其成长记录。写入前可在操作记录中撤销。','This removes the individual and its progress. You can undo it in session history before saving.')]
  if (!await confirmBox(action,note.filter(Boolean).join('\n'),action)) return
  return change(record.hire ? 'editMercenary':'rosterAnimal',{key:actor.key,number:actor.number,action:'remove'},action+' · '+label)
}

const currentLevel = a => Number(a.stats.find(s=>s.id==='level')?.value) || 1
const workSkills = (ids,knowledge) => ids.map(k=>knowledge[k] || '#'+k).join(t('、',', '))

export function bindWorker(board,a,label,knowledge) {
  for (const b of board.querySelectorAll('[data-work-level]')) b.onclick = async () => {
    const level = Number(b.dataset.workLevel)
    const prior = currentLevel(a)
    const changed = a.levels.filter(row=>(row.level<=level)!==(row.level<=prior)).flatMap(row=>row.skills)
    const title = `${label} · Lv. ${prior} → ${level}`
    const note = [changed.length && ((level>prior?t('解锁 ','Unlock '):t('失去 ','Lose '))+workSkills(changed,knowledge)),
      t('更改等级并清空当前级经验。','Change the level and reset current level experience.')].filter(Boolean)
    if (await confirmBox(title,note.join('\n')))
      await change('editMercenary',{...target(a),action:'level',level},title)
  }
}

export function workerInfo(a,knowledge) {
  const level = currentLevel(a)
  const levels = a.levels || []
  const known = levels.length ? levels.filter(s=>s.level<=level).flatMap(s=>s.skills) : a.skills
  return `<div class="cp-work">
    <strong>${esc(role(a))}</strong>${a.workplace ? `<small>${t('工作地点','Workplace')} #${a.workplace}</small>` : ''}
    ${known.length ? `<h3>${t('已习得工作技能','Learned work skills')}</h3><div class="cp-chips">
    ${known.map(key=>`<span title="#${key}">${esc(knowledge[key] || '#'+key)}</span>`).join('')}</div>` : ''}
    ${levels.length>1 ? `<h3>${t('佣兵成长','Mercenary progression')}</h3><div class="cp-levels">
      ${levels.map(row=>`<button data-work-level="${row.level}" aria-pressed="${row.level===level}" ${a.readOnly||row.level===level?'disabled':''}>
        ${icon(row.level<=level?'circle-check':'lock',16)}<b>Lv. ${row.level}</b>
        <span>${esc(workSkills(row.skills,knowledge) || t('本级无新增技能','No new skills at this level'))}</span>
        <small>${row.exp ? t('升级经验 ','EXP to next ') + row.exp : t('满级','Max level')}</small>
      </button>`).join('')}</div>` : ''}
    ${a.slots.length ? `<p>${t('外观复制会保留原物品和染色。可以从持有物品复制，或使用目录中的默认配色。','Copy a look with its dyes from an owned item, or use default colors from the catalog. Your original item stays in place.')}</p>` : ''}
  </div>`
}

const skillSets = s => [...new Set(s.gear.map(g=>g.skill))].map(id => s.gear.filter(g=>g.skill===id))
const target = a => ({key:a.key,number:a.number})
const names = parts => parts.map(p=>p.label).join(t('、',', '))

export function abilityPanel(actor,info,name,art) {
  if (!info) return ''
  const groups = skillSets(info)
  const passives = info.skills.filter(s=>s.passive)
  const learned = info.skills.filter(s=>!s.passive)
  const readonly = actor.readOnly || info.readOnly
  const levels = Array.from({length:info.max},(_,i)=>i+1)
  const active = learned.filter(s=>s.active).length
  const summary = info.max>1 && learned.length ? `<span>${active} / ${learned.length}</span>` : ''
  return `<section class="cp-skills">
    <h3>${icon('sparkles',16)}${t('伙伴技能','Companion abilities')} ${summary}</h3>
    ${passives.length ? `<div class="cp-chips"><small>${t('固有能力','Innate')}</small>${passives.map(s=>`<span title="#${s.skill}">${esc(s.label)}</span>`).join('')}</div>` : ''}
    ${info.max>1 ? `<p>${!learned.length ? t('选择成长阶段会同时清空当前级经验。','Changing growth stage resets experience in this level.') : t('技能随成长等级一同解锁。选择等级可预览增减的技能，确认后将清空当前级经验。','Skills unlock together by level. Select a level to preview changes. Applying it resets progress within the level.')}</p>
      <div class="cp-levels">${levels.map(l=>{
        const rows=learned.filter(s=>s.level===l)
        return `<button data-level="${l}" aria-pressed="${l===info.level}" ${readonly||l===info.level?'disabled':''}>
        ${icon(l<=info.level?'circle-check':'lock',16)}<b>Lv. ${l}</b><span>${esc(names(rows) || t('成长阶段','Growth stage'))}</span>
        <small>${l===info.level?t('当前','Current'):l<info.level?t('回退','Revert'):t('解锁','Unlock')}</small></button>`
      }).join('')}</div>` : learned.length ? `<details><summary>${t('固有技能','Innate skills')} · ${learned.length}</summary><p>${esc(names(learned))}</p></details>` : ''}
    ${groups.length ? `<h3>${t('装备特技','Gear abilities')}</h3>
    <div class="cp-kits">${groups.map(parts=>{
      const worn = parts.filter(p=>p.active).length, complete = worn===parts.length
      const canEquip = parts.every(p=>{
        const s=actor.slots.find(s=>s.slot===p.slot)
        return s && !s.readOnly && (complete ? !s.required : p.active || s.owned.some(i=>i.key===p.item) || s.choices.includes(p.item))
      })
      return `<button data-kit="${parts[0].skill}" ${!canEquip||readonly?'disabled':''} aria-pressed="${complete}">
        <span class="eq-art">${art(parts[0].item)}</span><span><b>${esc(parts[0].label)}</b>${parts.length>1?` · ${worn}/${parts.length}`:''}
        <small>${esc(parts.map(p=>name(p.item)).join(' · '))}</small></span><em>${!canEquip?t('受保护','Protected'):complete?t('卸下','Unequip'):t('装备','Equip')}</em></button>`
    }).join('')}</div>` : ''}
    <div class="cp-flag"><span>${info.blocked?t('能力禁用标记已开启','Ability block flag is on'):t('能力禁用标记已关闭','Ability block flag is off')} · <code>_isBlockedAbility</code></span>
    <button data-flag ${readonly||!info.canBlock?'disabled':''}>${icon(info.blocked?'lock':'lock-open',14)}${info.blocked?t('解除禁用','Unblock'):t('禁用能力','Block abilities')}</button></div>
    </section>`
}
export function bindAbilities(board,a,info,label,name) {
  if (!info || a.readOnly || info.readOnly) return
  const apply = async (title,note,args) => {
    if (await confirmBox(title,[label,note].join('\n\n')))
      await change('animalSkill',{...target(a),...args},label+' · '+title)
  }
  for (const button of board.querySelectorAll('[data-level]')) button.onclick = () => {
    const level = Number(button.dataset.level)
    const affected = info.skills.filter(s=>!s.passive && s.active !== (s.level<=level))
    const title = t('技能等级','Ability level') + ` · Lv. ${info.level} → ${level}`
    const note = [affected.length ? (level>info.level?t('解锁 ','Unlock '):t('失去 ','Lose '))+names(affected):'',
      t('将同步更改该个体的等级，清空当前级经验。','This changes the individual’s level and clears experience within this level.')].filter(Boolean)
    return apply(title,note.join('\n'),{action:'level',level})
  }
  const flag = $('[data-flag]',board)
  if (flag) flag.onclick = () => apply(info.blocked?t('解除能力禁用','Unblock abilities'):t('禁用能力','Block abilities'),
    t('将修改该个体的 _isBlockedAbility 存档标记，保留等级和装备。不同种类的实际表现尚未在游戏内验证。','Changes the _isBlockedAbility flag for this individual. Its level and equipment stay the same. The in-game effect by species is unverified.'),
    {action:'block',blocked:!info.blocked})
  for (const button of board.querySelectorAll('[data-kit]')) button.onclick = async () => {
    const skill = Number(button.dataset.kit), kit = info.gear.filter(g=>g.skill===skill)
    const enable = kit.some(g=>!g.active)
    const title = (enable?t('装备特技','Equip ability'):t('卸下特技','Remove ability')) + ' · ' + kit[0].label
    const parts=[], notes=[label]
    for (const part of kit.filter(g=>g.active!==enable)) {
      const s = a.slots.find(row=>row.slot===part.slot)
      const owned = enable && s.owned.find(i=>i.key===part.item)
      const bag = owned?.bag || 2
      parts.push({slot:s.slot,previous:s.item?.number || '',item:enable?part.item:0,source:owned?.number || '',bag})
      const source = bag===2 ? t('随身背包','Inventory'):t('个人仓库','Personal Storage')
      if (enable) notes.push((owned ? t('取自','From ')+source : t('新建','Create'))+' · '+name(part.item))
      if (s.item) notes.push(t('退回','Return to ')+source+' · '+name(s.item.key))
    }
    if (await confirmBox(title,notes.join('\n')))
      await change('animalSkillGear',{...target(a),enable,skill,parts},label+' · '+title)
  }
}
