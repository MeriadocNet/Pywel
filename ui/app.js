import icons from './icons.js'
import { t, english, locale, setLocale, englishView } from './i18n.js'
import {atlas, resetMap} from './atlas.js'
import {bag} from './bag.js'
import {freight} from './freight.js'
import {addingReward,protectRewards} from './reward-guard.js'
import {loadout} from './loadout.js'
import {performancePage} from './performance.js'
import {modPage,modLabel} from './mods.js'
import {journal} from './journal.js'
import {homes} from './homes.js'
import {skills} from './skills.js'
import {research} from './research.js'
import {realm} from './realm.js'
import {dlcProgress} from './dlc-progress.js'
import {lifeProgress} from './life-progress.js'
import { layoutTabs } from './navigation.js'
import {fields, knowledge, pathTo} from './records.js'
import {pickSlot, slotName, slotTitle} from './slots.js'
import {backupList,backupBlocked} from './backup-list.js'

export const $ = (sel,parent=document)=>parent.querySelector(sel)
export const esc = s => String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c])
export function icon(name,size=18){
  return `<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">${icons[name]||icons.circle}</svg>`
}
export const state={doc:null,tab:'atlas',config:null}
const modes={
  atlas:['地图探索','map',atlas,'Map'],journal:['任务','scroll-text',journal,'Quests'],
  performance:['游戏优化','settings-2',performancePage,'Graphics'],
  mods:['MOD 管理器','boxes',modPage,'Mods'],
  bag:['背包','backpack',bag,'Inventory'],freight:['仓储','archive',freight,'Storage'],loadout:['装备与伙伴','shield',loadout,'Gear & Party'],
  knowledge:['知识','book-open',knowledge,'Knowledge'],life:['生活与图鉴','book-marked',lifeProgress,'Life & Journal'],
  skills:['技能树','network',skills,'Skills'],research:['研究树','flask-conical',research,'Research'],
  realm:['领地','castle',realm,'Territory'],homes:['自建房','house',homes,'Housing'],dlcProgress:['未知征途','waves',dlcProgress,'DLC'],fields:['全部字段','database',fields,'All Fields']
}
const requests=new Map(), cache=new Map()
let next=0, timeout, switching=false
export function api(op,args={}){
  const id=++next
  const pending=new Promise((resolve,reject)=>{
    requests.set(id,{resolve,reject})
    window.chrome.webview.postMessage({...args,op,id,language:locale()})
  })
  pending.requestId=id
  return pending
}
window.chrome.webview.addEventListener('message',({data:{id,reply,error}})=>{
  const request=requests.get(id)
  requests.delete(id)
  if(request) error?request.reject(new Error(error)):request.resolve(reply)
})
export function json(name,source='catalog'){
  const en=english() && source==='catalog'
  const file=en && ['stages','knowledge'].includes(name)?name+'-en':name
  const url=`https://${source}.pywel.local/${file}.json`
  if(!cache.has(url))cache.set(url,fetch(url).then(r=>{
    if(!r.ok)throw Error(t('无法读取本地资源 ','Could not load local data for ')+name)
    return r.json()
  }).catch(error=>{cache.delete(url);throw error}))
  if(en && file===name){
    const key='en:'+url
    if(!cache.has(key))cache.set(key,cache.get(url).then(data=>englishView(name,data)).catch(error=>{cache.delete(key);throw error}))
    return cache.get(key)
  }
  return cache.get(url)
}
export function toast(text){
  clearTimeout(timeout)
  $('#toast').textContent=text
  $('#toast').hidden=false
  timeout=setTimeout(()=>$('#toast').hidden=true,3500)
}
const modal=$('#modal')
export function dialog(title,body,actions=[['ok',t('确定','OK')]],image='info'){
  if(modal.open)modal.close('')
  modal.innerHTML=`<h2>${icon(image,21)}${esc(title)}</h2>${body}<div class="buttons">${actions.map(([id,label,cls])=>`<button class="${cls||''}" data-close="${id}">${esc(label)}</button>`).join('')}</div>`
  modal.returnValue=''
  modal.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>modal.close(b.dataset.close))
  modal.showModal()
  return new Promise(resolve=>modal.onclose=()=>resolve(modal.returnValue))
}
export const confirmBox=async(title,body,yes=t('确认修改','Apply changes'))=>(await dialog(title,`<p>${esc(body)}</p>`,[['',t('取消','Cancel')],['yes',yes,'primary']],'triangle-alert'))==='yes'
function fail(error){
  console.error(error)
  if(modal.open)modal.close('')
  dialog(t('无法完成操作','Could not complete the action'),`<p>${esc(error?.message||error)}</p>`,[['ok',t('知道了','OK')]],'triangle-alert')
}
window.addEventListener('unhandledrejection',event=>{event.preventDefault();fail(event.reason)})
window.addEventListener('error',event=>{if(event.error)fail(event.error)})
function busy(b){ $('#busy').hidden=!b; switching=b }
function wire(id,fn){const e=$(id);if(e)e.onclick=fn}
const fogWarning = () => toast(t('请先应用或退出迷雾预览。','Apply or exit the fog preview first.'))
async function switchLanguage(){
  if(switching || modal.open || $('#slot-picker').open)return
  if(state.fogEdit)return fogWarning()
  const value=english()?'zh-CN':'en-US'
  busy(true)
  try{
    if(globalThis.pywelLanguage)await api('setLanguage',{value})
    setLocale(value)
    $('#toast').hidden=true
    await render()
  }finally{busy(false)}
}
async function contentMode(){
  if(switching || modal.open || $('#slot-picker').open)return
  if(state.fogEdit)return fogWarning()
  const {dlc,dlcAvailable,gameFolder,canFindGame}=state.config
  const base=t('仅本体','Base game'),expansion=t('未知征途','Charting the Unknown')
  const notice=state.doc?.dirty?t('切换模式或目录前，请先保存或撤销尚未写入的修改。','Save or undo your edits before switching modes or game folders.'):
    !dlcAvailable?t('未检测到「未知征途」资源。安装 DLC 后，重新打开编辑器即可更新目录。','Charting the Unknown files were not found. After installing the expansion, reopen the editor to refresh the catalogs.'):
    t('切换后会重新打开当前存档，并清空本次会话的操作记录。切换模式不会写入存档。','Switching reopens the current save and clears session history. It does not write to your save.')
  const card=(active,title,subtitle,glyph)=>`<div class="content-choice ${active?'current':''}">${icon(glyph,22)}<div><b>${title}</b><p>${subtitle}</p></div>${active?icon('check',18):''}</div>`
  const answer=await dialog(t('游戏内容','Game content'),
    card(!dlc,base,t('适合没有安装 DLC 的游戏或本体存档。','Use the original map and base game catalogs.'),'map')+
    card(dlc,expansion,t('含本体及扩展的海域、任务、物品、技能与建造进度。','Includes the base game, new seas, quests, items, skills and housing.'),'waves')+
    `<div class="game-folder"><div><b>${t('游戏安装目录','Game installation')}</b><code>${esc(gameFolder || t('未找到目录','Folder not found'))}</code></div>
      ${canFindGame?`<button data-close="locate" ${state.doc?.dirty?'disabled':''}>${icon('folder-open',16)}${t('自动查找','Find game')}</button>`:''}</div>`+
    `<p class="mode-note">${notice}</p>`,
    dlcAvailable&&!state.doc?.dirty?[['',t('取消','Cancel')],['switch',dlc?t('切换至本体','Use base game'):t('切换至未知征途','Use DLC'),'primary']]:[['',t('关闭','Close')]],'layers')
  if(answer==='locate' && canFindGame && !state.doc?.dirty){
    busy(true)
    try { if(!await api('findGameFolder'))busy(false) } catch(e){busy(false);throw e}
    return
  }
  if(answer!=='switch')return
  busy(true)
  try {await api('setContentMode',{dlc:!dlc})}catch(e){busy(false);throw e}
}
function brand(){
  document.title=t('红色沙漠存档编辑器','Crimson Desert Save Editor')
  $('#brand>div').innerHTML=t('红色沙漠<small>CRIMSON DESERT</small>','Crimson Desert<small>SAVE EDITOR</small>')
  $('#slot-picker').setAttribute('aria-label',t('游戏存档','Game saves'))
}
function canOpenTab(tab){return !!state.doc||tab==='performance'||tab==='mods'}
function chromeUI(){
  const s=state.doc
  brand()
  const dlc=state.config?.dlc===true
  document.body.classList.toggle('with-dlc',dlc)
  $('#tabs').innerHTML=Object.entries(modes).filter(([key])=>key!=='dlcProgress'||dlc).map(([k,[name,img,,en]])=>`<button data-tab="${k}" class="${k===state.tab?'on':''}" ${canOpenTab(k)?'':'disabled'}>${icon(img,19)}${k==='mods'?modLabel(t(name,en)):t(name,en)}</button>`).join('')
  const tabs=$('#tabs')
  tabs.querySelectorAll('button').forEach(b=>b.onclick=()=>openTab(b.dataset.tab))
  tabs.onwheel=e=>{
    if(tabs.scrollWidth>tabs.clientWidth&&e.deltaY){e.preventDefault();tabs.scrollLeft+=e.deltaY}
  }
  $('#tools').innerHTML=`<button id="language" title="${t('Switch to English','切换至简体中文')}" aria-label="${t('Switch to English','切换至简体中文')}">${icon('languages',16)}${t('EN','中文')}</button>
   <button id="undo" class="ghost" title="${t('撤销','Undo')}  Ctrl+Z" ${!s?.canUndo?'disabled':''}>${icon('undo-2')}</button>
   <button id="redo" class="ghost" title="${t('重做','Redo')}  Ctrl+Y" ${!s?.canRedo?'disabled':''}>${icon('redo-2')}</button><i class="sep"></i>
   <button id="export" class="out" title="${t('导出到新文件夹','Export to a new folder')}" ${!s?'disabled':''}>${icon('file-output',17)}<span>${t('导出副本','Export')}</span></button>
   <button id="save-new" class="out" aria-label="${t('保存至新槽位','Save to New Slot')}" title="${t('保存至新槽位','Save to New Slot')}  Ctrl+Shift+S" ${!s?'disabled':''}>${icon('files',17)}<span>${t('保存至新槽位','Save to New Slot')}</span></button>
   <button id="commit" class="primary" title="${t('保存并备份','Save and back up')}  Ctrl+S" ${!s?.dirty?'disabled':''}>${icon('save',17)}${t('写入存档','Save')}</button>`
  layoutTabs(tabs)
  wire('#language',switchLanguage)
  wire('#undo',()=>change('undo',{},t('已撤销','Undone')))
  wire('#redo',()=>change('redo',{},t('已重做','Redone')))
  wire('#export',()=>save('export'))
  wire('#save-new',()=>slots(true))
  wire('#commit',()=>save('commit'))
  $('#foot').innerHTML=`<button class="slot ghost" title="${esc(s?.file.path||t('选择主存档','Select a save'))}  Ctrl+O">${icon('folder-open',17)}${s?esc(slotName(s.file)):t('打开存档','Open save')}${icon('chevrons-up-down',14)}</button>`+(s?`
  <button class="game-date ghost" title="${t('主文件修改　','File modified  ')}${esc(s.file.date)}${s.canStamp?t('&#10;点击更新游戏读档时间','&#10;Click to update the in-game save date'):''}" data-pending="${s.file.gameDate!==s.gameDate}" ${s.canStamp?'':'disabled'}>${s.gameDate?t('读档　','Saved ')+esc(s.gameDate):t('文件　','File ')+esc(s.file.date)}${s.canStamp?icon('pencil',13):''}</button>
  <i class="sep"></i><span>${icon('clock-3',15)}${t(`第 ${s.days+1} 天`,`Day ${s.days+1}`)} · ${s.time}</span>
  <span title="${t('背包格数','Inventory slots')}">${icon('backpack',15)}${s.used} / ${s.capacity}</span>
  <i class="spacer"></i><button id="history" class="ghost ${s.dirty?'modified':'pristine'}">${icon('history',15)}${t('操作记录','History')} ${s.history?.length||0}${s.dirty?t(' · 待写入',' · Unsaved'):''}</button>
  <button id="backups" class="ghost">${icon('folder-clock',16)}${t('备份列表','Backups')}</button><i class="sep"></i><span id="version-label">v${s.version}</span>`:
  `<i class="spacer"></i><button id="backups" class="ghost">${icon('folder-clock',16)}${t('备份列表','Backups')}</button>`)
  wire('#foot .slot',()=>slots())
  if(state.config){
    const label=t('切换游戏内容或查找游戏目录','Switch game content or find the game folder')
    $('#foot .slot').insertAdjacentHTML('afterend',`<button id="content-mode" title="${label}" aria-label="${label}">${icon(dlc?'waves':'layers',15)}${dlc?'DLC':t('本体','Base')}${icon('chevron-down',13)}</button>`)
    wire('#content-mode',contentMode)
  }
  wire('#foot .game-date',stampSlot)
  wire('#backups',backups)
  wire('#history',history)
}
export async function openTab(tab){
  if(switching||!canOpenTab(tab))return
  if(state.fogEdit&&!await state.fogEdit.leave())return
  state.tab=tab
  await render()
}
export function raw(path){pathTo(path);return openTab('fields')}
async function render(){
  busy(true)
  chromeUI()
  const work=$('#work')
  const root=document.createElement('div')
  root.style.height='100%'
  work.replaceChildren(root)
  const loading=setTimeout(()=>{if(!root.childElementCount)root.innerHTML=`<div class="empty" data-loading>${t('正在读取存档数据…','Loading save data…')}</div>`},200)
  try{
    if(!canOpenTab(state.tab)){
      const [name,img,,en]=modes.performance
      root.innerHTML=`<div class="empty">${icon('folder-open',47)}<h2>${t('打开红色沙漠存档','Open a Crimson Desert save')}</h2>${t('选择存档槽内的 save.save 文件，编辑器会自动读取同目录的 lobby.save。','Select save.save in a slot folder. The editor will also load lobby.save from that folder.')}<button class="primary" id="load">${t('选择本地存档','Choose save file')}</button>
        <div class="start-tools"><button id="open-performance">${icon(img)}${t(name,en)}</button><button id="open-mods">${icon('boxes')}${modLabel(t('MOD 管理器','Mod manager'))}</button></div></div>`
      wire('#load',()=>slots())
      wire('#open-performance',()=>openTab('performance'))
      wire('#open-mods',()=>openTab('mods'))
    }else await modes[state.tab][2](root)
  }catch(e){
    root.innerHTML=`<div class="empty">${icon('triangle-alert',40)}<p>${esc(e.message)}</p><button id="retry">${t('重新加载','Retry')}</button></div>`
    wire('#retry',render)
  }finally{clearTimeout(loading);busy(false)}
}
export async function change(command,data={},label=t('修改记录','Edit')){
  if(switching)return
  if(state.fogEdit&&command!=='fogBatch'){
    if(command==='undo'||command==='redo')return state.fogEdit.history(command==='undo')
    return fogWarning()
  }
  busy(true)
  const old=state.doc
  try{
    state.doc=await api('change',{command,label,revision:old.revision,...data})
    if(state.doc.blocks!==old.blocks || ['editRegion','historyToggle','undo','redo'].includes(command))pathTo('')
    const added = state.doc.labels.length > old.labels.length
    await render()
    toast(['undo','redo','historyToggle'].includes(command)?label:!added?t('数值未变化','No changes'):t('已暂存 · ','Pending · ')+label)
    // Rendering releases the busy state. Keep this edit visible and prevent
    // another edit from opening a dialog while the optional check is pending.
    if (added && addingReward(command,data)) {
      busy(true)
      await protectRewards(true)
    }
    return true
  }catch(e){fail(e)}
  finally{busy(false)}
}
async function stampSlot(){
  if(switching||!state.doc?.canStamp)return
  if(state.fogEdit)return fogWarning()
  const s=state.doc
  const {path,value,gameDate}=await api('slotStamp')
  if(state.doc!==s)return
  const message=t('只调整游戏读档列表中的日期和时间，不推进世界时间。该修改可撤销，点击「写入存档」后生效。','This updates the date in the Load menu without advancing game time. You can undo the change before clicking Save.')
  if(await confirmBox(t('更新读档时间','Update save date'),`${slotName(s.file)}\n${s.gameDate}  →  ${gameDate}\n\n${message}`,t('暂存修改','Apply')))
    await change('setField',{lobby:true,path,value},t('更新读档时间 · ','Updated save date · ')+gameDate)
}
async function slots(saveMode=false){
  if(switching||$('#slot-picker').open)return
  if(state.fogEdit&&!await state.fogEdit.leave())return
  let choice
  busy(true)
  try{choice=await pickSlot(saveMode)}finally{busy(false)}
  if(!choice)return
  if(choice==='stamp')return stampSlot()
  if(choice.startsWith('new:'))return save('saveToNewSlot',undefined,Number(choice.slice(4)))
  if(state.doc?.dirty&&!await confirmBox(t('放弃当前修改？','Discard unsaved changes?'),t('切换存档后，尚未写入的更改将丢失。','Opening another save will discard your unsaved changes.'),t('继续切换','Switch saves')))return
  busy(true)
  try{
    const s=choice==='choose'?await api('choose'):await api('open',{index:+choice})
    if(s){state.doc=s;resetMap();pathTo('');await render()}
  }finally{busy(false)}
}
async function history(){
  if(state.fogEdit)return state.fogEdit.log()
  let offset=0
  while(true){
    const s=state.doc,rows=s.history||[]
    const answer=dialog(t('本次会话 · 操作记录','Session history'),`<p class="history-meta">${esc(slotName(s.file))}　${t('启用','Active')} ${s.labels.length} / ${rows.length}　${s.dirty?t('有待写入的修改','Unsaved changes'):t('已与磁盘一致','Saved')}</p>
      <div class="history-rows">${rows.slice().reverse().map(r=>`<div class="history-entry ${r.enabled?'':'off'}">
        <small>${r.index+1}</small><div>${esc(r.label)}<small>${r.enabled?t('已启用','Active'):r.undone?t('已撤销','Undone'):t('已取消','Disabled')}${r.enabled!==r.savedEnabled?t(' · 待写入',' · Unsaved'):''}</small></div>
        <button data-index="${r.index}">${r.enabled?t('取消','Disable'):t('恢复','Restore')}</button></div>`).join('')||`<p>${t('暂无修改','No changes yet')}</p>`}</div>
      <p class="hint">${t('按原顺序重放已启用的操作。若后续修改依赖已取消的物品，请先取消相关修改。重新打开存档或恢复备份会清空列表。','Active actions replay in their original order. Disable dependent changes before removing an earlier action. Reopening the save or restoring a backup clears this list.')}</p>
      <details><summary>${t('存档信息','Save details')}</summary><p>${esc(s.file.path)}\n${s.lobby?t('已读取配套的 lobby.save','Companion lobby.save loaded'):t('当前仅有主存档','Main save only')} · ${s.blocks} ${t('个区块','blocks')} · ${s.types} ${t('类数据','data types')}</p></details>`,[['',t('完成','Done'),'primary']],'history')
    const list=$('.history-rows')
    list.scrollTop=offset
    list.onclick=e=>{const b=e.target.closest('button');if(b){offset=list.scrollTop;modal.close(b.dataset.index)}}
    const key=await answer
    if(!key)return
    const item=rows[Number(key)]
    if(!item||!await change('historyToggle',{index:item.index,enabled:!item.enabled},item.enabled?t('已取消操作','Action disabled'):t('已恢复操作','Action restored')))return
  }
}
async function backups(){
  if(state.fogEdit)return fogWarning()
  if(switching||document.querySelector('dialog[open]'))return
  const result=await backupList()
  if(!result)return
  if(result==='guard')return protectRewards(false)
  if(result==='current')return currentBackups()
  // The file may already be on disk when opening the new document fails.
  // Drop stale edit controls and the old session before showing the result.
  state.doc=result.data??null
  if(!state.doc)state.tab='atlas'
  resetMap()
  pathTo('')
  await render()
  const title=!state.doc?t('存档已写入，未能自动打开','Save written but could not be opened'):
    result.restoredToSource?t('已恢复到原槽位','Restored to the original slot'):
    result.created?t('已从备份创建存档','Created save from backup'):t('已覆盖并校验目标存档','Destination save replaced and verified')
  const file=state.doc?.file??{name:'slot'+result.slotId}
  const answer=await dialog(title,`<div class="bulk-scope">${esc(slotName(file))}${state.doc?.gameDate?' · '+esc(state.doc.gameDate):''}</div>
      ${result.warning?`<p>${esc(result.warning)}</p>`:''}
      ${!state.doc?`<p>${t('已关闭旧存档。请从「打开存档」重新选择目标槽位，无需再次恢复。','The previous document was closed. Use Open save to select the destination slot again. You do not need to restore it twice.')}</p>`:''}
      ${result.folder?`<p>${t('保存位置','Saved to')}\n${esc(result.folder)}</p>`:''}
      ${result.backup?`<p>${t('覆盖前的文件已备份到','Previous save backed up to')}\n${esc(result.backup)}</p>`:''}
      ${result.protection?`<p>${esc(result.protection)}</p>`:''}`,
      [['open',t('打开槽位文件夹','Open slot folder')],['',t('完成','Done'),'primary']],state.doc?'shield-check':'triangle-alert')
  if(answer==='open')await api('showFolder')
}
async function currentBackups(){
  const doc=state.doc
  if(!doc||switching)return
  async function allowed(){
    const why=backupBlocked(await api('backupStatus'))
    if(why)await dialog(t('暂时无法恢复','Cannot restore now'),`<p>${esc(why)}</p>`,undefined,'triangle-alert')
    return !why&&state.doc===doc
  }
  let backup
  busy(true)
  try{
    if(!await allowed())return
    const list=await api('backups')
    const choice=await dialog(t('当前文件备份','Backups for this file'),
      `<p>${list.length?t('恢复将替换当前整个槽位。写入前会再次备份。','Restoring replaces the entire slot. A backup will be made first.'):t('此存档还没有备份。','No backups yet.')}</p>
      ${list.map((path,i)=>`<button class="choice" title="${esc(path)}" data-close="${i}">${icon(path.endsWith('_reward')?'shield-check':'file-clock')}${esc(path.split('\\').pop().slice(0,19).replace('_',' '))}
      ${path.endsWith('_reward')?t('特典保护','Reward Guard'):''}<span>${t('恢复','Restore')}</span></button>`).join('')}`,
      [['guard',t('特典保护','Reward Guard')],['',t('关闭','Close')]],'history')
    if(choice==='guard')return protectRewards(false)
    if(!/^\d+$/.test(choice)||!list[+choice]||!await allowed())return
    backup=list[+choice]
  }finally{busy(false)}
  await save('restore',backup)
}
async function save(op,backup,slot){
  if(switching||!state.doc)return
  if(state.fogEdit)return fogWarning()
  busy(true)
  try{
    const result=await api(op,{revision:state.doc.revision,backup,slot})
    if(!result)return
    const created=op==='saveToNewSlot'
    if(created){resetMap();pathTo('')}
    if(result.data){state.doc=result.data;await render()}
    const copy=op==='export'
    const s=state.doc,heading=created?t('已保存并切换到新槽位','Saved to a new slot and opened it'):copy?t('已导出副本','Copy exported'):op==='restore'?t('已恢复存档','Backup restored'):t('已写入并校验','Saved and verified')
    const title=!copy && s.title ? slotTitle(s,...await Promise.all(['missions','quests'].map(key=>json(key).catch(()=>({}))))) : ''
    const target=copy?'':`<div class="bulk-scope">${esc(slotName(s.file))}${title?' · '+esc(title):''}<br>${s.gameDate?t('游戏读档时间　','In-game save date  ')+esc(s.gameDate):t('无法读取游戏列表时间','In-game save date unavailable')}</div>`
    const message=created?t('原槽位保持不变。请在游戏中按上方时间读取新档。','The original slot is unchanged. Look for the date above in the game’s Load menu.'):copy?t('原存档未改动，当前修改仍保留在编辑器中。副本已保存到','The original save is unchanged. Your edits are still in the editor. The exported copy is in'):t('请按上方槽位和时间读取游戏。写入前的文件已备份到','Load the slot and date shown above. The previous files were backed up to')
    const click=await dialog(heading,`${target}<p>${message}\n${esc(result.folder||result)}</p>${result.protection?`<p class="guard-info">${esc(result.protection)}</p>`:''}`,[['folder',t('打开文件夹','Open folder')],['',t('完成','Done'),'primary']],'shield-check')
    if(click==='folder')await api('showFolder')
  }finally{busy(false)}
}
document.addEventListener('keydown',e=>{
  if(!e.ctrlKey||modal.open||$('#slot-picker').open||document.querySelector('dialog[open]')||switching)return
  const k=e.key.toLowerCase()
  if(['z','y'].includes(k)&&/INPUT|TEXTAREA/.test(e.target.tagName))return
  const btn={s:e.shiftKey?'#save-new':'#commit',o:'#foot .slot',z:'#undo',y:'#redo'}[k]
  if(btn){e.preventDefault();$(btn)?.click()}
})
async function start(){
  // Keep the built-in emblem if the optional local game icon isn't installed.
  const emblem=new Image(44,44)
  emblem.alt=''
  emblem.onload=()=>$('#brand>svg')?.replaceWith(emblem)
  emblem.src='CrimsonDesert.ico'
  brand()
  $('#work .empty').textContent=t('正在读取本地存档…','Reading local saves…')
  busy(true)
  try{
    state.config=await api('config')
    state.doc=await api('init')
    await render()
  }catch(e){busy(false);await render();fail(e)}
}
start()
