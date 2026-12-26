import { $, esc, icon, dialog, json } from './app.js'
import { t, english } from './i18n.js'
import { watchItemPages } from './bag-paging.js'

import { kinds } from './npc-groups.js'
const groupName = key => t(...(kinds[key] || kinds.other))
const norm = s=>String(s || '').normalize('NFKC').toLowerCase().replace(/[\s_\-’']/g,'')
const title = (person,key) => (english() && person?.en) || person?.name || person?.en || '#'+key

// Keep explicit gear, visual references and other carried items separate.
// Name matches are only a way to find a character; they never assign clothing.
export function indexOutfits(data,people,items,knowledge) {
  const terms = new Map()
  function itemTerms(id) {
    if (!terms.has(id)) {
      const item = items[id]
      terms.set(id,[id,item?.name,item?.zh,item?.en,item?.code].map(norm).join('|'))
    }
    return terms.get(id)
  }
  return Object.entries(data).map(([key,row])=>{
    const p = people[key]
    const labels = [p?.name,p?.en,p?.zh].filter(Boolean).map(norm)
    const journalNames = [...new Set(row.journal.map(id=>knowledge[id]).filter(Boolean))]
    const identifiers = [key,...labels,row.code,row.appearance,...journalNames]
    const tags = row.groups.flatMap(g=>kinds[g] || [])
    const text = [...identifiers,...tags,row.model].map(norm).join('|')+'|'+
      [...row.items,...row.similar].map(itemTerms).join('|')
    return {...row,key:Number(key),name:title(p,key),labels,journalNames,text}
  })
}
export function filterOutfits(rows,group,query,clothesOnly) {
  const raw = query.trim().normalize('NFKC')
  const exact = /^#\s*\d+$/.test(raw) ? Number(raw.slice(1)) : null
  const parts = raw.split(/\s+/).map(norm).filter(Boolean)
  const found = rows.filter(row=>(!group || row.groups.includes(group)) &&
    (!clothesOnly || row.clothes.length || row.similar.length) &&
    (exact!==null ? row.key===exact : parts.every(term=>row.text.includes(term))))
  const name = norm(raw)
  const rank = row=> !name ? 0 : row.labels.includes(name) ? 0 :
    row.labels.some(label=>parts.every(p=>label.includes(p))) ? 1 : 2
  const clothed = row=>Number(!!(row.clothes.length || row.similar.length))
  return found.sort((a,b)=>rank(a)-rank(b) || clothed(b)-clothed(a) || a.key-b.key)
}

let last
export async function wardrobe(catalog,byKey,art) {
  const [data,people,seats,knowledge] = await Promise.all([
    json('npc-outfits'),json('characters'),json('equipment-slots'),json('knowledge')
  ])
  const all = indexOutfits(data,people,catalog,knowledge)
  const names = new Map(), npc = new Set()
  for (const [id,list] of Object.entries(seats)) for (const seat of list) {
    if (seat.slot>=20) continue
    for (const key of seat.items) {
      if (!names.has(key)) names.set(key,new Set())
      names.get(key).add(title(people[id],id))
    }
    for (const key of seat.npc||[]) npc.add(key)
  }
  const prefs = last?.data===data ? last : (last={data,group:'',word:'',only:false})
  const answer=dialog(t('NPC 服装与装备','NPC outfits & gear'),`<div class="npc-outfits">
    <nav>${Object.keys(kinds).map(k=>`<button data-npc-kind="${k}">${groupName(k)}</button>`).join('')}</nav>
    <div class="npc-search"><input type="search" value="${esc(prefs.word)}" placeholder="${t('角色名、#角色编号、服装名或物品编号','Character, #character ID, item name or item ID')}">
      <label><input type="checkbox" ${prefs.only?'checked':''}>${t('仅有服装或同款线索','Clothes or visual matches only')}</label><output></output></div>
    <div class="npc-split"><aside></aside><section></section></div>
    <footer>${t('剧情人物按人物图鉴归类。点击物品可在目录中查看，不会直接修改存档。','Story characters are grouped by journal entries. Select an item to inspect it in the catalog without editing the save.')}</footer>
  </div>`,[['',t('关闭','Close')]],'shirt')
  const root=$('#modal .npc-outfits'), rail=$('aside',root), detail=$('section',root)
  const input=$('input[type=search]',root), only=$('input[type=checkbox]',root)
  let rows=[],drawn=0,selected
  function append(){
    const block=rows.slice(drawn,drawn+65)
    rail.insertAdjacentHTML('beforeend',block.map(r=>`<button data-npc="${r.key}" aria-pressed="${r.key===prefs.key}">
      <span>${esc(r.name)}<small>#${r.key} · ${esc(groupName(prefs.group || r.groups[0]))}</small></span>
      <b>${r.clothes.length || (r.similar.length?'≈':'—')}</b></button>`).join(''))
    drawn+=block.length
  }
  const fill=watchItemPages(rail,()=>drawn<rows.length,append)
  function pick(row) {
    if (!row) {
      detail.innerHTML=`<p>${t('没有匹配的角色，请更改搜索词或类型。','No matches. Try another name or group.')}</p>`
      return
    }
    $('button[aria-pressed=true]',rail)?.setAttribute('aria-pressed','false')
    prefs.key=row.key
    $(`[data-npc="${row.key}"]`,rail)?.setAttribute('aria-pressed','true')
    const list=(label,keys)=>!keys.length?'':`<h4>${label} · ${keys.length}</h4><div class="npc-pieces">${keys.map(key=>{
      const info=catalog[key], rule=byKey.get(key)
      const who = names.has(key) ? [...names.get(key)].join(' / ') :
        npc.has(key) && ['normal','experimental'].includes(rule?.kind) ? t('NPC 试穿 · 无玩家模型保证','NPC trial · Unverified model') :
        t('无对应角色装备栏','No matching hero slot')
      return `<button data-npc-item="${key}" ${rule?'':'disabled'}>
        <span class="eq-art">${art(key,28)}</span><span>${esc(info?.name||'#'+key)}
        <small>#${key} · ${esc(who)}</small></span>${icon('chevron-right',15)}</button>`
    }).join('')}</div>`
    detail.innerHTML=`<h3>${esc(row.name)} <small>#${row.key}</small></h3>
      <div class="npc-meta">${esc(row.groups.map(groupName).join(' · '))}</div>
      ${row.journalNames.length ? `<div class="npc-meta">${t('关联图鉴','Journal')} · ${esc(row.journalNames.join(' / '))}</div>` : ''}
      <div class="npc-refs">${esc(row.code)}${row.appearance?'<br>'+esc(row.appearance):''}</div>
      ${row.unreadable?`<p>${t('无法识别该角色的装备记录。','Unrecognized character equipment record.')}</p>`:
      row.clothes.length ? list(t('角色表关联服装','Clothing in character record'),row.clothes):
        `<p>${t('该角色没有固定的服装物品记录。外观可能由角色模型直接提供。','No fixed clothing item is recorded. The character model may supply the outfit.')}</p>`}
      ${row.similar.length ? list(t('同款外观线索','Shared visual parts'),row.similar)+
        `<p>${t('这些物品使用相同模型部件，未列在该角色的固定装备中。','These items share a visual part and are absent from the character’s fixed gear.')}</p>` : ''}
      ${list(t('其他关联装备','Other linked gear'),row.items.filter(k=>!row.clothes.includes(k)))}`
    detail.scrollTop=0
  }
  function draw(){
    for (const b of root.querySelectorAll('[data-npc-kind]')) b.setAttribute('aria-pressed',String(b.dataset.npcKind===prefs.group))
    rows=filterOutfits(all,prefs.group,prefs.word,prefs.only)
    $('output',root).textContent=t(`${rows.length} 个角色`,`${rows.length} characters`)
    rail.replaceChildren()
    rail.scrollTop=0
    drawn=0
    const current=rows.find(r=>r.key===prefs.key) || rows[0]
    if(current && rows.indexOf(current)>=65) {
      rows.splice(rows.indexOf(current),1)
      rows.unshift(current)
    }
    append()
    fill()
    pick(current)
  }
  for(const btn of root.querySelectorAll('[data-npc-kind]')) btn.onclick=()=>{
    prefs.group=btn.dataset.npcKind
    prefs.key=undefined
    draw()
  }
  input.oninput=()=>{prefs.word=input.value; prefs.key=undefined; draw()}
  only.onchange=()=>{prefs.only=only.checked; draw()}
  rail.onclick=e=>{
    const btn=e.target.closest('[data-npc]')
    if(btn) pick(rows.find(r=>r.key===Number(btn.dataset.npc)))
  }
  detail.onclick=e=>{
    const btn=e.target.closest('[data-npc-item]')
    if(!btn) return
    selected=Number(btn.dataset.npcItem)
    $('#modal').close('inspect')
  }
  draw()
  input.focus()
  if(await answer==='inspect') return selected
}
