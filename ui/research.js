import { $, esc, icon, api, json, state, change, confirmBox } from './app.js'
import { t } from './i18n.js'
import { kukuTree } from './kuku.js'
import { manualTree } from './research-manuals.js'

let site, selected, file, zoom=1, includeClues=true
let sizing
const symbols=['flask-conical','orbit','leaf','anvil','zap','gem','sprout','wind']

// Place leaves first, then center each parent above its children. Ordering
// follows the local client, including the fork inside Pororin's second branch.
function arrange(rows){
  let leaves=0,depth=0
  function place(row,level){
    const children=rows.filter(r=>r.parent===row.key)
    depth=Math.max(depth,level)
    row.level=level
    if(!children.length)row.column=leaves++
    else{
      children.forEach(c=>place(c,level+1))
      row.column=(children[0].column+children.at(-1).column)/2
    }
  }
  place(rows[0],0)
  for(const p of rows){
    p.x=(p.column+.5)/leaves*100
    p.y=(p.level+.35)/(depth+1.16)*100
  }
  return {leaves,depth}
}
export async function research(root){
  const [trees,names,items,library]=await Promise.all([api('research'),json('knowledge'),json('items'),json('knowledge-groups')])
  if(file!==state.doc.file.path){file=state.doc.file.path;site=selected=undefined;zoom=1}
  const title=k=>names[k]||'#'+k, label=k=>esc(title(k))
  const count=tree=>tree.projects.filter(p=>p.learned).length
  const status=(tree,p)=>tree.active===p.id?(tree.stopped?t('已暂停','Paused'):t('研究中','In progress')):p.learned?t('已习得','Learned'):t('未习得','Unlearned')
  root.className='research'
  function draw(){
    const tree=trees.find(r=>r.node===site)||trees[0]
    site=tree.node
    const rows=tree.projects, byKey=k=>rows.find(p=>p.key===k)
    const current=byKey(selected)||(tree.manuals&&rows.find(p=>p.group===1571))||rows.find(p=>p.id===tree.active)||rows[0]
    selected=current.key
    const nav=`<nav class="rs-sites">${trees.map(r=>`<button data-site="${r.node}" class="${r===tree?'active':''}">
      <span>${r.manuals?t('DLC 制作手册','DLC Manuals'):r.kuku?t('嘟嘟鸟系列','Kuku Series'):label(r.location)}</span><small><i style="width:${count(r)/r.projects.length*100}%"></i></small><b>${count(r)} / ${r.projects.length}</b></button>`).join('')}</nav>`
    root.onclick=e=>{
      const btn=e.target.closest('[data-site]')
      if(!btn)return
      site=+btn.dataset.site
      selected=undefined
      draw()
      $('.rs-view',root)?.scrollTo(0,0)
    }
    if(tree.manuals){
      sizing?.disconnect()
      root.innerHTML=nav+'<div class="rs-body manuals-body"></div>'
      manualTree($('.manuals-body',root),tree,current,names,library.groups,items,key=>{selected=key})
      return
    }
    if(tree.kuku){
      sizing?.disconnect()
      root.innerHTML=nav+'<div class="rs-body kuku-body"></div>'
      kukuTree($('.kuku-body',root),rows,current,names,library.groups,items,key=>{selected=key})
      return
    }
    const {leaves,depth}=arrange(rows)
    const pos=$('.rs-view',root)
    const scroll=pos?[pos.scrollLeft,pos.scrollTop]:[0,0]
    const edges=rows.slice(1).map(p=>{
      const parent=byKey(p.parent), bend=parent.y+(p.y-parent.y)*.65
      return `<path d="M${parent.x} ${parent.y} V${bend} H${p.x} V${p.y}" class="${p.learned&&parent.learned?'lit':''}"/>`
    })
    const done=count(tree), total=rows.length
    const action=(a,name,symbol,disabled=false)=>`<button data-rs="${a}" class="${a==='learn'?'primary':''}" ${disabled?'disabled':''}>${icon(symbol,16)}${name}</button>`
    const active=tree.active===current.id
    const trail=[]
    for(let p=current;p;p=byKey(p.parent))trail.unshift(p)
    const branch=new Set([selected])
    for(const p of rows)if(branch.has(p.parent))branch.add(p.key)
    const canReset=rows.some(p=>branch.has(p.key)&&p.learned)
    const clues=trail.flatMap(p=>p.clues.map(k=>({key:k,missing:p.missing.includes(k)})))
    root.innerHTML=`${nav}
      <div class="rs-body"><section class="rs-main">
      <header><h2>${icon('telescope',23)}${t('研究项目树','Research tree')}</h2>
        <span>${done} / ${total}</span>
        <div>${action('all',t('全部习得','Learn all'),'list-checks',done===total&&tree.discovered&&(!includeClues||rows.every(p=>!p.missing.length)))}
        ${action('clear',t('重置本树','Reset tree'),'rotate-ccw',!done)}</div></header>
      <div class="rs-view"><div class="rs-tree" style="--w:${leaves*180}px;--h:${(depth+1)*140}px">
       <svg class="rs-edges" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">${edges.join('')}</svg>
       ${rows.map((p,i)=>`<button data-project="${p.key}" aria-pressed="${p===current}" title="${label(p.key)} · ${status(tree,p)}"
        class="rs-node ${p.learned?'lit':''} ${p===current?'selected':''} ${tree.active===p.id?'running':''}" style="left:${p.x}%;top:${p.y}%">
          <i>${icon(symbols[i%symbols.length],23)}${p.learned?`<b>${icon('check',13)}</b>`:''}</i><span>${label(p.key)}</span></button>`).join('')}
      </div></div>
      <footer><span><i></i>${t('未习得','Unlearned')}</span><span><i class="lit"></i>${t('已习得','Learned')}</span>
      <div><button data-zoom="-1" title="${t('缩小','Zoom out')}">${icon('minus',15)}</button><button data-zoom="0">${Math.round(zoom*100)}%</button><button data-zoom="1" title="${t('放大','Zoom in')}">${icon('plus',15)}</button></div></footer>
      </section>
      <aside class="rs-detail">
        <p class="rs-kicker">${label(tree.location)} · #${selected}</p>
        <h2>${label(selected)}</h2>
        <strong class="${current.learned?'lit':''}">${icon(active?'hourglass':current.learned?'circle-check':'circle',15)}${status(tree,current)}</strong>
        <p class="rs-desc">${esc(current.description)}</p>
        <h4>${t('前置研究','Prerequisites')}</h4>
        <div class="rs-trail">${trail.length>1?trail.slice(0,-1).map(p=>`<button data-jump="${p.key}">${icon(p.learned?'check':'circle',13)}${label(p.key)}</button>`).join(''):t('起始项目','Root project')}</div>
        ${clues.length?`<h4>${t('沿途线索','Clues on this path')}</h4>${clues.map(c=>`<p class="rs-clue">${icon(c.missing?'circle':'circle-check',14)}${label(c.key)}</p>`).join('')}`:''}
        ${active?`<form class="rs-running"><label>${t('存档进度值','Saved progress')}<input type="number" min="0" max="4294967295" required value="${tree.progress}"></label><button>${t('更新','Update')}</button></form>
          ${action('pause',tree.stopped?t('继续研究','Resume'):t('暂停研究','Pause'),'timer')}`:''}
        <div class="rs-actions">
        <label><input type="checkbox" id="rs-clues" ${includeClues?'checked':''}>${t('一并习得相关线索','Include related clues')}</label>
        ${action('learn',t('习得项目及前置','Learn with prerequisites'),'flask-conical',active||tree.discovered&&trail.every(p=>p.learned&&(!includeClues||!p.missing.length)))}
        ${action('reset',t('重置此分支','Reset branch'),'rotate-ccw',!canReset||active)}
        <p>${t('习得时一并解锁研究所知识。重置会移除所选项目及后续研究，保留地点和线索。不会发放任务奖励或结算计时。','Learning includes the institute. Reset removes this branch but keeps location and clues. No quest rewards or timer payouts are granted.')}</p>
        </div>
      </aside></div>`
    const view=$('.rs-view',root)
    const canvas=$('.rs-tree',view)
    const fit=()=>{
      const base=Math.min(1,view.clientWidth/(leaves*180),view.clientHeight/((depth+1)*140))
      canvas.style.zoom=zoom*Math.max(.68,base)
    }
    sizing?.disconnect()
    sizing=new ResizeObserver(fit)
    sizing.observe(view)
    fit()
    view.scrollTo(...scroll)
    root.querySelectorAll('[data-project],[data-jump]').forEach(b=>b.onclick=()=>{
      selected=+(b.dataset.project||b.dataset.jump);draw()
      $('.rs-node.selected',root).scrollIntoView({block:'nearest',inline:'nearest'})
    })
    function scale(dir){
      const ratio=(view.scrollLeft+view.clientWidth/2)/view.scrollWidth
      zoom=dir?Math.max(.7,Math.min(1.8,Math.round((zoom+.1*dir)*10)/10)):1
      fit()
      view.scrollLeft=view.scrollWidth*ratio-view.clientWidth/2
      $('[data-zoom="0"]',root).textContent=Math.round(zoom*100)+'%'
    }
    root.querySelectorAll('[data-zoom]').forEach(b=>b.onclick=()=>scale(+b.dataset.zoom))
    view.onwheel=e=>{if(e.ctrlKey){e.preventDefault();scale(Math.sign(-e.deltaY))}}
    $('#rs-clues',root).onchange=e=>{includeClues=e.target.checked;draw()}
    const submit=(action,key,label,value)=>change('editResearch',{action,node:site,key,clues:includeClues,value},label)
    const running=$('.rs-running',root)
    if(running)running.onsubmit=e=>{e.preventDefault();submit('progress',selected,t('研究进度 · ','Research progress · ')+title(selected),+running.querySelector('input').value)}
    root.querySelectorAll('[data-rs]').forEach(b=>b.onclick=async()=>{
      const op=b.dataset.rs, all=op==='all'||op==='clear',reset=op==='reset'||op==='clear'
      const name=title(all?tree.location:selected)
      if(all||reset){
        const n=all?rows.length:branch.size
        const message=reset?t(`将重置「${name}」下的研究知识，涉及 ${n} 个项目。保留研究所与线索。`,`Reset research knowledge for ${n} projects under ${name}? The institute and clues are kept.`):
          t(`习得「${name}」的全部 ${n} 个项目${includeClues?'和相关线索':''}。`,`Learn all ${n} projects at ${name}${includeClues?' and their clues':''}?`)
        if(!await confirmBox(b.textContent,message))return
      }
      await submit(reset?'reset':op==='pause'?'pause':'learn',all?0:selected,b.textContent+' · '+name,op==='pause'?!tree.stopped:undefined)
    })
  }
  draw()
}
