import { $, api, change, confirmBox, dialog, esc, icon, json, openTab, state, toast } from './app.js'
import { english, t } from './i18n.js'
import { editTopics } from './relationship-topics.js'
import { kinds } from './npc-groups.js'
import { matchRelationships, relationshipIndex } from './relationship-model.js'

const dailyTitles=()=>[t('场景互动','World interaction'),t('动作互动','Action'),t('交谈','Conversation'),
  t('分享知识','Knowledge sharing'),t('赠礼','Gift')]
const groupName=k=>t(...(kinds[k]||kinds.other))
const init=()=>({q:'',group:'',kind:'',page:0,scroll:0})
let openFile,filter=init()
const pageSize=50
const sourceTitles=()=>({
  global:t('个人记录','Personal'),field:t('场景个体','Instance'),bond:t('角色羁绊','Bond'),
  new:t('可建立记录','No personal record'),waiting:t('等待出现','Awaiting spawn'),protected:t('仅奖励标记','Reward flag only')
})
function loadPresets(key,catalog){
  const presets={}
  try{
    const saved=JSON.parse(localStorage.getItem(key)||'{}')
    for(const [k,v] of Object.entries(saved))if(Object.hasOwn(catalog,k)&&!catalog[k].shared&&
      Number.isInteger(v)&&v>=0&&v<=100)presets[k]=v
  }catch{}
  return presets
}

export async function relationshipPage(body,active){
  const token=state.doc.file.path+'|'+state.config.dlc
  if(token!==openFile){openFile=token;filter=init()}
  if(state.relationshipTarget){
    filter={...init(),q:'K#'+state.relationshipTarget}
    delete state.relationshipTarget
  }
  const [data,catalog,people,knowledge,book,hidden]=await Promise.all([api('relationships'),json('npc-relations'),
    json('characters'),json('knowledge'),json('knowledge-groups'),json('knowledge-hidden')])
  const extras=data.rows.some(r=>!catalog[r.key])?await json('npc-outfits'):{}
  if(!active())return
  const rows=relationshipIndex(data,catalog,people,knowledge,english(),extras,[book,hidden])
  const storageKey='pywel.relationship.presets.'+(state.config.dlc?'dlc':'base')
  const presets=loadPresets(storageKey,catalog)
  const groupCounts={}
  for(const p of Object.values(catalog))for(const g of p.groups)groupCounts[g]=(groupCounts[g]||0)+1
  const titles=sourceTitles(),daily=dailyTitles()
  const options=[['',t('全部记录','All records')],['active',t('存档中已有','In this save')],['edit',t('可直接编辑','Editable now')],
    ['global',titles.global],['field',titles.field],['new',titles.new],['waiting',titles.waiting],['bond',titles.bond],
    ['topics',t('有知识话题','With topics')],['daily',t('有每日计数','Daily counters')],['preset',t('本地预设','Local presets')]]
  body.innerHTML=`<div class="relationships">
    <header class="dlc-title"><h2>${icon('heart',23)}${t('好感度与羁绊','Friendship & bonds')}</h2>
      <span>${t(`${Object.keys(catalog).length} 个模板 · ${data.rows.length} 条存档记录`,`${Object.keys(catalog).length} templates · ${data.rows.length} saved gauges`)}</span></header>
    <div class="nr-tools"><label>${icon('search',16)}<input type="search" aria-label="${t('搜索人物','Search NPCs')}" placeholder="${t('姓名、分类、#角色、@场景、K#知识','Name, group, #ID, @instance, K#knowledge')}" value="${esc(filter.q)}"></label>
      <select class="nr-group" aria-label="${t('人物分类','NPC category')}">${Object.keys(kinds).map(k=>`<option value="${k}">${k?groupName(k)+' · '+(groupCounts[k]||0):t('全部分类','All categories')}</option>`).join('')}</select>
      <select class="nr-status" aria-label="${t('关系状态','Relationship status')}">${options.map(([k,n])=>`<option value="${k}">${n}</option>`).join('')}</select>
      <button class="ghost" data-nr="help">${icon('info',16)}${t('说明','Help')}</button></div>
    <div class="nr-list"></div><footer class="nr-pages"></footer></div>`
  const root=$('.relationships',body),list=$('.nr-list',body),foot=$('.nr-pages',body)
  const input=$('input[type=search]',root),group=$('.nr-group',root),status=$('.nr-status',root)
  group.value=filter.group;status.value=filter.kind
  const id=r=>'#'+r.key+(r.instance?' · @'+r.instance:r.playable?' · '+r.player:'')
  const line=r=>r.name+'  '+id(r)
  const hasPreset=r=>!r.playable&&Object.hasOwn(presets,r.key)
  function explain(){
    return dialog(t('如何编辑好感度','How relationships work'),`<p>${t('个人记录按人物保存。输入 K#知识编号可定位相关人物。可在支持的 2.07 存档中首次建立。场景个体按 @ 编号单独保存，即使同名也可分别调整。','Personal records belong to one character. Search K# followed by a knowledge ID to find related characters. Supported 2.07 saves allow new records. Each @ number identifies a separate field instance, even for identical names.')}</p>
    <p>${t('尚未出现的普通居民和动物没有场景编号。可按模板保存本地预设，重新读档后在「本地预设」里选择实际个体，手动套用。预设只保存在此编辑器，按本体和 DLC 分开，不随存档撤销。','Residents and animals without an instance do not have an @ number yet. Save a local preset, then open the next save and apply it to a specific instance under Local presets. Presets stay in this editor, separately for each mode, outside save history.')}</p>
    <p>${t('好感度范围为 0–100。羁绊只显示已有数值，只能提高。修改好感度不会生成角色、改变婚姻状态、派发奖励或推进任务。首次建立记录建议另存新槽位。','Friendship ranges from 0 to 100. Existing bonds can only increase. Editing does not spawn an NPC, change marital status, grant a reward or advance a quest. Use a new save slot for newly created records.')}</p>`)
  }
  $('[data-nr=help]',body).onclick=explain
  async function details(r){
    const answer=dialog(line(r),`<div class="nr-info"><p>${esc(r.groups.map(groupName).join(' · '))}</p>
      <code>${esc(r.code||'#'+r.key)}</code>
      ${r.locations.length?`<p>${t('所属图鉴','Journal group')} · ${esc(r.locations.join(' / '))}</p>`:''}
      ${r.journalIds.map(k=>`<button type="button" data-nr-book="${k}">${icon('book-open',15)}${esc(knowledge[k]||'#'+k)} · ${hidden.paths[k]?t('隐藏知识','Hidden'):t('知识树','Knowledge tree')}</button>`).join('')}
      <p>${titles[r.source]}${r.player?' · '+esc(r.player):''} · ${r.value??'—'} / 100</p>
      ${r.copies.length?`<p>${t('关联场景编号','Field IDs')} · ${r.copies.map(k=>'@'+k).join(' / ')}</p>`:''}
      ${r.daily.length?`<p>${t('已记录每日互动','Recorded daily interactions')} · ${r.daily.map(i=>daily[i]).join(' / ')}</p>`:''}
      <p>${hint(r)}</p></div>`,undefined,'heart')
    for(const button of document.querySelectorAll('#modal [data-nr-book]')){
      button.onclick=()=>$('#modal').close(button.dataset.nrBook)
    }
    const next=Number(await answer)
    if(r.journalIds.includes(next)){
      state.knowledgeTarget=next
      return openTab('knowledge')
    }
  }
  function hint(r){
    if(r.source==='waiting')return t('此存档未生成场景个体。可先存本地预设，出现后手动套用。','No instance yet. Store a local preset and apply it after the NPC appears.')
    if(r.source==='protected')return t('只有威胁奖励记录，未写入好感值。','Only a threat reward is recorded. There is no gauge.')
    if(r.source==='new')return r.editable?t('将建立此人的好感度记录，不会生成场景人物。','Creates a personal gauge without spawning a character.'):
      t('此存档不支持首次建立。请先在游戏中与本人互动。','This save cannot create a new gauge. Interact in the game first.')
    if(!r.editable)return t('数值不完整或记录冲突，已保护原数据。','Incomplete or conflicting values are protected.')
    if(r.sync)return t('场景值与全局值不一致，应用后会同步。','Applying synchronizes the field and personal values.')
    if(r.playable)return t('已有羁绊只能提高，剧情仍需在游戏中推进。','Existing bonds can only increase. Continue the story in game.')
    if(r.instance)return t('仅修改该场景编号的个体。','Edits only this instance.')
    return t('个人记录和关联场景值将一起更新。','Updates the personal record and any linked instance together.')
  }
  function savePreset(r,value){
    const next={...presets}
    if(value==null)delete next[r.key];else next[r.key]=value
    try{localStorage.setItem(storageKey,JSON.stringify(next))}
    catch{return toast(t('无法保存本地预设。','Could not save local presets.'))}
    if(value==null)delete presets[r.key];else presets[r.key]=value
    draw()
    toast(value==null?t('已删除预设','Preset removed'):t('已存为本地预设，未改动存档。','Preset saved locally. Your save is unchanged.'))
  }
  function target(r){return {key:r.key,playable:r.playable,instance:r.instance}}
  async function resetCounts(r){
    const promise=dialog(t('重置每日互动','Reset daily interactions'),`<p>${esc(line(r))}</p><div class="nr-counts">${r.daily.map(i=>`<label><input type="checkbox" value="${i}" checked>${daily[i]}</label>`).join('')}</div>
      <p>${t('仅清零选中的次数，保留时间、好感度、奖励和剧情标记。','Clears selected counts while preserving timestamps, friendship, reward flags and story progress.')}</p>`,
      [['',t('取消','Cancel')],['reset',t('重置所选','Reset selected'),'primary']],'rotate-ccw')
    const checked=()=>Array.from(document.querySelectorAll('#modal .nr-counts input:checked'),c=>Number(c.value))
    const boxes=$('#modal .nr-counts')
    boxes.onchange=()=>{$('#modal [data-close=reset]').disabled=!checked().length}
    if(await promise==='reset'&&checked().length)await change('relationship',{...target(r),reset:checked()},t('重置每日互动 · ','Reset daily interactions · ')+line(r))
  }
  function rowHtml(r,i){
    const waiting=r.source==='waiting',can=r.editable||waiting
    const amount=waiting?presets[r.key]??0:r.value??0
    const kind=r.playable?r.player:titles[r.source]
    const label=r.playable?t('羁绊','Bond'):t('好感度','Friendship')
    const tags=[...r.groups.map(groupName),...r.locations].join(' · ')
    const submit=waiting?t('存预设','Save preset'):r.source==='new'?t('建立','Create'):r.sync?t('同步','Sync'):t('应用','Apply')
    return `<form class="nr-row ${waiting?'waiting':''}" data-id="${r.identity}" data-row="${i}">
      <button type="button" class="nr-name ghost" title="${esc(r.code)}">
        <span>${esc(r.name)}</span><small>${esc(id(r))}</small>
        <small title="${esc(tags)}">${esc(tags)}</small>
      </button>
      <div class="nr-source"><b>${esc(kind)}</b>
        <small class="${r.sync?'sync':''}">${r.playable?label+' · ':''}${r.sync?t('待同步','Sync needed'):waiting?(hasPreset(r)?t('已存预设','Preset saved'):t('未生成','Not spawned')):r.source==='new'?t('尚未记录','Unrecorded'):(r.value??'—')+' / 100'}</small>
        ${r.topics?`<button type="button" data-nr="topics" class="ghost">${t('分享话题','Topics')} · ${r.topics.keys.filter(Boolean).length}</button>`:''}
        ${r.daily.length&&r.editable?`<button type="button" data-nr="reset" class="ghost">${t('每日互动','Daily')} · ${r.daily.length}</button>`:''}
      </div>
      <div class="nr-editor">${can?`<input type="range" min="${r.playable?r.value:0}" max="100" value="${amount}" aria-label="${esc(r.name+' '+label)}">
        <input type="number" required min="${r.playable?r.value:r.source==='new'?1:0}" max="100" step="1" value="${amount}" aria-label="${esc(r.name+' '+label)}">
        <button type="button" data-nr="max" title="${t('设为 100','Set to 100')}">100</button>
        <button type="submit" class="primary">${submit}</button>`:`<small>${hint(r)}</small>`}</div>
      ${hasPreset(r)?`<div class="nr-preset"><small>${t('本地预设','Local preset')} · ${presets[r.key]}</small>
        ${r.editable?`<button type="button" class="ghost" data-nr="fill">${t('填入预设','Fill from preset')}</button>`:''}
        <button type="button" class="ghost" data-nr="clear">${t('删除预设','Remove preset')}</button></div>`:''}
    </form>`
  }
  function bind(form,r){
    $('.nr-name',form).onclick=()=>details(r)
    form.oncontextmenu=e=>{if(e.target.closest('input'))return;e.preventDefault();details(r)}
    form.onsubmit=e=>e.preventDefault()
    const on=(selector,fn)=>{const b=$(selector,form);if(b)b.onclick=fn}
    on('[data-nr=topics]',()=>editTopics(r,knowledge,book))
    on('[data-nr=reset]',()=>resetCounts(r))
    on('[data-nr=clear]',()=>savePreset(r,null))
    const number=$('input[type=number]',form),range=$('input[type=range]',form),button=$('button[type=submit]',form)
    if(!number)return
    const sync=()=>{
      const n=number.valueAsNumber
      button.disabled=!number.checkValidity()||!Number.isInteger(n)||(r.source==='waiting'?n===presets[r.key]:!r.sync&&n===r.value)
      if(Number.isInteger(n))range.value=String(n)
    }
    function fill(n){number.value=String(n);sync()}
    number.oninput=sync;range.oninput=()=>fill(range.value)
    on('[data-nr=max]',()=>fill(100))
    on('[data-nr=fill]',()=>fill(presets[r.key]))
    form.onsubmit=async e=>{
      e.preventDefault();sync()
      if(button.disabled)return
      const value=number.valueAsNumber
      if(r.source==='waiting')return savePreset(r,value)
      const create=r.source==='new'
      if(create&&!await confirmBox(t('建立个人好感度','Create a personal gauge'),line(r)+' · '+value+' / 100\n'+hint(r)+'\n'+
        t('首次建立为实验功能，游戏可能重算或忽略。建议另存新槽位。','This is experimental. The game may recalculate or ignore it. Save to a new slot.'),
        t('建立记录','Create record')))return
      await change('relationship',{...target(r),create,value},(r.playable?t('羁绊','Bond'):t('好感度','Friendship'))+' · '+line(r)+' → '+value)
    }
    sync()
  }
  function draw(){
    const result=matchRelationships(rows,filter,presets)
    const pages=Math.max(1,Math.ceil(result.length/pageSize))
    filter.page=Math.min(pages-1,Math.max(0,filter.page))
    const shown=result.slice(filter.page*pageSize,(filter.page+1)*pageSize)
    list.innerHTML=shown.map(rowHtml).join('')||`<div class="empty">${t('没有匹配的记录','No matching records')}</div>`
    list.querySelectorAll('form').forEach((f,i)=>bind(f,shown[i]))
    list.scrollTop=filter.scroll
    foot.innerHTML=`<small>${t(`共 ${result.length} 条 · 右键查看详情`,`${result.length} results · Right-click for details`)}</small>
      <button data-step="-1" ${filter.page===0?'disabled':''} aria-label="${t('上一页','Previous')}">${icon('chevron-left',15)}</button>
      <input aria-label="${t('页码','Page')}" type="number" min="1" max="${pages}" value="${filter.page+1}"> / ${pages}
      <button data-step="1" ${filter.page+1>=pages?'disabled':''} aria-label="${t('下一页','Next')}">${icon('chevron-right',15)}</button>`
    foot.querySelectorAll('button').forEach(b=>b.onclick=()=>{filter.page+=Number(b.dataset.step);filter.scroll=0;draw()})
    $('input',foot).onchange=e=>{filter.page=Math.trunc(+e.target.value||1)-1;filter.scroll=0;draw()}
  }
  function refresh(){filter.q=input.value;filter.group=group.value;filter.kind=status.value;filter.page=filter.scroll=0;draw()}
  input.oninput=group.onchange=status.onchange=refresh
  list.onscroll=()=>{if(active())filter.scroll=list.scrollTop}
  draw()
}
