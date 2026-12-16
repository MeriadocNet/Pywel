import { $, esc, icon, json, api, change, dialog, confirmBox, state, toast } from './app.js'

const colors=['#ee967b','#92b9ff','#8cd3a5','#ea9dc2','#afbbc5','#e5ce7b','#f7e8bf','#ef8d70','#87b6ff','#87daa5']
const tint=node=>colors[node?.branch]||'#d8b87d'
const art=(src,size=32)=>/^catalog\/skill-icons\/\d+\.webp$/.test(src||'')?
  `<img src="https://catalog.pywel.local/${src.slice(8)}" alt="" draggable="false">`:icon('sparkles',size)
let opened,owner=0,views={},disconnect
const num=n=>Number(n).toLocaleString('zh-CN')
const clamp=(n,lo,hi)=>Math.max(lo,Math.min(hi,n))
const same=(a,b)=>a[0]===b[0]&&a[1]===b[1]

export async function skills(root){
  disconnect?.()
  const [tree,states,levels,names,items,inventory]=await Promise.all([json('skill-tree'),api('skills'),api('knowledge'),json('knowledge'),json('items'),api('inventory')])
  if(opened!==state.doc.file.path){
    opened=state.doc.file.path;views={}
    owner=tree.characters.find(c=>c.player===state.doc.character)?.owner??0
  }
  const roster=tree.characters, defs=tree.skills, ranks=new Map(states.map(s=>[s.key,s]))
  const learnt=k=>ranks.get(k)?.level??levels[k]??0
  const parents=new Map()
  for(const s of Object.values(defs))for(const level of s.levels)for(const [key] of level.grants){
    if(!parents.has(key))parents.set(key,[])
    parents.get(key).push([s.key,level.level])
  }
  const amount=(key,bag)=>inventory.filter(i=>i.source==='Inventory'&&i.bag===bag&&i.key===key).reduce((n,row)=>n+Number(row.quantity),0)
  root.className='skill-page'
  root.innerHTML=`<section class="sk-main">
    <header class="sk-head">
      <div class="sk-chars" aria-label="选择角色">${roster.map(c=>`<button data-owner="${c.owner}">${esc(c.name)}</button>`).join('')}</div>
      <div class="sk-batch" role="group" aria-label="当前角色批量操作">
        <button data-batch="max">${icon('arrow-up',15)}一键满级</button>
        <button data-batch="reset">${icon('rotate-ccw',15)}重置技能</button>
      </div>
      <div class="sk-find">${icon('search',16)}<input type="search" aria-label="搜索当前角色技能" placeholder="搜索技能或编号"><button class="ghost" title="全部角色技能">${icon('list',17)}</button></div>
      <div class="sk-results" hidden></div>
    </header>
    <div class="sk-scene" tabindex="0" aria-label="技能树，滚轮缩放，拖动平移">
      <div class="sk-board"></div><div class="sk-tip" hidden></div>
      <div class="sk-zoom">
        <button data-zoom="out" title="缩小">${icon('minus',16)}</button><output></output>
        <button data-zoom="in" title="放大">${icon('plus',16)}</button><button data-zoom="fit" title="显示整棵技能树">${icon('maximize-2',16)}</button>
      </div>
      <div class="sk-legend"></div>
    </div>
    <div class="sk-base"><span class="sk-summary"></span><span title="编辑技能时不扣除道具">${icon('gem',16)}阿比斯神器　背包 <b>${num(amount(75001,2))}</b>　仓库 <b>${num(amount(75001,8))}</b></span></div>
  </section><aside class="sk-info"></aside>`
  const el=s=>$(s,root),scene=el('.sk-scene'),board=el('.sk-board'),info=el('.sk-info'),tip=el('.sk-tip')
  const search=el('.sk-find input'),results=el('.sk-results')
  let char,v,nodes,pool,nodeFor,bounds,focusKey,pan
  const owners=new Map()
  for(const c of roster)for(const key of new Set(c.nodes.map(n=>n.key))){
    if(!key)continue
    if(!owners.has(key))owners.set(key,[])
    owners.get(key).push(c.name)
  }
  const isShared=key=>owners.get(key)?.length>1
  let previewing=false
  async function batch(action){
    if(previewing)return
    const target=char,reset=action==='reset',verb=reset?'重置技能':'一键满级'
    previewing=true
    const {total,changed,retained}=await api('skillBatchPreview',{owner:target.owner,action}).finally(()=>{previewing=false})
    if(!root.isConnected||target!==char||$('#modal').open)return
    if(!changed)return toast(target.name+(reset?'的专属技能已重置':'的专属技能已全部满级'))
    const shared=target.nodes.filter(n=>isShared(n.key)).map(n=>n.name)
    const note=reset?`保留 ${retained} 项基础能力，包括默认技能、观察或剧情习得的技能及其关联能力。重置不返还材料。`
      :'将所有专属技能提升至各自的等级上限，包括未习得的技能和关联技能。不会消耗材料或完成前置任务。'
    const answer=await dialog(verb,`<div class="bulk-scope">${esc(target.name)} · ${total} 项专属技能</div>
      <p>将调整 <strong>${changed}</strong> 项技能。${note}</p>
      <p class="bulk-note">${shared.length?'共享技能「'+esc(shared.join('」「'))+'」保持原状。':''}其他角色不受影响，整批修改可一次撤销。</p>`,
      [['','取消'],['apply',reset?'确认重置':'确认满级',reset?'bulk-danger':'primary']],'network')
    if(answer==='apply'&&target===char&&root.isConnected)
      await change('skillBatch',{owner:target.owner,action},`技能 · ${target.name} · ${verb}（${changed} 项）`)
  }
  for(const button of root.querySelectorAll('.sk-batch button'))button.onclick=()=>batch(button.dataset.batch)
  function enter(){
    char=roster.find(c=>c.owner===owner)
    for(const b of root.querySelectorAll('.sk-batch button'))b.title=char.name+' · '+b.textContent
    nodes=char.nodes.filter(n=>n.branch!==20)
    nodeFor=new Map(nodes.map(n=>[n.key,n]))
    const keys=new Set([...char.nodes.map(n=>n.key),...states.filter(s=>s.owner===owner).map(s=>s.key)])
    pool=[...keys].filter(k=>k&&defs[k]&&ranks.has(k))
    v=views[owner]??={key:nodes.find(n=>n.branch===7)?.key||pool[0],zoom:1,dx:0,dy:0}
    for(const b of root.querySelectorAll('[data-owner]'))b.setAttribute('aria-pressed',String(+b.dataset.owner===owner))
    const xs=nodes.map(n=>n.x),ys=nodes.map(n=>n.y),left=Math.min(...xs),top=Math.min(...ys)
    const w=Math.max(...xs)-left,h=Math.max(...ys)-top
    bounds={w:w+175,h:h+182,cx:left+w/2,cy:top+h/2}
    const byId=new Map(nodes.map(n=>[n.id,n]))
    const strands=[]
    for(const n of nodes)for(const line of n.guides){
      const start=byId.get(line.parent)
      if(!start)continue
      const a=[[start.x,start.y],...line.points,[n.x,n.y]].filter((p,i,arr)=>!i||!same(p,arr[i-1]))
      const color=tint(n.branch===6?start:n)
      strands.push(`<polyline data-end="${n.key}" data-start="${start.key}" class="${learnt(n.key)&&learnt(start.key)?'active':''}" stroke="${color}" points="${a.map(p=>p.join(',')).join(' ')}"/>`)
    }
    const roots=nodes.filter(n=>[7,8,9].includes(n.branch))
    const ambient=roots.map(n=>`radial-gradient(ellipse 610px 530px at ${n.x+400}px ${n.y+600}px,${tint(n)}24, transparent 95%)`).join(',')
    const circles=[128,214,222,339,451,460,551].map(r=>`<circle cx="${bounds.cx}" cy="${bounds.cy}" r="${r}" stroke-dasharray="${r===222||r===451?'2 9':'none'}"/>`).join('')
    board.innerHTML=`<div class="sk-atmosphere" style="background:${ambient}"></div>
      <svg class="sk-web" aria-hidden="true" width="1700" height="1700" viewBox="-200 -500 1700 1700">
        <g class="sk-rings">${circles}</g>
        <g class="sk-links">${strands.join('')}</g>
      </svg>
      ${nodes.map(n=>{
        const r=ranks.get(n.key),large=n.branch>=6,learned=!!r?.level
        return `<button class="sk-node ${large?'major':''} ${learned?'learned':''}" data-key="${n.key}" aria-label="${esc(n.name)}" style="left:${n.x}px;top:${n.y}px;--hue:${tint(n)}">
          <span>${art(n.icon)}</span>
          ${r?.max>1?`<b>${r.level}/${r.max}</b>`:learned?`<i>${icon('check',13)}</i>`:''}
          ${n.branch>=7?`<strong>${esc(n.name)}</strong>`:''}</button>`
      }).join('')}`
    el('.sk-legend').innerHTML=roots.sort((a,b)=>a.branch-b.branch).map(n=>`<button data-root="${n.key}" style="--hue:${tint(n)}"><i></i>${esc(n.name)} <span>${learnt(n.key)}</span></button>`).join('')
    const exclusive=pool.filter(k=>!isShared(k)),shared=pool.filter(isShared)
    const progress=keys=>`${keys.filter(k=>learnt(k)>0).length} / ${keys.length}`
    el('.sk-summary').textContent=`${char.name}　已习得专属技能 ${progress(exclusive)}`+(shared.length?'　共享技能 '+progress(shared):'')
    for(const b of board.querySelectorAll('button')){
      const key=Number(b.dataset.key),row=ranks.get(key)
      b.onclick=()=>select(key)
      b.onmouseenter=()=>{
        if(pan)return
        const r=b.getBoundingClientRect(),rect=scene.getBoundingClientRect()
        tip.textContent=nodeFor.get(key).name+(row?`　${row.level} / ${row.max}`:' · 连接节点')
        tip.hidden=false
        tip.style.left=clamp(r.left-rect.left+r.width/2-tip.offsetWidth/2,6,rect.width-tip.offsetWidth-6)+'px'
        tip.style.top=(r.top-rect.top<52?r.bottom-rect.top+7:r.top-rect.top-45)+'px'
      }
      b.onmouseleave=()=>tip.hidden=true
    }
    el('.sk-legend').querySelectorAll('button').forEach(b=>b.onclick=()=>select(+b.dataset.root,true))
    select(v.key);position()
  }
  const fit=()=>Math.min(scene.clientWidth/bounds.w,(scene.clientHeight-38)/bounds.h)
  function position(){
    const w=scene.clientWidth,h=scene.clientHeight,scale=fit()*v.zoom
    if(scale<=0)return
    v.dx=clamp(v.dx,-bounds.w*scale*.52,bounds.w*scale*.52)
    v.dy=clamp(v.dy,-bounds.h*scale*.52,bounds.h*scale*.52)
    board.style.transform=`translate(${w/2+v.dx-bounds.cx*scale}px,${(h-34)/2+v.dy-bounds.cy*scale}px) scale(${scale})`
    el('.sk-zoom output').textContent=Math.round(v.zoom*100)+'%'
    tip.hidden=true
  }
  function zoom(to,x=0,y=0){
    const before=v.zoom
    v.zoom=clamp(to,.65,3.8)
    v.dx=x-(x-v.dx)*v.zoom/before
    v.dy=y-(y-v.dy)*v.zoom/before
    position()
  }
  scene.onwheel=e=>{
    e.preventDefault()
    const r=scene.getBoundingClientRect()
    zoom(v.zoom*Math.exp(-e.deltaY*.0015),e.clientX-r.left-r.width/2,e.clientY-r.top-(r.height-34)/2)
  }
  scene.onpointerdown=e=>{
    if(e.button!==0||e.target.closest('button'))return
    scene.setPointerCapture(e.pointerId)
    pan=[e.clientX-v.dx,e.clientY-v.dy]
    scene.classList.add('panning')
  }
  scene.onpointermove=e=>{
    if(pan){v.dx=e.clientX-pan[0];v.dy=e.clientY-pan[1];position()}
  }
  scene.onpointerup=scene.onpointercancel=scene.onlostpointercapture=()=>{pan=null;scene.classList.remove('panning')}
  root.querySelectorAll('[data-zoom]').forEach(b=>b.onclick=()=>{
    if(b.dataset.zoom==='fit'){v.zoom=1;v.dx=v.dy=0;position()}
    else zoom(v.zoom*(b.dataset.zoom==='in'?1.3:1/1.3))
  })
  root.querySelectorAll('[data-owner]').forEach(b=>b.onclick=()=>{owner=+b.dataset.owner;search.value='';enter()})
  function showList(){
    const text=search.value.trim().toLowerCase()
    const list=pool.filter(k=>[defs[k].name,defs[k].group,k,defs[k].skill].join(' ').toLowerCase().includes(text))
    results.hidden=false
    results.innerHTML=`<div>${char.name} · ${list.length} 项技能</div>`+list.map(k=>`<button data-skill="${k}"><span>${art(defs[k].icon)}</span><div>${esc(defs[k].name)}<small>${nodeFor.has(k)?esc(defs[k].group):'关联技能'} · #${k}</small></div><b>${learnt(k)}/${ranks.get(k).max}</b></button>`).join('')
    results.scrollTop=0
  }
  search.oninput=search.onfocus=showList
  search.onkeydown=e=>{
    if(e.key==='Escape')results.hidden=true
    if(e.key==='Enter')$('button',results)?.click()
  }
  el('.sk-find button').onclick=()=>{search.value='';showList();search.focus()}
  results.onclick=e=>{const b=e.target.closest('button');if(b){select(+b.dataset.skill,true);search.value=''}}
  root.onpointerdown=e=>{if(!e.target.closest('.sk-find,.sk-results'))results.hidden=true}
  function select(key,center=false){
    if(key&&!pool.includes(key))return
    results.hidden=true;v.key=key
    focusKey=nodeFor.has(key)?key:parents.get(key)?.find(([k])=>nodeFor.has(k))?.[0]
    const node=nodeFor.get(focusKey)
    if(center&&node){
      v.zoom=Math.max(v.zoom,1.4);v.dx=(bounds.cx-node.x)*fit()*v.zoom;v.dy=(bounds.cy-node.y)*fit()*v.zoom
      position()
    }
    for(const b of board.querySelectorAll('.sk-node'))b.classList.toggle('picked',+b.dataset.key===focusKey)
    for(const line of board.querySelectorAll('polyline'))line.classList.toggle('picked',+line.dataset.end===focusKey||+line.dataset.start===focusKey)
    details(key,node)
  }

  function details(key,node){
    const skill=defs[key],r=ranks.get(key)
    info.scrollTop=0
    info.style.setProperty('--hue',tint(node))
    if(!skill||!r){
      info.innerHTML=`<h2>${esc(node?.name)}</h2><p>此节点仅用于显示技能树的连接关系。没有匹配到可独立编辑的等级记录。</p>`
      return
    }
    const shared=owners.get(key)||[]
    const direct=nodeFor.has(key)
    const lvl=r.level
    let value=lvl
    const related=(parents.get(key)||[]).filter(([k])=>pool.includes(k))
    info.innerHTML=`<div class="sk-status"><span>${esc(skill.group||char.name)}</span><small>#${key}</small></div>
      <div class="sk-name"><span>${art(skill.icon,42)}</span><div><h2>${esc(skill.name)}</h2>
        <div>${lvl?'已习得':'未习得'}　<b>${lvl}</b> / ${r.max}</div></div></div>
      ${shared.length>1?`<p>共享记录 · ${esc(shared.join(' / '))}</p>`:''}
      ${!direct?`<p>关联技能${related.length?'，在树中标出了对应的上级节点。':'，可从角色技能列表中选择。'}</p>`:''}
      <div class="sk-rank">
        <div class="sk-line"><span>目标等级</span><small>可设 ${r.min} – ${r.max}</small></div>
        <div class="sk-step"><button data-delta="-1" aria-label="降低等级">${icon('minus',15)}</button>
        <input aria-label="目标等级" type="number" min="${r.min}" max="${r.max}" step="1" value="${lvl}">
        <button data-delta="1" aria-label="提高等级">${icon('plus',15)}</button><button class="primary" id="sk-apply">应用等级</button></div>
        <div class="sk-pips">${Array.from({length:r.max},(_,i)=>`<button data-lvl="${i+1}" title="选择等级 ${i+1}" aria-label="选择等级 ${i+1}"></button>`).join('')}</div>
        <div class="sk-line"><button class="ghost" id="sk-min">${icon('undo-2',14)}重置为 ${r.min}</button>
          <button class="ghost" id="sk-max">${icon('chevron-up',15)}设为满级</button></div>
        ${r.canObserve?`<button id="sk-observe" ${r.observed?'disabled':''}>${icon('eye',16)}${r.observed?'已观察习得':'标记为已观察'}</button>`:''}
      </div>
      <div class="sk-description"></div><div class="sk-more"></div>
      <p class="sk-note">编辑等级不消耗材料，也不会补全剧情条件。默认技能和其他技能授予的等级会限制重置范围。</p>`
    const input=$('.sk-step input',info),apply=el('#sk-apply'),minus=el('[data-delta="-1"]'),plus=el('[data-delta="1"]')
    const pill=(k,text)=>pool.includes(k)?`<button class="sk-link" data-link="${k}">${esc(text)}${icon('arrow-up-right',13)}</button>`:`<span>${esc(text)}</span>`
    function update(next){
      if(next!==undefined)input.value=next
      const n=input.valueAsNumber,valid=Number.isInteger(n)&&n>=r.min&&n<=r.max
      input.setAttribute('aria-invalid',String(!valid))
      value=valid?n:lvl
      apply.disabled=!valid||value===lvl
      minus.disabled=value<=r.min;plus.disabled=value>=r.max
      el('#sk-min').disabled=valid&&value===r.min
      el('#sk-max').disabled=valid&&value===r.max
      for(const b of info.querySelectorAll('[data-lvl]')){
        const i=+b.dataset.lvl
        b.disabled=i<r.min
        b.className=i<=value?i<=lvl?'full':'pending':i<=lvl?'lower':''
      }
      const rank=skill.levels[Math.max(value,1)-1]
      const grants=skill.levels.flatMap(s=>s.grants.map(([k])=>[k,s.level])).filter(([k])=>defs[k])
      const deps=rank?.requires||[],cost=rank?.items||[]
      const linked=skill.levels.slice(Math.min(lvl,value),Math.max(lvl,value)).flatMap(s=>s.grants)
      el('.sk-description').innerHTML=`<h3>技能效果 · 等级 ${rank?.level||1}</h3><p>${esc(rank?.description||rank?.title||skill.name)}</p>`
      el('.sk-more').innerHTML=`${linked.length?`<p class="sk-caution">本次调整涉及 ${linked.length} 项关联技能。</p>`:''}
        ${deps.length?`<h3>学习条件</h3>${deps.map(([k,v])=>`<div class="sk-line">${pill(k,defs[k]?.name||names[k]||'#'+k)}<small class="${learnt(k)>=v?'met':''}">${learnt(k)} / ${v}</small></div>`).join('')}`:''}
        ${cost.length?`<h3>游戏内所需材料</h3>${cost.map(([k,n])=>`<div class="sk-line"><span>${esc(items[k]?.name||'#'+k)}</span><small>× ${n}</small></div>`).join('')}`:''}
        ${related.length?`<h3>上级技能</h3>${related.map(([k,l])=>pill(k,defs[k].name+' · '+l+' 级')).join('')}`:''}
        ${grants.length?`<h3>关联技能</h3>${grants.map(([k,l])=>`<div class="sk-line">${pill(k,defs[k].name)}<small class="${learnt(k)?'met':''}">${l} 级授予</small></div>`).join('')}`:''}`
    }
    minus.onclick=()=>update(value-1);plus.onclick=()=>update(value+1)
    el('#sk-min').onclick=()=>update(r.min)
    el('#sk-max').onclick=()=>update(r.max)
    input.oninput=()=>update()
    input.onkeydown=e=>{if(e.key==='Enter')apply.click()}
    for(const b of info.querySelectorAll('[data-lvl]'))b.onclick=()=>update(+b.dataset.lvl)
    el('.sk-more').onclick=e=>{const link=e.target.closest('[data-link]');if(link)select(+link.dataset.link,true)}
    const label=`${char.name} · ${skill.name}`
    apply.onclick=async()=>{
      if(apply.disabled)return
      const next=value
      if(next<lvl&&!await confirmBox('降低技能等级',`${label} 将从 ${lvl} 级降至 ${next} 级。仅由这些等级授予的关联技能也可能被移除。`,'确认调整'))return
      await change('skill',{key,owner:r.owner,value:next},label+` · ${lvl} → ${next} 级`)
    }
    if(r.canObserve)el('#sk-observe').onclick=()=>change('skill',{key,owner:r.owner,action:'observe'},'观察习得 · '+label)
    update()
  }
  enter()
  const resize=new ResizeObserver(()=>{if(root.isConnected)position();else resize.disconnect()})
  resize.observe(scene)
  disconnect=()=>resize.disconnect()
}
