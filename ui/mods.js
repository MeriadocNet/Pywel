import { $, api, confirmBox, dialog, esc, icon, state, toast } from './app.js'
import { t, english } from './i18n.js'
import { nexusPanel, matchNames, resetNexusPreview, adultMod, adultLocked, adultLabel } from './mods-nexus.js'

const date=value=>{
  const d=new Date(value)
  return value&&Number.isFinite(+d)?[d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-'):'—'
}
const size=n=>!n?'—':n>=1048576?`${(n/1048576).toFixed(1)} MiB`:`${Math.ceil(n/1024)} KiB`
const count=n=>Number(n||0).toLocaleString(english()?'en-US':'zh-CN')
const option=(value,title,current)=>`<option value="${esc(value)}" ${value===current?'selected':''}>${esc(title)}</option>`
const button=(action,title,image='',style='',disabled=false)=>`<button type="button" data-mm="${action}" class="${style}" ${disabled?'disabled':''}>${image?icon(image,16):''}${esc(title)}</button>`
const tag=(name,style='')=>`<span class="mm-tag ${style}">${esc(name)}</span>`
const info=(message,style='',image='info')=>`<div class="mm-note ${style}">${icon(image,16)}<span>${esc(message)}</span></div>`
const field=(label,value)=>`<dt>${esc(label)}</dt><dd>${esc(value||'—')}</dd>`
const empty=(image,title,hint='')=>`<div class="mm-empty">${icon(image,35)}<b>${esc(title)}</b>${hint?`<p>${esc(hint)}</p>`:''}</div>`
const kindName=kind=>({asi:'ASI',loader:t('加载器','Loader'),manager:'DMM',runtime:t('运行时','Runtime'),guard:t('特典保护','Guard'),data:t('DMM 模组','DMM mod')})[kind]||kind
const kindIcon=kind=>({loader:'layers',manager:'boxes',runtime:'workflow',guard:'shield-check',data:'archive'})[kind]||'box'
const outcome=status=>({
  current:t('已是最新','Up to date'),available:t('可更新','Update available'),unlinked:t('未关联','Unlinked'),
  login:t('需连接','Sign in'),select:t('需选择文件','Select a file'),manual:t('需手动确认','Manual'),
  bundled:t('随主程序维护','Bundled'),conflict:t('文件冲突','Conflict'),error:t('检查失败','Failed')
})[status]||''
const staleHint=()=>t('MOD 早于游戏更新，可能损坏。请查看作者说明和加载日志。','This mod predates the game update and may be broken. Check the author’s notes and loader logs.')
const remount=()=>t('请在 DMM 中重新挂载，使模组库的更改生效。','Re-mount in DMM to apply changes to its library.')
const warning=m=>m.conflict?tag(t('文件冲突','Conflict'),'bad'):m.error?tag(t('加载报错','Log error'),'bad'):
  m.stale?tag(t('可能损坏','May be broken'),'warn'):''
const status=m=>m.disabled?tag(t('已禁用','Disabled')):m.kind==='data'?tag(t('模组库','In library')):m.kind==='manager'?tag(t('已识别','Detected'),'good'):tag(t('已启用','Enabled'),'good')
const localName=m=>adultLocked(m)?`Nexus Mods · #${m.nexusId}`:m?.name||''
const adultTag=(m,full=false)=>adultMod(m)?tag(full&&adultLocked(m)?adultLabel():'18+','warn'):''
const rowTitle=m=>`${adultTag(m)}<strong title="${esc(localName(m))}">${esc(localName(m))}</strong>`
const detailTitle=m=>`<div>${tag(kindName(m.kind),'gold')} ${status(m)} ${adultTag(m,true)}</div><h2>${esc(localName(m))}</h2>`
const monthAge=(when,base)=>date(when)!=='—'&&date(base)!=='—'&&date(when)<date(base)
const maskedSummary=m=>({id:m.id,adult:true,locked:true,updated:m.updated})

function transferStats(node,p){
  if(!p.total){delete node.sample;return ''}
  const now=performance.now()
  let last=node.sample
  if(!last||last.current!==p.current||last.mode!==p.mode||last.total!==p.total||p.bytes<last.bytes)
    last=node.sample={current:p.current,mode:p.mode,total:p.total,at:now,bytes:p.bytes,rate:0}
  const elapsed=now-last.at
  if(elapsed>=400){
    last.rate=(p.bytes-last.bytes)*1000/elapsed
    last.bytes=p.bytes;last.at=now
  }
  const mode=p.mode==='parallel'?t('4 路并行','4 parallel streams'):p.mode==='single'?t('单连接','Single stream'):''
  return [mode,`${size(p.bytes)} / ${size(p.total)}`,last.rate>0?`${size(last.rate)}/s`:''].filter(Boolean).join(' · ')
}

window.chrome.webview.addEventListener('message',({data:{modProgress:p,requestId}})=>{
  const node=$('#mm-progress')
  if(!p||!node||requestId!=null&&String(requestId)!==node.dataset.requestId)return
  if(p.mode==='catalog'){
    $('b',node).textContent=`${p.label}　${count(p.current)} / ${count(p.count)}`
    $('progress',node).value=p.current/Math.max(1,p.count)
    return
  }
  $('b',node).textContent=`${p.current} / ${p.count}　${p.label}`
  $('small',node).textContent=transferStats(node,p)
  $('progress',node).value=(p.current-1+(p.total?p.bytes/p.total:0))/Math.max(1,p.count)
})

export function modLabel(title){
  if(!state.config?.unfinishedMods)return esc(title)
  const hint=t('MOD 管理器尚未完成。申请并取得 Nexus SSO slug 后将发布正式版。','Mod manager unfinished. The stable release will follow registration of the Nexus SSO slug.')
  return `<span class="mm-preview-title" title="${esc(hint)}">${esc(title)} <small>${t('尚未完成','Unfinished')}</small></span>`
}

export async function modPage(root){
  const initial=await api('modsScan')
  let {scan,backup,rememberAdult=false,keySaved=false,keyUnreadable=false,keyNotice=null}=initial
  let section=scan.account?'nexus':'library', selected='', filter='', term='', updates=new Map()
  let query='', sort='updated', results=null, chosen=null, targetKey='', locked=false, reviewed=false, peek=0, resultScroll=0
  let direction='desc', category='', categories=[], lastSearch=''
  const mod=()=>scan.items.find(x=>x.key===selected)
  const requestedPages=new Set()
  const risk=m=>m.error||m.stale||m.conflict
  const blockedFor=m=>scan.running||(scan.dmmRunning&&(m.dmmSource||m.kind==='runtime'||m.kind==='manager'))
  const matchable=m=>!m.nexusId&&m.registeredName&&!m.conflict
  const openSite=modId=>api('modsWebsite',{modId})
  const reloadFiles=()=>files(chosen.mod.id,chosen.selected||'',targetKey)
  const connect=async(automatic=false)=>{
    // The native window owns sign-in, clipboard access and key verification.
    resetNexusPreview()
    let reply
    if(automatic){
      try{reply=await request('modsAutoLogin',{},t('正在使用已保存的密钥连接 Nexus…','Connecting to Nexus with the saved key…'))}
      catch{
        if(root.isConnected)showKeyNotice(t('无法自动连接 Nexus。仍可管理本地 MOD，或点击「连接 Nexus」手动登录。','Automatic connection to Nexus failed. Local mods are available. Select Connect Nexus to sign in manually.'))
        return
      }
    }else reply=await api('modsLogin')
    if(!reply||!root.isConnected)return
    if(!reply.scan.account){updateState(reply);return}
    const scroll=section==='nexus'?['.mm-results','.mm-downloads','.mm-detail']
      .map(selector=>[selector,$(selector,root)?.scrollTop]):[]
    section='nexus'
    updateState(reply,false)
    // Remembering a local prompt does not carry files or media across accounts.
    clearPreviews(true)
    if(chosen||results?.mods.some(adultLocked))root.innerHTML=top()+nexusTab()
    toast(t('已连接 Nexus Mods','Connected to Nexus Mods'))
    try{
      await search(results?.page||1,{keep:true,paint:false,refresh:true})
    }catch(error){
      if(!chosen){draw();throw error}
      toast(error.message)
    }
    const allowedHere=rememberAdult&&chosen&&results?.mods.some(m=>m.id===chosen.mod.id&&adultMod(m)&&m.locked===false)
    if(chosen&&(!adultLocked(chosen.mod)||allowedHere)){
      try{if(!await reloadFiles())draw()}catch(error){draw();throw error}
    }else draw()
    for(const [selector,top] of scroll){
      const node=$(selector,root)
      if(top&&node)node.scrollTop=top
    }
  }
  function showKeyNotice(text){
    keyNotice=text
    const notice=$('.mm-key-notice',root)
    if(!notice)return
    notice.hidden=!text
    $('span',notice).textContent=text||''
  }
  function readStatus(reply){
    ;({scan,backup,rememberAdult=false,keySaved=false,keyUnreadable=false,keyNotice=null}=reply)
    showKeyNotice(keyNotice)
  }
  function updateState(reply,redraw=true){
    if(!reply)return
    readStatus(reply)
    updates.clear()
    if(redraw)draw()
  }
  async function request(op,data,label,cancellable=true){
    resetNexusPreview()
    let cancelled=false
    const busy=document.createElement('dialog')
    busy.id='mm-progress'
    busy.innerHTML=`<h3>${icon('loader-circle',21)} ${esc(label)}</h3><b></b><progress max="1"></progress><small></small>${cancellable?button('stop',t('取消','Cancel')):''}`
    busy.oncancel=e=>{e.preventDefault();$('button',busy)?.click()}
    if(cancellable)$('button',busy).onclick=e=>{
      cancelled=true
      e.currentTarget.disabled=true
      e.currentTarget.textContent=t('正在取消…','Cancelling…')
      window.chrome.webview.postMessage({cancelModJob:pending.requestId})
    }
    document.body.append(busy)
    busy.showModal()
    const pending=api(op,data)
    busy.dataset.requestId=String(pending.requestId)
    try{return await pending}
    catch(error){if(cancelled&&op==='modsAutoLogin')return null;throw error}
    finally{busy.close();busy.remove()}
  }
  function top(){
    const page=(k,title,n)=>`<button class="mm-tab ${section===k?'on':''}" data-mm="page-${k}" aria-pressed="${section===k}">${title}${n!=null?`<small>${n}</small>`:''}</button>`
    const errors=scan.items.filter(m=>m.error).length+scan.otherErrors.length
    return `<div class="mm-top">
      ${page('library',t('已安装','Installed'),scan.items.length)}
      ${page('nexus','Nexus Mods')}
      ${page('logs',t('日志诊断','Diagnostics'),errors||null)}
      <span class="mm-fill"></span>
      ${button('refresh',t('刷新','Refresh'),'rotate-cw','ghost')}
      ${button('setup',t('管理设置','Settings'),'settings-2','ghost')}
      ${button('account',scan.account?scan.account.name:t('连接 Nexus','Connect Nexus'),scan.account?'user-round':'key-round','mm-user')}
      </div>
      <div class="mm-strip">
        <span title="${esc(scan.game)}">${icon('hard-drive',15)} ${esc(scan.game)}</span>
        <span title="${esc(scan.steam?'Steam · LastUpdated':t('使用游戏文件时间估算','Estimated from installed game files'))}">${t('游戏更新','Game updated')} ${scan.steam?'':'≈ ' }${date(scan.gameDate)}</span>
        <span class="${scan.running?'mm-gold':''}">${scan.running?t('游戏运行中 · 只读','Game running · Read only'):scan.dmmRunning?t('DMM 运行中','DMM running'):scan.dmm?`DMM ${esc(scan.dmm.version)}`:t('未找到 DMM','DMM not detected')}</span>
        ${state.config?.unfinishedMods?modLabel(t('MOD 管理器','Mod manager')):''}
      </div>
      <div class="mm-note warn mm-key-notice" role="status" ${keyNotice?'':'hidden'}>${icon('triangle-alert',16)}<span>${esc(keyNotice||'')}</span></div>`
  }
  function library(){
    const counters=[
      ['',t('全部','All'),scan.items.length],['issues',t('需注意','Needs attention'),scan.items.filter(risk).length],
      ['enabled',t('未禁用','Not disabled'),scan.items.filter(x=>!x.disabled).length],
      ['disabled',t('已禁用','Disabled'),scan.items.filter(x=>x.disabled).length],
      ['updates',t('可更新','Updates'),[...updates.values()].filter(x=>x.status==='available').length],
      ['unlinked',t('未关联','Unlinked'),scan.items.filter(x=>!x.nexusId&&['asi','data'].includes(x.kind)).length]
    ]
    return `<div class="mm-tools">
      <label class="mm-search">${icon('search',16)}<input type="search" id="mm-local" value="${esc(term)}" placeholder="${t('搜索名称、文件名或编号','Name, file or Nexus ID')}"></label>
      <select id="mm-filter" aria-label="${t('状态','Status')}">${counters.map(([id,title,n])=>option(id,`${title} · ${n}`,filter)).join('')}</select>
      <span class="mm-fill"></span>
      ${scan.items.some(m=>matchable(m)&&!m.skipMatch)?button('match-all',t('匹配登记名','Match DMM'),'network'):''}
      ${button('import',t('本地安装','Install file'),'folder-open','',scan.running)}
      ${button('check',t('检查更新','Check updates'),'rotate-cw','',!scan.items.length)}
      ${button('all',t('一键更新','Update all'),'download','primary',scan.running||!scan.items.length)}
    </div><div class="mm-grid">
        <div class="mm-master"><div class="mm-labels"><span>${t('模组与加载器','Mods & loaders')}</span><span>${t('版本','Version')}</span><span>${t('更新日期','Updated')}</span><span>${t('状态','Status')}</span></div><div class="mm-rows"></div></div>
        <aside class="mm-detail"></aside>
    </div>`
  }
  function rows(reset=false,explicit=false){
    const source=scan.items.filter(m=>{
      const matches={'':true,issues:risk(m),enabled:!m.disabled,disabled:m.disabled,updates:updates.get(m.key)?.status==='available',unlinked:!m.nexusId&&['asi','data'].includes(m.kind)}
      return matches[filter]&&[localName(m),m.filename,m.path,m.registeredName,m.registeredAuthor,...(m.aliases||[]),m.nexusId?'#'+m.nexusId:'',kindName(m.kind)].join(' ').toLowerCase().includes(term.trim().toLowerCase())
    })
    if(!source.some(x=>x.key===selected))selected=source[0]?.key||''
    const list=$('.mm-rows',root), scroll=list.scrollTop
    list.innerHTML=source.map(m=>{
      const u=updates.get(m.key)
      return `<button class="mm-row ${m.key===selected?'selected':''} ${m.disabled?'inactive':''}" data-key="${esc(m.key)}" aria-pressed="${m.key===selected}">
        <span class="mm-entity"><i>${icon(kindIcon(m.kind),19)}</i><span><span class="mm-local-title">${rowTitle(m)}</span><small>${esc(kindName(m.kind))} · ${esc(m.kind==='data'?m.dmmSource?.split('\\').pop():m.filename)}</small></span></span>
        <span class="mm-version" title="${esc(m.version)}">${esc(m.version||'—')}${u?`<small class="${u.status==='available'?'mm-green':''}">${esc(outcome(u.status))}</small>`:''}</span>
        <span class="mm-date" title="${m.released?t('发布日','Release date'):t('文件修改日','File modified')}">${m.released?'':'≈ '}${date(m.date)}</span>
        <span class="mm-flags">${warning(m)}${!risk(m)||m.disabled?status(m):''}</span>
      </button>`
    }).join('') || empty('boxes',scan.items.length?t('没有匹配的 MOD','No matching mods'):t('尚未找到 MOD','No mods detected'),t('可以在 Nexus Mods 检索，或使用本地安装。','Search Nexus Mods or install a local archive.'))
    list.scrollTop=reset?0:scroll
    details(explicit,reset&&term.trim()?250:0)
  }
  function details(explicit=false,delay=0){
    const m=mod(),panel=$('.mm-detail',root)
    if(!m){
      panel.innerHTML=empty('layers',t('选择一个 MOD','Select a mod'))+button('page-nexus',t('浏览 Nexus Mods','Browse Nexus Mods'),'search')+
        (!scan.items.some(x=>x.kind==='loader')?button('loader',t('安装 ASI 加载器','Install ASI Loader'),'download','',scan.running):'')
      return
    }
    const u=updates.get(m.key), blocked=blockedFor(m)
    const linkable=['asi','data'].includes(m.kind)
    panel.innerHTML=`<div class="mm-title">${detailTitle(m)}</div>
      <div class="mm-actions">
        ${m.kind!=='manager'?button('toggle',m.disabled?t('启用','Enable'):t('禁用','Disable'),m.disabled?'eye':'eye-off',m.disabled?'primary':'',!m.canToggle||blocked):''}
        ${m.kind==='loader'||m.nexusId?button('update',t('更新','Update'),'download','',blocked||m.conflict):''}
        ${m.nexusId?button('versions',t('查看文件','Files'),'files'):''}
      </div>
      ${m.nexusId&&adultLocked(m)?'<div class="mm-linked"></div>':''}
      ${m.conflict?info(t('发现内容变动或同名文件。请先检查启用和禁用的副本。','Changed or duplicate files. Check enabled and disabled copies before proceeding.'),'bad','triangle-alert'):''}
      ${m.error?info(m.error,'bad','triangle-alert'):''}
      ${m.stale?info(staleHint(),'warn','clock-3'):''}
      ${m.kind==='data'?info(remount()):''}
      ${u?info([outcome(u.status),u.latest,u.reason].filter(Boolean).join(' · '),u.status==='available'?'good':u.status==='error'?'bad':''):''}
      ${blocked?info(scan.running?t('请退出游戏后再更改文件。','Close the game to modify files.'):t('请先退出 DMM。','Close DMM before making changes.')):''}
      <dl>${field(t('当前版本','Version'),m.version)}
          ${field(m.released?t('发布日期','Released'):t('文件修改日','File modified'),date(m.date))}
          ${field(t('更新来源','Source'),m.nexusId?'Nexus Mods #'+m.nexusId:m.kind==='loader'?'GitHub · ThirteenAG':m.kind==='guard'?'Pywel':m.kind==='runtime'?'DMM':t('未关联','Unlinked'))}
          ${m.registeredName?field(t('DMM 登记名','DMM title'),m.registeredName):''}
          ${m.registeredAuthor?field(t('登记作者','Author'),m.registeredAuthor):''}
          ${field(t('文件路径','File'),m.path)}
          ${m.dmmSource?field(t('模组目录','Library'),m.dmmSource):''}
          ${m.errorLog?field(t('日志','Log'),m.errorLog):''}</dl>
      <div class="mm-actions">
        ${matchable(m)?button('match',t('按登记名匹配','Match DMM title'),'search'):''}
        ${linkable?button('bind',m.nexusId?t('更改关联','Edit source'):t('关联 Nexus','Link Nexus'),'network'):''}
        ${linkable||m.kind==='manager'?button('replace',t('本地替换','Replace file'),'folder-open','',blocked||m.conflict):''}
        ${m.nexusId?button('website',t('在网页查看','Open website'),'arrow-up-right','ghost'):''}
      </div>
      ${m.nexusId&&!adultLocked(m)?'<div class="mm-linked"></div>':''}
      ${m.kind==='runtime'?info(t('DMM Runtime 由 DMM 管理。请在更新 DMM 后重新部署运行时。','DMM manages its runtime. Re-deploy it in DMM after updating.')):''}
      ${m.kind==='guard'?info(t('特典保护随编辑器提供，可在「特典保护」中维护。','The reward guard is bundled with Pywel and managed under Reward Guard.')):''}`
    panel.scrollTop=0
    if(m.nexusId&&(adultLocked(m)||explicit||term||requestedPages.has(m.key))){
      requestedPages.add(m.key)
      const summary=adultMod(m)?m:results?.mods.find(x=>x.id===m.nexusId)||m
      nexusPanel($('.mm-linked',panel),m.nexusId,{summary,delay,interactive:explicit,onVerified})
    }
  }

  function orderOptions(){
    const downloads=['downloads',t('下载量','Downloads')]
    const sorts=query.trim()?[['overall',t('综合','Overall')],['relevance',t('相关性','Relevance')],downloads]:
      [['updated',t('更新日期','Updated')],downloads,['endorsements',t('点赞量','Endorsements')]]
    if(!sorts.some(([id])=>id===sort))sort=sorts[0][0]
    return sorts.map(([id,title])=>option(id,title,sort)).join('')
  }
  function onVerified(m){
    if(chosen?.mod.id===m.id&&(chosen.refreshDetails||adultLocked(chosen.mod)&&!adultLocked(m))){
      chosen.mod=m
      chosen.refreshDetails=false
    }
    if(!adultMod(m))return
    for(const item of scan.items){
      if(item.nexusId!==m.id||adultMod(item)&&adultLocked(item)===adultLocked(m))continue
      item.adult=true
      item.locked=adultLocked(m)
      item.name=item.locked?localName(item):m.name
      if(section!=='library')continue
      const row=[...root.querySelectorAll('.mm-row')].find(el=>el.dataset.key===item.key)
      if(row)$('.mm-local-title',row).innerHTML=rowTitle(item)
      if(item.key===selected)$('.mm-title',root).innerHTML=detailTitle(item)
    }
    const i=results?.mods.findIndex(r=>r.id===m.id)??-1
    if(i<0||adultMod(results.mods[i])&&adultLocked(m)===adultLocked(results.mods[i]))return
    const row=results.mods[i]=adultLocked(m)?maskedSummary(results.mods[i]):
      {...m,category:m.category||m.details?.category,endorsements:m.endorsements||m.details?.endorsements}
    const card=$(`[data-peek="${m.id}"]`,root)?.closest('.mm-result-row')
    if(card)card.outerHTML=resultRow(row)
  }
  function resultRow(m){
    const restricted=adultLocked(m),active=m.id===peek
    const warning=monthAge(m.updated,scan.gameDate)?`<span class="mm-result-warning">${t('此mod尚未跟进更新，可能损坏或无效','This mod predates the game update and may be broken or ineffective.')}</span>`:''
    const meta=restricted?`<strong>#${m.id}</strong> ${tag(adultLabel(),'warn')}`:
      `<strong>${esc(m.name)}</strong> ${scan.items.some(x=>x.nexusId===m.id)?tag(t('已安装','Installed'),'good'):''}
      <small>${esc(['#'+m.id,m.category,m.author,m.version,m.updated?date(m.updated):''].filter(Boolean).join('  ·  '))}</small>
      ${m.summary?`<span class="mm-summary">${esc(m.summary)}</span>`:''}`
    return `<div class="mm-result-row ${active?'selected':''}"><button data-peek="${m.id}" aria-pressed="${active}" class="mm-result">
      <span>${meta}${warning}</span></button><div>
      ${restricted?'':`<span title="${t('下载量','Downloads')}">${icon('download',14)} ${count(m.downloads)}</span>
      <span title="${t('点赞量','Endorsements')}">${icon('heart',14)} ${count(m.endorsements)}</span>`}
      <button data-remote="${m.id}">${t('选文件','Files')}${icon('chevron-right',14)}</button></div></div>`
  }
  function nexusTab(){
    return `<div class="mm-tools mm-nexus-tools">
      <label class="mm-search mm-remote">${icon('search',17)}<input type="search" id="mm-query" maxlength="200" value="${esc(query)}" placeholder="${t('名称、Nexus 编号或链接','Search name, ID or URL')}"></label>
      <select id="mm-category" aria-label="${t('分类','Category')}">${option('',t('全部分类','All categories'),category)}
        ${categories.map(name=>option(name,name==='Uncategorized'?t('未分类',name):name,category)).join('')}
        ${option('*',t('加载全部分类…','Load all categories…'),category)}</select>
      <select id="mm-sort" aria-label="${t('排列方式','Sort by')}">${orderOptions()}</select>
      <select id="mm-direction" aria-label="${t('排序方向','Sort direction')}">${option('desc',t('降序','Descending'),direction)}${option('asc',t('升序','Ascending'),direction)}</select>
      ${button('search',t('搜索','Search'),'search','primary')}
      ${button('import',t('本地安装','Install file'),'folder-open','',scan.running)}
    </div>
    <div class="mm-grid mm-browse">
      <div class="mm-master"><div class="mm-results" ${chosen?'hidden':''}>
        ${results?results.mods.map(resultRow).join('')||empty('search',t('未找到相关 MOD','No results'),t('尝试作者使用的英文名称或项目编号。','Try the original title or the Nexus mod ID.')):
        empty('search',t('搜索红色沙漠 MOD','Search Crimson Desert mods'),t('按回车开始搜索，也可以输入项目编号或完整链接。','Press Enter to search or paste a mod ID or URL.'))}
      </div>${results&&!chosen?`<div class="mm-pagination">
        <span>${results.partial?t('部分结果','Partial'):t('共','Total')} ${count(results.total??results.mods.length)}</span>
        ${results.partial?button('expand',t('继续加载','Load more'),'','ghost'):''}<span class="mm-fill"></span>
        ${button('prev',t('上一页','Previous'),'chevron-left','ghost',results.page<=1)}<b>${results.page}</b>${button('next',t('下一页','Next'),'chevron-right','ghost',!results.next)}
        </div>`:''}
      ${chosen?`<div class="mm-downloads">${button('results',results?t('返回搜索结果','Back to results'):t('返回已安装','Back to installed'),'chevron-left','ghost')}${filePanel()}</div>`:''}
      </div>
      <aside class="mm-detail">${chosen||results?.mods.length?'':filePanel()}</aside>
    </div>`
  }
  function filePanel(){
    const intro=!scan.account?info(t('无需登录即可搜索。要选择或下载文件，请在内置窗口登录 Nexus，并使用个人 API 密钥连接。','Search without signing in. To choose or download files, use the built-in Nexus sign-in window and your Personal API Key.'))+button('account',t('连接 Nexus','Connect Nexus'),'key-round'):''
    if(!chosen)return intro+empty('files',t('选择一个搜索结果','Select a search result'),t('安装前将显示目标文件列表。','Review destination files before installing.'))
    const {mod:m,groups,versions,selected:group}=chosen
    const local=scan.items.find(x=>x.key===(chosen.targetKey||targetKey))
    return `<div class="mm-file-heading">${icon('files',18)} ${t('选择安装文件','Choose files')} · #${m.id} ${local?tag(t('已安装','Installed'),'good'):''}</div>${intro}
      ${scan.account&&(chosen.publicOnly||chosen.fileError)?button('retry-files',t('重新加载文件列表','Retry loading files'),'rotate-cw'):''}
      ${scan.account&&!chosen.publicOnly?`${local?info(`${t('替换目标','Replace')} · ${localName(local)} ${local.version}`):''}
        ${chosen.fileError?info(chosen.fileError,'warn'):''}
        ${groups.length?`<label class="mm-choose">${t('文件分组','File group')}<select id="mm-group">${groups.map(g=>option(g.id,g.name,group)).join('')}</select></label>`:''}
        ${versions.map(f=>`<div class="mm-file"><b>${esc(f.name)}</b>
          <small>${esc([f.version,f.category,size(f.size),date(f.uploaded)].filter(Boolean).join(' · '))}</small>
          ${monthAge(f.uploaded,scan.gameDate)?tag(t('可能损坏','May be broken'),'warn'):''}
          ${f.canDownload?`<div class="mm-actions">${button('download-'+f.fileId,t('下载并预览','Download & review'),'download','primary',scan.running)}
          ${button('nxm-'+f.fileId,'NXM','key-round','',scan.running)}</div>`:info(t('该文件不支持管理器下载，或安全扫描尚未通过。','This file disallows manager downloads or has not cleared the security scan.'),'warn')}</div>`).join('')||
          (chosen.fileError?'':info(t('此分组没有可安装的文件。可在网站查看其他版本。','No installable files in this group. Check other versions on Nexus.')))}
        ${!scan.account.premium?info(t('如账号无法直接下载，可粘贴网页签发的 NXM 链接，或在网站手动下载后导入。','If direct download is unavailable, use a signed NXM link or import the file from the website.')):''}`:''}
      <div class="mm-actions">${button('external',t('网站下载','Download on Nexus'),'arrow-up-right')}</div>`
  }
  async function search(page=1,{refresh=false,expand=false,keep=false,paint=true}={}){
    orderOptions()
    const criteria={query:query.trim(),sort,direction,category}
    const signature=JSON.stringify(criteria)
    if(signature!==lastSearch)page=1
    let result
    try{
      result=await request('modsSearch',{...criteria,page,refresh,...(expand?{expand:true}:{})},
        expand?t('正在加载更多项目…','Loading more projects…'):t('正在搜索 Nexus Mods…','Searching Nexus Mods…'))
    }catch(error){
      // Cancelled multi-page filters must not relabel the last successful list.
      if(lastSearch&&results&&section==='nexus'){
        const previous=JSON.parse(lastSearch)
        if(criteria.query===previous.query){
          ;({sort,direction,category}=previous)
          for(const [key,value] of Object.entries({sort,direction,category})){
            const select=$('#mm-'+key,root)
            if(select)select.value=value
          }
        }
      }
      throw error
    }
    if(!result)return
    lastSearch=signature
    results=result
    if(chosen&&adultLocked(results.mods.find(m=>m.id===chosen.mod.id)))lockTarget()
    categories=[...new Set([...(result.categories||[]),category].filter(c=>c&&c!=='*'))]
    if(!keep||!results.mods.some(m=>m.id===peek))peek=results.mods[0]?.id||0
    if(!keep){
      resultScroll=0
      chosen=null
      targetKey=''
    }
    if(paint)draw()
  }
  async function files(modId,group='',key=''){
    const next=await request('modsFiles',{modId,group,key},t('正在核对文件版本…','Checking file versions…'))
    if(!next||adultLocked(next.mod))return false
    if(!chosen)resultScroll=$('.mm-results',root)?.scrollTop||0
    chosen={...next,publicOnly:!scan.account}
    onVerified(chosen.mod)
    resetNexusPreview(chosen.mod.id)
    if(results?.mods.some(m=>m.id===modId))peek=modId
    targetKey=key
    section='nexus'
    draw()
    return true
  }
  function logs(){
    const failed=scan.items.filter(m=>m.error)
    return `<div class="mm-grid mm-log">
      <div class="mm-loglist">
      <h3>${t('有加载错误的 MOD','Mods with loader errors')} <span>${failed.length}</span></h3>
      ${failed.map(m=>`<article><div>${icon('triangle-alert',18)}<b>${esc(localName(m))}</b> ${adultTag(m)} ${status(m)}
        <span class="mm-fill"></span><button data-key="${esc(m.key)}">${t('查看详情','Details')}</button>
        <button data-switch="${esc(m.key)}" ${!m.canToggle||blockedFor(m)?'disabled':''}>${m.disabled?t('启用','Enable'):t('禁用','Disable')}</button></div>
        <p>${esc(m.error)}</p><small>${esc(m.errorLog)}</small></article>`).join('')||
        info(scan.logs.length?t('在可读取的日志中未找到能归属到具体 MOD 的加载错误。','No loader failures could be attributed to an installed mod in the logs.'):t('未找到可读日志。请先运行游戏并确认加载器记录了日志。','No readable logs. Run the game and confirm logging is enabled.'))}
      ${scan.otherErrors.length?`<h3>${t('未能归属的错误','Unassigned errors')}</h3>${scan.otherErrors.map(x=>`<p>${esc(x)}</p>`).join('')}`:''}
      </div><aside class="mm-detail">
        <h3>${t('日志来源','Log sources')} <span>${scan.logs.length}</span></h3>
        ${scan.logs.map(x=>`<div class="mm-logpath">${icon('file-text',16)} <span>${esc(x)}</span></div>`).join('')}
        ${info(t('只分析 DMM 和 ASI 加载器的近期记录。历史错误可能已解决，缺少错误记录也不能保证兼容。','Only recent DMM and ASI loader records are analyzed. Old errors may be resolved. Missing errors do not prove compatibility.'))}
        ${info(t('若找不到 ASI 日志，可检查 Ultimate ASI Loader 是否支持并开启了 [GlobalSets] 下的 DebugLog=1。','If the ASI log is missing, check that Ultimate ASI Loader supports and enables DebugLog=1 under [GlobalSets].'))}
        ${info(t('禁用会在扩展名后追加 .disabled。托管的 ASI 文件若有内容相同的 DMM 副本，也会同步改名。','Disabling appends .disabled after the extension. An identical DMM copy of the plugin is renamed too.'))}
        ${button('refresh',t('重新分析','Recheck logs'),'rotate-cw')}
      </aside>
    </div>`
  }

  function draw(explicit=false){
    root.className='mm'
    root.innerHTML=top()+(section==='library'?library():section==='nexus'?nexusTab():logs())
    if(section==='library'){
      rows(false,explicit)
      $('#mm-local',root).oninput=e=>{term=e.target.value;rows(true)}
      $('#mm-filter',root).onchange=e=>{filter=e.target.value;rows(true)}
    }else if(section==='nexus'){
      const preview=chosen?.mod||results?.mods.find(m=>m.id===peek)||results?.mods[0]
      $('.mm-results',root).scrollTop=resultScroll
      if(preview)nexusPanel($('.mm-detail',root),preview.id,{loaded:chosen?.refreshDetails?null:chosen?.mod,summary:results?.mods.find(m=>m.id===preview.id),onVerified})
      $('#mm-query',root).oninput=e=>{
        const changed=!!query.trim()!==!!e.target.value.trim()
        query=e.target.value
        if(changed)$('#mm-sort',root).innerHTML=orderOptions()
      }
      $('#mm-query',root).onkeydown=e=>{if(!e.isComposing&&e.key==='Enter')run(()=>search())}
      $('#mm-sort',root).onchange=e=>{sort=e.target.value;run(()=>search())}
      $('#mm-direction',root).onchange=e=>{direction=e.target.value;run(()=>search())}
      $('#mm-category',root).onchange=e=>{
        const expand=e.target.value==='*'
        category=expand?'':e.target.value
        e.target.value=category
        run(()=>search(1,{expand}))
      }
      const group=$('#mm-group',root)
      if(group)group.onchange=e=>run(async()=>{
        try{await files(chosen.mod.id,e.target.value,targetKey)}
        finally{if(group.isConnected)group.value=chosen.selected||''}
      })
    }
  }
  async function run(action){
    if(locked)return
    locked=true
    try{await action()}
    catch(e){await dialog(t('MOD 管理器','Mod manager'),`<p>${esc(e.message)}</p>`,undefined,'triangle-alert')}
    finally{locked=false}
  }

  function lockTarget(){
    chosen={mod:{id:chosen.mod.id,adult:true,locked:true},groups:[],versions:[],publicOnly:true}
  }
  function clearPreviews(changingAccount=false){
    resetNexusPreview()
    requestedPages.clear()
    if(adultMod(chosen?.mod))lockTarget()
    // Translation text and authorized media are session-bound, including
    // descriptions without any images. Only retain the public file selection.
    else if(changingAccount&&chosen)chosen={mod:{id:chosen.mod.id},selected:chosen.selected,groups:[],versions:[],publicOnly:true,refreshDetails:true}
    if(results)results.mods=results.mods.map(m=>adultMod(m)?maskedSummary(m):m)
  }
  const forgetLabel=()=>t('删除已保存的密钥','Delete saved key')
  async function rememberKey(remember){
    const reply=await api('modsRemember',{remember})
    if(!reply||!root.isConnected)return
    readStatus(reply)
    if(keyNotice||keyUnreadable||keySaved!==remember)return
    toast(remember?t('已记住 Nexus 密钥','Nexus key saved'):t('已删除本机保存的 Nexus 密钥','Saved Nexus key deleted from this device'))
  }
  async function account(){
    const user=scan.account
    if(!user)return connect()
    const saved=keySaved&&!keyUnreadable?
      t('已在本机记住密钥。断开连接只结束本次会话，下次打开 MOD 管理器时会自动连接。删除已保存的密钥不会退出当前会话。','Your key is saved on this device. Disconnect only ends this session. The mod manager will reconnect automatically the next time you open it. Deleting the saved key keeps you signed in.') :
      t('个人 API 密钥仅在本次会话中使用。记住密钥后，下次打开 MOD 管理器时会自动连接。','Your Personal API Key is in use for this session only. Save it to reconnect automatically the next time you open the mod manager.')
    const choice=await dialog('Nexus Mods',`<div class="mm-account"><p>${esc(user.name)} · ${user.premium?'Premium':t('普通账号','Standard')}</p>
      <p>${saved}</p>
      ${keyNotice?info(keyNotice,'warn','triangle-alert'):''}
      <button data-close="${keySaved?'forget':'remember'}">${icon(keySaved?'trash-2':'key-round',16)}${keySaved?forgetLabel():t('记住密钥','Remember key')}</button>
      <p class="hint">${t('直接下载取决于账号和文件授权。普通账号可使用网站签发的 NXM 链接，或下载后选择本地安装。','Direct downloads depend on account and file permissions. Standard accounts can use signed NXM links or import a manual download.')}</p></div>`,
      [['',t('关闭','Close')],['keys',t('管理密钥','Manage API key')],['logout',t('断开连接','Disconnect')]],'user-round')
    if(choice==='keys')await openSite(0)
    if(choice==='remember'||choice==='forget')return rememberKey(choice==='remember')
    if(choice==='logout'){
      resetNexusPreview()
      const reply=await api('modsDisconnect')
      if(!reply)return
      clearPreviews(true)
      updateState(reply)
      if(keySaved&&!keyUnreadable)toast(t('已断开本次连接。下次打开 MOD 管理器时会自动连接。','Disconnected for this session. The mod manager will reconnect automatically the next time you open it.'))
    }
  }
  async function setup(){
    const fresh=await request('modsScan',{},t('读取管理设置…','Reading mod settings…'),false)
    const previousNotice=keyNotice
    readStatus(fresh)
    if(!keyNotice&&!scan.account&&(keySaved||keyUnreadable))showKeyNotice(previousNotice)
    const loader=scan.items.find(m=>m.kind==='loader')
    const answer=await dialog(t('管理设置','Mod settings'),`<div class="mm-setup">
      <dl>${field(t('游戏目录','Game folder'),scan.game)}
      ${field(t('游戏更新','Game updated'),date(scan.gameDate)+' · '+(scan.steam?'Steam':t('文件时间估算','Estimated from game files')))}
      ${field('DMM',scan.dmm?.folder)}${field(t('模组库','Mod library'),scan.dmm?.mods)}
      ${field('ASI Loader',loader?loader.path:t('未检测到','Not detected'))}</dl>
      ${info(t('日期仅用于预警。优先使用已安装版本的发布日期，缺失时按本地文件时间估算。','Dates provide warnings only. Installed release dates take precedence over local file timestamps.'))}
      ${keyNotice?info(keyNotice,'warn','triangle-alert'):''}
      ${keyUnreadable||keySaved&&!scan.account?`<p>${keyUnreadable?t('无法读取本机保存的 Nexus 密钥，已暂停自动连接。','The saved Nexus key could not be read. Automatic sign-in is paused.'):
        t('本机保存了 Nexus 密钥。下次打开 MOD 管理器时会自动连接。','A Nexus key is saved on this device. The mod manager will reconnect automatically the next time you open it.')}</p>
        <div class="mm-actions">${keyUnreadable?'':`<button data-close="retry-nexus">${icon('key-round',16)}${t('重新连接 Nexus','Reconnect Nexus')}</button>`}
        <button data-close="forget">${icon('trash-2',16)}${forgetLabel()}</button></div>`:''}
      <div class="mm-actions"><button data-close="manual">${t('指定 DMM.exe','Choose DMM.exe')}</button><button data-close="auto">${t('自动查找 DMM','Detect DMM')}</button>
        ${!loader?`<button data-close="loader" ${scan.running?'disabled':''}>${t('安装 ASI 加载器','Install ASI Loader')}</button>`:''}</div>
      <div class="mm-actions"><button data-close="restore" ${!backup||scan.running?'disabled':''}>${icon('history',16)}${t('还原上次部署','Restore last deployment')}</button></div>
      <div class="mm-proxy">
        <button data-close="web-proxy">${icon('network',16)}${t('网页代理','Web proxy')}</button>
        <p>${t('仅用于内置 Nexus 登录和 Google 翻译。默认跟随系统，未设置代理时直连。不会更改系统设置，也不影响 MOD 下载。','Only for the built-in Nexus sign-in and Google Translate windows. Follows system settings by default and connects directly without a proxy. System settings and mod downloads are unaffected.')}</p>
      </div>
      ${rememberAdult?`<div class="mm-actions"><button data-close="reset-adult">${icon('shield-check',16)}${t('恢复成人内容提示','Restore adult content prompts')}</button></div>`:''}
      </div>`,[['',t('关闭','Close')]],'settings-2')
    if(answer==='forget')return rememberKey(false)
    if(answer==='retry-nexus')return connect(true)
    if(answer==='web-proxy'){
      if(await api('modsBrowserProxy')===true)toast(t('网页代理已更新','Web proxy updated'))
      return
    }
    if(answer==='manual'||answer==='auto')updateState(await request(answer==='auto'?'modsDmmAuto':'modsDmm',{},t('正在查找 DMM…','Locating DMM…'),false))
    if(answer==='loader')await installLoader()
    if(answer==='restore')await preview(await request('modsRestore',{},t('正在检查备份…','Verifying backup…'),false),true)
    if(answer==='reset-adult'){
      const reply=await api('modsResetAdult')
      if(!reply)return
      clearPreviews()
      updateState(reply)
      if(results||section==='nexus')await search(results?.page||1,{refresh:true,keep:true})
      toast(t('已恢复成人内容提示','Adult content prompts restored'))
    }
  }
  async function bind(m){
    const answer=await dialog(t('关联 Nexus 项目','Link Nexus mod'),`<p>${esc(localName(m))}</p>
      <input id="mm-source" class="field" value="${m.nexusId||''}" placeholder="${t('Nexus 编号或项目链接','Nexus mod ID or URL')}">
      <p class="hint">${t('仅关联同一 MOD，更新时将核对主文件。清空后保存可取消关联。','Link the same mod only. Updates will check its main file. Clear and save to unlink.')}</p>`,
      [['',t('取消','Cancel')],['ok',t('保存','Save'),'primary']],'network')
    if(answer==='ok')updateState(await request('modsBind',{key:m.key,source:$('#mm-source').value},t('核对 Nexus 项目…','Verifying Nexus mod…')))
  }
  async function toggle(m){
    const name=m.disabled?t('启用','Enable'):t('禁用','Disable')
    const text=[localName(m),m.path+'  →  '+m.filename+(m.disabled?'':'.disabled'),
      m.dmmSource?remount():'',m.kind==='loader'?t('修改加载器会影响依赖它的所有 ASI 插件。','Changing the loader affects all dependent ASI plugins.'):'',
      m.kind==='runtime'?t('修改 DMM 运行时会影响所有依赖它的 MOD。','Changing the DMM runtime affects all dependent mods.'):'',
      m.disabled&&m.stale?staleHint():''].filter(Boolean).join('\n\n')
    if(!await confirmBox(name+' MOD',text,name))return
    const reply=await request('modsToggle',{key:m.key,disable:!m.disabled,digest:m.digest},t('正在重命名…','Renaming…'),false)
    if(!reply)return
    updateState(reply)
    toast(m.dmmSource?remount():name+' · '+localName(m))
  }
  async function preview(plan,restore=false){
    if(!plan)return
    const action=restore?t('还原','Restore'):t('确认部署','Deploy')
    const verb={add:t('新增','Add'),replace:t('替换','Replace'),remove:t('移除','Remove')}
    const answer=await dialog(restore?t('还原预览','Review restore'):t('部署预览','Review deployment'),`<div class="mm-preview">
      <h3>${esc(plan.names.join(' · '))}</h3>
      <p>${t('文件','Files')} ${plan.count}　${t('已有文件','Existing files')} ${plan.replacing}　${t('变更前自动备份','Backed up before changes')}</p>
      ${plan.native?info(t('含可执行代码。仅在你信任作者和文件来源时继续。','Contains executable code. Continue only if you trust the author and source.'),'warn','shield'):''}
      ${[...new Set(plan.notes)].map(v=>info(v,'warn')).join('')}
      <div class="mm-changes">${plan.files.map(f=>`<div><span>${verb[f.action]}</span>${esc(f.key.replace(/^bin\//,'bin64/').replace(/^lib\//,'DMM mods/').replace(/^manager\//,'DMM/'))}</div>`).join('')}</div>
      ${plan.files.length<plan.count?`<p class="hint">${t('仅列出前','Showing the first')} ${plan.files.length} ${t('个文件','files')}</p>`:''}
      </div>`,[['',t('取消','Cancel')],['yes',action,'primary']],'list-checks')
    if(answer!=='yes'){resetNexusPreview();await api('modsCancel');return}
    let reply
    try{reply=await request('modsCommit',{ticket:plan.ticket},t('正在备份并应用文件…','Backing up and applying files…'),false)}
    catch(e){await api('modsCancel');throw e}
    section='library'
    filter=term=''
    selected=reply.scan.items.find(m=>plan.files.some(f=>f.key===m.key||f.key===m.key+'.disabled'))?.key||''
    updateState(reply)
    $('.mm-row.selected',root)?.scrollIntoView({block:'nearest'})
    toast(plan.library?remount():restore?t('已还原上次部署','Restored the last deployment'):t('部署完成','Deployment complete'))
  }
  async function match(key='',automatic=false){
    const data=await matchNames(key,request,automatic)
    if(!key&&data!==false)reviewed=true
    if(data){
      for(const item of data.scan.items)if(item.nexusId&&!scan.items.find(m=>m.key===item.key)?.nexusId)requestedPages.add(item.key)
      updateState(data)
      toast(t('已保存 Nexus 关联','Nexus links saved'))
    }
    return data!==false
  }
  async function check(download,key=''){
    if(!key&&!reviewed&&scan.items.some(m=>matchable(m)&&!m.skipMatch)&&!await match('',true))return
    const result=await request('modsUpdates',{key,download},download?t('核对并下载更新…','Checking and downloading updates…'):t('检查更新…','Checking for updates…'))
    if(!key)updates.clear()
    result.updates.forEach(u=>updates.set(u.key,u))
    draw()
    if(result.preview){await preview(result.preview);return}
    if(key&&result.updates.length===1){
      const u=result.updates[0]
      toast([outcome(u.status),u.reason].filter(Boolean).join(' · '))
      return
    }
    const available=result.updates.filter(x=>x.status==='available')
    const choice=await dialog(t('更新检查','Update check'),`<div class="mm-preview">
      <p>${t('可更新','Updates available')} ${available.length} / ${scan.items.length}</p>
      ${!scan.account?info(t('连接 Nexus 可检查每个项目的具体文件。ASI 加载器可独立更新。','Connect Nexus to check individual mod files. ASI Loader updates independently.')):''}
      ${result.updates.map(u=>`<div class="mm-check"><b>${esc(localName(scan.items.find(x=>x.key===u.key)))}</b>${tag(outcome(u.status),u.status==='available'?'good':u.status==='error'?'bad':'')}<span>${esc(u.latest)}</span>${u.reason?`<small>${esc(u.reason)}</small>`:''}</div>`).join('')}
      </div>`,[['',t('关闭','Close')],...(!scan.account?[['account',t('连接 Nexus','Connect Nexus')]]:[]),...(!scan.running&&available.length&&!download?[['all',t('一键更新','Update all'),'primary']]:[])],'rotate-cw')
    if(choice==='all')await check(true)
    if(choice==='account')await account()
  }
  async function installLoader(){
    await preview(await request('modsLoader',{},t('下载并验证 ASI 加载器…','Downloading and verifying ASI Loader…')))
  }
  root.onclick=e=>{
    const btn=e.target.closest('button')
    if(!btn||btn.disabled)return
    run(async()=>{
      const {mm:a,key,remote,switch:flip}=btn.dataset
      if(key){
        selected=key
        if(section!=='library'){requestedPages.add(key);section='library';term=filter='';draw(true);$('.mm-row.selected',root)?.scrollIntoView({block:'nearest'})}
        else{
          for(const row of root.querySelectorAll('.mm-row')){
            const active=row.dataset.key===key
            row.classList.toggle('selected',active)
            row.setAttribute('aria-pressed',String(active))
          }
          details(true)
        }
        return
      }
      if(remote)return files(+remote)
      if(btn.dataset.peek){
        peek=Number(btn.dataset.peek)
        root.querySelectorAll('[data-peek]').forEach(row=>{
          const active=Number(row.dataset.peek)===peek
          row.setAttribute('aria-pressed',String(active))
          row.parentNode.classList.toggle('selected',active)
        })
        nexusPanel($('.mm-detail',root),peek,{summary:results.mods.find(x=>x.id===peek),interactive:true,onVerified})
        return
      }
      if(flip)return toggle(scan.items.find(m=>m.key===flip))
      if(a?.startsWith('page-')){
        if(a==='page-nexus'&&scan.account&&chosen?.publicOnly&&!adultLocked(chosen.mod))return reloadFiles()
        section=a.slice(5);draw()
        if(section==='nexus')$('#mm-query',root).focus()
        return
      }
      const current=mod()
      switch(a){
        case 'account':return account()
        case 'retry-files':return reloadFiles()
        case 'setup':return setup()
        case 'loader':return installLoader()
        case 'refresh':
          if(section==='nexus')return search(1,{refresh:true})
          reviewed=false;updateState(await request('modsScan',{},t('重新扫描…','Scanning…'),false));return
        case 'match-all':return match()
        case 'match':return match(current.key)
        case 'results':chosen=null;targetKey='';if(!results)section='library';draw();return
        case 'toggle':return toggle(current)
        case 'bind':return bind(current)
        case 'website':return openSite(current.nexusId)
        case 'external':return openSite(chosen.mod.id)
        case 'check':return check(false)
        case 'all':return check(true)
        case 'update':return check(true,current.key)
        case 'import':case 'replace':return preview(await request('modsImport',{key:a==='replace'?current.key:''},t('解析安装包…','Reading package…')))
        case 'search':return search()
        case 'expand':return search(results.page,{expand:true,keep:true})
        case 'prev':return search(results.page-1)
        case 'next':return search(results.page+1)
        case 'versions':return files(current.nexusId,'',current.key)
      }
      if(/^(nxm|download)-\d+$/.test(a)){
        const [type,id]=a.split('-')
        await preview(await request('modsDownload',{modId:chosen.mod.id,group:chosen.selected,fileId:+id,key:chosen.targetKey||targetKey,useNxm:type==='nxm'},t('正在下载并检查文件…','Downloading and checking files…')))
      }
    })
  }
  draw()
  // This is the only automatic login attempt per visit. A refresh, a failed
  // check or an explicit disconnect must not put the user into a retry loop.
  if(!scan.account&&keySaved&&!keyUnreadable)run(()=>connect(true))
  else if(scan.account)setTimeout(()=>{if(root.isConnected&&section==='nexus'&&!results&&!chosen)run(()=>search())},0)
}
