import { bindTreeRange } from './tree-range.js'
import { $, esc, icon, dialog, state, change, toast } from './app.js'
import { t } from './i18n.js'
import { flowGroup, sliceFlow, summarizeFlow, objectiveGraph } from './quest-graph.js'

let source,view
const regions=()=>t({16960:'埃尔南德',16961:'德梅尼斯',16962:'佩伦',16963:'德雷西亚',16964:'红色沙漠',16965:'灰鬃团',16967:'大海洋',0:'其他地区'},
  {16960:'Hernand',16961:'Demeniss',16962:'Pailune',16963:'Delesyia',16964:'Crimson Desert',16965:'Greymanes',16967:'Great Ocean',0:'Other areas'})
const marker=(s,extra='')=>`<i class="qt-dot qt-s${s} ${extra}"></i>`
const primary=(cmd,text,img='check',disabled=false)=>`<button data-action="${cmd}" class="primary" ${disabled?'disabled':''}>${icon(img,15)}${text}</button>`


export function questTree(root,{db,flows,knowledge,name,status,statusName,dlcIds,qs,tracedQuest,openList}){
  const here=state.doc.file.path+'|'+state.config.dlc
  if(here!==source){source=here;view={key:tracedQuest,group:null,q:'',area:'main',rail:0,top:0}}
  const {details}=db,groups=new Map(),rowByKey=new Map()
  const title=r=>name('quest',r.key)
  function add(row,id,label,region,area){
    if(!groups.has(id))groups.set(id,{id,label,region,area,rows:[]})
    const group=groups.get(id)
    group.rows.push(row);rowByKey.set(row.key,{row,group})
  }
  for(const r of flows){
    const main=r.kind==='main'
    const chapter=r.chapter===1000?t('序章','Prologue'):r.chapter>=1001&&r.chapter<=1012?
      t('第 '+(r.chapter-1000)+' 章','Chapter '+(r.chapter-1000)):r.chapter===1013?t('终章','Epilogue'):t('后续','Afterword')
    const label=main?details.quest[r.key]?.chapter||chapter:
      knowledge[r.sectionKnowledge]||t('其他任务','Other quests')+' #'+r.section
    add(r,flowGroup(r),label,main?chapter:regions()[r.region]||'#'+r.region,main?'main':'faction')
  }
  // Catalog-only entries have no validated completion plan. Keep their
  // objective trees and the existing per-record editor available.
  const kindNames={main:t('未分类主线','Other main quests'),regional:t('地区任务','Regional quests'),challenge:t('挑战任务','Challenges'),other:t('其他任务','Other quests')}
  const extra=new Map()
  for(const key of qs)if(!rowByKey.has(key)){
    const item=details.quest[key],kind=item?.kind||'other'
    const category=(dlcIds.quest.has(key)?'DLC · ':'')+(item?.chapter||kindNames[kind]||kindNames.other)
    if(!extra.has(category))extra.set(category,[])
    extra.get(category).push(key)
  }
  for(const [category,keys] of extra){
    keys.sort((a,b)=>a-b)
    keys.forEach((key,i)=>{
      const missions=db.children.get(key)||[]
      const page=Math.floor(i/20),label=category+(keys.length>20?' · '+(page+1):'')
      add({key,kind:'single',missions,edges:missions.flatMap(m=>(details.mission[m]?.children||[]).map(k=>[m,k])),
        conditional:[],stages:[],keptStages:[],completed:status('quest',key)===5,single:true},
        'single/'+category+'/'+page,label,t('单项编辑','Individual edits'),'single')
    })
  }
  if(!groups.size)return openList()
  const first=rowByKey.get(view.key)||rowByKey.get(tracedQuest)||rowByKey.get(flows.find(r=>status('quest',r.key)===2)?.key)||rowByKey.values().next().value
  view.group=first.group.id;view.area=first.group.area;view.key=first.row.key
  const group=()=>groups.get(view.group),active=()=>rowByKey.get(view.key).row
  const searchable=new Map([...rowByKey].map(([key,{row,group:g}])=>{
    const q=details.quest[key]
    return [key,[title(row),key,q?.zh,q?.en,q?.code,g.label,g.region,...row.missions.flatMap(k=>[k,name('mission',k),details.mission[k]?.code])].join(' ').toLowerCase()]
  }))
  const wrap=document.createElement('div')
  wrap.className='quest-tree'
  root.replaceChildren(wrap)
  const el=s=>$(s,wrap)
  const areas=[['main',t('主线','Main')],['faction',t('地区势力','Factions')],['single',t('其他','Other')]]
  wrap.innerHTML=`<aside class="qt-index"><header><h2>${icon('git-fork',21)}${t('任务树','Quest tree')}</h2>
    <button data-action="list" class="ghost">${icon('list',15)}${t('列表','List')}</button></header>
    <div class="qt-search">${icon('search',16)}<input type="search" placeholder="${t('搜索任务、目标或编号','Quests, objectives, IDs')}" value="${esc(view.q)}"></div>
    <nav>${areas.map(([id,label])=>`<button data-area="${id}">${label}</button>`).join('')}</nav>
    <div class="qt-groups"></div>
    <button data-action="individual">${icon('list-checks',15)}${t('全部任务、目标与阶段','All quests and stages')}</button>
    </aside>
    <section class="qt-map"><header></header>
      <div class="qt-scroll"><div class="qt-canvas" tabindex="0" role="group" aria-label="${t('任务连线','Connect quests')}"></div></div>
      <div class="qt-help"></div><div class="qt-actions"></div>
    </section>
    <aside class="qt-detail"></aside>`
  const rail=el('.qt-groups'),search=el('input[type=search]'),pane=el('.qt-detail'),scroll=el('.qt-scroll'),canvas=el('.qt-canvas')
  const matched=row=>searchable.get(row.key).includes(view.q.trim().toLowerCase())
  const firstMatch=g=>g.rows.find(matched)
  function renderGroups(){
    const query=view.q.trim()
    for(const b of wrap.querySelectorAll('[data-area]'))b.setAttribute('aria-pressed',String(!query&&view.area===b.dataset.area))
    let last=''
    const html=[]
    for(const g of groups.values()){
      if(query?!firstMatch(g):g.area!==view.area)continue
      if(g.area!=='main'&&g.region!==last)html.push(`<h4>${esc(g.region)}</h4>`)
      last=g.region
      if(query){
        for(const r of g.rows.filter(matched)){
          html.push(`<button data-result="${r.key}" class="${r.key===view.key?'active':''}">
            <span>${esc(title(r))}<small>${esc(g.label)} · #${r.key}</small></span>${marker(status('quest',r.key))}</button>`)
        }
      }else{
        html.push(`<button data-group="${esc(g.id)}" class="${g.id===view.group?'active':''}"><span>${g.area==='main'?`<small>${esc(g.region)}</small>`:''}${esc(g.label)}</span>
          <b>${g.rows.filter(r=>r.completed).length}/${g.rows.length}</b></button>`)
      }
    }
    rail.innerHTML=html.join('')||`<p>${t('未找到匹配的记录','No matching records')}</p>`
    rail.scrollTop=view.rail
  }
  function choose(g,key){
    cancel()
    view.group=g.id;view.area=g.area
    const progress=g.rows.find(r=>status('quest',r.key)===2)||g.rows.find(r=>!r.completed)
    view.key=key??progress?.key??g.rows[0].key
    view.top=0
    renderGroups();renderMap()
    el('.qt-quest.is-current')?.scrollIntoView({block:'nearest'})
  }
  function renderMap(){
    const g=group(),single=g.area==='single'
    el('.qt-map header').innerHTML=`<div><small>${esc(g.region)} · ${g.rows.length} ${t('个任务','quests')}</small><h2>${esc(g.label)}</h2></div>
      <span>${g.rows.filter(r=>r.completed).length} / ${g.rows.length}</span>`
    canvas.innerHTML=`<div class="qt-origin">${icon(single?'scroll-text':'git-fork',19)}</div>
      <div class="qt-branch">${g.rows.map((r,i)=>{
        const s=status('quest',r.key)
        return `<div class="qt-stop ${i%2?'right':'left'}">
          <button class="qt-quest ${r.key===view.key?'is-current':''}" data-quest="${i}" aria-pressed="${r.key===view.key}" title="${esc(title(r))} · #${r.key} · ${esc(statusName(s))}">
            ${marker(s)}<span><b>${esc(title(r))}</b>
            <small>${String(i+1).padStart(2,'0')} · ${dlcIds.quest.has(r.key)?'DLC · ':''}${esc(statusName(s))}${r.blocked&&!r.completed?' · '+icon('triangle-alert',12):''}</small></span>
          </button></div>`
      }).join('')}</div><svg class="qt-ink" aria-hidden="true"><polyline/></svg>`
    el('.qt-help').innerHTML=`<div>${marker(5)}${t('已完成','Completed')}${marker(2)}${t('进行中','Active')}${marker(0)}${t('未开始','Not started')}</div>
      <p>${single?t('右键查看详情。此组仅提供单项编辑。','Right-click for details. This group supports individual edits only.'):
        t('长按左键，从起点拖到终点后松开。所选区间按日志顺序计算。右键查看详情。','Hold the left button and drag between quests to select a journal range. Right-click for details.')}</p>`
    el('.qt-actions').innerHTML=single?`<button data-action="edit">${icon('pencil',15)}${t('编辑选中任务','Edit selected quest')}</button>`:
      `<span aria-live="polite"></span><button data-action="all">${icon('list-checks',16)}${g.area==='main'?t('完成本章','Complete chapter'):t('完成本节','Complete section')}</button>`
    scroll.scrollTop=view.top
    renderDetails()
  }
  function renderDetails(){
    const r=active(),graph=objectiveGraph(r.missions,r.edges)
    const conditional=new Set(r.conditional),missionStatus=k=>status('mission',k)
    const step=Math.min(18,112/Math.max(graph.depth,1)),x=n=>16+step*n.depth,y=n=>n.index*42+21
    const blocked=!r.completed&&r.blocked
    const count=r.missions.filter(k=>missionStatus(k)===5).length
    pane.innerHTML=`<header><div><small>${dlcIds.quest.has(r.key)?'DLC · ':''}#${r.key} · ${esc(statusName(status('quest',r.key)))}</small>
      <h2>${esc(title(r))}</h2></div><button data-action="details" title="${t('右键查看详情','Right-click for details')}">${icon('book-open',16)}${t('详情','Details')}</button></header>
      <div class="qt-sub"><span>${t('目标分支','Objective tree')} · ${count} / ${r.missions.length}</span>
        ${conditional.size?`<small>${t('虚线为条件分支','Dashed lines are conditional')}</small>`:''}</div>
      <div class="qt-objectives">${graph.nodes.length?`<div class="qt-objective-rows">
        <svg aria-hidden="true" width="${Math.ceil(36+step*graph.depth)}" height="${graph.nodes.length*42}">
        ${graph.links.map(({from:a,to:b,primary})=>{
          const route=primary?`M ${x(a)} ${y(a)} V ${y(b)-8} Q ${x(a)} ${y(b)} ${x(b)} ${y(b)}`:
            `M ${x(a)} ${y(a)} H 3 V ${y(b)} H ${x(b)}`
          return `<path d="${route}" class="${conditional.has(b.key)?'conditional':''} ${missionStatus(b.key)===5?'finished':''}"/>`
        }).join('')}</svg>
        ${graph.nodes.map(n=>`<button style="padding-left:${x(n)-6}px" data-mission="${n.key}" title="${esc(name('mission',n.key))} · #${n.key}">
          ${marker(missionStatus(n.key))}<span>${esc(name('mission',n.key))}</span><small>${esc(statusName(missionStatus(n.key)))}</small>
        </button>`).join('')}</div>`:`<p>${t('没有关联目标','No linked objectives')}</p>`}</div>
      ${blocked?`<p class="qt-warning">${icon('triangle-alert',15)} ${esc(r.blocked)}</p>`:''}
      <footer><button data-action="edit">${icon('pencil',15)}${t('单项编辑','Edit record')}</button>
        ${r.single?'':primary('finish',r.completed?t('已完成','Completed'):t('完成此流程','Complete flow'),'check',!!blocked||r.completed)}</footer>`
    const all=el('[data-action="all"]')
    if(all)all.disabled=group().rows.every(r=>r.completed)
  }
  async function detailsFor(kind,k){
    const row=kind==='quest'?rowByKey.get(k)?.row:active(),item=details[kind][k]
    const isQuest=kind==='quest',label=name(kind,k)
    const linked=isQuest?row.missions:item?.stages||[],linkType=isQuest?'mission':'stage'
    const body=`<div class="qt-popup">
      <p class="bulk-scope">${isQuest?t('任务','Quest'):t('目标','Objective')} #${k} · ${esc(statusName(status(kind,k)))}</p>
      ${item?.code?`<small>${esc(item.code)}</small>`:''}
      ${!isQuest?`<p>${esc(title(row))} · #${row.key}</p>`:''}
      ${linked.length?`<h4>${isQuest?t('关联目标','Objectives'):t('关联阶段','Stages')} · ${linked.length}</h4>
        <div class="qt-related">${linked.map(key=>`<div>${marker(status(linkType,key))}<span>${esc(name(linkType,key))}</span><small>#${key}</small></div>`).join('')}</div>`:''}
      ${isQuest&&row.keptStages.length?`<p>${t('共享或受保护阶段将保留','Shared or protected stages retained')} · ${row.keptStages.length}</p>`:''}
      ${!row.completed&&row.blocked?`<p class="qt-warning">${esc(row.blocked)}</p>`:''}</div>`
    const actions=[['',t('关闭','Close')],['edit',t('单项编辑','Edit record')]]
    if(isQuest&&!row.completed&&!row.blocked&&!row.single)actions.push(['finish',t('完成此流程','Complete flow'),'primary'])
    const result=await dialog(label,body,actions,'scroll-text')
    if(result==='edit')return openList(kind,k)
    if(result==='finish')return complete([row])
  }
  async function complete(rows){
    if(!rows.length||rows.some(r=>r.single)||!wrap.isConnected)return
    const {pending,blocked,missions,stages,kept}=summarizeFlow(rows,status)
    if(!pending.length)return toast(t('所选流程均已完成。','All selected quests are complete.'))
    const heading=t('完成任务流程','Complete quest flow')
    if(blocked.length)return dialog(t('所选流程包含受限任务','This selection contains blocked quests'),
      `<div class="qt-popup">${blocked.map(r=>`<p>${esc(title(r))} · #${r.key}<br>${esc(r.blocked)}</p>`).join('')}
      <p class="bulk-note">${t('本次未做修改。可重新选择连续的可编辑任务。','No changes made. Select a consecutive range of editable quests.')}</p></div>`,[['',t('关闭','Close')]],'triangle-alert')
    const body=`<div class="qt-popup"><p class="bulk-scope">${t(`任务 ${pending.length} 项 · 目标 ${missions} 项 · 阶段 ${stages} 项`,`${pending.length} quests · ${missions} objectives · ${stages} stages`)}</p>
      <div class="qt-related">${rows.map(r=>`<div>${marker(status('quest',r.key))}<span>${esc(title(r))}</span><small>${r.completed?t('跳过','Skipped'):'#'+r.key}</small></div>`).join('')}</div>
      <p class="bulk-note">${t(`保留 ${kept} 个共享或受保护阶段。已完成的任务不变。整个选区记为一次操作。`,
        `Preserves ${kept} shared or protected stages and skips completed quests. One history entry covers the selection.`)}</p>
      <p>${t('只写入日志进度，不会触发剧情脚本、发放奖励或检查世界事件。跳过前置事件可能使后续任务中断，建议另存新槽位。','Only journal progress changes. This does not run story scripts, grant rewards or check world events. Skipping prerequisites can interrupt later quests. Use a new slot.')}</p></div>`
    const result=await dialog(heading,body,[['',t('取消','Cancel')],['yes',t('确认完成','Complete selection'),'primary']],'triangle-alert')
    if(result!=='yes'||!wrap.isConnected)return
    await change('questFlow',{keys:rows.map(r=>r.key)},heading+' · '+(rows.length===1?title(rows[0]):group().label+' × '+pending.length))
  }
  function select(index){
    const r=group().rows[index]
    if(!r)return
    view.key=r.key
    for(const b of canvas.querySelectorAll('[data-quest]')){
      const current=+b.dataset.quest===index
      b.classList.toggle('is-current',current);b.setAttribute('aria-pressed',String(current))
    }
    if(search.value)renderGroups()
    renderDetails()
  }
  const {cancel,dragging}=bindTreeRange({canvas,scroll,el,select,attribute:'quest',
    canStart:()=>group().area!=='single',
    apply:(start,end)=>complete(sliceFlow(group().rows,start,end))})
  wrap.oncontextmenu=e=>{
    const node=e.target.closest('[data-quest],[data-mission]')
    if(!node)return
    e.preventDefault();cancel()
    if(node.dataset.mission)return detailsFor('mission',+node.dataset.mission)
    select(+node.dataset.quest)
    return detailsFor('quest',view.key)
  }
  wrap.onclick=e=>{
    const b=e.target.closest('button')
    if(!b||b.disabled||dragging())return
    const {action,area,group:id,result,quest,mission}=b.dataset
    if(area){
      view.q=search.value='';view.rail=0
      const g=[...groups.values()].find(a=>a.area===area)
      if(g)choose(g)
    }else if(id)choose(groups.get(id))
    else if(result)choose(rowByKey.get(+result).group,+result)
    else if(quest!=null&&e.detail===0)select(+quest)
    else if(mission)return detailsFor('mission',+mission)
    else if(action==='individual'||action==='list')return openList()
    else if(action==='edit')return openList('quest',view.key)
    else if(action==='details')return detailsFor('quest',view.key)
    else if(action==='all')return complete(group().rows)
    else if(action==='finish')return complete([active()])
  }
  search.oninput=()=>{view.q=search.value;view.rail=0;renderGroups()}
  search.onkeydown=e=>{if(e.key==='Enter')el('[data-result]')?.click()}
  rail.onscroll=()=>{if(rail.isConnected)view.rail=rail.scrollTop}
  scroll.onscroll=()=>{if(scroll.isConnected)view.top=scroll.scrollTop}
  renderGroups();renderMap()
  el('.qt-groups .active')?.scrollIntoView({block:'nearest'})
  el('.qt-quest.is-current')?.scrollIntoView({block:'nearest'})
}
