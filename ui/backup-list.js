import { $, api, dialog, esc, icon, json, state } from './app.js'
import { t } from './i18n.js'
import { slotName, slotTitle } from './slots.js'

const auto=[0,1,2], manual=Array.from({length:9},(_,i)=>100+i), slots=[...auto,...manual]
const label=id=>slots.includes(id)?slotName({name:'slot'+id}):t('来源未知','Unknown slot')
const kind=entry=>entry.interrupted?t('中断前备份','Before interruption'):entry.kind==='legacy'?t('旧版整库','Legacy snapshot'):
  entry.kind==='reward'?t('特典保护','Reward Guard'):t('编辑器','Editor')
const bytes=n=>n>0?(n/1048576).toFixed(2)+' MB':'—'
const missing=()=>t('未知','Unknown')
const tag=(text,cls='')=>`<span class="bp-tag ${cls}">${esc(text)}</span>`
const option=(value,text)=>`<option value="${esc(value)}">${esc(text)}</option>`
const field=(key,value)=>`<dt>${esc(key)}</dt><dd>${esc(value||'—')}</dd>`
const note=(text,warn=false)=>text?`<div class="bp-note ${warn?'bp-alert':''}">${icon(warn?'triangle-alert':'info',16)}<span>${esc(text)}</span></div>`:''
const gameBusy=()=>t('游戏正在运行。退出游戏并刷新后即可恢复备份。','The game is running. Close it and refresh to restore a backup.')
export const backupBlocked=({dirty=false,running=false}={})=>dirty||state.doc?.dirty?
  t('有未写入的修改，请先保存或撤销，再恢复备份。','Save or undo pending edits before restoring a backup.'):running?gameBusy():''
const emptyManual=()=>t('仅可另存到空的手动槽位。','Only empty manual slots can be used.')
const keepTime=()=>t('恢复后保留备份中的游戏读档时间。','The restored save keeps its original in-game timestamp.')
const empty=(head,body)=>`<div class="bp-empty">${icon('folder-clock',36)}<b>${esc(head)}</b><span>${esc(body)}</span></div>`

// Tokens and tickets live only in this dialog. The DOM addresses rows by index,
// and a write always uses the ticket issued for this backup and destination profile.
export async function backupList(){
  if($('#backup-picker'))return null
  const root=document.createElement('dialog')
  root.id='backup-picker'
  root.setAttribute('aria-labelledby','bp-heading')
  root.innerHTML=`<div class="bp-shell">
    <header class="bp-header">
      <h2 id="bp-heading">${icon('folder-clock',23)}${t('备份列表','Save backups')} <small></small></h2>
      <span class="bp-step"></span><span class="bp-fill"></span>
      ${state.doc?`<button class="ghost" data-cmd="current" disabled>${icon('history',16)}${t('当前文件备份','This file')}</button>`:''}
      ${state.doc?`<button class="ghost" data-cmd="guard">${icon('shield-check',16)}${t('特典保护','Reward Guard')}</button>`:''}
      <button class="ghost" data-cmd="refresh">${icon('rotate-cw',16)}${t('刷新','Refresh')}</button>
      <button class="ghost" data-cmd="close" aria-label="${t('关闭','Close')}">${icon('x',20)}</button>
    </header>
    <div class="bp-content"></div>
    <footer class="bp-footer"></footer>
    </div>
    <div class="bp-writing" role="status" hidden>${icon('loader-circle',24)}${t('正在校验并恢复备份…','Verifying and restoring the backup…')}</div>`
  document.body.append(root)
  const el=selector=>$(selector,root)
  const panel=el('.bp-content'),footer=el('.bp-footer')
  let entries=[],profiles=[],running=false,missions={},quests={},selected=null,profile='',plan=null,target=null
  let waiting=false,writing=false,choosing=false,sequence=0,answer=null,scroll=0,source=null
  const titles=Promise.all([json('missions').catch(()=>({})),json('quests').catch(()=>({}))])
  const filters={search:'',kind:'',profile:'',slot:''}
  const title=entry=>slotTitle(entry,missions,quests)
  const active=()=>entries[selected]
  const find=id=>plan?.targets?.find(slot=>slot.id===id)
  const sameProfile=()=>profile&&profiles.includes(profile)&&(!active()?.profile||profile===active().profile)
  const atOrigin=id=>!!active()?.profile&&active().profile===profile&&active().originId===id
  const restricted=slot=>!active()?.profile&&(slot?.occupied||!manual.includes(slot?.id))
  const safe=slot=>!!(active()&&!active().issue&&sameProfile()&&plan?.ticket&&slot&&slots.includes(slot.id)&&
    !restricted(slot)&&!slot.issue&&!waiting&&!writing&&!plan.running&&!running&&!state.doc?.dirty)
  const original=()=>active()?.profile&&slots.includes(active().originId)?find(active().originId):null
  function currentStatus(loading=false){
    const button=el('[data-cmd=current]')
    const why=backupBlocked({running:running||plan?.running})
    if(button){
      button.disabled=loading||waiting||writing||!state.doc||!!why
      button.title=why
    }
    return button&&!button.disabled
  }
  const command=(cmd,name,glyph,style='',disabled=false)=>`<button data-cmd="${cmd}" class="${style}" ${disabled?'disabled':''}>${glyph?icon(glyph,16):''}${esc(name)}</button>`
  const back=()=>command(choosing?'back':'close',choosing?t('返回备份列表','Back to backups'):t('返回','Back'),'chevron-left','ghost')
  const done=new Promise(resolve=>root.onclose=()=>{sequence++;root.remove();resolve(answer)})
  const close=result=>{if(!writing){answer=result;root.close()}}
  const step=()=>{el('.bp-step').innerHTML=choosing?icon('chevron-right',17)+t('选择目标槽位','Choose a destination'):''}

  function filtersBar(){
    const accounts=[...new Set(entries.map(e=>e.profile).filter(Boolean))]
    return `<div class="bp-filters">
      <label>${icon('search',16)}<input type="search" id="backup-search" autocomplete="off" aria-label="${t('搜索备份','Search backups')}" placeholder="${t('搜索标题、槽位或日期','Title, slot or date')}"></label>
      <select id="backup-profile" aria-label="${t('原账号','Source profile')}">
        ${option('',t('全部账号','All profiles'))}${accounts.map(p=>option(p,p)).join('')}
        ${entries.some(e=>!e.profile)?option('?',t('账号未知','Unknown profile')):''}</select>
      <select id="backup-slot" aria-label="${t('原槽位','Original slot')}">
        ${option('',t('全部槽位','All slots'))}${slots.map(id=>option(id,label(id))).join('')}</select>
      <select id="backup-kind" aria-label="${t('备份类型','Backup type')}">
        ${option('',t('全部类型','All types'))}${['editor','reward','legacy'].map(kindId=>option(kindId,kind({kind:kindId}))).join('')}</select>
    </div>`
  }
  function renderList(requireSelection=false){
    choosing=false
    target=null
    step()
    panel.innerHTML=`${filtersBar()}<div class="bp-body">
      <section class="bp-list"><div class="bp-columns">
        <span>${t('原槽位与标题','Source slot and title')}</span>
        <span>${t('游戏读档时间','Saved in game')}</span>
        <span>${t('备份创建时间','Backup created')} ${icon('arrow-down',13)}</span></div>
        <div class="bp-scroll"></div></section>
      <aside class="bp-detail"></aside>
    </div>`
    for(const key of Object.keys(filters)){
      const input=el('#backup-'+key)
      input.value=filters[key]
      input[key==='search'?'oninput':'onchange']=()=>{filters[key]=input.value;scroll=0;rows()}
      filters[key]=input.value
    }
    rows(requireSelection)
  }
  function rows(requireSelection=false){
    const query=filters.search.trim().toLowerCase()
    const shown=[]
    entries.forEach((e,i)=>{
      if(filters.profile && filters.profile!==(e.profile||'?'))return
      if(filters.slot!=='' && String(e.originId)!==filters.slot)return
      if(filters.kind && filters.kind!==e.kind)return
      if(query&&![title(e),label(e.originId),e.gameDate,e.savedAt,e.profile,kind(e)].join(' ').toLowerCase().includes(query))return
      shown.push(i)
    })
    el('#bp-heading small').textContent=shown.length===entries.length?String(entries.length):shown.length+' / '+entries.length
    const list=el('.bp-scroll')
    list.innerHTML=shown.map(i=>{
      const e=entries[i]
      return `<button class="bp-row" data-backup="${i}" aria-pressed="false">
        <span class="bp-origin">
          <span><b>${esc(label(e.originId))}</b>${e.current?tag(t('当前','Current'),'bp-gold'):''}
            ${e.issue?tag(t('不可用','Unavailable'),'bp-warn'):''}</span>
          <strong title="${esc(title(e))}">${esc(title(e))}</strong>
        </span>
        <span class="bp-date"><time>${esc(e.gameDate||missing())}</time><small>${esc(e.profile||t('账号未知','Unknown profile'))}</small></span>
        <span class="bp-date"><time>${esc(e.savedAt||missing())}</time><small>${icon(e.kind==='reward'?'shield-check':'archive',13)}${kind(e)}</small></span>
      </button>`
    }).join('')||(entries.length?empty(t('没有匹配的备份','No matching backups'),t('请更改筛选条件。','Try another search or filter.')):
      empty(t('暂无备份','No backups yet'),t('覆盖已有存档时，编辑器会先保留一份备份。','Existing saves are backed up before they are overwritten.')))
    list.scrollTop=scroll
    if(!shown.includes(selected))selected=requireSelection?null:shown.find(i=>!entries[i].issue)??shown[0]??null
    chooseEntry(selected,false)
    if(requireSelection&&selected==null)el('.bp-detail').innerHTML=empty(
      t('原备份已变更或移除','Backup changed or removed'),t('请重新选择要恢复的备份。','Select a backup again to continue.'))
  }

  function chooseEntry(index,focus=true){
    selected=index
    const e=active()
    const unchanged=e===source
    if(!unchanged)profile=e?.profile||''
    source=e
    for(const row of root.querySelectorAll('[data-backup]')){
      const on=+row.dataset.backup===index
      row.setAttribute('aria-pressed',String(on))
      if(on&&focus){
        row.focus({preventScroll:true})
        row.scrollIntoView({block:'nearest'})
      }
    }
    const detail=el('.bp-detail')
    detail.innerHTML=e?`<div class="bp-kicker">${icon(e.kind==='reward'?'shield-check':'archive',16)}
        ${kind(e)} · ${esc(label(e.originId))}</div>
      <h3>${esc(title(e))}</h3>
      <dl>${field(t('原账号','Source profile'),e.profile||missing())}
        ${field(t('游戏读档时间','Saved in game'),e.gameDate)}
        ${field(t('备份创建时间','Backup created'),e.savedAt)}
        ${field(t('备份大小','Backup size'),bytes(e.size))}</dl>
      ${!e.profile&&!e.issue?`<label class="bp-account">${t('目标账号','Destination profile')}
          <select id="backup-account">${option('',t('请先选择目标账号','Select a profile'))}${profiles.map(p=>option(p,p)).join('')}</select></label>`:''}
      <div class="bp-status" aria-live="polite"></div>`:empty(t('备份详情','Backup details'),t('选择备份后可查看恢复选项。','Select a backup to see restore options.'))
    detail.scrollTop=0
    const account=el('#backup-account')
    if(account){
      account.value=profile
      account.disabled=!profiles.length
      account.onchange=()=>{profile=account.value;loadTargets()}
    }
    // Changing a text filter need not re-scan twelve slots for the same row.
    if(unchanged&&!focus&&plan&&!plan.running&&plan.targets.some(safe))showActions()
    else loadTargets()
  }
  function showActions(message='',warn=false){
    currentStatus()
    const e=active(),slot=original()
    const status=el('.bp-status')
    if(status){
      if(!message&&e?.interrupted){
        message=t('上次写入中断，原槽位中的两个文件不匹配。此备份保留了写入前的完整存档。','A write was interrupted. The two files in the original slot do not match. This backup contains the complete save from before the write.')
        warn=true
      }
      if(!message&&e&&!e.profile)message=emptyManual()
      if(!message&&slot){
        if(slot.issue){message=slot.issue;warn=true}
        else if(slot.occupied)message=`${t('原槽位现有存档','Currently in original slot')}\n${title(slot)} · ${slot.gameDate||missing()}`
        else message=t('原槽位为空，可直接恢复或另选槽位。','The original slot is empty. Restore there or choose another slot.')
      }
      status.innerHTML=note(message,warn)
    }
    const canChoose=plan?.targets?.some(safe)
    footer.innerHTML=`${back()}<span class="bp-fill"></span>
      ${e?.profile&&slots.includes(e.originId)?command('origin',t('恢复到原槽位','Restore to original slot'),'rotate-ccw','',!safe(slot)):''}
      ${command('targets',t('选择目标槽位','Choose destination'),'grid-3x3','primary',!canChoose)}`
  }
  async function loadTargets(){
    const seq=++sequence,entry=active()
    waiting=false
    plan=null
    if(!entry){showActions();return}
    if(entry.issue){showActions(entry.issue,true);return}
    const blocked=backupBlocked({running})
    if(blocked){showActions(blocked,true);return}
    if(!profiles.length){showActions(t('没有检测到游戏存档账号。','No game save profiles found.'),true);return}
    if(!sameProfile()){
      showActions(entry.profile?t('原账号不在此电脑上。','The original profile is not on this computer.'):
        t('未识别原账号。请手动选择目标账号，只能另存到空的手动槽位。','Source profile unknown. Select a profile and an empty manual slot.'),true)
      return
    }
    waiting=true
    showActions(t('正在读取目标槽位…','Reading destination slots…'))
    try{
      const reply=await api('backupTargets',{token:entry.token,profile})
      if(seq!==sequence||!root.open)return
      waiting=false
      plan=reply
      if(plan.running){running=true;showActions(gameBusy(),true)}
      else if(!plan.targets.some(safe))showActions(!entry.profile?
        t('此账号没有可用的空手动槽位。请选择其他账号，或在游戏中腾出一个手动槽位再刷新。','No empty manual slots for this profile. Choose another profile or free a manual slot in the game and refresh.'):
        original()?.issue||t('没有可写入的槽位。请检查游戏状态后刷新。','No writable slots. Check the game and refresh.'),true)
      else showActions()
    }catch(error){
      if(seq!==sequence||!root.open)return
      waiting=false
      plan=null
      showActions(error.message,true)
    }
  }

  function renderTargets(){
    if(!plan?.targets.some(safe))return
    choosing=true
    scroll=el('.bp-scroll').scrollTop
    step()
    const entry=active()
    const card=id=>{
      const slot=find(id)
      const issue=slot?.issue||(!slot?t('槽位不可用','Unavailable'):restricted(slot)?t('仅限空的手动槽位','Empty manual slots only'):'')
      const occupied=slot?.occupied
      const summary=issue||(!occupied?t('空槽位','Empty slot'):title(slot))
      return `<button class="bp-card ${id<100?'auto':''} ${occupied?'':'bp-free'}" data-id="${id}"
          aria-pressed="false" ${safe(slot)?'':'disabled'} title="${esc(summary)}">
        <span><b>${esc(label(id))}</b>
          ${slot?.current?tag(t('当前','Current'),'bp-gold'):''}
          ${entry.profile&&entry.originId===id?tag(t('原位','Original')):''}
          <small>${issue?t('不可用','Blocked'):occupied?t('覆盖','Replace'):t('新增','New')}</small></span>
        <strong>${issue?icon('lock',14):!occupied?icon('plus',16):''}${esc(summary)}</strong>
        <span class="bp-card-meta">${occupied?esc(slot.gameDate||missing()):'—'}<small>${occupied?bytes(slot.size):''}</small></span>
      </button>`
    }
    const group=(text,ids)=>`<h3>${text}<small>${ids.filter(id=>find(id)?.occupied).length} / ${ids.length}</small></h3>${ids.map(card).join('')}`
    panel.innerHTML=`<div class="bp-source">
      <span>${icon('file-clock',17)}${esc(label(entry.originId))} · ${esc(title(entry))}</span>
      <span>${t('游戏读档','In game')} ${esc(entry.gameDate||missing())}</span>
      <span>${t('备份','Backup')} ${esc(entry.savedAt||missing())}</span>
      <span>${icon('user-round',15)}${esc(profile)}</span></div>
      <div class="sp-grid bp-grid">${group(t('自动保存','Autosaves'),auto)}${group(t('手动保存','Manual saves'),manual)}</div>`
    selectTarget(null)
    el('[data-id]:enabled')?.focus({preventScroll:true})
  }
  function selectTarget(id,focus=false){
    target=find(id)
    for(const card of root.querySelectorAll('[data-id]')){
      const selected=Number(card.dataset.id)===id
      card.setAttribute('aria-pressed',String(selected))
      if(selected&&focus)card.focus()
    }
    const tip=!active().profile?emptyManual():
      !target?t('选择一个空槽位，或覆盖已有的存档。','Select an empty slot or an existing save to replace.'):
      id<100?t('游戏可能覆盖自动存档。','The game may overwrite this autosave.'):
      target.occupied?t('覆盖前会自动备份目标存档。','The destination save will be backed up first.'):keepTime()
    const text=atOrigin(id)?t('恢复到原槽位','Restore to original slot'):target?.occupied?t('覆盖并恢复','Replace save'):t('新增并恢复','Create save')
    footer.innerHTML=`${back()}<span class="bp-fill"></span>
      <span class="bp-hint" aria-live="polite">${target?`<b>${esc(label(id))}</b>`:''}${tip}</span>
      ${command('write',target?text:t('确认槽位','Confirm slot'),'save','primary',!safe(target))}`
  }
  async function restore(slot){
    if(!safe(slot))return
    const entry=active(),ticket=plan.ticket
    const overwrite=slot.occupied,origin=atOrigin(slot.id)
    const confirm=overwrite?t('确认覆盖','Confirm overwrite'):origin?t('确认恢复','Restore save'):t('确认新增','Create save')
    const titleText=origin?
      (overwrite?t('覆盖原槽位的存档？','Replace the original save?'):t('恢复到空的原槽位？','Restore to the empty original slot?')):
      (overwrite?t('覆盖另一个槽位的存档？','Replace a different save?'):t('另存到空槽位？','Create a save in an empty slot?'))
    const effect=origin?
      (overwrite?t('写入前会自动备份原槽位的现有存档，再将它替换为所选备份。','The original save will be backed up before it is replaced with this backup.'):
        t('原槽位已空，将在原位重建存档，不会覆盖其他存档。','The original slot is empty. The save will be recreated there without replacing another save.')):
      (overwrite?t('写入前会自动备份目标槽位的现有存档。此操作会覆盖目标存档，原槽位保持不变。','The destination will be backed up before being overwritten. The original slot stays unchanged.'):
        t('将在空槽位新建存档，其他槽位保持不变。','A new save will be created in the empty slot. Other slots will stay unchanged.'))
    const body=`<section class="bp-confirm">
      <dl>${field(t('来源备份','Backup'),label(entry.originId)+' · '+title(entry))}
        ${field(t('备份创建时间','Backup created'),entry.savedAt)}
        ${field(t('保留读档时间','Time to keep'),entry.gameDate)}
        ${field(t('目标账号','Destination profile'),profile)}
        ${field(t('目标槽位','Destination slot'),label(slot.id))}
        ${overwrite?field(t('将被替换','Replacing'),title(slot)+' · '+(slot.gameDate||missing())):''}</dl>
      ${note(effect,overwrite)}
      ${!entry.profile?note(t('此备份的原账号未知。','The original profile is unknown.')+' '+emptyManual(),true):''}
      ${slot.id<100?note(t('此为自动保存槽位，游戏可能在下次自动保存时覆盖它。','The game may replace this slot on its next autosave.'),true):''}
      <p>${keepTime()} ${t('完成后将打开目标存档并清空当前操作记录。','The restored save will open and the session history will be cleared.')}</p>
    </section>`
    if(await dialog(titleText,body,[['',t('取消','Cancel')],['yes',confirm,'primary']],overwrite?'triangle-alert':'file-check-2')!=='yes')return
    if(!root.open||plan?.ticket!==ticket||!safe(slot))return
    writing=true
    el('.bp-shell').inert=true
    el('.bp-writing').hidden=false
    try{
      const result=await api('backupWrite',{ticket,slot:slot.id})
      if(result){answer={...result,restoredToSource:origin,slotId:slot.id};root.close();return}
    }catch(error){
      await dialog(t('未能恢复备份','Could not restore backup'),`<p>${esc(error.message)}</p>`,undefined,'triangle-alert')
    }finally{
      el('.bp-shell').inert=false
      el('.bp-writing').hidden=true
      writing=false
    }
    if(root.open)await refresh()
  }

  async function refresh(){
    const seq=++sequence
    currentStatus(true)
    const previous=active()
    if(!choosing&&el('.bp-scroll'))scroll=el('.bp-scroll').scrollTop
    choosing=false
    plan=null
    step()
    panel.innerHTML=empty(t('正在读取备份…','Reading backups…'),'')
    footer.innerHTML=back()
    try{
      const [list,names]=await Promise.all([api('backupList'),titles])
      if(seq!==sequence||!root.open)return
      ;[missions,quests]=names
      profiles=list.profiles
      running=list.running
      entries=list.entries.slice().sort((a,b)=>(b.savedAt||'').localeCompare(a.savedAt||''))
      const prior=previous?entries.findIndex(e=>previous.reference?e.reference===previous.reference:e.token===previous.token):-1
      selected=prior>=0?prior:null
      renderList(!!previous&&prior<0)
    }catch(error){
      if(seq!==sequence||!root.open)return
      panel.innerHTML=empty(t('无法读取备份','Could not read backups'),error.message)
    }
  }

  root.onclick=e=>{
    const btn=e.target.closest('button')
    if(!btn||btn.disabled||writing)return
    if(btn.dataset.backup!=null){chooseEntry(+btn.dataset.backup);return}
    if(btn.dataset.id!=null){selectTarget(+btn.dataset.id);return}
    switch(btn.dataset.cmd){
      case 'guard':if(state.doc)close('guard');break
      case 'current':if(currentStatus())close('current');break
      case 'close':close(null);break
      case 'refresh':refresh();break
      case 'origin':restore(original());break
      case 'targets':renderTargets();break
      case 'back':renderList();break
      case 'write':restore(target);break
    }
  }
  root.oncancel=e=>{
    e.preventDefault()
    if(writing)return
    if(choosing)renderList()
    else close(null)
  }
  root.onkeydown=e=>{
    e.stopPropagation()
    if(writing||e.target.matches('input,select'))return
    if(e.target.matches('[data-backup]')&&['ArrowUp','ArrowDown'].includes(e.key)){
      e.preventDefault()
      const row=e.key==='ArrowUp'?e.target.previousElementSibling:e.target.nextElementSibling
      if(row?.dataset.backup!=null)chooseEntry(+row.dataset.backup)
    }
    const delta={ArrowLeft:-1,ArrowRight:1,ArrowUp:-3,ArrowDown:3}[e.key]
    if(choosing&&delta&&e.target.matches('[data-id]')){
      e.preventDefault()
      for(let i=slots.indexOf(+e.target.dataset.id)+delta;i>=0&&i<slots.length;i+=delta){
        if(safe(find(slots[i]))){selectTarget(slots[i],true);break}
      }
    }
  }
  root.showModal()
  refresh()
  return done
}
