import {$,esc,icon,json,api,state,change,dialog,confirmBox,toast} from './app.js'
import {t,locale} from './i18n.js'
import {knowledgeTree} from './knowledge-tree.js'
let loc={path:'',page:0,query:'',lobby:false}, fieldScroll=0
export function pathTo(path,lobby=false){loc={path,lobby,page:0,query:''};fieldScroll=0}
export const placeNames={
  get 0(){return t('据点','Settlement')}, get 1(){return t('地区','Region')},
  get 2(){return t('隐藏空间','Hidden area')}, get 3(){return t('洞穴','Cave')},
  get 4(){return t('尖塔','Spire')}, get 5(){return t('黑暗圣所','Sanctum of Darkness')},
  get 6(){return t('女巫据点','Witch’s hideout')}, get 7(){return t('灰鬃祠堂','Greymane shrine')},
  get 8(){return t('阿比斯','Abyss')}, get 19(){return t('记忆碎片','Memory fragment')},
  get 21(){return t('传送点','Fast travel')}
}
function pager(root,page,pages,total,go){
  const footer=$('.pages',root)
  footer.innerHTML=`${t(`共 ${total.toLocaleString(locale())} 条　`,`${total.toLocaleString(locale())} ${total===1?'record':'records'}`)}<button title="${t('上一页','Previous page')}" ${page===0?'disabled':''}>${icon('chevron-left',16)}</button><input aria-label="${t('页码','Page number')}" value="${page+1}"> / ${pages}<button title="${t('下一页','Next page')}" ${page>=pages-1?'disabled':''}>${icon('chevron-right',16)}</button>`
  $('button',footer).onclick=()=>go(page-1)
  $('button:last-child',footer).onclick=()=>go(page+1)
  $('input',footer).onchange=e=>go(Math.max(0,Math.min(pages-1,parseInt(e.target.value,10)-1||0)))
}
export async function fields(root){
  const d=state.doc
  root.className='pane'
  root.innerHTML=`<aside><h2>${t('全部字段','All fields')}</h2><p>${t(`主存档共 ${d.blocks} 个区块，按 ${d.types} 个类型分组。`,`Main save · ${d.blocks} blocks in ${d.types} types`)}</p>
  <button class="${!loc.lobby?'active':''}" id="main-fields">${icon('database')}${t('主存档 · save.save','Main · save.save')}</button>
  <button class="${loc.lobby?'active':''}" id="lobby-fields" ${!d.lobby?'disabled':''}>${icon('file-text')}${t('配套 · lobby.save','Lobby · lobby.save')}</button><hr>
  <p>${t('常用数据','Shortcuts')}</p><div id="links"></div><hr>
  <button id="clock">${icon('clock-3')}${t('推进世界时间','Advance world time')}</button>
  <p>${t('高级编辑会验证数据结构。修改关联编号、进度和数值时，游戏内的依赖关系仍需自行核对。建议先导出副本。','The editor checks data structure. Verify game dependencies before changing IDs, progress or values. Export a copy first.')}</p>
  </aside><section>
  <div class="bar"><h3>${t('存档结构','Save structure')}</h3><input type="search" placeholder="${t('搜索字段名、类型或当前层的值','Search field, type or value')}" value="${esc(loc.query)}"><button id="json" hidden>${icon('message-circle-code',16)}${t('编辑 JSON','Edit JSON')}</button></div>
  <div class="trail"></div><div class="record head"><span>${t('名称','Name')}</span><span>${t('类型','Type')}</span><span>${t('值 / 内容','Value / content')}</span><span></span></div>
  <div class="rows"></div><div class="pages"></div></section>`
  const links=await api('browse',{path:'',lobby:false,page:0,query:''})
  const icons={CharacterStatusSaveData:'user-round',InventoryItemContentsSaveData:'coins',CustomizationSaveData:'shirt',
    MercenaryClanSaveData:'swords',FriendlySaveData:'circle-check',TransformSaveData:'navigation',FieldSaveData:'flag',FactionSaveData:'castle'}
  for(const r of links.rows.filter(x=>icons[x.type])){
    const b=document.createElement('button')
    b.innerHTML=icon(icons[r.type])+esc(r.name)
    b.onclick=()=>go(r.path,false)
    $('#links',root).appendChild(b)
  }
  $('#main-fields',root).onclick=()=>go('',false)
  $('#lobby-fields',root).onclick=()=>go('',true)
  $('#clock',root).onclick=async()=>{
    const ans=dialog(t('推进世界时间','Advance world time'),`<p>${t(`当前时间为第 ${d.days+1} 天 ${d.time}，向前推进可能影响限时任务和事件。输入要推进的小时数。`,`It is day ${d.days+1}, ${d.time}. Advancing time may affect timed quests and events. Enter the number of hours to advance.`)}</p><input class="field" type="number" value="1" min="1" max="720">`,[['',t('取消','Cancel')],['ok',t('推进时间','Advance'),'primary']],'clock-3')
    if(await ans==='ok'){
      const value=Number($('#modal .field').value)
      if(!Number.isInteger(value)||value<1||value>720)return toast(t('输入 1 至 720 的整数小时','Enter a whole number of hours from 1 to 720.'))
      await change('time',{value},t(`世界时间 +${value} 小时`,`World time +${value} h`))
    }
  }
  const input=$('.bar input',root), rows=$('.rows',root)
  let request=0,timer
  $('#json',root).onclick=async()=>{
    const target={path:loc.path,lobby:loc.lobby}
    const text=await api('tree',target)
    const prompt=dialog(t('编辑当前记录的 JSON','Edit record JSON'),`<p>${t('这是结构编辑功能。请保留类型、编号及数值的引号。删除属性会清除字段，修改列表可能破坏游戏内引用。建议先导出副本。','Keep quotes around types, IDs and values. Removing a property clears the field. Editing lists can break in-game references. Export a copy first.')}</p>
      <textarea spellcheck="false" class="field tree-edit"></textarea>`,[['',t('取消','Cancel')],['apply',t('校验并应用','Validate and apply'),'primary']],'database')
    const field=$('#modal textarea')
    field.value=text
    if(await prompt==='apply'&&field.value!==text){
      try{JSON.parse(field.value)}catch(ex){throw Error(t('JSON 格式错误。','Invalid JSON. ')+ex.message)}
      await change('setTree',{...target,value:field.value},t('结构编辑 · ','Edit structure · ')+target.path)
    }
  }
  function go(path,lobby=loc.lobby){
    const refresh=lobby!==loc.lobby
    pathTo(path,lobby);input.value=''
    if(refresh)return fields(root)
    load()
  }
  input.oninput=()=>{loc.query=input.value;loc.page=fieldScroll=0;clearTimeout(timer);timer=setTimeout(load,200)}
  rows.onscroll=()=>{if(root.isConnected)fieldScroll=rows.scrollTop}
  async function load(){
    const seq=++request
    const data=await api('browse',loc)
    if(seq!==request||!root.isConnected)return
    loc.page=data.page
    $('#json',root).hidden=!loc.path.startsWith('b')||data.rows.some(r=>r.isArray)
    const trail=$('.trail',root)
    trail.innerHTML=data.crumbs.map((c,i)=>`<button class="ghost" data-crumb="${i}">${esc(c.name)}</button>`).join(icon('chevron-right',13))
    trail.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>go(data.crumbs[i].path))
    rows.innerHTML=data.rows.map(r=>`<button class="record" title="${esc(r.hint)} · ${r.offset} · ${r.size} bytes" ${r.open||r.editable?'':'disabled'}><span>${esc(r.name)}</span><span>${esc(r.type)}</span><span class="${r.editable?'value':''}">${r.present?esc(r.value.slice(0,180)):t('未写入','Not set')}</span>${icon(r.open?'chevron-right':r.editable?'pencil':'lock',16)}</button>`).join('')||`<div class="empty">${t('没有符合条件的字段','No matching fields')}</div>`
    rows.querySelectorAll('button').forEach((b,i)=>{const r=data.rows[i];b.onclick=()=>r.open?go(r.path):edit(r)})
    rows.scrollTop=fieldScroll
    pager(root,data.page,data.pages,data.total,p=>{loc.page=p;fieldScroll=0;load()})
  }
  async function edit(r){
    const area=['text','hex'].includes(r.kind)
    const editor=area?`<textarea class="field" style="height:145px" spellcheck="false">${esc(r.value)}</textarea>`:r.kind==='bool'?`<select class="field"><option>false</option><option ${r.value==='true'?'selected':''}>true</option></select>`:`<input class="field" value="${esc(r.value)}">`
    const answer=dialog(r.name,`<p>${esc(r.type)} · ${r.size} ${t('字节','bytes')} · 0x${r.offset.toString(16).toUpperCase()}\n${esc(r.hint)}${r.name==='_generateNo'?t('\n写入时此编号会自动提升至物品所需的最小安全值。','\nWhen saving, the editor raises this ID to the minimum safe value required by your items.'):''}</p>${editor}`,[['',t('取消','Cancel')],['ok',t('应用修改','Apply changes'),'primary']],'pencil')
    $('#modal .field').focus()
    if(await answer==='ok')await change('setField',{path:r.path,value:$('#modal .field').value,lobby:loc.lobby},t('字段 · ','Field · ')+r.name)
  }
  try{await load()}catch(e){if(!loc.path)throw e;go('')}
}

const groupIcons={2:'user-round',8:'shield',6:'map',4:'bird',11:'skull',15:'horse',19:'compass',5:'sprout',9:'boxes',14:'hammer',7:'scroll-text',77:'sparkles',98:'book-open'}
const library=()=>({mode:'tree',group:'all',filter:'all',query:'',page:0,scroll:0,rail:0,dlcOnly:false})
let kb=library(),opened
export async function knowledge(root){
  const [levels,names,tree]=await Promise.all([api('knowledge'),json('knowledge'),json('knowledge-groups')])
  const file=state.doc.file.path+'|'+state.config.dlc
  if(opened!==file){kb=library();opened=file}
  const dlc=new Set(state.config.dlcKnowledge),limits=state.config.levels
  const include=k=>!!limits[k]&&(!kb.dlcOnly||dlc.has(k))
  const groups=Object.fromEntries(Object.entries(tree.groups)
    .filter(([,g])=>g.members.some(include))
    .map(([id,g])=>[id,{...g,members:g.members.filter(include),children:g.children.filter(c=>tree.groups[c].members.some(include))}]))
  const roots=tree.roots.filter(k=>groups[k]),paths=tree.paths
  const all=roots.flatMap(k=>groups[k].members).filter(key=>limits[key])
  const extra=new Map()
  for(const g of state.config.actions)if(placeNames[g.n])for(const k of g.keys)if(!limits[k]&&!extra.has(k))extra.set(k,g.n)
  const auxiliary=[...extra.keys()].filter(k=>!kb.dlcOnly||dlc.has(k))
  const count=keys=>keys.reduce((sum,k)=>sum+Number(!!levels[k]),0)
  const totals=keys=>count(keys).toLocaleString(locale())+' / '+keys.length.toLocaleString(locale())
  const title=id=>id==='all'?t('全部知识','All knowledge'):id==='map'?t('其他地图记录','Map records'):groups[id]?.name||t('知识','Knowledge')
  const listFor=id=>id==='all'?all:id==='map'?auxiliary:groups[id].members
  const entry=(id,img)=>`<button data-group="${id}">${icon(img,17)}${esc(title(id))}<small>${totals(listFor(id))}</small></button>`
  const activeRoot=()=>groups[kb.group]?paths[groups[kb.group].members[0]]?.[0]:kb.group
  if(state.knowledgeTarget)kb=library()
  if(kb.mode==='tree'){
    const {fromList}=kb
    delete kb.fromList
    return knowledgeTree(root,{tree,levels,names,groupIcons,edit,fromList,openList:options=>{
      kb={...library(),mode:'list',...options}
      return knowledge(root)
    }})
  }
  root.className='pane knowledge-page'
  root.innerHTML=`<aside><h2>${t('知识图鉴','Knowledge')}</h2><p>${t(`已习得 ${totals(all)} 项`,`Learned ${totals(all)}`)}</p>
    ${state.config.dlc?`<button class="content-filter" aria-pressed="${kb.dlcOnly}">${icon('waves',16)}${t('仅未知征途','DLC only')}</button>`:''}
    <button data-knowledge-tree>${icon('git-fork',16)}${t('返回知识树','Back to tree')}</button>
    ${entry('all','book-open')}<hr>
    ${roots.map(id=>entry(id,groupIcons[id]||'book-open')).join('')}
    <hr>${entry('map','map-pin')}
    </aside><section><div class="bar"><h3></h3><input type="search" aria-label="${t('搜索知识','Search knowledge')}" value="${esc(kb.query)}" placeholder="${t('搜索名称、编号或分类','Name, ID or category')}">
    <select aria-label="${t('知识状态','Knowledge status')}"><option value="all">${t('全部状态','All statuses')}</option><option value="learned">${t('已习得','Learned')}</option><option value="missing">${t('未习得','Unlearned')}</option></select></div>
    <div class="kb-crumbs"></div><div class="kb-groups"></div>
    <div class="kb-batch" role="group" aria-label="${t('批量编辑知识','Bulk knowledge actions')}">
      <div><strong></strong><small></small></div>
      <button data-batch="learn">${icon('book-open',15)}${t('批量习得','Learn all')}</button>
      <button data-batch="max">${icon('arrow-up',15)}${t('升至满级','Max all')}</button>
      <button data-batch="forget">${icon('undo-2',15)}${t('批量遗忘','Forget all')}</button>
    </div>
    <div class="record head"><span>${t('知识名称','Entry')}</span><span>${t('所属分类','Category')}</span><span>${t('当前等级 / 上限','Level / max')}</span><span></span></div>
    <div class="rows"></div><div class="pages"></div></section>`
  const rows=$('.rows',root),query=$('input',root),sel=$('select',root),rail=$('aside',root)
  const bulk=$('.kb-batch',root)
  const toggle=$('.content-filter',rail)
  $('[data-knowledge-tree]',rail).onclick=()=>{kb={...library(),fromList:kb};return knowledge(root)}
  if(toggle)toggle.onclick=()=>{kb={...library(),mode:'list',dlcOnly:!kb.dlcOnly};return knowledge(root)}
  const operations={
    learn:[t('批量习得','Learn all'),t('仅将未习得的知识设为 1 级，保留已习得的等级。','Set unlearned entries to level 1. Existing levels stay unchanged.')],
    max:[t('升至满级','Max all'),t('包含尚未习得的条目，每项知识分别提升到自己的等级上限。','Raise each entry to its own maximum level, including unlearned entries.')],
    forget:[t('批量遗忘','Forget all'),t('清除已习得的等级和学习来源。已触发的剧情和奖励不会回退。','Clear learned levels and sources. Events and rewards already triggered will not be reversed.')]
  }
  function updateBulk(id,chain,filtered){
    bulk.hidden=id==='map'
    if(bulk.hidden)return
    const members=listFor(id),total=members.length,known=count(members)
    const scope=(kb.dlcOnly?'DLC · ':'')+(chain.length?chain.map(title).join(' › '):title(id))
    const number=n=>n.toLocaleString(locale())
    const counts={learn:total-known,forget:known,max:members.filter(k=>(levels[k]||0)<limits[k]).length}
    const label=$('strong',bulk)
    label.textContent=(kb.dlcOnly?'DLC · ':'')+title(id)+' · '+number(total)+t(' 项',total===1?' entry':' entries')
    label.title=scope
    $('small',bulk).textContent=filtered?t('批量范围不受筛选影响','Filters do not limit this batch'):id==='all'?t('涵盖全部知识大类','All knowledge categories'):groups[id].children.length?t('包含全部下级分类','Includes all subcategories'):t('当前子类的全部条目','All entries in this subcategory')
    for(const b of bulk.querySelectorAll('[data-batch]')){
      const action=b.dataset.batch,changed=counts[action],[name,help]=operations[action]
      b.disabled=changed===0
      b.title=changed?name+t(` · 将修改 ${number(changed)} 项`,` · Entries to change: ${number(changed)}`):t('此分类没有需要修改的条目','No entries to change in this category')
      b.onclick=async()=>{
        const note=filtered?t('本次操作跨全部分页，搜索与状态筛选不限制修改范围。','This applies to every page, regardless of your search or status filter. '):t('本次操作包含所选分类下的全部分页和子类。','This includes all pages and subcategories in the selection. ')
        const answer=await dialog(name,`<div class="bulk-scope">${esc(scope)}</div>
          <p>${t(`共 ${number(total)} 项知识，将修改 <strong>${number(changed)}</strong> 项。`,`Entries to change: <strong>${number(changed)}</strong> of ${number(total)}. `)}${help}</p>
          <p class="bulk-note">${note}${t('整批修改可一次撤销。','You can undo the entire batch in one step.')}</p>`,
          [['',t('取消','Cancel')],['apply',name,action==='forget'?'bulk-danger':'primary']],'book-open')
        if(answer==='apply')await change('knowledgeBatch',{group:id,action,total,dlcOnly:kb.dlcOnly},t(`知识 · ${scope} · ${name}（${number(changed)} 项）`,`Knowledge · ${scope} · ${name} (${number(changed)})`))
      }
    }
  }
  sel.value=kb.filter;rail.scrollTop=kb.rail
  rail.onscroll=()=>{if(root.isConnected)kb.rail=rail.scrollTop}
  rows.onscroll=()=>{if(root.isConnected)kb.scroll=rows.scrollTop}
  function reset(){kb.page=kb.scroll=0;draw()}
  query.oninput=()=>{kb.query=query.value;reset()}
  sel.onchange=()=>{kb.filter=sel.value;reset()}
  root.onclick=e=>{
    const item=e.target.closest('[data-group]')
    if(!item)return
    const key=item.dataset.group
    kb.group=groups[key]?Number(key):key
    reset()
  }
  function groupPath(k){
    if(extra.has(k))return [placeNames[extra.get(k)]]
    return (paths[k]||[]).map(title)
  }
  function draw(){
    const id=kb.group,g=groups[id],needle=kb.query.trim().toLowerCase()
    const active=String(activeRoot())
    rail.querySelectorAll('button').forEach(b=>b.classList.toggle('active',b.dataset.group===active))
    $('h3',root).textContent=g?title(activeRoot()):title(id)
    const chain=[]
    for(let n=g&&id;n&&groups[n];n=groups[n].parent)chain.unshift(n)
    updateBulk(id,chain,!!needle||kb.filter!=='all')
    const crumbs=$('.kb-crumbs',root)
    crumbs.hidden=chain.length<2
    crumbs.innerHTML=chain.map(k=>`<button class="ghost" data-group="${k}">${esc(title(k))}</button>`).join(icon('chevron-right',14))
    const children=$('.kb-groups',root)
    children.hidden=!g?.children.length
    children.innerHTML=g?.children.map(k=>`<button data-group="${k}">${esc(title(k))} <small>${totals(listFor(k))}</small></button>`).join('')||''
    const list=listFor(id).filter(k=>(kb.filter==='all'||(kb.filter==='learned')===!!levels[k])&&
      (!needle||[names[k],k,...groupPath(k)].join(' ').toLowerCase().includes(needle)))
    const pages=Math.max(1,Math.ceil(list.length/60))
    kb.page=Math.min(pages-1,kb.page)
    const shown=list.slice(kb.page*60,kb.page*60+60)
    rows.innerHTML=shown.map(k=>{
      const trail=groupPath(k).join(' › ')
      return `<button class="record"><span title="${esc(names[k]||t('地图条目','Map entry'))}">${esc(names[k]||t('地图条目','Map entry'))}<small>#${k}</small></span>
        <span title="${esc(trail)}">${esc(trail)}</span>
        <span class="${levels[k]?'done':''}">${limits[k]?`${levels[k]||0} / ${limits[k]}`:levels[k]?t('已发现','Discovered'):t('未发现','Undiscovered')}</span>
        ${icon('pencil',15)}</button>`
    }).join('')||`<div class="empty">${t('没有符合条件的条目','No matching entries')}</div>`
    rows.scrollTop=kb.scroll
    rows.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>edit(shown[i]))
    pager(root,kb.page,pages,list.length,p=>{kb.page=p;kb.scroll=0;draw()})
  }
  async function edit(key){
    const name=names[key]||t('知识 #','Knowledge #')+key,max=limits[key],now=levels[key]||0
    if(!max){
      const action=now?t('遗忘','Forget'):t('发现','Discover')
      if(extra.has(key)&&await confirmBox(action+t('地点知识',' location'),name+' · #'+key+(extra.get(key)===21
        ?t('\n同时修改阿比斯痕迹的知识和场景发现记录。','\nUpdates the knowledge and discovery record for this Abyss Nexus.')
        :t('\n仅修改对应知识，保留附近场景的发现记录。','\nThis only changes the matching knowledge entry. Nearby discovery records stay unchanged.')),action))
        await change(now?'forgetMap':'marker',{group:extra.get(key),scene:'',key},action+' · '+name)
      return
    }
    const choices=[['',t('取消','Cancel')]]
    if(now)choices.push(['forget',t('遗忘','Forget')])
    if(now<max&&max>1)choices.push(['max',t('升至上限','Max level')])
    if(!now||max>1)choices.push([now?'level':'learn',now?t('修改等级','Set level'):t('习得','Learn'),'primary'])
    const action=await dialog(name,`<p>${esc(groupPath(key).join(' › '))}\n${t('知识编号','Knowledge ID')} #${key} · ${t('当前等级','Level')} ${now} / ${max}</p>${now&&max>1?`<input class="field" type="number" min="1" max="${max}" value="${now}">`:''}`,choices,'book-open')
    if(!action)return
    const value=action==='level'?Number($('#modal .field').value):1
    if(!Number.isInteger(value)||value<1||value>max)return toast(t('请输入有效等级','Enter a valid level.'))
    if(action==='forget'&&!await confirmBox(t('遗忘知识','Forget knowledge'),t('相关的学习来源也会清除。游戏内已经触发的事件不会回退。','This also clears the learning source. In-game events already triggered will not be reversed.'),t('遗忘','Forget')))return
    await change('learn',{key,action,value},t('知识 · ','Knowledge · ')+name)
  }
  draw()
}
