import { $, esc, icon, json, api, change, dialog, confirmBox, state, toast } from './app.js'
import { t, locale } from './i18n.js'

const colors=['#ee967b','#92b9ff','#8cd3a5','#ea9dc2','#afbbc5','#e5ce7b','#f7e8bf','#ef8d70','#87b6ff','#87daa5']
const tint=node=>colors[node?.branch]||'#d8b87d'
const art=(src,size=32)=>/^catalog\/skill-icons\/\d+\.webp$/.test(src||'')?
  `<img src="https://catalog.pywel.local/${src.slice(8)}" alt="" draggable="false">`:icon('sparkles',size)
let opened,owner=0,views={},disconnect
const num=n=>Number(n).toLocaleString(locale())
const clamp=(n,lo,hi)=>Math.max(lo,Math.min(hi,n))
const same=(a,b)=>a[0]===b[0]&&a[1]===b[1]

export async function skills(root){
  disconnect?.()
  const [tree,states,levels,names,items,inventory]=await Promise.all([json('skill-tree'),api('skills'),api('knowledge'),json('knowledge'),json('items'),api('inventory')])
  if(opened!==state.doc.file.path){
    opened=state.doc.file.path;views={}
    owner=tree.characters.find(c=>c.player===state.doc.character)?.owner??0
  }
  const defs=tree.skills, ranks=new Map(states.map(s=>[s.key,s]))
  const roster=tree.characters.map(c=>({...c,nodes:c.nodes.filter(n=>!n.key||ranks.has(n.key))}))
  const gates=state.config?.dlc?tree.ascend||[]:[]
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
      <div class="sk-chars" aria-label="${t('选择角色','Select character')}">${roster.map(c=>`<button data-owner="${c.owner}">${esc(c.name)}</button>`).join('')}</div>
      <div class="sk-batch" role="group" aria-label="${t('当前角色批量操作','Bulk actions for this character')}">
        <button data-batch="max">${icon('arrow-up',15)}${t('一键满级','Max all')}</button>
        <button data-batch="reset">${icon('rotate-ccw',15)}${t('重置技能','Reset skills')}</button>
      </div>
      <div class="sk-find">${icon('search',16)}<input type="search" aria-label="${t('搜索当前角色技能','Search this character’s skills')}" placeholder="${t('搜索技能或编号','Skill name or ID')}"><button class="ghost" title="${t('全部角色技能','List this character’s skills')}">${icon('list',17)}</button></div>
      <div class="sk-results" hidden></div>
    </header>
    <div class="sk-scene" tabindex="0" aria-label="${t('技能树，滚轮缩放，拖动平移','Skill tree. Scroll to zoom and drag to pan.')}">
      <div class="sk-board"></div><div class="sk-tip" hidden></div>
      ${gates.length?`<button class="sk-ascend" data-ascend>${icon('sparkles',16)}DLC · ${t('极意','Ascend')}
        <span>${t('共享条件','Shared requirements')} ${gates.filter(k=>learnt(k)).length}/${gates.length}</span></button>`:''}
      <div class="sk-zoom">
        <button data-zoom="out" title="${t('缩小','Zoom out')}">${icon('minus',16)}</button><output></output>
        <button data-zoom="in" title="${t('放大','Zoom in')}">${icon('plus',16)}</button><button data-zoom="fit" title="${t('显示整棵技能树','Fit skill tree')}">${icon('maximize-2',16)}</button>
      </div>
      <div class="sk-legend"></div>
    </div>
    <div class="sk-base"><span class="sk-summary"></span><span title="${t('编辑技能时不扣除道具','Editing skills does not consume artifacts')}">${icon('gem',16)}${t('阿比斯神器　背包','Abyss Artifacts · Inventory')} <b>${num(amount(75001,2))}</b>${t('　仓库',' · Storage')} <b>${num(amount(75001,8))}</b></span></div>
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
    const target=char,reset=action==='reset',verb=reset?t('重置技能','Reset skills'):t('一键满级','Max all')
    previewing=true
    const {total,changed,retained}=await api('skillBatchPreview',{owner:target.owner,action}).finally(()=>{previewing=false})
    if(!root.isConnected||target!==char||$('#modal').open)return
    if(!changed)return toast(target.name+(reset?t('的专属技能已重置','’s unique skills are already reset.'):t('的专属技能已全部满级','’s unique skills are already at maximum level.')))
    const shared=target.nodes.filter(n=>isShared(n.key)).map(n=>n.name)
    const note=reset?t(`保留 ${retained} 项基础能力，包括默认技能、观察或剧情习得的技能及其关联能力。重置不返还材料。`,`The editor will retain ${retained} core abilities, including default skills, skills learned through observation or the story, and their linked abilities. Resetting skills does not refund materials.`)
      :t('将所有专属技能提升至各自的等级上限，包括未习得的技能和关联技能。不会消耗材料或完成前置任务。','Raise every unique skill to its own maximum level, including unlearned and linked skills. This will not consume materials or complete prerequisite quests.')
    const answer=await dialog(verb,`<div class="bulk-scope">${esc(target.name)} · ${total} ${t('项专属技能','unique skills')}</div>
      <p>${t(`将调整 <strong>${changed}</strong> 项技能。`,`Skills to change: <strong>${changed}</strong>. `)}${note}</p>
      <p class="bulk-note">${shared.length?t('共享技能「'+esc(shared.join('」「'))+'」保持原状。','Shared skills stay unchanged ('+esc(shared.join(', '))+'). '):''}${gates.length?t('包含本角色的极意技能，保留共享极意条件。','Includes this character’s Ascend skills. Shared requirements stay unchanged. '):''}${t('其他角色不受影响，整批修改可一次撤销。','Other characters are unaffected. Undo the entire batch in one step.')}</p>`,
      [['',t('取消','Cancel')],['apply',reset?t('确认重置','Reset skills'):t('确认满级','Max all'),reset?'bulk-danger':'primary']],'network')
    if(answer==='apply'&&target===char&&root.isConnected)
      await change('skillBatch',{owner:target.owner,action},t(`技能 · ${target.name} · ${verb}（${changed} 项）`,`Skills · ${target.name} · ${verb} (${changed})`))
  }
  for(const button of root.querySelectorAll('.sk-batch button'))button.onclick=()=>batch(button.dataset.batch)
  function enter(){
    char=roster.find(c=>c.owner===owner)
    for(const b of root.querySelectorAll('.sk-batch button'))b.title=char.name+' · '+b.textContent
    nodes=char.nodes.filter(n=>n.branch!==20)
    nodeFor=new Map(nodes.map(n=>[n.key,n]))
    const ascend=nodes.find(n=>defs[n.key]?.dlc)
    if(el('[data-ascend]')){
      el('[data-ascend]').hidden=!ascend
      el('[data-ascend]').onclick=()=>select(ascend.key,true)
    }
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
        return `<button class="sk-node ${large?'major':''} ${learned?'learned':''} ${defs[n.key]?.dlc?'dlc-node':''}" data-key="${n.key}" aria-label="${esc(n.name)}" style="left:${n.x}px;top:${n.y}px;--hue:${tint(n)}">
          <span>${art(n.icon)}</span>
          ${r?.max>1?`<b>${r.level}/${r.max}</b>`:learned?`<i>${icon('check',13)}</i>`:''}
          ${n.branch>=7?`<strong>${esc(n.name)}</strong>`:''}</button>`
      }).join('')}`
    el('.sk-legend').innerHTML=roots.sort((a,b)=>a.branch-b.branch).map(n=>`<button data-root="${n.key}" style="--hue:${tint(n)}"><i></i>${esc(n.name)} <span>${learnt(n.key)}</span></button>`).join('')
    const exclusive=pool.filter(k=>!isShared(k)),shared=pool.filter(isShared)
    const progress=keys=>`${keys.filter(k=>learnt(k)>0).length} / ${keys.length}`
    el('.sk-summary').textContent=`${char.name}${t('　已习得专属技能 ',' · Unique skills learned ')}${progress(exclusive)}`+(shared.length?t('　共享技能 ',' · Shared ')+progress(shared):'')
    for(const b of board.querySelectorAll('button')){
      const key=Number(b.dataset.key),row=ranks.get(key)
      b.onclick=()=>select(key)
      b.onmouseenter=()=>{
        if(pan)return
        const r=b.getBoundingClientRect(),rect=scene.getBoundingClientRect()
        tip.textContent=nodeFor.get(key).name+(row?`　${row.level} / ${row.max}`:t(' · 连接节点',' · Connector'))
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
    const list=pool.filter(k=>[defs[k].name,defs[k].group,k,defs[k].skill,defs[k].dlc?'DLC':''].join(' ').toLowerCase().includes(text))
    results.hidden=false
    results.innerHTML=`<div>${esc(char.name)} · ${list.length} ${t('项技能',list.length===1?'skill':'skills')}</div>`+list.map(k=>`<button data-skill="${k}" title="${esc(defs[k].name)}"><span>${art(defs[k].icon)}</span><div>${esc(defs[k].name)}<small>${nodeFor.has(k)?esc(defs[k].group):t('关联技能','Linked skill')} · #${k}</small></div><b>${learnt(k)}/${ranks.get(k).max}</b></button>`).join('')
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
      info.innerHTML=`<h2>${esc(node?.name)}</h2><p>${t('此节点仅用于显示技能树的连接关系。没有匹配到可独立编辑的等级记录。','This node connects branches in the skill tree. It has no editable level.')}</p>`
      return
    }
    const shared=owners.get(key)||[]
    const direct=nodeFor.has(key)
    const lvl=r.level
    let value=lvl
    const related=(parents.get(key)||[]).filter(([k])=>pool.includes(k))
    info.innerHTML=`<div class="sk-status"><span>${skill.dlc?'DLC · ':''}${esc(skill.group||char.name)}</span><small>#${key}</small></div>
      <div class="sk-name"><span>${art(skill.icon,42)}</span><div><h2>${esc(skill.name)}</h2>
        <div>${lvl?t('已习得','Learned'):t('未习得','Not learned')}　<b>${lvl}</b> / ${r.max}</div></div></div>
      ${shared.length>1?`<p>${t('共享记录 · ','Shared by ')}${esc(shared.join(' / '))}</p>`:''}
      ${!direct?`<p>${related.length?t('关联技能，在树中标出了对应的上级节点。','Linked skill. The tree highlights its parent node.'):t('关联技能，可从角色技能列表中选择。','Linked skill. Select it from the character’s skill list.')}</p>`:''}
      <div class="sk-rank">
        <div class="sk-line"><span>${t('目标等级','Target level')}</span><small>${t('可设 ','Range ')}${r.min} – ${r.max}</small></div>
        <div class="sk-step"><button data-delta="-1" aria-label="${t('降低等级','Decrease level')}">${icon('minus',15)}</button>
        <input aria-label="${t('目标等级','Target level')}" type="number" min="${r.min}" max="${r.max}" step="1" value="${lvl}">
        <button data-delta="1" aria-label="${t('提高等级','Increase level')}">${icon('plus',15)}</button><button class="primary" id="sk-apply">${t('应用等级','Apply level')}</button></div>
        <div class="sk-pips">${Array.from({length:r.max},(_,i)=>`<button data-lvl="${i+1}" title="${t('选择等级 ','Set level ')}${i+1}" aria-label="${t('选择等级 ','Set level ')}${i+1}"></button>`).join('')}</div>
        <div class="sk-line"><button class="ghost" id="sk-min">${icon('undo-2',14)}${t('重置为 ','Reset to ')}${r.min}</button>
          <button class="ghost" id="sk-max">${icon('chevron-up',15)}${t('设为满级','Max level')}</button></div>
        ${r.canObserve?`<button id="sk-observe" ${r.observed?'disabled':''}>${icon('eye',16)}${r.observed?t('已观察习得','Learned by observation'):t('标记为已观察','Mark as observed')}</button>`:''}
      </div>
      <div class="sk-description"></div><div class="sk-conditions"></div><div class="sk-more"></div>
      <p class="sk-note">${t('编辑等级不消耗材料，也不会补全剧情条件。默认技能和其他技能授予的等级会限制重置范围。','Editing levels does not use materials or satisfy story requirements. Default skills and levels granted by other skills limit how far you can reset.')}</p>`
    if(skill.dlc&&gates.length){
      const list=direct?gates:gates.filter(k=>skill.gates.includes(k))
      const panel=el('.sk-conditions')
      panel.innerHTML=`<h3>${t('共享极意条件','Shared Ascend requirements')} · ${list.filter(k=>learnt(k)).length}/${list.length}</h3>
        <p>${t('这些知识由三名角色共用。即使已提升技能等级，仍需满足对应条件。','All three characters share these entries. Raising skill levels alone may leave these requirements unmet.')}</p>
        ${direct?`<div class="sk-line">
          <button data-gate="0" data-learn ${list.every(k=>learnt(k))?'disabled':''}>${t('全部习得','Learn all')}</button>
          <button data-gate="0" ${list.some(k=>learnt(k))?'':'disabled'}>${t('全部遗忘','Forget all')}</button></div>`:''}
        ${list.map(k=>`<button class="sk-gate ${learnt(k)?'met':''}" data-gate="${k}" ${learnt(k)?'':'data-learn'} title="#${k}">
          ${icon(learnt(k)?'circle-check':'circle',15)}<span>${esc(names[k])}</span>
          <small>${learnt(k)?t('遗忘','Forget'):t('习得','Learn')}</small></button>`).join('')}`
      panel.onclick=async e=>{
        const b=e.target.closest('[data-gate]')
        if(!b)return
        const key=+b.dataset.gate,learn=b.hasAttribute('data-learn')
        const label=(learn?t('习得','Learn'):t('遗忘','Forget'))+' · '+(key?names[key]:t('全部共享极意条件','All shared Ascend requirements'))
        if(await confirmBox(label,t('此操作会修改三名角色共享的知识，不会改动角色技能等级。','This changes shared knowledge for all three characters. Their skill levels stay unchanged.')))
          await change('skill',{action:learn?'ascendLearn':'ascendForget',key,total:key?1:gates.length},label)
      }
    }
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
      const deps=(rank?.requires||[]).filter(([k])=>!gates.includes(k)),cost=rank?.items||[]
      const linked=skill.levels.slice(Math.min(lvl,value),Math.max(lvl,value)).flatMap(s=>s.grants)
      el('.sk-description').innerHTML=`<h3>${t('技能效果 · 等级 ','Skill effect · Level ')}${rank?.level||1}</h3><p>${esc(rank?.description||rank?.title||skill.name)}</p>`
      el('.sk-more').innerHTML=`${linked.length?`<p class="sk-caution">${t(`本次调整涉及 ${linked.length} 项关联技能。`,`Linked skills affected: ${linked.length}`)}</p>`:''}
        ${deps.length?`<h3>${t('学习条件','Requirements')}</h3>${deps.map(([k,v])=>`<div class="sk-line">${pill(k,defs[k]?.name||names[k]||'#'+k)}<small class="${learnt(k)>=v?'met':''}">${learnt(k)} / ${v}</small></div>`).join('')}`:''}
        ${cost.length?`<h3>${t('游戏内所需材料','Materials needed in game')}</h3>${cost.map(([k,n])=>`<div class="sk-line"><span>${esc(items[k]?.name||'#'+k)}</span><small>× ${n}</small></div>`).join('')}`:''}
        ${related.length?`<h3>${t('上级技能','Parent skills')}</h3>${related.map(([k,l])=>pill(k,defs[k].name+' · '+t(`${l} 级`,`Lv. ${l}`))).join('')}`:''}
        ${grants.length?`<h3>${t('关联技能','Linked skills')}</h3>${grants.map(([k,l])=>`<div class="sk-line">${pill(k,defs[k].name)}<small class="${learnt(k)?'met':''}">${t(`${l} 级授予`,`Granted at Lv. ${l}`)}</small></div>`).join('')}`:''}`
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
      if(next<lvl&&!await confirmBox(t('降低技能等级','Lower skill level'),t(`${label} 将从 ${lvl} 级降至 ${next} 级。仅由这些等级授予的关联技能也可能被移除。`,`Lower ${label} from level ${lvl} to ${next}? This may also remove linked skills granted only by the levels you lose.`),t('确认调整','Apply changes')))return
      await change('skill',{key,owner:r.owner,value:next},label+t(` · ${lvl} → ${next} 级`,` · Lv. ${lvl} → ${next}`))
    }
    if(r.canObserve)el('#sk-observe').onclick=()=>change('skill',{key,owner:r.owner,action:'observe'},t('观察习得 · ','Learn by observation · ')+label)
    update()
  }
  enter()
  const resize=new ResizeObserver(()=>{if(root.isConnected)position();else resize.disconnect()})
  resize.observe(scene)
  disconnect=()=>resize.disconnect()
}
