import { $, api, esc, icon } from './app.js'
import { t } from './i18n.js'
import { hardwarePanel } from './hardware-panel.js'
import { graphicsControls } from './graphics-controls.js'
import { dlssDialog } from './dlss-dialog.js'

// Preferences are scoped to this editor process. No network call before opt-in.
const options={adapter:-1,width:0,height:0,target:0,goal:'balanced',online:false}
export async function performancePage(root){
  root.innerHTML=`<section class="perf-stage">
    <div class="perf-head">
      <div><h2>${icon('settings-2',23)}${t('游戏优化','Game optimization')}</h2>
      <p>${t('根据这台电脑生成建议，确认后才会备份并写入游戏画质设置。','Preview a profile for this PC. Only a confirmed change backs up and writes the game’s graphics settings.')}</p></div>
      <button id="perf-refresh">${icon('rotate-cw',16)}${t('重新检测','Detect again')}</button>
    </div>
    <div class="perf-layout">
      <aside>
        <div id="perf-hardware"></div>
        <div class="perf-mod">
          <header>${icon('sparkles')}<b>DLSS 5</b><span>${t('可选模组','Optional mod')}</span></header>
          <p>${t('第三方神经渲染方案，限 RTX 50 系列。独立检查、安装或卸载。一键优化不会安装插件。','Third-party neural rendering for RTX 50 GPUs. Installation is separate. Optimization installs no plug-ins.')}</p>
          <button id="perf-dlss" disabled>${icon('download',16)}${t('安装或管理 DLSS 5','Install or manage DLSS 5')}</button>
        </div>
      </aside>
      <div id="perf-controls"></div>
    </div>
    <div class="perf-veil" role="status" hidden>${icon('loader-circle',26)}<span></span></div>
  </section>`
  const stage=$('.perf-stage',root), veil=$('.perf-veil',root)
  let loading=false, selection=-1
  function busy(on) {
    loading=on
    veil.hidden=!on
    stage.setAttribute('aria-busy',String(on))
    $('.perf-layout',root).inert=on
    $('#perf-refresh',root).disabled=on
    if(on)$('span',veil).textContent=options.online?t('正在匹配参考成绩与显卡功能…','Matching public scores and GPU capabilities…'):t('正在检测硬件与游戏配置…','Checking hardware and game settings…')
  }
  async function refresh(){
    if(loading||!root.isConnected)return
    busy(true)
    try{
      const data=await api('performance',options)
      if(!root.isConnected)return
      selection=data.selected
      hardwarePanel($('#perf-hardware',root),data,options,refresh)
      graphicsControls($('#perf-controls',root),data,options,refresh)
      $('#perf-dlss',root).disabled=false
    }catch(error){
      $('#perf-controls',root).innerHTML=`<section class="perf-unavailable">${icon('triangle-alert',26)}<p>${esc(error.message)}</p>
        <button id="perf-reset">${t('重新检测，使用默认选项','Retry with default options')}</button></section>`
      $('#perf-hardware',root).replaceChildren()
      $('#perf-dlss',root).disabled=true
      $('#perf-reset',root).onclick=()=>{
        Object.assign(options,{adapter:-1,online:false,width:0,height:0,target:0,goal:'balanced'})
        return refresh()
      }
    }finally{busy(false)}
  }
  $('#perf-refresh',root).onclick=()=>{options.adapter=-1;return refresh()}
  $('#perf-dlss',root).onclick=async()=>{
    if(loading)return
    busy(true)
    $('span',veil).textContent=t('正在检查 DLSS 5 组件…','Checking DLSS 5 components…')
    try{await dlssDialog(selection)}finally{busy(false)}
  }
  await refresh()
}
