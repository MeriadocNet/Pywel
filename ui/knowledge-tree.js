import { $,api,change,confirmBox,dialog,esc,icon,json,openTab,state,toast } from './app.js'
import { t } from './i18n.js'
import { craftDialog } from './craft-dialog.js'
import { bindTreeRange } from './tree-range.js'
import { knowledgeChanges,knowledgeGraph,knowledgeRange } from './knowledge-graph.js'

const initial=()=>({q:'',status:'all',root:0,scope:0,selected:0,expanded:new Set(),top:0,rail:0})
let source,view
const marker=s=>`<i class="qt-dot qt-s${s}"></i>`
const operations=()=>({
  learn:[t('习得','Learn'),'book-open'],max:[t('满级','Max'),'arrow-up'],forget:[t('遗忘','Forget'),'undo-2']
})
const changedName=action=>operations()[action][0]
const hiddenWarning=()=>t('这是游戏图鉴隐藏的内部记录，可能影响剧情、商店、区域或系统功能。游戏可能重算这些数值。建议另存新槽位。',
  'The journal hides these internal flags. Changes may affect story, shops, areas or systems. The game may recalculate them. Save to a new slot.')
const groupOptions=()=>[
  ['all',t('全部状态','All states')],['learned',t('已习得','Learned')],['missing',t('未习得','Unlearned')],
  ['new',t('带有新标记','Marked new')],['partial',t('未满级','Partially learned')],['max',t('已满级','At max level')]
]

export async function knowledgeTree(root,{tree,levels,names,groupIcons,edit,openList,fromList}){
  const file=state.doc.file.path+'|'+state.config.dlc
  if(source!==file){source=file;view={...initial(),hidden:false,dlcOnly:false}}
  if(fromList){
    const id=Number(fromList.group)||0
    view={...initial(),hidden:false,dlcOnly:fromList.dlcOnly,q:fromList.query,status:fromList.filter,
      root:tree.paths[tree.groups[id]?.members[0]]?.[0]||0,scope:id}
    if(id)view.selected=tree.groups[id]?.members[0]||0
  }
  const target=state.knowledgeTarget
  if(target){
    delete state.knowledgeTarget
    view={...initial(),hidden:!tree.paths[target],dlcOnly:false,q:'#'+target,selected:target}
  }
  const dlc=new Set(state.config.dlcKnowledge)
  const characters=new Map()
  const [profiles,indicators,descriptions,manuals]=await Promise.all([
    json('npc-relations'),api('knowledgeIndicators'),json('knowledge-details'),json('craft-manuals')])
  const unread=new Set(indicators.filter(k=>levels[k]))
  for(const profile of Object.values(profiles)){
    for(const key of profile.journal)characters.set(key,(characters.get(key)||0)+1)
  }
  if(!root.isConnected)return
  const wrap=document.createElement('div')
  wrap.className='quest-tree knowledge-tree'
  root.className='';root.onclick=null;root.replaceChildren(wrap)
  const el=s=>$(s,wrap)
  const modes=[['journal',t('图鉴','Journal')],['hidden',t('隐藏知识','Hidden')]]
  wrap.innerHTML=`<aside class="qt-index"><header><h2>${icon('git-fork',21)}${t('知识树','Knowledge tree')}</h2>
    <button data-kt="list" class="ghost">${icon('list',15)}${t('列表','List')}</button></header>
    <div class="qt-search">${icon('search',16)}<input type="search" aria-label="${t('搜索知识','Search knowledge')}" placeholder="${t('名称、#编号或分类','Name, #ID or category')}" value="${esc(view.q)}"></div>
    <nav>${modes.map(([id,n])=>`<button data-mode="${id}">${n}</button>`).join('')}</nav>
    <div class="kt-filter"><select aria-label="${t('知识状态','Knowledge status')}">${groupOptions().map(([k,v])=>`<option value="${k}">${v}</option>`).join('')}</select>
      ${state.config.dlc?`<button data-kt="dlc" title="${t('仅未知征途','DLC only')}" class="content-filter">${icon('waves',15)}DLC</button>`:''}</div>
    <div class="qt-groups"></div>
    <button data-kt="map">${icon('map-pin',15)}${t('其他地图记录','Map records')}</button></aside>
    <section class="qt-map"><header></header>
      <div class="qt-scroll"><div class="qt-canvas" tabindex="0" role="group" aria-label="${t('知识分类与连线','Knowledge groups and connections')}"></div></div>
      <div class="qt-help"></div><div class="qt-actions"><span aria-live="polite"></span>
        <button data-kt="collapse">${icon('chevron-up',14)}${t('收起分支','Collapse branches')}</button></div>
    </section><aside class="qt-detail"></aside>`
  const search=el('input[type=search]'),status=el('select'),rail=el('.qt-groups'),canvas=el('.qt-canvas')
  const scroll=el('.qt-scroll'),pane=el('.qt-detail')
  let model,limits,db,visible=[],result,request=0
  let skills=new Set(),map=new Set()
  const idName=id=>id===0?(view.hidden?t('全部隐藏知识','All hidden entries'):t('全部知识','All knowledge')):model.groups.get(id)?.name||'#'+id
  const name=key=>names[key]||db.codes?.[key]||'#'+key
  const path=id=>model.groups.get(id)?.path||[]
  const route=key=>model.paths.get(key)||[]
  const shade=key=>!levels[key]?0:levels[key]>=limits[key]?5:2
  const editable=k=>!skills.has(k)&&!map.has(k)
  const filtered=()=>!!view.q.trim()||view.status!=='all'
  const count=g=>`${g.known} / ${g.members.length}`
  const labels=keys=>keys.map(idName).join(' › ')
  const scopeTitle=id=>id?labels(path(id)):idName(0)
  const countsAt=id=>result.counts.get(id)||0
  const code=key=>`${dlc.has(key)?'DLC · ':''}#${key} · ${levels[key]||0} / ${limits[key]}`
  const active=()=>model.groups.get(view.root)||model.root
  const canWrite=()=>(!view.hidden||view.scope!==0)&&countsAt(view.scope)>0
  function select(index){
    const r=visible[index]
    if(!r)return
    view.selected=r.key;view.scope=r.group
    for(const b of canvas.querySelectorAll('[data-leaf]')){
      const on=+b.dataset.leaf===index
      b.classList.toggle('is-current',on)
      b.setAttribute('aria-pressed',String(on))
    }
    details()
  }

  const {cancel,dragging}=bindTreeRange({canvas,scroll,el,attribute:'leaf',select,
    canStart:i=>visible[i]?.editable===true,
    canEnd:(a,b)=>knowledgeRange(visible,a,b).length>0,
    apply:(a,b)=>batch(knowledgeRange(visible,a,b),visible[a].group,null,true)})
  async function load(){
    const token=++request
    cancel()
    const hidden=view.hidden
    wrap.setAttribute('aria-busy','true')
    try{
      const [catalog,meta]=hidden?await Promise.all([json('knowledge-hidden'),api('hiddenKnowledge')]):[tree,state.config]
      if(token!==request||!wrap.isConnected)return
      db=catalog;limits=meta.levels
      skills=new Set(hidden?meta.skills:[]);map=new Set(hidden?meta.map:[])
      model=knowledgeGraph(db,limits,names,levels,dlc,view.dlcOnly,unread)
      const newStatus=el('option[value=new]')
      newStatus.disabled=newStatus.hidden=hidden
      if(hidden&&view.status==='new')view.status='all'
      if(token===1&&target&&route(target).length)view.scope=route(target).at(-1)
      if(!model.groups.has(view.root))view.root=0
      if(!model.groups.has(view.scope))view.scope=view.root
      for(const b of wrap.querySelectorAll('[data-mode]'))b.setAttribute('aria-pressed',String(hidden===(b.dataset.mode==='hidden')))
      el('[data-kt=dlc]')?.setAttribute('aria-pressed',String(view.dlcOnly))
      search.value=view.q;status.value=view.status
      el('.qt-help').innerHTML=`<div>${marker(5)}${t('已满级','Max')}${marker(2)}${t('已习得','Learned')}${marker(0)}${t('未习得','Unlearned')}</div>
        <p>${t('右键查看详情。长按左键连起同组圆点，批量习得、满级或遗忘。','Right-click for details. Hold and drag across dots on one branch to learn, maximize or forget a range.')}</p>`
      refresh(false)
    }finally{if(token===request)wrap.removeAttribute('aria-busy')}
  }
  function openPath(key){
    for(const id of route(key))view.expanded.add(id)
  }
  function refresh(reset){
    cancel()
    if(reset){view.top=view.rail=0;view.expanded.clear();view.selected=0;view.scope=view.root}
    result=model.search(view.q,view.status)
    if(!countsAt(view.root)&&countsAt(0)){view.root=view.scope=0;view.top=0}
    if(!active().members.includes(view.selected)||!result.matches.has(view.selected)){
      view.selected=active().members.find(k=>result.matches.has(k))||0
    }
    if(view.selected&&(!view.expanded.size||reset))openPath(view.selected)
    if(filtered()&&result.matches.size<=70)for(const k of result.matches)openPath(k)
    renderRail();renderMap()
  }
  function renderRail(){
    const row=g=>`<button data-root="${g.id}" class="${view.root===g.id?'active':''}" aria-pressed="${view.root===g.id}">
      ${icon(groupIcons[g.id]||'book-open',16)}<span>${esc(idName(g.id))}</span><b>${filtered()?countsAt(g.id):count(g)}</b></button>`
    rail.innerHTML=row(model.root)+model.root.children.filter(id=>!filtered()||countsAt(id)).map(id=>row(model.groups.get(id))).join('')
    rail.scrollTop=view.rail
  }
  function leaf(key,group,i){
    const index=visible.length
    visible.push({key,group,editable:editable(key)})
    return `<div class="qt-stop ${i%2?'right':'left'}">
      <button class="qt-quest ${key===view.selected?'is-current':''}" data-leaf="${index}" data-key="${key}" aria-pressed="${key===view.selected}" title="${esc(name(key))} · ${code(key)}">
        ${marker(shade(key))}<span><b>${esc(name(key))}</b>
        <small>${unread.has(key)?`<em class="kt-new">${t("新","NEW")}</em>`:""}${!editable(key)?icon('external-link',11)+' ':''}${code(key)}</small></span></button></div>`
  }
  function branch(id,first=false){
    const node=model.groups.get(id)
    if(!node||!countsAt(id))return ''
    const open=first||view.expanded.has(id)
    const label=first?'':`<button data-branch="${id}" aria-expanded="${open}" class="kt-node depth-${node.path.length}" title="${esc(scopeTitle(id))}">
      ${icon(open?'chevron-down':'chevron-right',15)}<span>${esc(node.name)}</span>
      <small>${filtered()?countsAt(id):count(node)}</small></button>`
    if(!open)return label
    const leaves=node.keys.filter(k=>result.matches.has(k)).map((k,i)=>leaf(k,id,i)).join('')
    return label+`<div class="kt-children">${leaves?`<div class="qt-branch">${leaves}</div>`:''}${node.children.map(k=>branch(k)).join('')}</div>`
  }
  function renderMap(){
    cancel()
    visible=[]
    const g=active()
    el('.qt-map header').innerHTML=`<div><small>${view.hidden?t('隐藏知识 · 实验性','Hidden · Experimental'):t('图鉴知识','Journal')}${view.dlcOnly?' · DLC':''}
      ${filtered()?t(` · 匹配 ${countsAt(g.id)} 项`,` · ${countsAt(g.id)} matches`):''}</small><h2>${esc(idName(g.id))}</h2></div><span>${count(g)}</span>`
    canvas.innerHTML=countsAt(g.id)?`<div class="qt-origin">${icon(groupIcons[g.id]||'git-fork',20)}</div>
      ${branch(g.id,true)}<svg class="qt-ink" aria-hidden="true"><polyline/></svg>`:
      `<p class="kt-empty">${t('没有匹配的知识','No matching knowledge')}</p>`
    scroll.scrollTop=view.top
    details()
  }

  const noMatch=()=>t('尝试更换分类或清除筛选。','Try another group or clear the filters.')
  const destination=key=>skills.has(key)?['skills',t('打开技能树','Open Skills')]:['atlas',t('打开地图探索','Open Map')]
  function description(key){
    const level=levels[key]||0,versions=descriptions[key],recipe=manuals[key]
    const text=recipe?t(recipe.description,recipe.descriptionEn):
      t(...(versions?.[level]||versions?.[1]||[]))
    const contents=(text||'').trim().replace(/\{Key:([^{}]+)\}/gi,'[$1]')
      .replace(/\{Money:Money_Copper:(\d+)\}/gi,(_,n)=>n+t(' 铜币',' copper'))
      .replace(/\{StaticInfo:[^:{}]+:([^{}]+)\}/gi,'[$1]').replace(/\n{3,}/g,'\n\n')
    if(!contents||contents===name(key))return ''
    const title=t('游戏说明','In-game description')
    return `<details class="kt-description" ${level?'open':''}><summary>${title}</summary>
      <p>${esc(contents)}</p></details>`
  }
  function details(){
    const key=view.selected,g=model.groups.get(view.scope)
    const targets=g.members.filter(editable),skipped=g.members.length-targets.length
    const marked=targets.filter(k=>unread.has(k))
    const trail=(ids,current)=>ids.map(id=>`<button class="ghost" data-scope="${id}" aria-pressed="${current===id}">${esc(idName(id))}</button>`).join(icon('chevron-right',12))
    const operationButtons=Object.entries(operations()).map(([action,[label,image]])=>{
      const n=knowledgeChanges(targets,action,levels,limits).length
      return `<button data-batch="${action}" ${n&&canWrite()?'':'disabled'} title="${t('将修改 '+n+' 项','Will change '+n+' entries')}">${icon(image,14)}${label}</button>`
    }).join('')
    pane.innerHTML=`<header><div><small>${t('知识详情','Entry details')}</small><h2>${key?esc(name(key)):esc(idName(view.scope))}</h2></div></header>
      <div class="kt-body">${key?`<div class="kt-value">${marker(shade(key))}${code(key)}</div>
        <div class="kt-crumbs">${trail(route(key),view.scope)}</div>
        ${description(key)}
        ${manuals[key]?.options?.length?`<button data-kt="recipe">${icon('hammer',15)}${t('查看配方','View recipe')}</button>`:''}
        ${characters.has(key)?`<button data-kt="npc">${icon('heart',15)}${t('相关 NPC 好感度','NPC friendship')} · ${characters.get(key)}</button>`:''}
        ${!view.hidden&&levels[key]?`<button class="ghost" data-kt="indicator">${unread.has(key)?t('清除新标记','Mark as read'):t('标为新知识','Mark as new')}</button>`:''}
        ${db.codes?.[key]?`<code>${esc(db.codes[key])}</code>`:''}
        ${editable(key)?`<button class="primary" data-kt="edit">${icon('pencil',15)}${t('修改此项','Edit entry')}</button>`:
          `<p>${t('这项知识与其他记录联动，请在对应页面修改。','Use the linked editor to keep the associated records in sync.')}</p>
          <button data-kt="linked">${icon('external-link',14)}${destination(key)[1]}</button>`}`:
          `<p>${countsAt(view.root)?t('展开分支，选择一个圆点查看详情。','Expand a branch and select a dot to inspect the entry.'):noMatch()}</p>`}
        ${view.hidden?`<p class="qt-warning">${hiddenWarning()}</p>`:''}
      </div>
      <section class="kt-batch"><small>${t('批量修改范围','Batch scope')}</small>
        <div class="kt-crumbs">${trail([0,...path(g.id)],g.id)}</div>
        <p>${t('已习得 ','Learned ')}${count(g)} · ${t('已满级 ','Max ')}${g.maxed}</p>
        ${!countsAt(g.id)?`<p>${noMatch()}</p>`:!canWrite()?`<p>${t('请选择具体的隐藏分类。','Select a specific hidden category.')}</p>`:
          `<p>${filtered()?t('批量按钮包含筛选外条目和所有子类。','Batch buttons include filtered-out entries and subgroups.'):
          t('包含当前分类及下级分类。','Includes this group and all subgroups.')}${skipped?t(`跳过 ${skipped} 项联动记录。`,` Skips ${skipped} linked records.`):''}</p>`}
        <div class="kt-buttons">${operationButtons}</div>
        ${marked.length?`<button class="kt-mark-group ghost" data-kt="clear" ${canWrite()?'':'disabled'}>${t('清除此分类的新标记','Mark group as read')} · ${marked.length}</button>`:''}</section>`
    for(const b of canvas.querySelectorAll('[data-branch]'))b.classList.toggle('kt-scope',+b.dataset.branch===g.id)
  }

  async function mark(single){
    if(view.hidden)return
    const keys=single?[view.selected]:model.groups.get(view.scope).members.filter(k=>unread.has(k))
    if(!keys.length||single&&!levels[keys[0]])return
    const flag=single&&!unread.has(keys[0])
    const label=flag?t('标为新知识','Mark as new'):t('清除新标记','Mark as read')
    const scope=single?name(keys[0]):scopeTitle(view.scope)+' · '+keys.length
    if(!single&&!await confirmBox(label,scope+'\n'+t('清除此分类及子类的全部新标记，包含筛选外条目。知识等级和来源保持不变。',
      'Clear new flags throughout this group and subgroups, including filtered-out entries. Levels and learning sources stay unchanged.'),label))return
    await change('knowledgeIndicators',{keys,unread:flag},label+' · '+scope)
  }

  async function one(key){
    if(!editable(key)){
      const [tab,label]=destination(key)
      const go=await dialog(name(key),`<p>${esc(labels(route(key)))}<br>${code(key)}</p>
        <p>${t('请在专用页面修改相关记录，避免状态不同步。','Open the linked editor to keep the related records in sync.')}</p>`,
        [['',t('关闭','Close')],[tab,label,'primary']],'book-open')
      if(go===tab)await openTab(tab)
      return
    }
    if(!view.hidden)return edit(key)
    const now=levels[key]||0,max=limits[key]
    const choices=[['',t('取消','Cancel')]]
    if(now)choices.push(['forget',changedName('forget'),'bulk-danger'])
    if(max>1&&now<max)choices.push(['max',changedName('max')])
    if(now&&max>1)choices.push(['level',t('设为指定等级','Set level'),'primary'])
    else if(!now)choices.push(['learn',changedName('learn'),'primary'])
    const action=await dialog(name(key),`<div class="qt-popup"><small>${esc(labels(route(key)))}<br>${code(key)}<br>${esc(db.codes?.[key]||'')}</small>
      ${now&&max>1?`<input class="field" type="number" min="1" max="${max}" value="${now||1}">`:''}
      <p class="qt-warning">${hiddenWarning()}</p></div>`,choices,'triangle-alert')
    if(!action)return
    const value=action==='level'?Number($('#modal .field').value):1
    if(!Number.isInteger(value)||value<1||value>max)return toast(t('请输入有效等级','Enter a valid level.'))
    const label=t('隐藏知识 · ','Hidden knowledge · ')+name(key)
    if(!await confirmBox(label,hiddenWarning(),action==='level'?t('设为 ','Set to ')+value:changedName(action)))return
    await change('knowledgeSelection',{group:route(key).at(-1),keys:[key],action,value,confirmed:true,hidden:true,dlcOnly:view.dlcOnly},label)
  }

  async function batch(keys,group,action,range){
    const targets=keys.filter(editable)
    if(!targets.length||view.hidden&&!group)return
    const title=(view.dlcOnly?'DLC · ':'')+scopeTitle(group)
    const changes=a=>knowledgeChanges(targets,a,levels,limits)
    const options=action?[action]:Object.keys(operations())
    const choices=[['',t('取消','Cancel')]]
    for(const a of options){
      const n=changes(a).length
      if(n)choices.push([a,changedName(a)+' · '+n,a==='forget'?'bulk-danger':'primary'])
    }
    if(choices.length===1)return
    const preview=action?changes(action):targets
    const scope=range?t('仅修改连线选中的可见知识。','Only the visible entries in this range are included.'):
      t('包含此分类及全部子类，忽略搜索和状态筛选。','Includes all subgroups regardless of search and status filters.')
    const note=t('习得保留已有等级。满级按各项上限计算。遗忘清除学习来源，已发生的事件不会回退。整批可一次撤销。',
      'Learn preserves existing levels. Max uses each entry’s cap. Forget clears learning sources and leaves triggered events intact. Undo restores the whole batch.')
    const decision=await dialog(range?t('连线预览','Range preview'):changedName(action),`<div class="qt-popup">
      <div class="bulk-scope">${esc(title)}</div>
      <p>${scope} ${t('共 '+keys.length+' 项，可编辑 '+targets.length+' 项。','Editable entries '+targets.length+' / '+keys.length+'.')}</p>
      <div class="qt-related">${preview.slice(0,80).map(key=>`<div>${marker(shade(key))}<span>${esc(name(key))}</span><small>${code(key)}</small></div>`).join('')}
      ${preview.length>80?`<small>${t('另有 '+(preview.length-80)+' 项','Plus '+(preview.length-80)+' more')}</small>`:''}</div>
      <small>${note}</small>${view.hidden?`<p class="qt-warning">${hiddenWarning()}</p>`:''}</div>`,choices,'book-open')
    if(!decision)return
    const changed=changes(decision).length
    const label=(view.hidden?t('隐藏知识 · ','Hidden knowledge · '):t('知识 · ','Knowledge · '))+title+' · '+changedName(decision)+' ('+changed+')'
    if(view.hidden&&!await confirmBox(label,hiddenWarning(),changedName(decision)))return
    if(range||view.hidden)await change('knowledgeSelection',{group,keys:targets,hidden:view.hidden,confirmed:view.hidden,action:decision,dlcOnly:view.dlcOnly},label)
    else await change('knowledgeBatch',{group:group||'all',total:keys.length,action:decision,dlcOnly:view.dlcOnly},label)
  }

  const remember=()=>{view.top=scroll.scrollTop;view.rail=rail.scrollTop}
  scroll.onscroll=()=>{if(wrap.isConnected)view.top=scroll.scrollTop}
  rail.onscroll=()=>{if(wrap.isConnected)view.rail=rail.scrollTop}
  search.oninput=()=>{if(!model)return;view.q=search.value;refresh(true)}
  status.onchange=()=>{if(!model)return;view.status=status.value;refresh(true)}
  wrap.oncontextmenu=e=>{
    const leaf=e.target.closest('[data-leaf]')
    if(!leaf||!model)return
    e.preventDefault()
    if(dragging())cancel()
    select(+leaf.dataset.leaf)
    return one(view.selected)
  }
  wrap.onclick=e=>{
    const button=e.target.closest('button')
    if(!button||button.disabled||dragging()||wrap.hasAttribute('aria-busy'))return
    const d=button.dataset
    if(d.kt==='list'||d.kt==='map'){
      const group=d.kt==='map'?'map':view.hidden?'all':view.scope||'all'
      return openList({group,query:d.kt==='map'||view.hidden?'':view.q.replace(/^#(\d+)$/,'$1'),
        filter:['learned','missing'].includes(view.status)&&d.kt==='list'&&!view.hidden?view.status:'all',dlcOnly:view.dlcOnly})
    }
    if(d.kt==='dlc'||d.mode){
      const hidden=d.mode?d.mode==='hidden':view.hidden
      if(d.mode&&hidden===view.hidden)return
      view={...initial(),hidden,dlcOnly:d.kt==='dlc'?!view.dlcOnly:view.dlcOnly}
      return load()
    }
    if(!model)return
    remember()
    if(d.root!=null){
      view.root=+d.root
      refresh(true)
    }else if(d.branch!=null){
      const id=+d.branch
      view.scope=id
      const before=button.getBoundingClientRect().top
      if(view.expanded.has(id)){view.expanded.delete(id);view.selected=0}
      else{
        view.expanded.add(id)
        view.selected=model.groups.get(id).keys.find(k=>result.matches.has(k))||0
      }
      renderMap()
      const heading=el('[data-branch="'+id+'"]')
      heading?.focus({preventScroll:true})
      if(heading)scroll.scrollTop+=heading.getBoundingClientRect().top-before
    }else if(d.scope!=null){
      view.scope=+d.scope
      details()
    }else if(d.leaf!=null){
      if(e.detail===0)select(+d.leaf)
    }else if(d.kt==='collapse'){
      view.expanded.clear();view.selected=0;view.scope=view.root;view.top=0
      renderMap()
    }else if(d.kt==='edit')return one(view.selected)
    else if(d.kt==='recipe')return craftDialog(view.selected,name(view.selected))
    else if(d.kt==='indicator'||d.kt==='clear')return mark(d.kt==='indicator')
    else if(d.kt==='npc'){
      state.relationshipTarget=view.selected
      return openTab('life')
    }else if(d.kt==='linked')return openTab(destination(view.selected)[0])
    else if(d.batch&&canWrite())return batch(model.groups.get(view.scope).members,view.scope,d.batch,false)
  }
  await load()
}
