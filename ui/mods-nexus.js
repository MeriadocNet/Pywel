import { $, api, dialog, esc, icon, toast } from './app.js'
import { t, english } from './i18n.js'

const variant=(id,name,selected=false)=>`<option value="${Number(id)}" ${selected?'selected':''}>${esc(name)}</option>`
const number=n=>Math.max(0,Number(n)||0).toLocaleString(english()?'en-US':'zh-CN')
const date=value=>value?new Date(value).toLocaleDateString(english()?'en-US':'zh-CN'):''
const current=new WeakMap()
let cancelPending, galleryId=0
export const adultMod=m=>!!(m?.adult||m?.details?.adult)
export const adultLocked=m=>m?.locked===true||adultMod(m)&&m.locked!==false
export const adultLabel=()=>t('18+ 需确认','18+ Confirmation required')
const candidateName=c=>adultLocked(c)?`#${c.id} · ${adultLabel()}`:`#${c.id} · ${c.name} · ${c.author}`

// The native client stores just the last detail page's validated image URLs.
// A successful Files call also loaded that page, so its first cover can be used directly.
export function resetNexusPreview(freshId=0){
  cancelPending?.()
  galleryId=freshId
}

// WebView requests share a queue with local save operations. Cancel just this
// preview by request ID if the panel disappears, is replaced, or loses priority.
async function previewRequest(node,op,args,live,delay=0){
  cancelPending?.()
  let pending,timer,wake,cancelled=false
  const available=()=>live()&&!document.querySelector('#busy:not([hidden])')&&
    (!document.querySelector('dialog[open]')||node.closest('dialog[open]'))
  const cancel=()=>{
    if(cancelled)return
    cancelled=true
    observer.disconnect()
    clearTimeout(timer)
    wake?.()
    if(pending)window.chrome.webview.postMessage({cancelModJob:pending.requestId})
  }
  cancelPending=cancel
  const observer=new MutationObserver(()=>{if(!available())cancel()})
  observer.observe(document.body,{subtree:true,childList:true,attributeFilter:['open','hidden']})
  try{
    if(delay)await new Promise(resolve=>{wake=resolve;timer=setTimeout(resolve,delay)})
    if(cancelled||!available())return null
    if(op==='modsDetail')galleryId=0
    pending=api(op,args)
    const value=await pending
    if(cancelled||!available())return null
    if(op==='modsDetail'&&value?.id===args.modId)galleryId=value.id
    return value
  }catch(error){
    if(cancelled)return null
    throw error
  }finally{
    observer.disconnect()
    if(cancelPending===cancel)cancelPending=null
  }
}

// Render only text from Nexus. Images arrive from the native API as validated local data.
export async function nexusPanel(node,id,{loaded=null,summary=null,delay=0,interactive=false,onVerified}={}){
  const token={},modal=node.closest('dialog')
  current.set(node,token)
  const live=()=>node.isConnected&&current.get(node)===token&&(!modal||modal.open)
  const link=()=>`<button type="button" class="mm-page-link">${t('在 Nexus 查看','View on Nexus')}${icon('arrow-up-right',15)}</button>`
  const retry=e=>{e.stopPropagation();nexusPanel(node,id,{summary,interactive:true,onVerified})}
  function restricted(){
    node.innerHTML=`<section class="mm-empty mm-restricted">
      <span class="mm-tag">Nexus Mods · #${id}</span>
      <b>${adultLabel()}</b>
      <p>${t('此项目包含成人内容，确认后才能查看详情和图片。','Confirm before viewing this project’s adult content and images.')}</p>
      <button class="mm-reveal" type="button">${t('查看成人内容','View adult content')}</button>
    </section>`
    $('.mm-reveal',node).onclick=retry
  }
  function attachLink(){
    $('.mm-page-link',node).onclick=async e=>{
      e.stopPropagation()
      try{await api('modsWebsite',{modId:id,overview:true})}catch(error){toast(error.message)}
    }
  }
  node.scrollTop=0
  const known=loaded?.id===id?loaded:summary
  if(!interactive&&adultLocked(known)){
    resetNexusPreview()
    restricted()
    return
  }
  node.innerHTML=`<div class="mm-wait">${icon('loader-circle',19)} ${t('读取 Nexus 页面…','Loading Nexus page…')}</div>`
  try{
    const m=loaded?.id===id&&!adultLocked(loaded)?loaded:await previewRequest(node,'modsDetail',{modId:id,interactive},live,delay)
    if(!live())return
    if(m?.id===id)onVerified?.(m)
    if(adultLocked(m)||(!m&&adultLocked(known))){restricted();return}
    if(!m){
      node.innerHTML=`<button type="button" class="ghost">${t('重新加载预览','Reload preview')}</button>`
      $('button',node).onclick=retry
      return
    }
    if(m.id!==id)throw Error(t('无法核对 Nexus 项目。','Could not verify this Nexus mod.'))
    const data=m.details||{}
    const stamp=m.updated||summary?.updated
    const stat=(value,label)=>`<div><b>${number(value)}</b><small>${label}</small></div>`
    const text=(m.summary||summary?.summary||'').trim()
    const images=Math.min(20,Number(data.imageCount)||0)
    const translationHint=t('点击后仅将介绍文本发送给 Google，翻译成简体中文。','Send only the description text to Google for translation into Simplified Chinese.')
    node.innerHTML=`<section class="mm-portal">
        <div class="mm-eyebrow">${icon('network',15)} Nexus Mods · #${id} <span class="mm-fill"></span>${link()}</div>
        <h2>${esc(m.name)}</h2>
        <div class="mm-byline">${esc([m.author,m.version?'v'+m.version.replace(/^v/i,''):'',data.category,stamp?date(stamp):''].filter(Boolean).join('   ·   '))}</div>
        ${images?`<div class="mm-gallery">
          <div class="mm-photo"></div>
          ${images>1?`<button type="button" class="mm-gallery-prev" aria-label="${t('上一张','Previous image')}">${icon('chevron-left')}</button>
          <button type="button" class="mm-gallery-next" aria-label="${t('下一张','Next image')}">${icon('chevron-right')}</button>
          <span class="mm-page-count"></span>`:''}
        </div>`:''}
        <div class="mm-numbers">${stat(m.downloads,t('下载量','Downloads'))}${stat(data.uniqueDownloads,t('独立下载','Unique downloads'))}${stat(data.endorsements??m.endorsements,t('点赞量','Endorsements'))}</div>
        ${data.tags?.length?`<div class="mm-tags">${data.tags.slice(0,12).map(s=>`<span class="mm-tag">${esc(s)}</span>`).join('')}</div>`:''}
        ${text?`<p class="mm-intro">${esc(text)}</p>`:''}
        <div class="mm-description-heading"><h3>${t('作者说明','Description')}</h3>
          ${data.canTranslate===true?`<button type="button" class="mm-translate ghost" title="${esc(translationHint)}">${icon('languages',15)}${t('Google 翻译','Google Translate')}</button>`:''}
        </div>
        <div class="mm-body">${esc(data.description||t('未提供正文。请在 Nexus 查看作者说明和依赖要求。','No description available. Check Nexus for instructions and requirements.'))}</div>
      </section>`
    attachLink()
    const translate=$('.mm-translate',node)
    if(translate)translate.onclick=async e=>{
      e.stopPropagation()
      if(!live()||translate.disabled)return
      translate.disabled=true
      try{await api('modsTranslate',{modId:id})}
      catch(error){if(live())toast(error.message)}
      finally{if(live())translate.disabled=false}
    }
    if(images){
      let index=0, generation=0
      async function loadImage(next){
        index=(next+images)%images
        const sequence=++generation
        const photo=$('.mm-photo',node)
        photo.innerHTML=icon('loader-circle',24)
        if(images>1)$('.mm-page-count',node).textContent=`${index+1} / ${images}`
        const visible=()=>live()&&sequence===generation
        const missing=()=>{if(visible())photo.textContent=t('预览图暂不可用','Preview unavailable')}
        if(galleryId!==id){
          const fresh=await previewRequest(node,'modsDetail',{modId:id,interactive:false},visible).catch(()=>null)
          if(!visible())return
          if(adultLocked(fresh)){onVerified?.(fresh);restricted();return}
          if(fresh?.id!==id||!(fresh.details?.imageCount>index)){missing();return}
        }
        const src=await previewRequest(node,'modsCover',{modId:id,index},visible).catch(()=>null)
        if(!visible())return
        if(!src||!/^data:image\/(?:png|jpe?g|webp|gif|avif);base64,/i.test(src)){missing();return}
        const image=new Image()
        image.alt=m.name
        image.onerror=missing
        image.src=src
        photo.replaceChildren(image)
      }
      if(images>1){
        $('.mm-gallery-prev',node).onclick=e=>{e.stopPropagation();loadImage(index-1)}
        $('.mm-gallery-next',node).onclick=e=>{e.stopPropagation();loadImage(index+1)}
      }
      await loadImage(0)
    }
  }catch(error){
    if(!live())return
    node.innerHTML=`<div class="mm-note">${esc(error.message)}</div>${link()}`
    attachLink()
  }
}

export async function matchNames(key,request,automatic){
  const result=await request('modsMatches',{key},t('按 DMM 登记名匹配 Nexus…','Matching DMM titles on Nexus…'))
  if(!result)return false
  const {ticket,matches}=result
  if(!matches.length){if(!automatic)toast(t('没有待匹配的登记名','No registered titles to match'));return null}
  const options=matches.map((m,i)=>`<article data-match-index="${i}">
      <b>${esc(m.title)}</b>
      <small>${esc([m.author,m.key].filter(Boolean).join(' · '))}</small>
      ${m.candidates.length?`<select aria-label="${esc(m.title)}">
      ${variant(0,t('暂不关联','Skip for now'),!m.suggested)}
      ${m.candidates.map(c=>variant(c.id,candidateName(c),!adultLocked(c)&&m.suggested===c.id)).join('')}</select>
      <div class="mm-candidate-line"><span>${m.suggested?t('名称匹配，请核对','Title matches. Review before linking.'):t('请自行核对并选择','Choose after reviewing')}</span>
      <button type="button" class="ghost">${t('查看候选','Preview')} ${icon('chevron-right',14)}</button></div>`:
      `<div class="mm-note">${esc(m.error||t('没有找到候选。可在详情中手动关联编号。','No results. Link an ID manually in Details.'))}</div>`}
    </article>`).join('')
  const actions=[['',t('取消','Cancel')]]
  if(automatic)actions.push(['skip',t('跳过匹配','Skip matches')])
  if(matches.some(m=>m.candidates.length))actions.push(['ok',t('确认关联','Link selections'),'primary'])
  const decision=dialog(t('用 DMM 登记名匹配 Nexus','Match DMM titles to Nexus'),`<div class="mm-matches">
    <section class="mm-candidates">${options}</section>
    <aside class="mm-detail"></aside></div>`,actions,'network')
  const root=$('#modal .mm-matches'), cards=[...root.querySelectorAll('article')]
  const show=(i,interactive=false)=>{
    const card=cards[i],m=matches[i],select=$('select',card)
    const id=Number(select?.value)||m.candidates[0]?.id
    const candidate=m.candidates.find(c=>c.id===id)
    cards.forEach(el=>el.classList.toggle('selected',el===card))
    if(!candidate){
      $('.mm-detail',root).textContent=t('没有匹配的 Nexus 页面。','No matching Nexus page.')
      return
    }
    // Do not commit a restricted selection until its own native confirmation
    // succeeds. A cancelled or superseded preview leaves the other rows intact.
    let pending=adultLocked(candidate)&&Number(select.value)===id
    if(pending)select.value='0'
    const onVerified=mod=>{
      if(!adultMod(mod)&&!adultLocked(candidate))return
      const locked=adultLocked(mod)
      Object.assign(candidate,{adult:adultMod(mod),locked,name:mod.name,author:mod.author})
      const item=[...select.options].find(o=>Number(o.value)===id)
      if(item)item.textContent=candidateName(candidate)
      if(locked&&Number(select.value)===id)select.value='0'
      if(!locked&&pending)select.value=String(id)
      pending=false
    }
    nexusPanel($('.mm-detail',root),id,{summary:candidate,interactive,onVerified}).finally(()=>{pending=false})
  }
  cards.forEach((card,i)=>{
    const select=$('select',card)
    if(!select)return
    select.onchange=()=>show(i,Number(select.value)>0)
    $('button',card).onclick=()=>show(i,true)
  })
  show(Math.max(0,matches.findIndex(m=>m.candidates.length)))
  const answer=await decision
  if(answer==='')return false
  if(answer!=='ok')return null
  const choices=cards.flatMap((card,i)=>{
    const modId=Number($('select',card)?.value),match=matches[i]
    const candidate=match.candidates.find(c=>c.id===modId)
    return candidate&&!adultLocked(candidate)?[{key:match.key,modId}]:[]
  })
  if(!choices.length)return null
  return (await request('modsLinkMatches',{ticket,choices},t('正在核对关联…','Verifying selected matches…')))??false
}
