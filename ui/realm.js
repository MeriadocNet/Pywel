import { $, esc, api, state, change, json, icon, openTab, confirmBox } from './app.js'
import { t } from './i18n.js'
import { placeNames } from './records.js'
import { regions } from './regions.js'
import { royal } from './royal.js'

let section='contribution', file, scroll=0
const filter={text:'',group:'ruin',status:'all',page:0}
const button=label=>`<button class="primary" type="submit" disabled>${label||t('应用修改','Apply changes')}</button>`
const note=text=>`<p class="realm-note">${esc(text)}</p>`
const number=r=>`<input required type="number" min="${r.min}" max="${r.max}" value="${r.value}" step="1" title="${r.min} – ${r.max}">`
const option=(v,l,yes)=>`<option value="${esc(v)}" ${yes?'selected':''}>${esc(l)}</option>`

function camp(root,data){
  const field=r=>{
    const input=r.max===1
      ?`<select>${option(0,t('未建设','Not built'),!r.value)}${option(1,t('已建设','Built'),r.value)}</select>`
      :number(r)
    return `<label><span>${esc(r.name)}</span>${r.editable?input:`<input disabled value="${r.present===false?t('无物品堆叠','Missing stack'):r.value}">`}</label>`
  }
  const rows=['resources','facilities']
  root.innerHTML=note(t('资源只修改已有堆叠。扩建两次后可建设附属设施。修改建设标记不会完成剧情或派遣任务，游戏可能随任务进度重新计算。','Only existing resource stacks can change. Facilities require two expansions. Build flags do not complete quests or dispatches and may change with story progress.'))+
    `<form class="camp-form"><div class="realm-grid">${rows.map((name,i)=>`<div class="realm-card">
      <h3>${icon(i?'hammer':'boxes',21)}${i?t('营地扩建与设施','Camp facilities'):t('营地资源','Camp supplies')}</h3>
      <div class="camp-stack" data-camp="${name}">${data[name].map(field).join('')}</div>
      ${data[name].some(r=>!r.editable)?note(i?t('需要已有的初始营地记录及连续的扩建进度。','Requires an established camp and consecutive expansions.'):t('缺失或重复的物品堆叠保持原样。','Missing or duplicate stacks are left unchanged.')):''}
    </div>`).join('')}</div>
    <footer><button type="reset">${t('还原','Reset')}</button>${button(t('应用营地修改','Apply camp changes'))}</footer></form>`
  const form=$('form',root)
  function edits(){
    return Object.fromEntries(rows.map(k=>{
      const inputs=root.querySelectorAll(`[data-camp=${k}] :is(input,select)`)
      return [k,data[k].flatMap((r,i)=>r.editable&&+inputs[i].value!==r.value?[{key:r.key,value:+inputs[i].value}]:[])]
    }))
  }
  const update=()=>{ $('[type=submit]',form).disabled=Object.values(edits()).every(values=>!values.length) }
  form.oninput=update
  form.onreset=()=>queueMicrotask(update)
  form.onsubmit=async e=>{
    e.preventDefault()
    const values=edits()
    if(values.facilities.length&&!await confirmBox(t('修改营地设施','Change camp facilities'),t('将直接调整建设标记。建议另存至新槽位核对任务进度。','This changes construction flags. Check quest progress in a new save slot.')))return
    await change('editCamp',values,t('营地资源与设施','Camp supplies and facilities'))
  }
}

function estates(root,data){
  const rows=data.groups.flatMap(g=>g.rows)
  root.innerHTML=`<div class="property-list">${data.groups.map(g=>`<div class="realm-card"><h3>${esc(g.name)}</h3>
    ${g.note?note(g.note):''}
    ${g.rows.map(r=>`<form class="estate-row"><div><label>${esc(r.name)}</label><p>${esc(r.detail)}</p></div>
    ${r.options.length?`<select>${r.options.map(o=>option(o.value,o.label,o.value===r.value)).join('')}</select>`:number(r)}
    ${button(t('应用','Apply'))}</form>`).join('')}</div>`).join('')}</div>`
  root.querySelectorAll('form').forEach((form,i)=>{
    const r=rows[i],input=$('select,input',form)
    input.setAttribute('aria-label',r.name)
    input.oninput=()=>$('button',form).disabled=+input.value===r.value
    form.onsubmit=async e=>{
      e.preventDefault()
      if(r.kind==='level'&&!await confirmBox(r.name,t('修改等级会重置本级进度和升级条件，保留已领奖励记录。','Changing level resets progress and level requirements. Reward claims are preserved.')))return
      await change('editEstate',{kind:r.kind,key:r.key,value:+input.value},r.name+' · '+input.value)
    }
  })
}

export const occupationLabel=r=>r.occupied?t('解除占领','Liberate'):t('敌对占领','Occupy')
export async function editOccupation(r){
  if(!r.events.length)return
  const label=occupationLabel(r)+' · '+r.name
  const message=r.occupied?t('解除该地点的占领事件，保留任务和奖励进度。','Liberate this site without resolving quests or rewards.'):
    t(`恢复原有敌对势力「${r.enemy}」及其占领事件。`,`Restore the original occupation by ${r.enemy}.`)
  if(await confirmBox(label,message))
    await change('editStronghold',{kind:'occupation',key:r.key,value:r.occupied?0:r.events[0].value},label)
}

function sites(root,data,levels,names,coords){
  const battle=section==='occupation'
  const limit=45
  const categories=[['ruin',t('遗迹','Ruins')],['other',t('建筑与据点','Buildings & sites')],...[4,5,6,7,8].map(id=>[String(id),placeNames[id]])]
  const statuses=battle?[['all',t('全部状态','All states')],['occupied',t('已占领','Occupied')],['free',t('已解放','Liberated')],['limited',t('受保护或特殊事件','Protected or scripted')]]:
    [['all',t('全部状态','All states')],['unknown',t('未解锁','Locked')],['known',t('已解锁','Unlocked')]]
  if(!statuses.some(([k])=>k===filter.status))filter.status='all'
  root.innerHTML=note(battle?
    t('恢复原有敌对势力或解除占领。仅支持本地数据中可核对的初始事件，限时、受保护或其他特殊状态不可修改。不会结算任务和奖励。','Restore the original hostile faction or liberate a site. Only verified initial events are editable. Timed, protected or special states are read-only. Quests and rewards are unchanged.'):
    t('解锁地点知识并显示地图位置。解谜进度、敌对占领及任务奖励分别保留。','Unlock location knowledge to reveal a map location. Puzzle progress, occupation and rewards stay unchanged.'))+
    `<div class="site-filters">${battle?'':`<select id="site-group" aria-label="${t('分类','Type')}">${categories.map(([id,name])=>option(id,name,filter.group===id)).join('')}</select>`}
    <select id="site-status" aria-label="${t('状态','Status')}">${statuses.map(([id,name])=>option(id,name,filter.status===id)).join('')}</select>
    <input type="search" placeholder="${t('搜索地点、势力或编号','Search site, faction or ID')}" value="${esc(filter.text)}"></div><div class="site-results"></div>`
  const results=$('.site-results',root)
  function list(){
    const group=+filter.group
    let rows=battle?data.rows.filter(r=>r.enemy||r.occupied):
      group?state.config.actions[group].keys.filter(k=>names[k]).map(k=>({name:names[k],key:k,knowledge:k,landmark:true,discovered:!!levels[k]})):
        data.rows.filter(r=>r.ruin===(filter.group==='ruin'))
    const term=filter.text.toLowerCase().trim()
    rows=rows.filter(r=>(!term||[r.name,r.key,r.knowledge,r.enemy].join(' ').toLowerCase().includes(term))&&
      (filter.status==='all'||(battle?filter.status==='limited'?!r.events.length:r.occupied===(filter.status==='occupied'):r.discovered===(filter.status==='known'))))
      .sort((a,b)=>a.key-b.key)
    const pages=Math.max(1,Math.ceil(rows.length/limit))
    filter.page=Math.min(filter.page,pages-1)
    const visible=rows.slice(filter.page*limit,(filter.page+1)*limit)
    const missing=rows.filter(r=>!r.discovered).map(r=>r.key)
    results.innerHTML=`<div class="site-summary"><b>${rows.length} ${t('个地点','sites')}</b>
      ${!battle&&group?`<button id="site-all" ${missing.length?'':'disabled'}>${t('解锁筛选结果','Unlock matches')} · ${missing.length}</button>`:''}
      <div><button id="site-prev" ${filter.page?'':'disabled'}>${icon('chevron-left',15)}</button> ${filter.page+1} / ${pages} <button id="site-next" ${filter.page===pages-1?'disabled':''}>${icon('chevron-right',15)}</button></div></div>
      <div class="site-list">${visible.map((r,i)=>{
        const on=battle?r.occupied:r.discovered
        const locked=battle&&!r.events.length
        const status=battle?(on?t('敌对占领','Occupied'):t('已解放','Liberated')):(on?t('已解锁','Unlocked'):t('未解锁','Locked'))
        const action=battle?occupationLabel(r):(on?t('移除解锁','Forget'):t('解锁','Unlock'))
        return `<div class="site-row">${icon(battle?'swords':r.ruin?'landmark':'castle',20)}
        <div><strong>${esc(r.name)}</strong><small>#${r.key}${battle&&r.enemy?'　·　'+esc(r.enemy):''}${locked?'　·　'+t('特殊状态或事件不匹配','Special state or event mismatch'):''}</small></div>
        <span class="${on?(battle?'hostile':'known'):battle?'known':''}">${status}</span>
        ${coords[r.knowledge]?`<button class="ghost site-locate" data-locate="${r.knowledge}" title="${t('在地图上查看','Show on map')}">${icon('locate-fixed',17)}</button>`:''}
        <button data-site-row="${i}" ${locked||r.landmark&&on?'disabled':''}>${locked?t('只读','Read-only'):r.landmark&&on?t('已解锁','Unlocked'):action}</button></div>`
      }).join('')||note(t('没有匹配的地点。','No matching locations.'))}</div>`
    function page(delta){filter.page+=delta;list();root.scrollTop=0}
    $('#site-prev',root).onclick=()=>page(-1)
    $('#site-next',root).onclick=()=>page(1)
    results.querySelectorAll('[data-locate]').forEach(b=>b.onclick=()=>{
      state.siteToShow=+b.dataset.locate
      return openTab('atlas')
    })
    if($('#site-all',root))$('#site-all',root).onclick=async()=>{
      if(await confirmBox(t('批量解锁地点','Unlock locations'),t(`将解锁筛选结果中的 ${missing.length} 个地点。`,`Unlock ${missing.length} matching sites?`)))
        await change('editLandmarks',{group,keys:missing},t('批量解锁 · ','Unlock · ')+placeNames[group])
    }
    results.querySelectorAll('[data-site-row]').forEach((b,i)=>b.onclick=async()=>{
      const r=visible[i],label=b.textContent+' · '+r.name
      if(battle)return editOccupation(r)
      if(r.discovered){
        const message=t('移除此地点知识和学习来源，保留任务进度。','Remove this location’s knowledge and learning source. Quests will be kept.')
        if(!await confirmBox(label,message))return
      }
      if(r.landmark)return change('editLandmarks',{group,keys:[r.key]},label)
      await change('editStronghold',{kind:'discover',key:r.key,value:Number(!r.discovered)},label)
    })
  }
  for(const [selector,key] of [['#site-group','group'],['#site-status','status'],['[type=search]','text']]){
    const el=$(selector,root)
    if(el)el.oninput=()=>{filter[key]=el.value;filter.page=0;list()}
  }
  list()
}

export async function realm(root){
  if(file!==state.doc.file.path){file=state.doc.file.path;scroll=0;filter.page=0;filter.text='';filter.status='all'}
  const pages=[
    ['contribution','shield',t('领地贡献度','Contribution'),'regionStats'],
    ['wanted','skull',t('通缉状态','Bounties'),'regionStats'],
    ['camp','tent',t('营地','Camp'),'camp'],
    ['estates','store',t('产业与知名度','Estates & renown'),'estates'],
    ['royal','crown',t('王室贸易','Royal Trading'),'royalTrading'],
    ['locations','landmark',t('遗迹与建筑','Ruins & buildings'),'strongholds'],
    ['occupation','swords',t('敌对占领','Occupation'),'strongholds']
  ]
  root.className='pane realm'
  root.innerHTML=`<aside><h2>${t('领地管理','Territory')}</h2><p>${t('帕卫尔','Pywel')}</p>
    ${pages.map(([id,symbol,name],i)=>([2,5].includes(i)?'<hr>':'')+`<button data-realm="${id}">${icon(symbol,19)}${name}</button>`).join('')}
    <hr><p>${t('建议将涉及任务的修改保存至新槽位，进游戏确认后再覆盖原档。','For changes involving quests, use a new slot and verify in game before overwriting the original.')}</p></aside>
    <section><h2></h2><div class="realm-content"></div></section>`
  const body=$('.realm-content',root)
  let request=0
  async function load(id){
    const token=++request
    if(id!==section){section=id;scroll=0;filter.page=0;filter.status='all';filter.text=''}
    const [,symbol,name,op]=pages.find(p=>p[0]===id)
    root.querySelectorAll('[data-realm]').forEach(b=>b.classList.toggle('active',b.dataset.realm===id))
    $('section h2',root).innerHTML=icon(symbol,22)+esc(name)
    const initial=scroll
    body.innerHTML=note(t('正在读取…','Loading…'))
    try{
      const [data,levels,names,coords]=await Promise.all([api(op),id==='locations'&&api('knowledge'),
        id==='locations'&&json('knowledge'),op==='strongholds'&&json('nodes','world')])
      if(token!==request||!root.isConnected)return
      if(op==='regionStats')regions(body,data,id)
      else if(id==='camp')camp(body,data)
      else if(id==='estates')estates(body,data)
      else if(id==='royal'){
        const posts=document.createElement('div')
        await royal(posts,data)
        if(token!==request||!root.isConnected)return
        body.replaceChildren(posts)
      }
      else sites(body,data,levels,names,coords)
      body.scrollTop=initial
    }catch(e){if(token===request)body.innerHTML=note(e.message)}
  }
  body.onscroll=()=>{if(root.isConnected)scroll=body.scrollTop}
  root.querySelectorAll('[data-realm]').forEach(b=>b.onclick=()=>load(b.dataset.realm))
  await load(section)
}
