import { $, esc, icon } from './app.js'
import { t } from './i18n.js'

const unknown=()=>t('未知','Unknown')
const capacity=mib=>mib>=1024?`${+(mib/1024).toFixed(1)} GiB`:`${mib} MiB`

function benchmarks(score,reference,requested){
  const local=score?.source==='local'?score:null
  const online=reference??(score?.source==='online'?score:null)
  function result(item,label){
    return `<div class="hp-score">
      <span>${esc(label)}${item.date?' · '+esc(item.date):''}</span>
      <span>${esc(item.test)} <b>${esc(item.value)}</b></span>
    </div>`
  }
  if(!local&&!online)return `<p>${requested?
    t('未找到本地或同型号成绩，仅估算性能。','No local or matching public score. Estimate only.'):
    t('无本地成绩，仅估算性能。','No local score. Estimate only.')}</p>`
  return (local?result(local,t('本地报告','Local report')):'')+
    (online?result(online,t('同型号参考','Same model')):requested?`<p>${t('未获取同型号参考分。','No matching public score.')}</p>`:'')
}

function vram(card,{vramEstimate:estimate,vramBudget:budget}){
  if(!(card.memoryMiB>0))return `<div class="hp-vram"><div class="hp-line"><span>${t('专用显存','Dedicated VRAM')}</span><b>${unknown()}</b></div>
    <p>${t('无法核对显存预算，暂按保守画质预览。','VRAM budget unknown. Previewing conservative quality settings.')}</p></div>`
  const over=estimate>budget
  return `<div class="hp-vram${over?' hp-over':''}">
    <div class="hp-line"><span>${t('专用显存','Dedicated VRAM')}</span><b>${esc(capacity(card.memoryMiB))}</b></div>
    <div class="hp-track" aria-hidden="true"><div style="width:${budget>0?Math.min(100,100*estimate/budget):0}%"></div></div>
    <div class="hp-line"><span>${t('预计','Est.')} ${esc(estimate)} MiB</span>
      <span>${t('预算','Budget')} ${esc(budget)} MiB</span></div>
    ${over?`<p>${budget>0?t('预计超出显存预算','Over VRAM budget'):t('无可用专用显存预算','No dedicated VRAM budget')}</p>`:''}
  </div>`
}

function dlss(hw,card,scores,a){
  const gen=card.rtx
  const known=[20,30,40,50].includes(gen)
  const hags=hw.scheduling===2?t('已开启','On'):hw.scheduling===1?t('已关闭','Off'):unknown()
  const driver=card.driver>0?(card.driver/100).toFixed(2):unknown()
  const status=`<div class="hp-line">
    ${card.vendor===0x10de?`<span>${t('NVIDIA 驱动','NVIDIA driver')} <b>${esc(driver)}</b></span>`:''}
    <span><abbr title="${t('硬件加速 GPU 计划','Hardware-accelerated GPU scheduling')}">HAGS</abbr> <b>${esc(hags)}</b></span>
  </div>`
  const heading=`<h3>${icon('zap',17)}DLSS 4 / 4.5${known?`<small>RTX ${esc(gen)}</small>`:''}</h3>`
  if(!known)return `${heading}${status}<p>${t('未识别到适用的 GeForce RTX 系列，方案跳过 DLSS。','No eligible GeForce RTX series detected. This profile skips DLSS.')}</p>`

  // The game probe checks for file pairs only. The recommendation separately
  // accounts for driver, HAGS, public capability data and the profile's limits.
  const support=scores.support??{}
  const rows=[
    [t('超分辨率','Super Resolution'),20,hw.dlss,support.superResolution,a.dlss],
    [t('光线重建','Ray Reconstruction'),20,hw.rayReconstruction,support.rayReconstruction,a.reconstruction],
    [t('帧生成','Frame Generation'),40,hw.frameGeneration,support.frameGeneration,a.generation],
    [t('动态多帧生成','Dynamic MFG'),50,hw.frameGeneration,support.multiFrame,a.dynamic]
  ]
  function row([name,min,files,allowed,planned]){
    // A failed local file or scheduling check says nothing about the series.
    const excluded=scores.onlineDlss&&files&&(min<40||hw.scheduling!==1)&&allowed===false
    const series=gen>=min&&!excluded
    const use=series&&files&&allowed&&planned
    return `<tr>
      <th scope="row">${esc(name)}</th>
      <td>${series?t('支持','Yes'):t('不支持','No')}</td>
      <td>${files?t('已找到','Found'):t('未找到','Missing')}</td>
      <td>${use?`<b>${t('拟开启','On')}</b>`:t('跳过','Skip')}</td>
    </tr>`
  }
  const notes=[]
  if(card.driver<59174)notes.push(t('本方案的 DLSS 4.5 需驱动 591.74 或更高版本。','This profile requires driver 591.74 or later for DLSS 4.5.'))
  else if(gen===50&&card.driver<59597)notes.push(t('本方案的动态多帧生成需驱动 595.97 或更高版本。','Dynamic MFG requires driver 595.97 or later in this profile.'))
  if(gen>=40&&hw.scheduling!==2)notes.push(t('帧生成需确认已开启硬件加速 GPU 计划。','Frame generation requires hardware-accelerated GPU scheduling (HAGS) to be on.'))
  if(gen===50)notes.push(support.neural?
    t('神经渲染需另行检查和安装。','Neural rendering needs a separate check and installation.'):
    t('未确认神经渲染支持。','Neural rendering support is unverified.'))
  const source=scores.onlineDlss?t('已核对 NVIDIA 功能表','NVIDIA feature chart checked'):
    scores.requested?t('未获取 NVIDIA 功能表，按本地规则判断','NVIDIA chart unavailable. Using local rules'):t('按本地规则判断','Using local rules')
  return `${heading}${status}
    <table aria-label="${t('DLSS 功能与推荐方案','DLSS features and recommendations')}">
      <thead><tr><th scope="col">${t('功能','Feature')}</th><th scope="col">${t('系列','Series')}</th>
        <th scope="col">${t('游戏文件','Files')}</th><th scope="col">${t('方案','Plan')}</th></tr></thead>
      <tbody>${rows.map(row).join('')}</tbody>
    </table>
    <p>${source}${t('。游戏文件仅供参考，实际支持以游戏为准。','. Game files alone cannot confirm in-game support.')}</p>
    ${notes.map(note=>`<p class="hp-note">${esc(note)}</p>`).join('')}`
}

export function hardwarePanel(root,data,options,refresh){
  const {hardware:hw,scores,advice}=data
  const card=hw.cards.find(c=>c.index===data.selected)
  const display=hw.width>0&&hw.height>0?`${hw.width} × ${hw.height}${hw.hertz>1?' · '+hw.hertz+' Hz':''}`:unknown()
  root.innerHTML=`<section class="hp-panel">
    <div class="hp-spec">
      <h3>${icon('hard-drive',17)}${t('本机硬件','This PC')}</h3>
      <div class="hp-line"><b>CPU</b><span>${esc(hw.threads)} ${t('线程','threads')}</span></div>
      <strong>${esc(hw.cpu)}</strong>
      ${benchmarks(scores.cpu,scores.publicCpu,scores.requested)}
      <div class="hp-line"><b>GPU</b><span>${t('所选显卡','Selected adapter')}</span></div>
      <strong>${esc(card.name)}</strong>
      ${benchmarks(scores.gpu,scores.publicGpu,scores.requested)}
      ${vram(card,advice)}
      <div class="hp-line"><span>${t('系统内存','System RAM')}</span><b>${esc(hw.ramMiB>0?capacity(hw.ramMiB):unknown())}</b></div>
      <div class="hp-line"><span>${t('主显示器','Main display')}</span><b>${esc(display)}</b></div>
    </div>
    <div class="hp-lookup">
      <label for="perf-online">${icon('network',16)}${t('联网查分','Look up scores online')}
        <input type="checkbox" role="switch" id="perf-online" name="online" aria-describedby="hp-privacy" ${options.online?'checked':''}></label>
      <p id="hp-privacy">${t('只读取 CPU-Z、UL 和 NVIDIA 的固定公开页面，在本机匹配型号。不会上传硬件信息或存档，无需安装跑分软件。',
        'Reads fixed public pages from CPU-Z, UL and NVIDIA. Models are matched locally. No hardware data or saves are uploaded. No benchmark software required.')}</p>
    </div>
    <div class="hp-dlss">${dlss(hw,card,scores,advice)}</div>
  </section>`
  const toggle=$('#perf-online',root)
  toggle.onchange=async()=>{
    options.online=toggle.checked
    toggle.disabled=true
    try{await refresh()}
    finally{toggle.disabled=false}
    $('#perf-online',root)?.focus({preventScroll:true})
  }
}
