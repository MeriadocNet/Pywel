import { $, esc, icon, api, json, change, confirmBox, raw, state, toast } from './app.js'

const types = {quest:'任务', mission:'目标', stage:'阶段'}
const statuses = ['未开始','等待中','进行中','已暂停','已关闭','已完成']
const groups = [
  ['all','全部任务','scroll-text'], ['main','主线任务','flag'], ['regional','地区与势力','book-open'],
  ['challenge','挑战任务','swords'], ['other','其他任务','list'],
  ['mission','任务目标','list-checks'], ['stage','阶段记录','database'], ['roots','挑战进度','swords']
]
const pageSize = 60
const initial = () => ({group:'all', key:null, query:'', status:'', saved:false, page:0, y:0})
let view = initial(), history = [], source, cache, generation = 0
const format = n => n.toLocaleString('zh-CN')
const statusName = n => statuses[n] ?? `状态 ${n}`
const kindOf = group => group === 'stage' ? 'stage' : ['mission','roots'].includes(group) ? 'mission' : 'quest'
const tag = n => `<span class="jr-state jr-s${n}">${statusName(n)}</span>`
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
    return (kind === 'stage' ? data : data?.name || data?.en || data?.code) || `${types[kind]} #${key}`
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
  if (source !== path) { source = path; view = initial(); history = [] }
  cache ??= Promise.all(['quests','missions','stages'].map(s=>json(s))).then(data=>indexCatalog(...data))
  const [db, data] = await Promise.all([cache, api('journal')])
  if (generation !== token) return
  const {details, children, parents, owners, known, challenges, name, groupOf} = db
  const saved = {quest:data.quests, mission:data.missions, stage:data.stages}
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
  const wrap = document.createElement('div')
  wrap.className = 'jr'
  root.replaceChildren(wrap)
  const el = sel => $(sel,wrap)
  const groupsHtml = groups.map(([g,title,symbol],i)=>`
    ${i===5?'<div class="jr-label">关联记录</div>':''}
    <button data-group="${g}">${icon(symbol,17)}<span>${title}</span><small>${format(all[g].length)}</small></button>`).join('')
  function shortcut(kind,key,title) {
    return key && key in saved[kind] ? `<button class="jr-shortcut" data-go="${kind}" data-id="${key}">
      <small>${icon('flag',13)}${title}</small><b>${esc(name(kind,key))}</b></button>` : ''
  }
  wrap.innerHTML = `<aside class="jr-rail">
    <div class="jr-title">${icon('book-open',21)}任务日志</div>
    <div class="jr-groups">${groupsHtml}</div>
    <div class="jr-links">${shortcut('mission',data.trace,'当前追踪')}${shortcut('quest',data.last,'最近完成的主线')}</div>
  </aside>
  <div class="jr-center">
    <div class="jr-tools"><div class="jr-search">${icon('search',17)}<input type="search" aria-label="搜索任务记录" placeholder="搜索名称、编号或内部标识"></div>
    <select aria-label="按状态筛选" class="jr-filter"><option value="">全部状态</option>${statuses.map((s,i)=>`<option value="${i}">${s}</option>`).join('')}</select></div>
    <div class="jr-count"><span></span><label><input type="checkbox">仅看存档内</label></div>
    <div class="jr-list"></div>
    <div class="jr-pager"><button data-cmd="prev" title="上一页">${icon('chevron-left',15)}</button>
      <input type="number" aria-label="跳转至页码" min="1"><span></span>
      <button data-cmd="next" title="下一页">${icon('chevron-right',15)}</button></div>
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
    ['restart','重启','rotate-ccw'], ['rollback','回退','undo-2'], ['skip','跳过','skip-forward']
  ]
  function showDetail() {
    const k = view.key
    const back = history.length ? `<button class="jr-back" data-cmd="back">${icon('chevron-left',14)}返回上一级</button>` : ''
    detail.scrollTop = 0
    if (k == null) { detail.innerHTML = back + empty('尚未选择记录'); return }
    const item = details[kind][k], title = name(kind,k), s = status(kind,k)
    const inSave = k in saved[kind], canEdit = inSave || known[kind].has(k)
    const objective = kind === 'mission', checkpoint = objective && item?.quest && known.mission.has(k)
    const isChallenge = objective && challenges.has(k)
    const stateOptions = statuses.map((text,n)=>`<option value="${n}" ${n===s?'selected':''} ${!inSave && n!==2 && n!==5?'disabled':''}>${text}</option>`).join('')
    let connections=''
    if (kind === 'quest') {
      const targets = children.get(k) || []
      const ordered = [...targets].sort((a,b)=>Number(parents.has(a))-Number(parents.has(b)))
      connections = relations('关联目标','mission',ordered)
    } else if (objective) {
      connections = relations('所属任务','quest',item?.quest?[item.quest]:[]) +
        relations('上级目标','mission',parents.get(k)) + relations('子目标','mission',item?.children) +
        relations('关联阶段','stage',item?.stages)
    } else connections = relations('关联目标','mission',owners.get(k))
    detail.innerHTML = `<div class="jr-meta">${back || `<span>${types[kind]}详情</span>`}
      ${inSave?`<button data-cmd="raw" title="查看此记录的全部字段">${icon('database',14)}全部字段</button>`:''}</div>
      <div class="jr-head"><h3>${esc(title)}</h3>
        <div class="jr-id">${tag(s)}<span>${types[kind]} #${k}</span>${inSave?'':'<span>目录记录</span>'}</div>
        ${item?.code && item.code!==title ? `<div class="jr-code">${esc(item.code)}</div>` : ''}
      </div>
      <div class="jr-section"><h4>${inSave?'修改状态':'新增记录'}</h4>
        ${canEdit ? `<div class="jr-edit"><select aria-label="选择新状态">${stateOptions}</select>
          <button class="primary" data-cmd="apply" disabled>${icon('check',16)}应用</button></div>
          <p>仅更新此记录，不触发剧情、发放奖励或同步其他任务。</p>` :
        '<p>此记录尚未写入存档，当前版本没有可验证的新增规则。</p>'}
      </div>
      ${checkpoint ? `<div class="jr-section"><h4>检查点恢复</h4>
        <div class="jr-actions">${actions.map(([cmd,label,sym])=>`<button data-recover="${cmd}">${icon(sym,15)}${label}</button>`).join('')}</div>
        <p>选择操作后可预览受影响的目标和阶段数量。</p></div>` : ''}
      ${isChallenge ? `<div class="jr-section"><button class="jr-complete" data-cmd="challenge" ${s===5?'disabled':''}>${icon('swords',16)}${s===5?'挑战已完成':'完成整项挑战'}</button></div>` : ''}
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
      return [k,name(kind,k),x?.en,x?.code,x?.chapter].some(t=>t!=null && String(t).toLowerCase().includes(term))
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
    el('.jr-count span').textContent=`${groups.find(g=>g[0]===group)[1]} · ${format(keys.length)} 条`
    el('[data-cmd="prev"]').disabled=view.page===0
    el('[data-cmd="next"]').disabled=view.page===pages-1
    pager.value=view.page+1; pager.max=pages
    el('.jr-pager span').textContent=`/  ${pages} 页`
    list.innerHTML=slice.map(k=>{
      const item=details[kind][k], n=status(kind,k)
      const chapter=kind==='quest'?item?.chapter:kind==='mission'&&item?.quest?name('quest',item.quest):null
      const symbol=n===5?'check':kind==='mission'?'flag':kind==='stage'?'list':groupOf(k)==='challenge'?'swords':'scroll-text'
      const tracked=kind==='quest'?k===tracedQuest:kind==='mission' && k===data.trace
      const targets=kind==='quest'&&children.get(k)
      const progress=targets?.length?`${targets.filter(id=>data.missions[id]===5).length}/${targets.length} 目标`:''
      return `<button class="jr-row jr-s${n} ${k===view.key?'jr-selected':''}" data-pick="${k}" title="${esc(name(kind,k))} · #${k}">
        <i>${icon(symbol,17)}</i><span class="jr-rowtext">
          <strong>${tracked?icon('flag',13):''}${esc(name(kind,k))}</strong>
          <small>${chapter?esc(chapter)+' · ':''}#${k}${progress?' · '+progress:''}</small>
        </span>${tag(n)}</button>`
    }).join('') || empty('没有匹配的记录')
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
      NotInCatalog:'此目标未收录在可恢复的检查点目录中。', Dlc:'当前未启用对应的扩展内容。', DamagedRows:'存档含有损坏的任务记录。',
      QuestNotInProgress:'所属任务尚未进行或已结束。', QuestNotStarted:'所属任务尚未开始。', MissionNotInProgress:'只能重启进行中的目标。',
      MissionNotFinished:'尚未到达这个检查点。', NothingToRollBack:'当前检查点后没有可回退的内容。', QuestAlreadyCompleted:'所属任务已结束。', MissionAlreadyCompleted:'该目标已结束。'
    }
    if (!plan.valid) return toast(reasons[plan.reason] || '当前状态不支持此操作。')
    const label=actions.find(a=>a[0]===action)[1]
    const effect={restart:'重新开始当前目标及其活动阶段。',rollback:'重开检查点，删除受影响的后续进度。',skip:'完成此目标，并尝试激活后续内容。'}[action]
    const body=`《${title}》将影响 ${plan.missions} 个目标、${plan.stages} 个阶段。${effect}${plan.unstarted?'此目标尚未开始，所需的前置事件可能缺失。':''}此操作无法重演脚本或还原世界状态，可能导致剧情无法继续。`
    if (await confirmBox(label+'检查点',body,'确认'+label))
      await change('recover',{action,key:k,quest},label+'检查点 · '+title)
  }
  wrap.addEventListener('click',async event=>{
    const btn=event.target.closest('button')
    if (!btn || busy || btn.disabled || generation!==token) return
    const {group,go,id,pick,cmd,recover:action}=btn.dataset
    if (group) { history=[]; view={...initial(),group,saved:view.saved}; render(); return }
    if (pick) {
      el('.jr-selected')?.classList.remove('jr-selected')
      btn.classList.add('jr-selected'); view.key=Number(pick); showDetail(); return
    }
    if (go) {
      const key=Number(id), index=all[go==='quest'?'all':go].indexOf(key)
      if (index<0) return toast('未找到关联记录。')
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
        if (await confirmBox('修改'+types[kind]+'状态',`将《${title}》从“${statusName(status(kind,key))}”改为“${statusName(value)}”。仅修改该条记录，关联任务、脚本及奖励不会同步。建议先导出副本测试。`,'应用修改'))
          await change('quest',{kind,key,value},'修改'+types[kind]+'状态 · '+title)
      } else if (cmd==='challenge') {
        if (await confirmBox('完成整项挑战',`完成《${title}》及其子目标，并更新关联挑战任务。此操作不会在游戏内补发奖励。`,'确认完成'))
          await change('challenge',{key},'完成挑战 · '+title)
      } else if (action) await recover(key,action,title)
    } catch (e) { toast(e.message || String(e)) }
    finally {busy=false}
  })
  render(true)
}
