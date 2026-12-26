import { $, esc, icon, api, json, change, confirmBox, raw, state, toast } from './app.js'
import { t, english, locale } from './i18n.js'
import { questTree } from './quest-tree.js'

const typeName = kind => t({quest:'任务', mission:'目标', stage:'阶段'},{quest:'Quest',mission:'Objective',stage:'Stage'})[kind]
const statusLabels = () => t(['未开始','等待中','进行中','已暂停','已关闭','已完成'],['Not started','Pending','In progress','Paused','Closed','Completed'])
const categories = () => [
  ['all',t('全部任务','All quests'),'scroll-text'], ['main',t('主线任务','Main quests'),'flag'], ['regional',t('地区与势力','Regional & faction'),'book-open'],
  ['challenge',t('挑战任务','Challenges'),'swords'], ['other',t('其他任务','Other quests'),'list'],
  ...(state.config.dlc?[
    ['dlc',t('未知征途','DLC quests'),'waves'],['dlcMissions',t('DLC 目标','DLC objectives'),'flag'],
    ['dlcStages',t('DLC 阶段','DLC stages'),'database']
  ]:[]),
  ['mission',t('任务目标','Objectives'),'list-checks'], ['stage',t('阶段记录','Stages'),'database'], ['roots',t('挑战进度','Challenge progress'),'swords']
]
const pageSize = 60
const initial = () => ({group:'all', key:null, query:'', status:'', saved:false, page:0, y:0})
let treeMode = true, view = initial(), history = [], source, generation = 0
const catalogs = new Map()
const format = n => n.toLocaleString(locale())
const kindOf = group => ['stage','dlcStages'].includes(group) ? 'stage' : ['mission','roots','dlcMissions'].includes(group) ? 'mission' : 'quest'
const empty = text => `<div class="jr-empty">${icon('scroll-text',32)}<span>${text}</span></div>`

function indexCatalog(quests, missions, stages) {
  const children = new Map(), parents = new Map(), owners = new Map()
  const recovery = new Set(state.config.journal), challenges = new Set(state.config.challenge)
  const known = {quest:new Set(), mission:recovery, stage:new Set()}
  function add(map, key, child) {
    if (!map.has(key)) map.set(key, [])
    map.get(key).push(child)
  }
  for (const [id,m] of Object.entries(missions)) {
    const k = Number(id)
    if (m.quest) add(children,m.quest,k)
    for (const child of m.children) add(parents,child,k)
    for (const stage of m.stages) add(owners,stage,k)
    if (recovery.has(k)) {
      if (m.quest) known.quest.add(m.quest)
      for (const stage of m.stages) known.stage.add(stage)
    }
  }
  const details = {quest:quests,mission:missions,stage:stages}
  const name = (kind,key) => {
    const data = details[kind][key]
    return (kind === 'stage' ? data : data?.name || data?.en || data?.code) || `${typeName(kind)} #${key}`
  }
  const groupOf = key => {
    const group = quests[key]?.kind || 'other'
    return group === 'other' && known.quest.has(key) ? 'regional' : group
  }
  return {details, children, parents, owners, known, challenges, name, groupOf}
}

export async function journal(root) {
  const token = ++generation
  const path = state.doc.file.path
  if (source !== path) { source = path; view = initial(); history = []; treeMode = true }
  const language=locale(), statuses=statusLabels(), groups=categories()
  const statusName = n => statuses[n] ?? t(`状态 ${n}`,`Status ${n}`)
  const tag = n => `<span class="jr-state jr-s${n}">${statusName(n)}</span>`
  if (!catalogs.has(language)) {
    const catalog=Promise.all(['quests','missions','stages'].map(s=>json(s)))
      .then(data=>indexCatalog(...data)).catch(error=>{catalogs.delete(language);throw error})
    catalogs.set(language,catalog)
  }
  const [db, data] = await Promise.all([catalogs.get(language), api('journal')])
  if (generation !== token || language !== locale()) return
  const {details, children, parents, owners, known, challenges, name, groupOf} = db
  const saved = {quest:data.quests, mission:data.missions, stage:data.stages}
  const dlcIds = {quest:new Set(state.config.dlcQuests), mission:new Set(state.config.dlcMissions), stage:new Set(state.config.dlcStages)}
  if (!state.config.dlc) {
    for(const kind of ['quest','mission','stage'])for(const k of Object.keys(saved[kind]))
      if(dlcIds[kind].has(+k))delete saved[kind][k]
  }
  const status = (kind,k) => saved[kind][k] ?? 0
  const qs = Object.keys({...details.quest,...saved.quest}).map(Number)
  const tracedQuest = details.mission[data.trace]?.quest
  const score = k => (k === tracedQuest ? -100 : 0) +
    ['main','regional','challenge','other'].indexOf(groupOf(k))*10 +
    ([4,1,0,2,5,3][status('quest',k)] ?? 6)
  qs.sort((a,b)=>score(a)-score(b) || a-b)
  const all = {
    all:qs, mission:[...new Set([...Object.keys(details.mission).map(Number),...Object.keys(saved.mission).map(Number),...known.mission,...challenges])],
    stage:[...new Set([...Object.keys(details.stage).map(Number),...Object.keys(saved.stage).map(Number),...known.stage])],
    roots:[...challenges]
  }
  for (const k of ['main','regional','challenge','other']) all[k] = qs.filter(key=>groupOf(key)===k)
  if(state.config.dlc){
    all.dlc=qs.filter(k=>dlcIds.quest.has(k))
    all.dlcMissions=all.mission.filter(k=>dlcIds.mission.has(k))
    all.dlcStages=all.stage.filter(k=>dlcIds.stage.has(k))
  }
  if(treeMode){
    const [flows,knowledge]=await Promise.all([api('questFlows'),json('knowledge')])
    if(generation!==token||language!==locale()||state.tab!=='journal')return
    return questTree(root,{db,flows,knowledge,name,status,statusName,tag,dlcIds,qs,tracedQuest,
      openList:(kind,key)=>{
        if(generation!==token)return
        treeMode=false
        if(kind){history=[];view={...initial(),group:kind==='quest'?'all':kind,key}}
        return journal(root)
      }})
  }
  const wrap = document.createElement('div')
  wrap.className = 'jr'
  root.replaceChildren(wrap)
  const el = sel => $(sel,wrap)
  const groupsHtml = groups.map(([g,title,symbol],i)=>`
    ${g==='mission'?`<div class="jr-label">${t('关联记录','Related records')}</div>`:g==='dlc'?`<div class="jr-label">${t('扩展内容','Expansion')}</div>`:''}
    <button data-group="${g}">${icon(symbol,17)}<span>${title}</span><small>${format(all[g].length)}</small></button>`).join('')
  function shortcut(kind,key,title) {
    return key && key in saved[kind] ? `<button class="jr-shortcut" data-go="${kind}" data-id="${key}">
      <small>${icon('flag',13)}${title}</small><b>${esc(name(kind,key))}</b></button>` : ''
  }
  wrap.innerHTML = `<aside class="jr-rail">
    <div class="jr-title">${icon('book-open',21)}${t('任务日志','Quest journal')}</div>
    <button class="jr-tree-switch" data-cmd="tree">${icon('git-fork',16)}${t('返回任务树','Back to quest tree')}</button>
    <div class="jr-groups">${groupsHtml}</div>
    <div class="jr-links">${shortcut('mission',data.trace,t('当前追踪','Tracked objective'))}${shortcut('quest',data.last,t('最近完成的主线','Last main quest completed'))}</div>
  </aside>
  <div class="jr-center">
    <div class="jr-tools"><div class="jr-search">${icon('search',17)}<input type="search" aria-label="${t('搜索任务记录','Search quest records')}" placeholder="${t('搜索名称、编号或内部标识','Name, ID or code')}"></div>
    <select aria-label="${t('按状态筛选','Filter by status')}" class="jr-filter"><option value="">${t('全部状态','All statuses')}</option>${statuses.map((s,i)=>`<option value="${i}">${s}</option>`).join('')}</select></div>
    <div class="jr-count"><span></span><label><input type="checkbox">${t('仅看存档内','In save only')}</label></div>
    <div class="jr-list"></div>
    <div class="jr-pager"><button data-cmd="prev" title="${t('上一页','Previous page')}">${icon('chevron-left',15)}</button>
      <input type="number" aria-label="${t('跳转至页码','Go to page')}" min="1"><span></span>
      <button data-cmd="next" title="${t('下一页','Next page')}">${icon('chevron-right',15)}</button></div>
  </div>
  <div class="jr-detail"></div>`
  const search=el('.jr-search input'), filter=el('.jr-filter'), checkbox=el('.jr-count input')
  const list=el('.jr-list'), detail=el('.jr-detail'), pager=el('.jr-pager input')
  let keys=[], kind, pages, busy=false
  function link(type,k) {
    return `<button class="jr-link" data-go="${type}" data-id="${k}" title="${esc(name(type,k))} · #${k}"><span>${esc(name(type,k))}</span>
      ${tag(status(type,k))}${icon('chevron-right',14)}</button>`
  }
  function relations(title,type,ids) {
    if (!ids?.length) return ''
    return `<div class="jr-section"><h4>${title}<small>${ids.length}</small></h4>
      <div class="jr-relations">${ids.map(id=>link(type,id)).join('')}</div></div>`
  }
  const actions = [
    ['restart',t('重启','Restart'),'rotate-ccw'], ['rollback',t('回退','Roll back'),'undo-2'], ['skip',t('跳过','Skip'),'skip-forward']
  ]
  function showDetail() {
    const k = view.key
    const back = history.length ? `<button class="jr-back" data-cmd="back">${icon('chevron-left',14)}${t('返回上一级','Back')}</button>` : ''
    detail.scrollTop = 0
    if (k == null) { detail.innerHTML = back + empty(t('尚未选择记录','Select a record to view its details')); return }
    const item = details[kind][k], title = name(kind,k), s = status(kind,k)
    const inSave = k in saved[kind], canEdit = inSave || known[kind].has(k)
    const objective = kind === 'mission', checkpoint = objective && item?.quest && known.mission.has(k)
    const isChallenge = objective && challenges.has(k)
    const stateOptions = statuses.map((text,n)=>`<option value="${n}" ${n===s?'selected':''} ${!inSave && n!==2 && n!==5?'disabled':''}>${text}</option>`).join('')
    let connections=''
    if (kind === 'quest') {
      const targets = children.get(k) || []
      const ordered = [...targets].sort((a,b)=>Number(parents.has(a))-Number(parents.has(b)))
      connections = relations(t('关联目标','Related objectives'),'mission',ordered)
    } else if (objective) {
      connections = relations(t('所属任务','Parent quest'),'quest',item?.quest?[item.quest]:[]) +
        relations(t('上级目标','Parent objectives'),'mission',parents.get(k)) + relations(t('子目标','Sub-objectives'),'mission',item?.children) +
        relations(t('关联阶段','Related stages'),'stage',item?.stages)
    } else connections = relations(t('关联目标','Related objectives'),'mission',owners.get(k))
    detail.innerHTML = `<div class="jr-meta">${back || `<span>${typeName(kind)}${t('详情',' details')}</span>`}
      ${inSave?`<button data-cmd="raw" title="${t('查看此记录的全部字段','View all fields for this record')}">${icon('database',14)}${t('全部字段','All fields')}</button>`:''}</div>
      <div class="jr-head"><h3>${esc(title)}</h3>
        <div class="jr-id">${tag(s)}<span>${dlcIds[kind].has(k)?'DLC · ':''}${typeName(kind)} #${k}</span>${inSave?'':`<span>${t('目录记录','Catalog only')}</span>`}</div>
        ${item?.code && item.code!==title ? `<div class="jr-code">${esc(item.code)}</div>` : ''}
      </div>
      <div class="jr-section"><h4>${inSave?t('修改状态','Change status'):t('新增记录','Add record')}</h4>
        ${canEdit ? `<div class="jr-edit"><select aria-label="${t('选择新状态','Choose a status')}">${stateOptions}</select>
          <button class="primary" data-cmd="apply" disabled>${icon('check',16)}${t('应用','Apply')}</button></div>
          <p>${t('仅更新此记录，不触发剧情、发放奖励或同步其他任务。','Only this record will change. The editor will not trigger events, grant rewards or update related quests.')}</p>` :
        `<p>${t('此记录尚未写入存档，当前版本没有可验证的新增规则。','This record is missing from the save. There is no verified way to add it yet.')}</p>`}
      </div>
      ${checkpoint ? `<div class="jr-section"><h4>${t('检查点恢复','Checkpoint recovery')}</h4>
        <div class="jr-actions">${actions.map(([cmd,label,sym])=>`<button data-recover="${cmd}">${icon(sym,15)}${label}</button>`).join('')}</div>
        <p>${t('选择操作后可预览受影响的目标和阶段数量。','Select an action to preview how many objectives and stages it will affect.')}</p></div>` : ''}
      ${isChallenge ? `<div class="jr-section"><button class="jr-complete" data-cmd="challenge" ${s===5?'disabled':''}>${icon('swords',16)}${s===5?t('挑战已完成','Challenge completed'):t('完成整项挑战','Complete challenge')}</button></div>` : ''}
      ${connections}`
    const select=el('.jr-edit select')
    if (select) select.addEventListener('change',()=>{ el('[data-cmd="apply"]').disabled = Number(select.value)===s })
  }

  function render(restore=false) {
    const {group,query} = view
    kind = kindOf(group)
    if (search.value!==query) search.value=query
    filter.value=view.status
    checkbox.checked=view.saved
    for (const btn of wrap.querySelectorAll('[data-group]')) btn.classList.toggle('jr-active',btn.dataset.group===group)
    const term=query.trim().toLowerCase()
    keys=all[group].filter(k=>{
      if (view.saved && !(k in saved[kind])) return false
      if (view.status!=='' && status(kind,k)!==Number(view.status)) return false
      if (!term) return true
      const x=details[kind][k]
      return [k,name(kind,k),x?.en,x?.zh,x?.code,x?.chapter].some(t=>t!=null && String(t).toLowerCase().includes(term))
    })
    pages=Math.max(1,Math.ceil(keys.length/pageSize))
    // A status edit can change the selected quest's sort position.
    if (restore && view.key!==null) {
      const position=keys.indexOf(view.key)
      if (position>=0) view.page=Math.floor(position/pageSize)
    }
    view.page=Math.max(0,Math.min(view.page,pages-1))
    const start=view.page*pageSize
    const slice=keys.slice(start,start+pageSize)
    if (!slice.includes(view.key)) view.key=slice[0] ?? null
    el('.jr-count span').textContent=`${groups.find(g=>g[0]===group)[1]} · ${format(keys.length)}${t(' 条','')}`
    el('[data-cmd="prev"]').disabled=view.page===0
    el('[data-cmd="next"]').disabled=view.page===pages-1
    pager.value=view.page+1; pager.max=pages
    el('.jr-pager span').textContent=`/  ${pages}${t(' 页','')}`
    list.innerHTML=slice.map(k=>{
      const item=details[kind][k], n=status(kind,k)
      const chapter=kind==='quest'?item?.chapter:kind==='mission'&&item?.quest?name('quest',item.quest):null
      const symbol=n===5?'check':kind==='mission'?'flag':kind==='stage'?'list':groupOf(k)==='challenge'?'swords':'scroll-text'
      const tracked=kind==='quest'?k===tracedQuest:kind==='mission' && k===data.trace
      const targets=kind==='quest'&&children.get(k)
      const progress=targets?.length?`${targets.filter(id=>data.missions[id]===5).length}/${targets.length} ${t('目标',targets.length===1?'objective':'objectives')}`:''
      return `<button class="jr-row jr-s${n} ${k===view.key?'jr-selected':''}" data-pick="${k}" title="${esc(name(kind,k))} · #${k}">
        <i>${icon(symbol,17)}</i><span class="jr-rowtext">
          <strong>${tracked?icon('flag',13):''}${esc(name(kind,k))}</strong>
          <small>${chapter?esc(chapter)+' · ':''}#${k}${progress?' · '+progress:''}</small>
        </span>${tag(n)}</button>`
    }).join('') || empty(t('没有匹配的记录','No matching records'))
    list.scrollTop = restore ? view.y : 0
    const selected=el('.jr-selected')
    if (selected && (selected.offsetTop<list.scrollTop || selected.offsetTop+selected.clientHeight>list.scrollTop+list.clientHeight))
      list.scrollTop=selected.offsetTop
    showDetail()
  }
  function resetPage() { view.page=0; view.key=null; render() }
  search.addEventListener('input',()=>{ view.query=search.value; resetPage() })
  filter.addEventListener('change',()=>{ view.status=filter.value; resetPage() })
  checkbox.addEventListener('change',()=>{ view.saved=checkbox.checked; resetPage() })
  pager.addEventListener('change',()=>{ view.page=Math.trunc(Number(pager.value)||1)-1; render() })
  list.addEventListener('scroll',()=>{ if (generation===token) view.y=list.scrollTop })

  async function recover(k,action,title) {
    const quest=details.mission[k].quest
    const plan=await api('checkpoint',{action,key:k,quest})
    const reasons={
      NotInCatalog:t('此目标未收录在可恢复的检查点目录中。','This objective has no recoverable checkpoint.'), Dlc:t('当前未启用对应的扩展内容。','The required expansion is disabled.'), DamagedRows:t('存档含有损坏的任务记录。','This save contains damaged quest records.'),
      QuestNotInProgress:t('所属任务尚未进行或已结束。','The parent quest is not in progress.'), QuestNotStarted:t('所属任务尚未开始。','The parent quest has not started.'), MissionNotInProgress:t('只能重启进行中的目标。','Only active objectives can be restarted.'),
      MissionNotFinished:t('尚未到达这个检查点。','You have not reached this checkpoint.'), NothingToRollBack:t('当前检查点后没有可回退的内容。','There is no progress after this checkpoint to roll back.'), QuestAlreadyCompleted:t('所属任务已结束。','The parent quest has ended.'), MissionAlreadyCompleted:t('该目标已结束。','The objective has ended.')
    }
    if (!plan.valid) return toast(reasons[plan.reason] || t('当前状态不支持此操作。','This action is unavailable in the current state.'))
    const label=actions.find(a=>a[0]===action)[1]
    const effect={restart:t('重新开始当前目标及其活动阶段。','Restart the current objective and its active stages.'),rollback:t('重开检查点，删除受影响的后续进度。','Reopen the checkpoint and remove affected progress made after it.'),skip:t('完成此目标，并尝试激活后续内容。','Complete this objective and try to activate the next steps.')}[action]
    const body=english()
      ? `“${title}”\nObjectives affected: ${plan.missions} · Stages affected: ${plan.stages}\n\n${effect}${plan.unstarted?' This objective has not started and prerequisite events may be missing.':''} This cannot replay scripts or restore the world state. You may be unable to continue the story.`
      : `《${title}》将影响 ${plan.missions} 个目标、${plan.stages} 个阶段。${effect}${plan.unstarted?'此目标尚未开始，所需的前置事件可能缺失。':''}此操作无法重演脚本或还原世界状态，可能导致剧情无法继续。`
    const heading=label+t('检查点',' checkpoint')
    if (await confirmBox(heading,body,t('确认'+label,label)))
      await change('recover',{action,key:k,quest},heading+' · '+title)
  }
  wrap.addEventListener('click',async event=>{
    const btn=event.target.closest('button')
    if (!btn || busy || btn.disabled || generation!==token) return
    const {group,go,id,pick,cmd,recover:action}=btn.dataset
    if(cmd==='tree'){treeMode=true;return journal(root)}
    if (group) { history=[]; view={...initial(),group,saved:view.saved}; render(); return }
    if (pick) {
      el('.jr-selected')?.classList.remove('jr-selected')
      btn.classList.add('jr-selected'); view.key=Number(pick); showDetail(); return
    }
    if (go) {
      const key=Number(id), index=all[go==='quest'?'all':go].indexOf(key)
      if (index<0) return toast(t('未找到关联记录。','Related record not found.'))
      history.push({...view,y:list.scrollTop}); if (history.length>30) history.shift()
      view={...initial(),group:go==='quest'?'all':go,key,page:Math.floor(index/pageSize)}
      render(); return
    }
    if (cmd==='back') {view=history.pop();render(true);return}
    if (cmd==='prev' || cmd==='next') {view.page+=cmd==='next'?1:-1;render();return}
    const key=view.key, title=name(kind,key)
    busy=true
    try {
      if (cmd==='raw') await raw(await api('questPath',{kind,key}))
      else if (cmd==='apply') {
        const value=Number(el('.jr-edit select').value)
        const heading=t('修改'+typeName(kind)+'状态',`Change ${typeName(kind).toLowerCase()} status`)
        const message=english()
          ? `Change “${title}” from “${statusName(status(kind,key))}” to “${statusName(value)}”? This only changes the selected record. It does not update related quests, scripts or rewards. Export a copy first for testing.`
          : `将《${title}》从“${statusName(status(kind,key))}”改为“${statusName(value)}”。仅修改该条记录，关联任务、脚本及奖励不会同步。建议先导出副本测试。`
        if (await confirmBox(heading,message,t('应用修改','Apply changes')))
          await change('quest',{kind,key,value},heading+' · '+title)
      } else if (cmd==='challenge') {
        if (await confirmBox(t('完成整项挑战','Complete challenge'),t(`完成《${title}》及其子目标，并更新关联挑战任务。此操作不会在游戏内补发奖励。`,`Complete “${title}” and its sub-objectives, then update linked challenge quests? This will not grant in-game rewards.`),t('确认完成','Complete')))
          await change('challenge',{key},t('完成挑战 · ','Complete challenge · ')+title)
      } else if (action) await recover(key,action,title)
    } catch (e) { toast(e.message || String(e)) }
    finally {busy=false}
  })
  render(true)
}
