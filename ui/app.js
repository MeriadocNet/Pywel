import icons from './icons.js'
import {atlas, resetMap} from './atlas.js'
import {bag} from './bag.js'
import {journal} from './journal.js'
import {skills} from './skills.js'
import {fields, knowledge, pathTo} from './records.js'
import {pickSlot, slotName} from './slots.js'

export const $ = (sel,parent=document)=>parent.querySelector(sel)
export const esc = s => String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c])
export function icon(name,size=18){
  return `<svg aria-hidden="true" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">${icons[name]||icons.circle}</svg>`
}
export const state={doc:null,tab:'atlas',config:null}
const modes={atlas:['地图探索','map',atlas],journal:['任务','scroll-text',journal],bag:['背包','backpack',bag],knowledge:['知识','book-open',knowledge],skills:['技能树','network',skills],fields:['全部字段','database',fields]}
const requests=new Map(), cache=new Map()
let next=0, timeout, switching=false
export function api(op,args={}){
  return new Promise((resolve,reject)=>{
    const id=++next
    requests.set(id,{resolve,reject})
    window.chrome.webview.postMessage({...args,op,id})
  })
}
window.chrome.webview.addEventListener('message',({data:{id,reply,error}})=>{
  const request=requests.get(id)
  requests.delete(id)
  if(request) error?request.reject(new Error(error)):request.resolve(reply)
})
export function json(name,source='catalog'){
  const url=`https://${source}.pywel.local/${name}.json`
  if(!cache.has(url))cache.set(url,fetch(url).then(r=>{if(!r.ok)throw Error("无法读取本地资源 "+name);return r.json()}))
  return cache.get(url)
}
export function toast(text){
  clearTimeout(timeout)
  $('#toast').textContent=text
  $('#toast').hidden=false
  timeout=setTimeout(()=>$('#toast').hidden=true,3500)
}
const modal=$('#modal')
export function dialog(title,body,actions=[['ok','确定']],image='info'){
  if(modal.open)modal.close('')
  modal.innerHTML=`<h2>${icon(image,21)}${esc(title)}</h2>${body}<div class="buttons">${actions.map(([id,label,cls])=>`<button class="${cls||''}" data-close="${id}">${esc(label)}</button>`).join('')}</div>`
  modal.returnValue=''
  modal.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>modal.close(b.dataset.close))
  modal.showModal()
  return new Promise(resolve=>modal.onclose=()=>resolve(modal.returnValue))
}
export const confirmBox=async(title,body,yes='确认修改')=>(await dialog(title,`<p>${esc(body)}</p>`,[['','取消'],['yes',yes,'primary']],'triangle-alert'))==='yes'
function fail(error){
  console.error(error)
  if(modal.open)modal.close('')
  dialog('无法完成操作',`<p>${esc(error?.message||error)}</p>`,[['ok','知道了']],'triangle-alert')
}
window.addEventListener('unhandledrejection',event=>{event.preventDefault();fail(event.reason)})
window.addEventListener('error',event=>{if(event.error)fail(event.error)})
function busy(b){ $('#busy').hidden=!b; switching=b }
function wire(id,fn){const e=$(id);if(e)e.onclick=fn}
function chromeUI(){
  const s=state.doc
  $('#tabs').innerHTML=Object.entries(modes).map(([k,[name,img]])=>`<button data-tab="${k}" class="${k===state.tab?'on':''}" ${!s?'disabled':''}>${icon(img,19)}${name}</button>`).join('')
  $('#tabs').querySelectorAll('button').forEach(b=>b.onclick=()=>openTab(b.dataset.tab))
  $('#tools').innerHTML=`<button id="undo" class="ghost" title="撤销  Ctrl+Z" ${!s?.canUndo?'disabled':''}>${icon('undo-2')}</button>
   <button id="redo" class="ghost" title="重做  Ctrl+Y" ${!s?.canRedo?'disabled':''}>${icon('redo-2')}</button><i class="sep"></i>
   <button id="export" class="out" title="导出到新文件夹" ${!s?'disabled':''}>${icon('file-output',17)}<span>导出副本</span></button>
   <button id="save-new" class="out" aria-label="保存至新槽位" title="保存至新槽位  Ctrl+Shift+S" ${!s?'disabled':''}>${icon('files',17)}<span>保存至新槽位</span></button>
   <button id="commit" class="primary" title="保存并备份  Ctrl+S" ${!s?.dirty?'disabled':''}>${icon('save',17)}写入存档</button>`
  wire('#undo',()=>change('undo',{},'已撤销'))
  wire('#redo',()=>change('redo',{},'已重做'))
  wire('#export',()=>save('export'))
  wire('#save-new',()=>slots(true))
  wire('#commit',()=>save('commit'))
  $('#foot').innerHTML=`<button class="slot ghost" title="${esc(s?.file.path||'选择主存档')}  Ctrl+O">${icon('folder-open',17)}${s?esc(slotName(s.file)):'打开存档'}${icon('chevrons-up-down',14)}</button>`+(s?`
  <button class="game-date ghost" title="主文件修改　${esc(s.file.date)}${s.canStamp?'&#10;点击更新游戏读档时间':''}" data-pending="${s.file.gameDate!==s.gameDate}" ${s.canStamp?'':'disabled'}>${s.gameDate?'读档　'+esc(s.gameDate):'文件　'+esc(s.file.date)}${s.canStamp?icon('pencil',13):''}</button>
  <i class="sep"></i><span>${icon('clock-3',15)}第 ${s.days+1} 天 · ${s.time}</span>
  <span title="背包格数">${icon('backpack',15)}${s.used} / ${s.capacity}</span>
  <i class="spacer"></i><button id="history" class="ghost ${s.dirty?'modified':'pristine'}">${icon('history',15)}操作记录 ${s.history?.length||0}${s.dirty?' · 待写入':''}</button>
  <button id="backups" class="ghost">${icon('history',16)}备份与恢复</button><i class="sep"></i><span id="version-label">v${s.version}</span>`:'')
  wire('#foot .slot',()=>slots())
  wire('#foot .game-date',stampSlot)
  wire('#backups',backups)
  wire('#history',history)
}
export async function openTab(tab){
  if(switching||!state.doc)return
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
  const loading=setTimeout(()=>{if(!root.childElementCount)root.innerHTML='<div class="empty" data-loading>正在读取存档数据…</div>'},200)
  try{
    if(!state.doc){
      root.innerHTML=`<div class="empty">${icon('folder-open',47)}<h2>打开红色沙漠存档</h2>选择存档槽内的 save.save 文件，编辑器会自动读取同目录的 lobby.save。<button class="primary" id="load">选择本地存档</button></div>`
      wire('#load',()=>slots())
    }else await modes[state.tab][2](root)
  }catch(e){
    root.innerHTML=`<div class="empty">${icon('triangle-alert',40)}<p>${esc(e.message)}</p><button id="retry">重新加载</button></div>`
    wire('#retry',render)
  }finally{clearTimeout(loading);busy(false)}
}
export async function change(command,data={},label='修改记录'){
  if(switching)return
  if(state.fogEdit&&command!=='fogBatch'){
    if(command==='undo'||command==='redo')return state.fogEdit.history(command==='undo')
    return toast('请先应用或退出迷雾预览。')
  }
  busy(true)
  const old=state.doc
  try{
    state.doc=await api('change',{command,label,revision:old.revision,...data})
    await render()
    toast(['undo','redo','historyToggle'].includes(command)?label:state.doc.labels.length===old.labels.length?'数值未变化':'已暂存 · '+label)
    return true
  }catch(e){fail(e)}
  finally{busy(false)}
}
async function stampSlot(){
  if(switching||!state.doc?.canStamp)return
  if(state.fogEdit)return toast('请先应用或退出迷雾预览。')
  const s=state.doc
  const {path,value,gameDate}=await api('slotStamp')
  if(state.doc!==s)return
  if(await confirmBox('更新读档时间',`${slotName(s.file)}\n${s.gameDate}  →  ${gameDate}\n\n只调整游戏读档列表中的日期和时间，不推进世界时间。该修改可撤销，点击「写入存档」后生效。`,'暂存修改'))
    await change('setField',{lobby:true,path,value},'更新读档时间 · '+gameDate)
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
  if(state.doc?.dirty&&!await confirmBox('放弃当前修改？','切换存档后，尚未写入的更改将丢失。','继续切换'))return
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
    const answer=dialog('本次会话 · 操作记录',`<p class="history-meta">${esc(slotName(s.file))}　已启用 ${s.labels.length} / ${rows.length}　${s.dirty?'有待写入的修改':'已与磁盘一致'}</p>
      <div class="history-rows">${rows.slice().reverse().map(r=>`<div class="history-entry ${r.enabled?'':'off'}">
        <small>${r.index+1}</small><div>${esc(r.label)}<small>${r.enabled?'已启用':r.undone?'已撤销':'已取消'}${r.enabled!==r.savedEnabled?' · 待写入':''}</small></div>
        <button data-index="${r.index}">${r.enabled?'取消':'恢复'}</button></div>`).join('')||'<p>暂无修改</p>'}</div>
      <p class="hint">按原顺序重放已启用的操作。若后续修改依赖已取消的物品，请先取消相关修改。重新打开存档或恢复备份会清空列表。</p>
      <details><summary>存档信息</summary><p>${esc(s.file.path)}\n${s.lobby?'已读取配套的 lobby.save':'当前仅有主存档'} · ${s.blocks} 个区块 · ${s.types} 类数据</p></details>`,[['','完成','primary']],'history')
    const list=$('.history-rows')
    list.scrollTop=offset
    list.onclick=e=>{const b=e.target.closest('button');if(b){offset=list.scrollTop;modal.close(b.dataset.index)}}
    const key=await answer
    if(!key)return
    const item=rows[Number(key)]
    if(!item||!await change('historyToggle',{index:item.index,enabled:!item.enabled},item.enabled?'已取消操作':'已恢复操作'))return
  }
}
async function backups(){
  if(state.fogEdit)return toast('请先应用或退出迷雾预览。')
  const list=await api('backups')
  const choice=await dialog('备份与恢复',`<p>${list.length?'选择写入前的备份，可恢复该次修改前的完整存档。':'当前存档还没有备份。每次写入前，编辑器会将原文件保存在程序目录的 backups 文件夹中。'}</p>${list.map((path,i)=>`<button class="choice" title="${esc(path)}" data-close="${i}">${icon('file-clock')}${esc(path.split('\\').pop().slice(0,19).replace('_',' '))}<span>恢复</span></button>`).join('')}`,[['','关闭']],'history')
  if(choice)await save('restore',list[+choice])
}
async function save(op,backup,slot){
  if(switching||!state.doc)return
  if(state.fogEdit)return toast('请先应用或退出迷雾预览。')
  busy(true)
  try{
    const result=await api(op,{revision:state.doc.revision,backup,slot})
    if(!result)return
    const created=op==='saveToNewSlot'
    if(created){resetMap();pathTo('')}
    if(result.data){state.doc=result.data;await render()}
    const copy=op==='export'
    const s=state.doc,heading=created?'已保存并切换到新槽位':copy?'已导出副本':op==='restore'?'已恢复存档':'已写入并校验'
    const target=copy?'':`<div class="bulk-scope">${esc(slotName(s.file))}${s.title?' · '+esc(s.title):''}<br>${s.gameDate?'游戏读档时间　'+esc(s.gameDate):'无法读取游戏列表时间'}</div>`
    const message=created?'原槽位保持不变。请在游戏中按上方时间读取新档。':copy?'原存档未改动，当前修改仍保留在编辑器中。副本已保存到':'请按上方槽位和时间读取游戏。写入前的文件已备份到'
    const click=await dialog(heading,`${target}<p>${message}\n${esc(result.folder||result)}</p>`,[['folder','打开文件夹'],['','完成','primary']],'shield-check')
    if(click==='folder')await api('showFolder')
  }finally{busy(false)}
}
document.addEventListener('keydown',e=>{
  if(!e.ctrlKey||modal.open||$('#slot-picker').open||switching)return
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
  busy(true)
  try{
    state.config=await api('config')
    state.doc=await api('init')
    await render()
  }catch(e){busy(false);await render();fail(e)}
}
start()

