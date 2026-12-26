import { $, api, confirmBox, dialog, esc, icon, toast } from './app.js'
import { t } from './i18n.js'

const sizes=['1280x720','1280x800','1600x900','1920x1080','1920x1200','2560x1080','2560x1440',
  '2560x1600','3440x1440','3840x1600','3840x2160','5120x1440','5120x2880','7680x4320']
const levels=['Minimum','Low','Medium','High','Ultra','Cinematic']
const levelNames=['最低','低','中','高','极高','电影级']
const level=i=>t(levelNames[i],levels[i])??'—'
const option=(value,label,selected)=>`<option value="${esc(value)}"${selected?' selected':''}>${esc(label)}</option>`

const fields={
  _selectPreset:['画质预设','Preset'],
  _modelQualityLevelSelect:['模型','Models'],
  _textureQualityLevelSelect:['纹理','Textures'],
  _shadowQualityLevelSelect:['阴影','Shadows'],
  _lightingQualityLevelSelect:['光照','Lighting'],
  _reflectionQualityLevelSelect:['反射','Reflections'],
  _waterQualityLevelSelect:['水面','Water'],
  _foliageDensityLevelSelect:['植被密度','Foliage density'],
  _volumetricFogQualityLevelSelect:['体积雾','Volumetric fog'],
  _effectQualityLevelSelect:['特效','Effects'],
  _simulationQualityLevelSelect:['物理模拟','Simulation'],
  _postProcessingQualityLevelSelect:['后期处理','Post-processing'],
  _displacementScale:['位移强度','Displacement scale'],
  _enableAdvancedWeatherEffect:['高级天气效果','Advanced weather'],
  _enableSmallScaleAutoplacement:['小型物件自动布置','Small object placement'],
  _enableRaytracing:['光线追踪','Ray tracing'],
  _enableEnhancedRaytracing:['增强光追','Enhanced ray tracing'],
  _enableRaytracedDirectionalLightShadows:['光追方向光阴影','Ray-traced directional shadows'],
  _enableRayReconstruction:['光线重建','Ray reconstruction'],
  _upscaleModeSelect:['超分辨率模式','Upscaling mode'],
  _upscaleResolution:['渲染比例','Render scale'],
  _frameGenerationModeSelect:['帧生成模式','Frame generation mode'],
  _dynamicMultiFrameGeneration:['动态多帧生成','Dynamic multi-frame generation'],
  _numFramesToGenerate:['帧生成数量','Frames to generate'],
  _enableFrameGeneration:['帧生成','Frame generation'],
  _enableNvidiaReflex:['NVIDIA Reflex','NVIDIA Reflex']
}
function displayValue(value){
  if(levels.includes(value))return level(levels.indexOf(value))
  switch(value){
    case 'True': return t('开','On')
    case 'False': return t('关','Off')
    case 'Off': return t('关闭','Off')
    case 'None': return t('无','None')
    case 'Custom': return t('自定义','Custom')
    case 'AA': return t('原生抗锯齿','Native AA')
    default: return value||t('未指定','Unspecified')
  }
}
function differences(settings,count){
  if(!settings.length)return ''
  const rows=settings.slice().sort((x,y)=>(x.before===x.after)-(y.before===y.after))
  return `<details class="gc-diff" ${count?'open':''}>
    <summary>${t('画质设置对比','Settings comparison')} <span>${esc(t(`${count} 项变更，共 ${rows.length} 项`,`${count} of ${rows.length} changed`))}</span></summary>
    <div tabindex="0"><table>
      <thead><tr><th>${t('设置','Setting')}</th><th>${t('当前','Current')}</th><th>${t('应用后','After applying')}</th></tr></thead>
      <tbody>${rows.map(({key,before,after})=>`<tr class="${before===after?'':'gc-change'}">
        <th scope="row" title="${esc(key)}">${esc(Object.hasOwn(fields,key)?t(...fields[key]):key)}</th>
        <td title="${esc(before)}">${esc(displayValue(before))}</td>
        <td title="${esc(after)}">${before===after?'':icon('arrow-right',13)}${esc(displayValue(after))}</td>
      </tr>`).join('')}</tbody>
    </table></div></details>`
}

// Keep these messages in sync with the note codes emitted by QualityAdvisor.
const reasons={
  overBudget:['最低档的预估显存用量仍超出预算，可能出现卡顿。建议降低游戏分辨率后重新估算。','Even the lowest tier may exceed the VRAM budget and stutter. Try a lower game resolution and recalculate.'],
  unknownVram:['未读取到专用显存容量。方案采用保守画质，无法核对显存预算。','Dedicated VRAM could not be read. Using conservative quality without a verified budget.'],
  shared:['专用显存较少，按最低画质估算。共享内存不计入显存。','Low dedicated VRAM limits quality to Minimum. Shared memory is excluded.'],
  ram:['可用的内存规格不足或未知，基础画质最高设为低。','Low or unknown installed RAM caps base quality at Low.'],
  refresh:['目标帧率高于当前显示器刷新率，屏幕无法完整显示所有帧。','The target exceeds the current refresh rate. The display cannot show every frame.'],
  vram:['显存预算限制了纹理或其他高开销效果。','The VRAM budget limits textures or other demanding effects.'],
  cpuLimit:['处理器性能限制了基础画质和模拟精度。','CPU performance limits base quality and simulation detail.'],
  driver:['未检测到符合方案要求的 NVIDIA 驱动，暂不启用 DLSS 4.5。','A suitable NVIDIA driver was not detected. This profile skips DLSS 4.5.'],
  noDlss:['未确认 DLSS 超分辨率支持，暂不启用。','DLSS Super Resolution support could not be verified. This profile skips it.'],
  hags:['未确认硬件加速 GPU 计划已开启，暂不启用帧生成。','Hardware-accelerated GPU scheduling could not be confirmed. This profile skips frame generation.'],
  resolution:['较高的输出分辨率会增加渲染负担，已计入画质估算。','The profile accounts for the extra rendering cost at this resolution.'],
  cpuEstimate:['缺少匹配的处理器成绩，按型号和线程数估算。','No matching CPU score. The estimate uses the model and thread count.'],
  gpuEstimate:['缺少匹配的显卡成绩，按显卡型号或专用显存估算。','No matching GPU score. The estimate uses the model or dedicated VRAM.']
}
function targetWarning(data){
  const {advice:a,hardware:hw,limits}=data
  if(!limits?.reasons?.length)return ''
  const labels={
    gpu:[t('GPU 不足','GPU limit'),t('当前显卡难以在所选分辨率下持续输出目标帧率。','The GPU is unlikely to sustain this frame rate at the selected resolution.')],
    cpu:[t('CPU 不足','CPU limit'),a.target===30?t('处理器性能或线程数不足以稳定达到最低目标。','The CPU may not sustain the lowest target.'):t('处理器性能或可用线程不足，建议先降低目标帧率。','CPU performance or thread count is too low. Reduce the FPS target first.')],
    vram:[t('显存不足','Insufficient VRAM'),t(`降低画质后仍预计占用 ${a.vramEstimate} MiB，显存预算为 ${a.vramBudget} MiB。`,
      `Even after quality reductions, estimated usage is ${a.vramEstimate} MiB against a ${a.vramBudget} MiB budget.`)],
    ram:[t('内存不足','Insufficient RAM'),t(`系统内存约 ${+(hw.ramMiB/1024).toFixed(1)} GiB，建议至少配备 16 GB。`,
      `The system has about ${+(hw.ramMiB/1024).toFixed(1)} GiB of RAM. At least 16 GB is recommended.`)]
  }
  const problems=limits.reasons.filter(k=>Object.hasOwn(labels,k))
  if(!problems.length)return ''
  const next=limits.suggestion
  const what=`${a.width} × ${a.height} · ${a.target} FPS`
  return `<section class="gc-limits" role="status">
    <h4>${icon('triangle-alert',17)}${t('预估无法达成','Target unlikely to be met')} · ${esc(what)}</h4>
    <ul>${problems.map(k=>`<li data-limit="${k}"><strong>${esc(labels[k][0])}</strong>${esc(labels[k][1])}</li>`).join('')}</ul>
    ${next?`<button data-gc="alternative" type="button">${icon('rotate-cw',14)}${t('预览建议档位','Preview alternative')} · ${esc(next.width)} × ${esc(next.height)} · ${esc(next.target)} FPS</button>`:
      `<small>${t('当前没有通过估算的更低档位。请核对硬件和可用资源。','No lower profile passed the estimate. Check hardware and available resources.')}</small>`}
  </section>`
}

function recommendation(a,settings,limits){
  const source={game:t('游戏配置','Game'),monitor:t('显示器','Display'),fallback:t('默认值','Fallback'),manual:t('手动','Manual')}
  const notes=Object.keys(reasons).filter(key=>a.notes?.includes(key))
  const warning=limits?.reasons?.length?(notes.includes('refresh')?'refresh':null):
    notes.find(key=>['overBudget','unknownVram','shared','ram','refresh','vram'].includes(key))
  const guidance=a.goal==='detail'?t('优先保留画面细节，复杂场景可能掉帧。','This profile favors detail. Busy scenes may run slower.'):
    a.goal==='speed'?t('优先降低渲染和阴影开销，给帧率留出余量。','This profile favors smooth play by reducing rendering and shadow costs.'):
    t('根据显卡性能和目标帧率选择基础画质，再按处理器和显存调整细节。','GPU performance and target FPS set the base quality. CPU and VRAM limits guide individual settings.')
  const on=t('开','On'),off=t('关','Off')
  const noGeneration=settings.length&&!settings.some(row=>row.key==='_frameGenerationModeSelect')?t('保留原设置','Unchanged'):off
  const values=[
    [t('纹理','Textures'),level(a.textures)],[t('阴影','Shadows'),level(a.shadows)],[t('物理模拟','Simulation'),level(a.simulation)],
    [t('光线追踪','Ray tracing'),a.enhanced?t('增强','Enhanced'):a.rayTracing?on:off],
    ['DLSS 4.5',a.dlss?displayValue(a.scale):t('不启用','Skipped')],[t('光线重建','Reconstruction'),a.reconstruction?on:off],
    [t('帧生成','Frame gen.'),a.generation?on:noGeneration],[t('动态多帧生成','Dynamic MFG'),a.dynamic?on:a.generation?off:noGeneration]
  ]
  return `<div class="gc-plan">
    <div class="gc-heading"><h3>${icon('sparkles',17)}${t('推荐画质','Recommended')} · ${esc(level(a.quality))}</h3>
      <span>${esc(source[a.resolutionSource])} · ${esc(a.width)} × ${esc(a.height)} · ${esc(a.target)} FPS</span></div>
    <dl>${values.map(([key,value])=>`<div><dt>${esc(key)}</dt><dd>${esc(value)}</dd></div>`).join('')}</dl>
    ${warning?`<p class="gc-alert">${icon('triangle-alert',15)}${esc(t(...reasons[warning]))}</p>`:''}
    <details class="gc-notes"><summary>${t('推荐依据与限制','Why these settings')}</summary>
      <ul><li>${guidance}</li>
        ${notes.filter(key=>key!==warning).map(key=>`<li>${esc(t(...reasons[key]))}</li>`).join('')}
        <li>${t('自动旁的数值是当前配置的预估目标。实际帧率随场景变化，优化不会设置帧率上限。','Auto shows the estimated target for this setup. Actual frame rates vary by scene. Optimization leaves the frame cap unchanged.')}</li>
      </ul></details></div>`
}

export function graphicsControls(root,data,options,refresh){
  const {hardware,advice:a}=data
  const settings=data.settings??[],backups=data.backups??[]
  const count=settings.filter(s=>s.before!==s.after).length
  const selected=hardware.cards.find(card=>card.index===data.selected)
  const preferred=hardware.cards.find(card=>card.index===hardware.preferred)
  const manual=`${options.width}x${options.height}`
  const resolution=!options.width?'auto':sizes.includes(manual)?manual:'custom'
  const automatic=data.autoTarget??(options.target===0?a.target:null)
  const automaticLabel=data.limits?.autoBelowRange?t('自动（30 FPS 难达）','Auto (30 FPS unlikely)'):[30,60,90,120].includes(automatic)
    ?t(`自动（预计 ${automatic} FPS）`,`Auto (est. ${automatic} FPS)`):t('自动','Auto')
  const goals=[['speed',t('流畅优先','Performance')],['balanced',t('均衡','Balanced')],['detail',t('画质优先','Quality')]]
  const group=(key,label,items)=>`<div class="gc-group" role="group" aria-label="${esc(label)}"><span>${esc(label)}</span><div>
    ${items.map(([value,text])=>`<button type="button" data-${key}="${esc(value)}" aria-pressed="${options[key]===value}">${esc(text)}</button>`).join('')}
  </div></div>`
  const problem=data.error||(!data.config?.trim()||!data.ticket?.trim()||!settings.length?
    t('无法读取有效配置。请先在游戏内保存设置，退出后重新检测。','No valid configuration. Save settings in the game, exit and detect again.'):'')
  const locked=[problem,data.running!==false&&t('请完全退出游戏后重新检测，再应用或恢复设置。','Close the game and detect again to apply or restore settings.')].filter(Boolean).join(' ')
  const applyText=t('一键优化','Optimize'),restoreText=t('恢复配置','Restore')
  root.classList.add('graphics-controls')
  root.innerHTML=`<div class="gc-options">
    <div class="gc-heading"><h3>${icon('target',17)}${t('优化目标','Optimization goals')}</h3>
      <span>${t('仅用于估算，不会切换显卡或更改显示分辨率。','Estimates only. GPU and display resolution stay unchanged.')}</span></div>
    <div class="gc-fields">
      <label>${t('显卡','GPU')}<select name="adapter" title="${esc(selected?.name)}">
        ${option(-1,t('自动','Auto')+' · '+(preferred?.name||selected?.name),options.adapter===-1)}
        ${hardware.cards.map(card=>option(card.index,`#${card.index} · ${card.name}`,card.index===options.adapter)).join('')}
      </select></label>
      <label>${t('估算分辨率','Resolution for estimate')}<select name="resolution">
        ${option('auto',t('自动','Auto')+(resolution==='auto'?` · ${a.width} × ${a.height}`:''),resolution==='auto')}
        ${sizes.map(size=>option(size,size.replace('x',' × '),size===resolution)).join('')}
        ${option('custom',t('自定义','Custom'),resolution==='custom')}
      </select></label>
      <form class="gc-size" ${resolution==='custom'?'':'hidden'} novalidate>
        <label>${t('宽','Width')}<input type="number" name="width" min="640" max="16384" required value="${esc(a.width)}"></label>
        × <label>${t('高','Height')}<input type="number" name="height" min="480" max="16384" required value="${esc(a.height)}"></label>
        <button type="submit" data-gc="estimate">${icon('rotate-cw',14)}${t('重新估算','Recalculate')}</button>
      </form>
      ${group('goal',t('偏好','Preference'),goals)}
      ${group('target',t('目标帧率','Target FPS'),[[0,automaticLabel],...[30,60,90,120].map(n=>[n,n])])}
    </div></div>
    ${targetWarning(data)}
    ${recommendation(a,settings,data.limits)}
    ${differences(settings,count)}
    ${locked?`<p role="alert" class="gc-alert gc-error">${icon('triangle-alert',16)}${esc(locked)}</p>`:
      !count?`<p class="gc-match">${icon('circle-check',15)}${t('当前设置已符合推荐方案。','Your settings already match the profile.')}</p>`:''}
    <div class="gc-actions">
      <select name="backup" aria-label="${t('选择配置备份','Select a settings backup')}" ${backups.length?'':'disabled'}>
        ${backups.length?backups.map((b,i)=>option(b.id,`${i?'#'+(i+1):t('最新备份','Latest')} · ${b.time}`,!i)).join(''):
          option('',t('暂无配置备份','No backups yet'),true)}
      </select>
      <button type="button" data-gc="restore" disabled>${icon('history',16)}${restoreText}</button>
      <button type="button" data-gc="apply" class="primary" disabled>${icon('sparkles',16)}${applyText}</button>
    </div>`

  const adapter=$('[name=adapter]',root),size=$('[name=resolution]',root),custom=$('.gc-size',root)
  const width=$('[name=width]',root),height=$('[name=height]',root),backup=$('[name=backup]',root)
  const apply=$('[data-gc=apply]',root),restore=$('[data-gc=restore]',root)
  let pending=false
  function updateButtons(){
    const dirty=!custom.hidden&&(!custom.checkValidity()||+width.value!==options.width||+height.value!==options.height)
    const blocked=pending||!!locked||dirty
    apply.disabled=blocked||!data.canApply||!count
    restore.disabled=blocked||!backups.length
  }
  async function preview(changes){
    if(pending)return
    if(!custom.hidden&&changes.width==null){
      if(!custom.checkValidity()){
        adapter.value=String(options.adapter)
        toast(t('请输入整数。宽度为 640–16384，高度为 480–16384。','Enter whole pixels. Width 640–16384, height 480–16384.'))
        $('input:invalid',custom)?.focus()
        return
      }
      Object.assign(changes,{width:+width.value,height:+height.value})
    }
    pending=true
    updateButtons()
    Object.assign(options,changes)
    await refresh()
  }
  adapter.onchange=()=>preview({adapter:+adapter.value})
  size.onchange=()=>{
    custom.hidden=size.value!=='custom'
    updateButtons()
    if(!custom.hidden){width.focus();width.select();return}
    const [widthPx,heightPx]=size.value==='auto'?[0,0]:size.value.split('x').map(Number)
    return preview({width:widthPx,height:heightPx})
  }
  custom.oninput=updateButtons
  custom.onsubmit=event=>{event.preventDefault();return preview({})}
  root.querySelectorAll('[data-goal]').forEach(b=>b.onclick=()=>preview({goal:b.dataset.goal}))
  root.querySelectorAll('[data-target]').forEach(b=>b.onclick=()=>preview({target:+b.dataset.target}))

  const lower=data.limits?.suggestion
  if(lower&&data.limits.reasons?.length){
    const button=$('[data-gc=alternative]',root)
    if(button)button.onclick=()=>preview({
      target:lower.target,...(lower.width===a.width&&lower.height===a.height&&custom.hidden?
        {}:{width:lower.width,height:lower.height})
    })
  }

  async function write(restoring){
    if(pending||(restoring?restore:apply).disabled)return
    const item=restoring?backups.find(b=>b.id===backup.value):null
    if(restoring&&!item)return
    const title=restoring?restoreText:applyText
    const message=restoring?
      t(`恢复 ${item.time} 的完整配置？备份后更改的其他游戏选项也会被覆盖。`,
        `Restore all settings from ${item.time}? This also replaces other game options changed since that backup.`):
      t(`应用推荐方案并修改 ${count} 项画质设置？`,`Apply the profile and change ${count} graphics settings?`)+
        `\n${selected?.name} · ${a.width} × ${a.height} · ${a.target} FPS`+
        (data.limits?.reasons?.length?t('\n此方案预估无法达成目标帧率。','\nThis profile is unlikely to meet the target FPS.'):'')
    pending=true
    updateButtons()
    const confirmed=await confirmBox(title,`${message}\n\n${t('写入前会自动备份当前配置，不改动游戏存档。','Your current settings will be backed up before writing. Game saves stay untouched.')}\n${data.config}`,title)
    if(!confirmed){pending=false;updateButtons();return}
    try{
      const result=restoring?await api('restorePerformance',{ticket:data.ticket,backup:item.id}):
        await api('applyPerformance',{ticket:data.ticket})
      toast(result?.backup===null?t('配置相同，无需写入。','Identical settings. No changes made.'):
        restoring?t('已备份当前配置并恢复所选版本。','Current settings backed up. Selected backup restored.'):
          t('已备份并应用画质设置。','Settings backed up and optimized.'))
    }catch(error){
      dialog(t('未能写入画质设置','Could not write graphics settings'),`<p>${esc(error.message||error)}</p>`,undefined,'triangle-alert')
    }finally{
      // The service consumes the preview ticket even if a commit fails.
      await refresh()
    }
  }
  apply.onclick=()=>write(false)
  restore.onclick=()=>write(true)
  updateButtons()
}
