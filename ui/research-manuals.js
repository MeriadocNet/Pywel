import { $, esc, icon, change, confirmBox } from './app.js'
import { t } from './i18n.js'

// These are journal branches. Their headings are categories and must never be
// submitted as knowledge IDs. A batch affects DLC manuals in that branch only.
export function manualTree(root,tree,initial,names,groups,items,select){
  const rows=tree.projects
  const title=t('DLC 制作手册','DLC Manuals')
  const name=row=>names[row.key]||'#'+row.key
  const category=id=>groups[id]?.name||'#'+id
  // The game groups ships under Mounts. Name their actual DLC content in
  // the side navigation while keeping the original chapter title above it.
  const chapterName=id=>id===157?t('船只与 A.T.A.G.','Ships & A.T.A.G.'):
    id===159?t('传说船只','Legendary Ships'):category(id)
  const chapter=key=>rows.filter(p=>p.parent===key)
  const group=key=>rows.filter(p=>p.group===key)
  const count=list=>list.filter(p=>p.learned).length
  const progress=list=>`${count(list)} / ${list.length}`
  const chapters=groups[tree.node].children.filter(k=>chapter(k).length)
  const order=new Map(groups[tree.node].members.map((k,i)=>[k,i]))
  const buttons=(id,list,all=false)=>`<div class="rm-ops">
    <button data-learn="${id}" ${count(list)===list.length?'disabled':''}>${all?t('全部习得','Learn all'):t('习得','Learn')}</button>
    <button data-forget="${id}" ${!count(list)?'disabled':''}>${all?t('全部遗忘','Forget all'):t('遗忘','Forget')}</button></div>`
  function tile(row){
    const src=items[row.item]?.icon
    const art=/^catalog\/icons\/\d+\.webp$/.test(src||'')?
      `<img src="https://catalog.pywel.local/${src.slice(8)}" alt="" loading="lazy">`:icon('book-open',21)
    return `<button class="kk-tile leaf ${row.learned?'lit':''}" data-project="${row.key}"
      aria-pressed="${current===row}" title="${esc(name(row))} · #${row.key}">
      <i>${art}${row.learned?`<b>${icon('check',13)}</b>`:''}</i><span>${esc(name(row))}</span></button>`
  }
  let current=initial
  function details(){
    $('.rs-detail',root).innerHTML=`<p class="rs-kicker">${esc(category(current.group))} · #${current.key}</p>
      <h2>${esc(name(current))}</h2>
      <strong class="${current.learned?'lit':''}">${icon(current.learned?'circle-check':'circle',15)}
        ${current.learned?t('已习得','Learned'):t('未习得','Unlearned')}</strong>
      <p class="rs-desc">${esc(current.description)}</p>
      <div class="rs-actions">
        <button class="${current.learned?'':'primary'}" data-one>${current.learned?t('遗忘此项','Forget this entry'):t('习得此项','Learn this entry')}</button>
        <p>${t('仅修改 DLC 制作知识。不会发放成品、消耗材料、建造设施或推进任务。','Edits DLC crafting knowledge only. No items are granted, materials spent, facilities built or quests advanced.')}</p>
      </div>`
  }
  function draw(){
    const active=current.parent
    const branches=groups[active].children.filter(k=>group(k).length)
    root.innerHTML=`<section class="rs-main">
      <header><h2>${icon('book-open',21)}${title}</h2><span>${progress(rows)}</span>${buttons(0,rows,true)}</header>
      <div class="rm-layout">
        <nav class="rm-chapters">${chapters.map(id=>`<button data-chapter="${id}" title="${esc(category(id))}" aria-pressed="${id===active}">
          ${esc(chapterName(id))}<small>${progress(chapter(id))}</small></button>`).join('')}</nav>
        <div class="rs-view rm-groups">
          <section class="rm-line"><h3>${esc(category(active))}</h3>${buttons(active,chapter(active))}</section>
          ${branches.length>1?`<div class="rm-jumps">${branches.map(id=>
            `<button data-branch="${id}">${esc(category(id))}</button>`).join('')}</div>`:''}
          ${branches.map(id=>{
            const list=group(id).sort((a,b)=>order.get(a.key)-order.get(b.key))
            return `<div class="rm-branch" data-group="${id}"><div class="rm-line">
              <h4>${esc(category(id))} <small>${progress(list)}</small></h4>${branches.length>1?buttons(id,list):''}
              </div><div class="rm-grid">${list.map(tile).join('')}</div></div>`
          }).join('')}
        </div>
      </div>
    </section><aside class="rs-detail"></aside>`
    details()
    $('.rm-chapters [aria-pressed=true]',root).scrollIntoView({block:'nearest'})
    $('.rm-grid [aria-pressed=true]',root).scrollIntoView({block:'nearest'})
  }
  root.onclick=async e=>{
    const b=e.target.closest('button')
    if(!b||b.disabled)return
    if(b.dataset.chapter){
      const key=+b.dataset.chapter
      current=group(groups[key].children.find(g=>group(g).length))[0]
      select(current.key)
      draw()
      return
    }
    if(b.dataset.project||b.dataset.branch){
      const target=b.dataset.branch?$(`[data-group="${b.dataset.branch}"]`,root):null
      const tile=target?$('[data-project]',target):b
      current=rows.find(p=>p.key===+tile.dataset.project)
      select(current.key)
      $('.rm-grid [aria-pressed=true]',root).setAttribute('aria-pressed',false)
      tile.setAttribute('aria-pressed',true)
      target?.scrollIntoView({block:'start'})
      details()
      $('.rs-detail',root).scrollTop=0
      return
    }
    const one=b.hasAttribute('data-one'),forget=one?current.learned:b.hasAttribute('data-forget')
    const key=one?current.key:Number(b.dataset.learn??b.dataset.forget)
    const list=one?[current]:!key?rows:chapters.includes(key)?chapter(key):group(key)
    const changed=list.filter(p=>p.learned===forget).length
    if(!changed)return
    const label=one?name(current):key?category(key):title
    const verb=forget?t('遗忘','Forget'):t('习得','Learn')
    const message=one?t(`确定遗忘「${label}」吗？`,`Forget “${label}”?`):t(`将${verb}「${label}」中的 ${changed} 项 DLC 制作知识。本体内容保持不变。`,
      `${verb} ${changed} DLC ${changed===1?'manual':'manuals'} in “${label}”? Base-game entries stay unchanged.`)
    if((forget||!one)&&!await confirmBox(b.textContent,message))return
    const action=one?(forget?'forgetOne':'learnOne'):key?(forget?'resetBranch':'learnBranch'):(forget?'reset':'learn')
    await change('editResearch',{node:tree.node,key,action,total:list.length},`${title} · ${verb}${key?' · '+label:''} (${changed})`)
  }
  draw()
}
