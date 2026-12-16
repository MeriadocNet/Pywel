import {$,esc,icon,json,api,state,change,dialog,confirmBox,toast} from './app.js'
let loc={path:'',page:0,query:'',lobby:false}, fieldScroll=0
export function pathTo(path,lobby=false){loc={path,lobby,page:0,query:''};fieldScroll=0}
const labels={0:'据点',1:'地区',2:'隐藏空间',3:'洞穴',4:'尖塔',5:'黑暗圣所',6:'女巫据点',7:'灰鬃祠堂',8:'阿比斯',19:'记忆碎片',21:'传送点'}
export const placeNames=labels
function pager(root,page,pages,total,go){
  const footer=$('.pages',root)
  footer.innerHTML=`共 ${total.toLocaleString()} 条　<button title="上一页" ${page===0?'disabled':''}>${icon('chevron-left',16)}</button><input aria-label="页码" value="${page+1}"> / ${pages}<button title="下一页" ${page>=pages-1?'disabled':''}>${icon('chevron-right',16)}</button>`
  $('button',footer).onclick=()=>go(page-1)
  $('button:last-child',footer).onclick=()=>go(page+1)
  $('input',footer).onchange=e=>go(Math.max(0,Math.min(pages-1,parseInt(e.target.value,10)-1||0)))
}
export async function fields(root){
  const d=state.doc
  root.className='pane'
  root.innerHTML=`<aside><h2>全部字段</h2><p>主存档共 ${d.blocks} 个区块，按 ${d.types} 个类型分组。</p>
  <button class="${!loc.lobby?'active':''}" id="main-fields">${icon('database')}主存档 · save.save</button>
  <button class="${loc.lobby?'active':''}" id="lobby-fields" ${!d.lobby?'disabled':''}>${icon('file-text')}配套 · lobby.save</button><hr>
  <p>常用数据</p><div id="links"></div><hr>
  <button id="clock">${icon('clock-3')}推进世界时间</button>
  <p>高级编辑会验证数据结构。修改关联编号、进度和数值时，游戏内的依赖关系仍需自行核对。建议先导出副本。</p>
  </aside><section>
  <div class="bar"><h3>存档结构</h3><input type="search" placeholder="搜索字段名、类型或当前层的值" value="${esc(loc.query)}"><button id="json" hidden>${icon('message-circle-code',16)}编辑 JSON</button></div>
  <div class="trail"></div><div class="record head"><span>名称</span><span>类型</span><span>值 / 内容</span><span></span></div>
  <div class="rows"></div><div class="pages"></div></section>`
  const links=await api('browse',{path:'',lobby:false,page:0,query:''})
  const icons={'角色状态':'user-round','背包与银行':'coins','外观定制':'shirt','佣兵团':'swords','好感度':'circle-check','位置与朝向':'navigation','场景状态':'flag','势力':'castle'}
  for(const r of links.rows.filter(x=>icons[x.name])){
    const b=document.createElement('button')
    b.innerHTML=icon(icons[r.name])+esc(r.name)
    b.onclick=()=>go(r.path,false)
    $('#links',root).appendChild(b)
  }
  $('#main-fields',root).onclick=()=>go('',false)
  $('#lobby-fields',root).onclick=()=>go('',true)
  $('#clock',root).onclick=async()=>{
    const ans=dialog('推进世界时间',`<p>当前时间为第 ${d.days+1} 天 ${d.time}，向前推进可能影响限时任务和事件。输入要推进的小时数。</p><input class="field" type="number" value="1" min="1" max="720">`,[['','取消'],['ok','推进时间','primary']],'clock-3')
    if(await ans==='ok'){
      const value=Number($('#modal .field').value)
      if(!Number.isInteger(value)||value<1||value>720)return toast('输入 1 至 720 的整数小时')
      await change('time',{value},'世界时间 +'+value+' 小时')
    }
  }
  const input=$('.bar input',root), rows=$('.rows',root)
  let request=0,timer
  $('#json',root).onclick=async()=>{
    const target={path:loc.path,lobby:loc.lobby}
    const text=await api('tree',target)
    const prompt=dialog('编辑当前记录的 JSON',`<p>这是结构编辑功能。请保留类型、编号及数值的引号。删除属性会清除字段，修改列表可能破坏游戏内引用。建议先导出副本。</p>
      <textarea spellcheck="false" class="field tree-edit"></textarea>`,[['','取消'],['apply','校验并应用','primary']],'database')
    const field=$('#modal textarea')
    field.value=text
    if(await prompt==='apply'&&field.value!==text){
      try{JSON.parse(field.value)}catch(ex){throw Error('JSON 格式错误。'+ex.message)}
      await change('setTree',{...target,value:field.value},'结构编辑 · '+target.path)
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
    $('#json',root).hidden=!loc.path.startsWith('b')||data.rows.some(r=>r.name==='整组数据')
    const trail=$('.trail',root)
    trail.innerHTML=data.crumbs.map((c,i)=>`<button class="ghost" data-crumb="${i}">${esc(c.name)}</button>`).join(icon('chevron-right',13))
    trail.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>go(data.crumbs[i].path))
    rows.innerHTML=data.rows.map(r=>`<button class="record" title="${esc(r.hint)} · ${r.offset} · ${r.size} bytes" ${r.open||r.editable?'':'disabled'}><span>${esc(r.name)}</span><span>${esc(r.type)}</span><span class="${r.editable?'value':''}">${r.present?esc(r.value.slice(0,180)):'未写入'}</span>${icon(r.open?'chevron-right':r.editable?'pencil':'lock',16)}</button>`).join('')||'<div class="empty">没有符合条件的字段</div>'
    rows.querySelectorAll('button').forEach((b,i)=>{const r=data.rows[i];b.onclick=()=>r.open?go(r.path):edit(r)})
    rows.scrollTop=fieldScroll
    pager(root,data.page,data.pages,data.total,p=>{loc.page=p;fieldScroll=0;load()})
  }
  async function edit(r){
    const area=['text','hex'].includes(r.kind)
    const editor=area?`<textarea class="field" style="height:145px" spellcheck="false">${esc(r.value)}</textarea>`:r.kind==='bool'?`<select class="field"><option>false</option><option ${r.value==='true'?'selected':''}>true</option></select>`:`<input class="field" value="${esc(r.value)}">`
    const answer=dialog(r.name,`<p>${esc(r.type)} · ${r.size} 字节 · 0x${r.offset.toString(16).toUpperCase()}\n${esc(r.hint)}${r.name==='_generateNo'?'\n写入时此编号会自动提升至物品所需的最小安全值。':''}</p>${editor}`,[['','取消'],['ok','应用修改','primary']],'pencil')
    $('#modal .field').focus()
    if(await answer==='ok')await change('setField',{path:r.path,value:$('#modal .field').value,lobby:loc.lobby},'字段 · '+r.name)
  }
  try{await load()}catch(e){if(!loc.path)throw e;go('')}
}

const groupIcons={2:'user-round',8:'shield',6:'map',4:'bird',11:'skull',15:'horse',19:'compass',5:'sprout',9:'boxes',14:'hammer',7:'scroll-text',77:'sparkles',98:'book-open'}
const library=()=>({group:'all',filter:'all',query:'',page:0,scroll:0,rail:0})
let kb=library(),opened
export async function knowledge(root){
  const [levels,names,tree]=await Promise.all([api('knowledge'),json('knowledge'),json('knowledge-groups')])
  if(opened!==state.doc.file.path){kb=library();opened=state.doc.file.path}
  const {groups,roots,paths}=tree,limits=state.config.levels
  const all=roots.flatMap(k=>groups[k].members).filter(key=>limits[key])
  const extra=new Map()
  for(const g of state.config.actions)if(labels[g.n])for(const k of g.keys)if(!limits[k]&&!extra.has(k))extra.set(k,g.n)
  const auxiliary=[...extra.keys()]
  const count=keys=>keys.reduce((sum,k)=>sum+Number(!!levels[k]),0)
  const totals=keys=>count(keys).toLocaleString()+' / '+keys.length.toLocaleString()
  const title=id=>id==='all'?'全部知识':id==='map'?'其他地图记录':groups[id]?.name||'知识'
  const listFor=id=>id==='all'?all:id==='map'?auxiliary:groups[id].members
  const entry=(id,img)=>`<button data-group="${id}">${icon(img,17)}${esc(title(id))}<small>${totals(listFor(id))}</small></button>`
  const activeRoot=()=>groups[kb.group]?paths[groups[kb.group].members[0]]?.[0]:kb.group
  root.className='pane knowledge-page'
  root.innerHTML=`<aside><h2>知识图鉴</h2><p>已习得 ${totals(all)} 项</p>
    ${entry('all','book-open')}<hr>
    ${roots.map(id=>entry(id,groupIcons[id]||'book-open')).join('')}
    <hr>${entry('map','map-pin')}
    </aside><section><div class="bar"><h3></h3><input type="search" aria-label="搜索知识" value="${esc(kb.query)}" placeholder="搜索名称、编号或分类">
    <select aria-label="知识状态"><option value="all">全部状态</option><option value="learned">已习得</option><option value="missing">未习得</option></select></div>
    <div class="kb-crumbs"></div><div class="kb-groups"></div>
    <div class="kb-batch" role="group" aria-label="批量编辑知识">
      <div><strong></strong><small></small></div>
      <button data-batch="learn">${icon('book-open',15)}批量习得</button>
      <button data-batch="max">${icon('arrow-up',15)}升至满级</button>
      <button data-batch="forget">${icon('undo-2',15)}批量遗忘</button>
    </div>
    <div class="record head"><span>知识名称</span><span>所属分类</span><span>当前等级 / 上限</span><span></span></div>
    <div class="rows"></div><div class="pages"></div></section>`
  const rows=$('.rows',root),query=$('input',root),sel=$('select',root),rail=$('aside',root)
  const bulk=$('.kb-batch',root)
  const operations={
    learn:['批量习得','仅将未习得的知识设为 1 级，保留已习得的等级。'],
    max:['升至满级','包含尚未习得的条目，每项知识分别提升到自己的等级上限。'],
    forget:['批量遗忘','清除已习得的等级和学习来源。已触发的剧情和奖励不会回退。']
  }
  function updateBulk(id,chain,filtered){
    bulk.hidden=id==='map'
    if(bulk.hidden)return
    const members=listFor(id),total=members.length,known=count(members)
    const scope=chain.length?chain.map(title).join(' › '):title(id)
    const number=n=>n.toLocaleString('zh-CN')
    const counts={learn:total-known,forget:known,max:members.filter(k=>(levels[k]||0)<limits[k]).length}
    const label=$('strong',bulk)
    label.textContent=title(id)+' · '+number(total)+' 项'
    label.title=scope
    $('small',bulk).textContent=filtered?'批量范围不受筛选影响':id==='all'?'涵盖全部知识大类':groups[id].children.length?'包含全部下级分类':'当前子类的全部条目'
    for(const b of bulk.querySelectorAll('[data-batch]')){
      const action=b.dataset.batch,changed=counts[action],[name,help]=operations[action]
      b.disabled=changed===0
      b.title=changed?name+' · 将修改 '+number(changed)+' 项':'此分类没有需要修改的条目'
      b.onclick=async()=>{
        const note=filtered?'本次操作跨全部分页，搜索与状态筛选不限制修改范围。':'本次操作包含所选分类下的全部分页和子类。'
        const answer=await dialog(name,`<div class="bulk-scope">${esc(scope)}</div>
          <p>共 ${number(total)} 项知识，将修改 <strong>${number(changed)}</strong> 项。${help}</p>
          <p class="bulk-note">${note}整批修改可一次撤销。</p>`,
          [['','取消'],['apply',name,action==='forget'?'bulk-danger':'primary']],'book-open')
        if(answer==='apply')await change('knowledgeBatch',{group:id,action,total},`知识 · ${scope} · ${name}（${number(changed)} 项）`)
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
    if(extra.has(k))return [labels[extra.get(k)]]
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
      return `<button class="record"><span>${esc(names[k]||'地图条目')}<small>#${k}</small></span>
        <span title="${esc(trail)}">${esc(trail)}</span>
        <span class="${levels[k]?'done':''}">${limits[k]?`${levels[k]||0} / ${limits[k]}`:levels[k]?'已发现':'未发现'}</span>
        ${icon('pencil',15)}</button>`
    }).join('')||'<div class="empty">没有符合条件的条目</div>'
    rows.scrollTop=kb.scroll
    rows.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>edit(shown[i]))
    pager(root,kb.page,pages,list.length,p=>{kb.page=p;kb.scroll=0;draw()})
  }
  async function edit(key){
    const name=names[key]||'知识 #'+key,max=limits[key],now=levels[key]||0
    if(!max){
      const action=now?'遗忘':'发现'
      if(extra.has(key)&&await confirmBox(action+'地点知识',name+' · #'+key+'\n仅修改对应知识，保留附近场景的发现记录。',action))
        await change(now?'forgetMap':'marker',{group:extra.get(key),scene:'',key},action+' · '+name)
      return
    }
    const choices=[['','取消']]
    if(now)choices.push(['forget','遗忘'])
    if(now<max&&max>1)choices.push(['max','升至上限'])
    if(!now||max>1)choices.push([now?'level':'learn',now?'修改等级':'习得','primary'])
    const action=await dialog(name,`<p>${esc(groupPath(key).join(' › '))}\n知识编号 #${key} · 当前等级 ${now} / ${max}</p>${now&&max>1?`<input class="field" type="number" min="1" max="${max}" value="${now}">`:''}`,choices,'book-open')
    if(!action)return
    const value=action==='level'?Number($('#modal .field').value):1
    if(!Number.isInteger(value)||value<1||value>max)return toast('请输入有效等级')
    if(action==='forget'&&!await confirmBox('遗忘知识','相关的学习来源也会清除。游戏内已经触发的事件不会回退。','遗忘'))return
    await change('learn',{key,action,value},'知识 · '+name)
  }
  draw()
}
