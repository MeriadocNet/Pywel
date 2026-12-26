import { $, api, dialog, esc, icon } from './app.js'
import { t } from './i18n.js'

const size=bytes=>bytes>=1048576?(bytes/1048576).toFixed(2)+' MiB':bytes>=1024?(bytes/1024).toFixed(1)+' KiB':Number(bytes)+' B'
const downloads=files=>files.reduce((n,f)=>n+(f.source==='download'?f.bytes:0),0)
const destination=bin=>`<div class="dlss-target">${t('游戏目录','Game folder')}<code>${esc(bin)}</code></div>`
const guidance=()=>t('仅限离线游玩，尚未实机验证。安装后请在游戏内开启原生 DLSS，按 Home 打开 ReShade，检查 RenoDX 是否已加载。编辑器无法验证游戏中的加载状态。',
  'Use only for offline play. This mod has not been tested in game. After installation, enable native DLSS in the game, then press Home to open ReShade and check RenoDX. The editor cannot verify that it loaded.')
const sources=()=>t('ReShade 使用官方安装包。RenoDX 是社区插件，它和 NVIDIA DLSS NR 的下载均来自 RankFTW/rhi-repo 社区镜像。',
  'ReShade uses its official package. Downloads for the RenoDX community add-on and NVIDIA DLSS NR come from the RankFTW/rhi-repo community mirror.')

function component(file){
  const {name,version,length,source,localFile,url,digest,bytes,owned}=file
  const label=source==='present'?(owned?t('编辑器已安装','Managed by editor'):t('已存在 · 保留','Existing · keep')):
    source==='download'?t('需下载','Download')+' · '+size(bytes):
    source==='local'?t('本地文件','Local file'):t('文件冲突','File conflict')
  const from=source==='local'?localFile:source==='download'?url:t('游戏目录','Game folder')
  return `<li class="dlss-file" data-source="${esc(source)}">
    <div><b>${esc(version)}</b><span>${esc(label)}</span></div>
    <code>${esc(name)}</code> · ${esc(size(length))}
    <div class="dlss-source">${t('来源','Source')} · ${esc(from)}</div>
    <details class="dlss-digest"><summary>${t('预期文件 SHA-256','Expected file SHA-256')}</summary><code>${esc(digest)}</code></details>
  </li>`
}

function notices(id,title,list){
  if(!list.length)return ''
  return `<section id="dlss-${id}"><b>${icon('triangle-alert',15)} ${title}</b>
    <ul>${list.map(line=>`<li>${esc(line)}</li>`).join('')}</ul></section>`
}

// Keep the same modal open across inspection, consent and the operation. The
// installer consumes a ticket even if the user cancels a running download.
export async function dlssDialog(adapter){
  const modal=$('#modal')
  if(modal.open)return
  const closed=dialog(t('DLSS 5 · 组件管理','DLSS 5 · Manage components'),'<div id="dlss-body"></div>',[],'sparkles')
  const body=$('#dlss-body',modal), actions=$('.buttons',modal)
  actions.id='dlss-actions'
  const active=()=>modal.open&&$('#dlss-body',modal)===body
  let phase,plan
  const close=['close',t('关闭','Close'),()=>modal.close('')]
  const refresh=['refresh',t('重新检查','Recheck'),()=>inspect(false),'','rotate-cw']

  function render(view,html,buttons,focus){
    if(!active())return
    phase=view
    body.innerHTML=html
    body.scrollTop=0
    actions.innerHTML=buttons.map(([id,label,,style='',glyph])=>
      `<button type="button" id="dlss-${id}" class="${style}">${glyph?icon(glyph,16):''}${esc(label)}</button>`).join('')
    for(const [id,,run] of buttons){
      const button=$('#dlss-'+id,actions)
      button.onclick=event=>{
        if(!active()||phase!==view||button.disabled||event?.detail>1||$('#dlss-'+id,actions)!==button)return
        return run()
      }
      if(id===focus)button.focus()
    }
  }

  function failure(error){
    plan=null
    render('error',`<p role="alert">${esc(error?.message||error)}</p>`,[refresh,close],'close')
  }

  async function inspect(selectFolder){
    render('checking',`<p role="status">${t('正在检查组件和游戏目录…','Checking components and the game folder…')}</p>`,[])
    try{
      const result=await api('checkDlss',{adapter,selectFolder})
      // Cancelling the native picker leaves the current ticket valid.
      if(result!==null)plan=result
      if(!plan)throw Error(t('无法读取组件信息。','Could not read component details.'))
      review()
    }catch(error){failure(error)}
  }

  function review(){
    const {bin,files,ready,installed,removable,running,conflicts,warnings}=plan
    const blocks=running?[t('请完全退出游戏，再重新检查。','Close the game completely, then recheck.'),...conflicts]:conflicts
    const buttons=[['folder',t('选择组件文件夹','Choose component folder'),()=>inspect(true),'','folder-open'],refresh,close]
    if(removable&&!running)buttons.push(['remove',t('卸载','Uninstall'),()=>confirm(true),'','trash-2'])
    if(!installed)buttons.push(['install',t('安装 DLSS 5','Install DLSS 5'),()=>confirm(false),'primary'])
    render('review',`<div class="dlss-overview"><strong>${installed?t('组件已齐全','All components present'):
      ready?t('可以安装','Ready to install'):t('暂时无法安装','Installation blocked')}</strong>
      <span>${t('下载量','Download')} · ${esc(size(downloads(files)))}</span></div>
      ${destination(bin)}
      ${notices('conflicts',t('阻止安装','Installation blocked'),blocks)}
      ${notices('warnings',t('请检查兼容性','Check compatibility'),warnings)}
      <p>${sources()}</p>
      <ul class="dlss-files">${files.map(component).join('')}</ul>
      <p>${guidance()}</p>
      <p class="dlss-hint">${t('可选择已解压的组件文件夹。已匹配的现有文件会保留，缺少的文件仅在确认安装后下载。','You can select a folder of extracted components. Matching files stay in place. Missing files download only after you confirm installation.')}</p>`,buttons,'close')
    if(!installed)$('#dlss-install',actions).disabled=!ready||blocks.length>0
  }

  function confirm(remove){
    const {bin,files,warnings}=plan
    const affected=files.filter(f=>remove?f.owned:f.source!=='present')
    const title=remove?t('确认卸载？','Uninstall managed components?'):t('确认安装 DLSS 5？','Install DLSS 5?')
    const message=remove?t('只移除下列由编辑器安装且校验一致的文件。原有文件会保留。','Only the editor’s files listed below that still match their checksums will be removed. Pre-existing files stay in place.'):
      t('将下列组件写入游戏目录。保留已存在的文件。','The following components will be added to the game folder. Existing files stay in place.')
    const action=remove?['confirm-remove',t('确认卸载','Confirm uninstall'),()=>finish(true),'bulk-danger']:
      ['confirm-install',t('确认安装','Confirm install'),()=>finish(false),'primary']
    render('confirm',`<h3>${title}</h3><p>${message}</p>${destination(bin)}
      <ul class="dlss-changes">${affected.map(f=>`<li><code>${esc(f.name)}</code></li>`).join('')}</ul>
      ${remove?'':`<strong>${t('下载量','Download')} · ${esc(size(downloads(files)))}</strong>
      <p>${sources()}</p>${notices('warnings',t('请检查兼容性','Check compatibility'),warnings)}<p>${guidance()}</p>`}`,
      [action,['back',t('返回','Back'),review]],'back')
  }

  async function finish(remove){
    const {ticket}=plan
    plan=null
    const webview=window.chrome.webview
    const cancel=()=>{
      $('#dlss-cancel',actions).disabled=true
      $('#dlss-status',body).textContent=t('正在取消…','Cancelling…')
      webview.postMessage('cancelDlss')
    }
    render('working',`<p id="dlss-status" role="status">${remove?t('正在卸载…','Uninstalling…'):t('正在准备组件…','Preparing components…')}</p>
      <progress id="dlss-progress" max="100" aria-labelledby="dlss-status"></progress>`,
      remove?[]:[['cancel',t('取消安装','Cancel installation'),cancel]])
    function progress(event){
      const item=event.data?.dlssProgress
      if(!item||!active()||phase!=='working'||$('#dlss-cancel',actions).disabled)return
      const percent=Math.min(100,Math.max(0,Number(item.percent)||0))
      $('#dlss-status',body).textContent=`${item.file} · ${percent}%`
      $('#dlss-progress',body).value=percent
    }
    if(!remove)webview.addEventListener('message',progress)
    try{
      if(remove)await api('removeDlss',{ticket})
      else await api('installDlss',{ticket})
      render('done',`<h3>${icon('check')} ${remove?t('已卸载编辑器管理的组件','Managed components uninstalled'):t('组件文件已安装','Component files installed')}</h3>
        ${remove?'':`<p>${guidance()}</p>`}`,[refresh,close],'close')
    }catch(error){failure(error)}
    finally{if(!remove)webview.removeEventListener('message',progress)}
  }

  function escape(event){
    if(!active()||(event.type==='keydown'&&event.key!=='Escape'))return
    if(phase==='checking'||phase==='working'||phase==='confirm')event.preventDefault()
    if(phase==='confirm')review()
  }
  // Repeated Escape presses can make the native cancel event non-cancelable.
  document.addEventListener('keydown',escape,true)
  modal.addEventListener('cancel',escape)
  try{
    await inspect(false)
    await closed
  }finally{
    modal.removeEventListener('cancel',escape)
    document.removeEventListener('keydown',escape,true)
  }
}
