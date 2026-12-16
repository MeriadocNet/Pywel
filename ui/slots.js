import { $, api, esc, icon, json, state } from './app.js'

const auto=[0,1,2],manual=Array.from({length:9},(_,i)=>100+i)
const ids=[...auto,...manual]
const number=id=>String(id>=100?id-99:id+1).padStart(2,'0')
const label=id=>(id>=100?'手动存档 ':'自动保存存档 ')+number(id)
const idOf=file=>/^slot\d+$/i.test(file.name)?Number(file.name.slice(4)):NaN
const same=(a,b)=>a?.path.toLowerCase()===b?.path.toLowerCase()
export function slotName(file){
  const id=idOf(file)
  return ids.includes(id)?label(id):file.name
}

// Keep the host's original file indices even when the grid reorders slots or
// displays only one profile. Empty cells never get an index into the file list.
export async function pickSlot(saveMode){
  const s=state.doc,root=$('#slot-picker')
  const [list,missions,quests]=await Promise.all([api('slots'),json('missions').catch(()=>({})),json('quests').catch(()=>({}))])
  const active=list.find(f=>same(f,s?.file))
  const profiles=[...new Set(list.map(f=>f.profile))]
  const canSave=!!(active&&s?.lobby&&s.canStamp)
  const free=canSave?await api('freeSlots'):[]
  const why=!active?'请先打开游戏存档目录中的存档。':!canSave?'需要包含有效读档时间的配套文件 lobby.save。':
    !free.length?'手动槽位已满，可返回后导出副本。':''
  let profile=active?.profile??profiles[0],chosen=null
  root.innerHTML=`<header class="sp-head">
    <div class="sp-modes"><button data-mode="load">${icon('book-open',19)}读取存档</button>
    <button data-mode="save" ${s?'':'disabled'}>${icon('save',18)}保存至新槽位</button></div>
    <select aria-label="存档账号" ${profiles.length<2?'hidden':''}>${profiles.map((p,i)=>`<option value="${i}">账号 ${esc(p)}</option>`).join('')}</select>
    <button class="ghost sp-close" data-cmd="close" aria-label="关闭">${icon('x',20)}</button></header>
    <div class="sp-grid"></div>
    <div class="sp-detail" aria-live="polite"></div>
    <footer><button data-cmd="choose" class="ghost">${icon('folder-open',16)}浏览文件</button>
    <button data-cmd="stamp" class="ghost">${icon('clock-3',16)}更新读档时间</button>
    <span class="sp-keys"><kbd>↑↓←→</kbd> 选择</span>
    <button data-cmd="close" class="ghost"><kbd>Esc</kbd> 返回</button>
    <button data-cmd="apply" class="primary"></button></footer>`
  const el=selector=>$(selector,root),grid=el('.sp-grid'),detail=el('.sp-detail'),apply=el('[data-cmd=apply]')
  const accounts=el('select')
  const fileAt=id=>list.find(f=>f.profile===profile&&idOf(f)===id)
  const title=f=>f?.title||missions[f?.mission]?.name||quests[f?.quest]?.name||'未命名存档'
  const line=(text,info)=>`<h3>${text}<small>${info}</small></h3>`
  function card(id){
    const file=fileAt(id),empty=id>=100&&profile===active?.profile&&canSave?free.includes(id):!file
    const current=!!file&&same(file,active)
    const disabled=saveMode?(!canSave||!free.includes(id)):!file
    const chapter=quests[file?.quest]
    const quest=[chapter?.chapter,chapter?.name].filter(Boolean).join(' · ')
    return `<button type="button" class="sp-card ${file?'filled':'empty'} ${id<100?'auto':''}" data-id="${id}"
      aria-pressed="false" ${disabled?'disabled':''} title="${file?esc(file.path):label(id)}">
      <span class="sp-row"><b>${label(id)}</b><time>${file?icon('clock-3',13)+esc(file.gameDate||'时间未知'):'— / —　— : —'}</time></span>
      <span class="sp-row sp-name">${file?`<strong>${esc(quest||title(file))}</strong>`:
        `${icon(!empty?'lock':saveMode&&id>=100?'plus':'square-dashed-mouse-pointer',16)}${empty?'空槽位':'已占用'}`}
        ${current?'<em>当前</em>':''}</span>
      ${file?`<span class="sp-row sp-sub"><span>${esc(quest?title(file):'')}</span><small>${(file.size/1048576).toFixed(2)} MB</small></span>`:''}
    </button>`
  }
  function select(id,focus=false){
    chosen=id
    for(const b of grid.querySelectorAll('[data-id]'))b.setAttribute('aria-pressed',String(+b.dataset.id===id))
    apply.disabled=id==null
    el('[data-cmd=stamp]').disabled=!active||id!==idOf(active)||profile!==active.profile
    if(id==null)detail.textContent=saveMode?why:'没有可读取的游戏存档。可通过「浏览文件」打开主档。'
    else if(saveMode)detail.innerHTML=`<b>${esc(slotName(s.file))}　→　${label(id)}</b><span>包含暂存修改，使用当前时间。保存后切换到新档并清空会话记录，原档不变。</span>`
    else{
      const f=fileAt(id)
      detail.innerHTML=`<b>${label(id)}　${esc(title(f))}</b><span>游戏读档　${esc(f.gameDate||'未知')}　　 主文件修改　${esc(f.date)}</span>`
    }
    if(focus&&id!=null)el(`[data-id="${id}"]`).focus({preventScroll:true})
  }
  function draw(){
    if(saveMode&&active)profile=active.profile
    accounts.value=String(profiles.indexOf(profile))
    accounts.disabled=saveMode
    for(const b of root.querySelectorAll('[data-mode]'))b.setAttribute('aria-pressed',String(saveMode===(b.dataset.mode==='save')))
    const taken=manual.filter(id=>fileAt(id)).length
    grid.innerHTML=line('自动保存',saveMode?'仅供读取':`${auto.filter(id=>fileAt(id)).length} / 3`)+auto.map(card).join('')+
      line('手动保存',saveMode?`${free.length} 个可用槽位`:`${taken} / 9`)+manual.map(card).join('')
    el('[data-cmd=choose]').hidden=saveMode
    el('[data-cmd=stamp]').hidden=saveMode||!s?.canStamp||!active||profile!==active.profile
    apply.textContent=saveMode?'保存并切换':'读取存档'
    const first=list.find(f=>f.profile===profile&&ids.includes(idOf(f)))
    select(saveMode?(free[0]??null):active&&profile===active.profile&&ids.includes(idOf(active))?idOf(active):first?idOf(first):null)
  }
  accounts.onchange=()=>{profile=profiles[+accounts.value];draw()}
  function accept(){
    if(chosen==null)return
    root.close(saveMode?'new:'+chosen:String(list.indexOf(fileAt(chosen))))
  }
  root.onclick=e=>{
    const b=e.target.closest('button')
    if(!b||b.disabled)return
    if(b.dataset.mode){saveMode=b.dataset.mode==='save';draw()}
    else if(b.dataset.id)select(+b.dataset.id)
    else if(b.dataset.cmd==='apply')accept()
    else if(b.dataset.cmd)root.close(b.dataset.cmd==='close'?'':b.dataset.cmd)
  }
  grid.ondblclick=e=>{if(e.target.closest('[data-id]:enabled'))accept()}
  root.onkeydown=e=>{
    e.stopPropagation()
    if(e.target===accounts)return
    const step={ArrowLeft:-1,ArrowRight:1,ArrowUp:-3,ArrowDown:3}[e.key]
    if(step&&chosen!=null){
      e.preventDefault()
      for(let i=ids.indexOf(chosen)+step;i>=0&&i<ids.length;i+=step){
        if(!el(`[data-id="${ids[i]}"]`).disabled){select(ids[i],true);break}
      }
    }else if(e.key==='Enter'&&e.target.matches('[data-id]')){
      e.preventDefault();select(+e.target.dataset.id);accept()
    }
  }
  draw()
  root.returnValue=''
  root.showModal()
  select(chosen,true)
  return new Promise(resolve=>root.onclose=()=>{
    root.onclick=root.onkeydown=root.onclose=null
    root.replaceChildren()
    resolve(root.returnValue)
  })
}
