import {test,afterEach} from 'node:test'
import assert from 'node:assert/strict'
import {setImmediate as flush} from 'node:timers/promises'

// Only model the controls used by the preview and confirmation dialogs.
const elements=new Map()
function select(key){
  if(!elements.has(key))elements.set(key,node())
  return elements.get(key)
}
function node(){
  return {
    style:{},classList:{add(){},toggle(){}},isConnected:true,
    setAttribute(){},insertAdjacentHTML(){},addEventListener(){},removeEventListener(){},focus(){},
    replaceChildren(child){this.innerHTML='';this.child=child},
    showModal(){this.open=true},
    close(value){this.open=false;this.returnValue=value;this.onclose()},
    querySelector:select,
    querySelectorAll(selector){
      return this.buttons?.filter(b=>selector==='button'||selector==='[data-'+b.key+']')??[]
    },
    get innerHTML(){return this.html??''},
    set innerHTML(html){
      this.html=html
      this.buttons=[]
      for(const [tag,key,value] of html.matchAll(/<button\b[^>]*?data-(tab|goal|target|close|gc)="([^"]*)"[^>]*>/g)){
        const button={key,dataset:{[key]:value},disabled:/\bdisabled\b/.test(tag)}
        this.buttons.push(button)
        if(key==='gc')elements.set('[data-gc='+value+']',button)
      }
      for(const [,id] of html.matchAll(/<button\b[^>]*?id="((?:dlss|perf)-[^"]+)"/g))
        elements.set('#'+id,node())
      const form=html.match(/<form class="gc-size"[^>]*>/)
      if(form){
        select('.gc-size').hidden=form[0].includes('hidden')
        select('[name=backup]').value=html.match(/<select name="backup"[^>]*>\s*<option value="([^"]*)"/)?.[1]??''
      }
      const toggle=html.match(/<input[^>]*id="perf-online"[^>]*>/)
      if(toggle)select('#perf-online').checked=toggle[0].includes('checked')
    }
  }
}

const calls=[],unexpected=[]
let receive,profile,failure
globalThis.pywelLanguage='zh-CN'
globalThis.localStorage={setItem(){}}
globalThis.Image=class {}
globalThis.fetch=()=>{unexpected.push('fetch');throw Error('Network disabled')}
globalThis.document={...node(),documentElement:{},body:node(),createElement:node}
globalThis.window={addEventListener(){},chrome:{webview:{
  addEventListener(type,fn){if(type==='message')receive=fn},
  postMessage(message){
    const {id,op}=message
    calls.push(message)
    let reply,error
    switch(op){
      case 'config':reply={};break
      case 'init':reply=null;break
      case 'findGameFolder':reply=false;break
      case 'performance':reply=structuredClone(profile);error=failure;break
      case 'checkDlss':
        reply={ready:true,running:profile.running,bin:'mock',ticket:'mock-install',conflicts:[],warnings:[],
          files:[{name:'mock.dll',source:'download',length:100,bytes:100}]}
        break
      default:unexpected.push(message);error='Unexpected WebView operation'
    }
    queueMicrotask(()=>receive({data:{id,reply,error}}))
  }
}}}
const {state,openTab}=await import('../ui/app.js')
const {setLocale}=await import('../ui/i18n.js')
await flush()
afterEach(()=>assert.deepEqual(unexpected,[]))

function fixture(){
  return {
    selected:2,autoTarget:60,hardware:{cpu:'Mock CPU',threads:8,ramMiB:16384,width:1920,height:1080,hertz:60,
      preferred:2,cards:[{index:2,name:'Mock GPU',vendor:0x1002,rtx:0,memoryMiB:4096}]},
    scores:{requested:false},advice:{quality:3,textures:3,shadows:2,simulation:2,goal:'balanced',
      target:60,width:1920,height:1080,resolutionSource:'monitor',vramEstimate:3000,vramBudget:3500,
      notes:['cpuEstimate','gpuEstimate']},
    settings:[{key:'_shadowQualityLevelSelect',before:'Medium',after:'Medium'},
      {key:'_textureQualityLevelSelect',before:'Low',after:'High'}],
    config:'mock.xml',ticket:'mock-preview',running:false,canApply:true,backups:[{id:'first',time:'12:00'}]
  }
}
const hardware=select('#perf-hardware'),controls=select('#perf-controls'),modal=select('#modal')
const action=name=>select('[data-gc='+name+']')
async function preview(data=fixture(),language='zh-CN',error){
  profile=data
  failure=error
  calls.length=0
  setLocale(language)
  await openTab('performance')
  assert.equal(state.doc,null)
  assert.deepEqual(calls.map(c=>c.op),['performance'])
  assert.equal(calls[0].language,language)
  assert.equal(calls[0].online,false)
}

test('未打开存档也能预览 / graphics available without a save',async()=>{
  assert.deepEqual(calls.map(c=>c.op),['config','init'])
  const tab=select('#tabs').buttons.find(b=>b.dataset.tab==='performance')
  assert.equal(tab.disabled,false)
  profile=fixture()
  await tab.onclick()
  assert.equal(state.doc,null)
  assert.equal(calls.at(-1).op,'performance')
  assert.equal(calls.at(-1).online,false)
  assert.match(controls.innerHTML,/推荐画质/)
})

for(const language of ['zh-CN','en-US']){
  const en=language==='en-US'
  test(language+' · 非 RTX 离线预览 / offline estimates without RTX or scores',async()=>{
    await preview(fixture(),language)
    assert.equal(select('#perf-online').checked,false)
    assert.match(hardware.innerHTML,en?/No local score/:/无本地成绩/)
    assert.match(hardware.innerHTML,en?/skips DLSS/:/方案跳过 DLSS/)
    assert.match(hardware.innerHTML,/4 GiB/)
    assert.match(controls.innerHTML,en?/Recommended · High/:/推荐画质 · 高/)
    assert.match(controls.innerHTML,en?/1 of 2 changed/:/1 项变更，共 2 项/)
    assert.match(controls.innerHTML,en?/No matching GPU score/:/缺少匹配的显卡成绩/)
    assert.match(controls.innerHTML,en?/title="Low">Low</:/title="Low">低</)
    assert.match(controls.innerHTML,en?/title="High">.*High</:/title="High">.*高</)
    assert.ok(controls.innerHTML.indexOf('title="_texture')<controls.innerHTML.indexOf('title="_shadow'))
    const toggle=select('#perf-online')
    profile.scores.requested=true
    toggle.checked=true
    await toggle.onchange()
    assert.equal(calls.at(-1).online,true)
    assert.match(hardware.innerHTML,en?/No local or matching public score/:/未找到本地或同型号成绩/)
    toggle.checked=false
    profile.scores.requested=false
    await toggle.onchange()
    assert.equal(toggle.disabled,false)
    assert.deepEqual(calls.map(c=>c.online),[false,true,false])
  })

  test(language+' · 取消优化与恢复 / cancel changes and restore',async()=>{
    await preview(fixture(),language)
    for(const name of ['apply','restore']){
      assert.equal(action(name).disabled,false)
      const pending=action(name).onclick()
      assert.ok(modal.open)
      assert.match(modal.innerHTML,name==='apply'?(en?/change 1 graphics/:/修改 1 项/):(en?/Restore all settings/:/恢复 12:00/))
      assert.ok(action('apply').disabled&&action('restore').disabled)
      assert.deepEqual(calls.map(c=>c.op),['performance'])
      modal.querySelectorAll('[data-close]').find(b=>b.dataset.close==='').onclick()
      await pending
      assert.equal(action(name).disabled,false)
      assert.deepEqual(calls.map(c=>c.op),['performance'])
    }
  })
}

test('调整目标帧率只刷新预览 / changing target FPS only recalculates',async()=>{
  await preview()
  for(const target of [90,60]){
    profile.advice.target=target
    const button=controls.querySelectorAll('[data-target]').find(b=>+b.dataset.target===target)
    const pending=button.onclick()
    assert.ok(action('apply').disabled&&action('restore').disabled)
    await pending
    assert.equal(calls.at(-1).target,target)
    assert.match(controls.innerHTML,/data-target="0" aria-pressed="false">自动（预计 60 FPS）/)
    assert.ok(controls.innerHTML.includes('data-target="'+target+'" aria-pressed="true"'))
    assert.ok(controls.innerHTML.includes('· '+target+' FPS'))
    assert.equal(action('apply').disabled,false)
  }
  assert.deepEqual(calls.map(c=>c.op),['performance','performance','performance'])
})

test('自动目标随预览刷新且不会提交 / Auto estimate refreshes in both locales without commits',async()=>{
  for(const language of ['zh-CN','en-US']){
    const r=fixture()
    r.autoTarget=120
    await preview(r,language)
    assert.ok(controls.innerHTML.includes(language==='zh-CN'?'自动（预计 120 FPS）':'Auto (est. 120 FPS)'))
    r.autoTarget=30
    r.advice.target=30
    await controls.querySelectorAll('[data-target]').find(b=>b.dataset.target==='0').onclick()
    assert.ok(controls.innerHTML.includes(language==='zh-CN'?'自动（预计 30 FPS）':'Auto (est. 30 FPS)'))
    assert.ok(calls.every(c=>c.op==='performance'))
  }
})

test('运行中或配置无效时锁定 / block unsafe writes',async()=>{
  for(const [changes,warning] of [[{running:true},/请完全退出游戏/],[{running:undefined},/请完全退出游戏/],
    [{ticket:''},/无法读取有效配置/],[{config:' '},/无法读取有效配置/],[{settings:[]},/无法读取有效配置/]]){
    await preview({...fixture(),...changes})
    assert.match(controls.innerHTML,warning)
    for(const name of ['apply','restore']){
      assert.equal(action(name).disabled,true)
      await action(name).onclick()
      assert.ok(!modal.open)
    }
  }
})

test('转义硬件、配置与检测错误 / escape markup and recover after a failed preview',async()=>{
  const bad='<img src="x">&',safe='&lt;img src=&quot;x&quot;&gt;&amp;'
  const data=fixture()
  data.hardware.cpu='cpu'+bad
  data.hardware.cards[0].name='gpu'+bad
  data.scores.cpu={source:'local',test:'test'+bad,value:'score'+bad,date:'date'+bad}
  data.settings.push({key:'key'+bad,before:'old'+bad,after:'new'+bad})
  data.error='error'+bad
  await preview(data)
  for(const [root,keys] of [[hardware,['cpu','gpu','test','score','date']],[controls,['gpu','key','old','new','error']]]){
    assert.doesNotMatch(root.innerHTML,/<img\b/)
    for(const key of keys)assert.ok(root.innerHTML.includes(key+safe),key)
  }
  assert.ok(action('apply').disabled&&action('restore').disabled)
  await preview(fixture(),'en-US',bad)
  assert.equal(hardware.innerHTML,'')
  assert.ok(controls.innerHTML.includes(safe))
  assert.doesNotMatch(controls.innerHTML,/<img\b/)
  assert.equal(select('#perf-dlss').disabled,true)
  failure=undefined
  await select('#perf-reset').onclick()
  assert.match(controls.innerHTML,/Recommended/)
  assert.equal(calls.at(-1).online,false)
})

test('未确认不安装 / review and back out without installing',async()=>{
  for(const running of [true,false]){
    const data=fixture()
    data.running=running
    Object.assign(data.hardware.cards[0],{rtx:50,vendor:0x10de,driver:59500})
    data.scores.requested=true
    await preview(data)
    assert.match(hardware.innerHTML,/未获取 NVIDIA 功能表，按本地规则判断/)
    const opened=select('#perf-dlss').onclick()
    await flush()
    assert.equal(select('#dlss-install').disabled,running)
    if(!running){
      select('#dlss-install').onclick()
      assert.match(select('#dlss-body').innerHTML,/确认安装 DLSS 5/)
      select('#dlss-back').onclick()
    }
    select('#dlss-close').onclick()
    await opened
    assert.deepEqual(calls.map(c=>c.op),['performance','checkDlss'])
    assert.equal(calls[1].selectFolder,false)
  }
})

test('不可行的目标列出全部原因，换档只刷新预览 / all limits and safe alternative preview',async()=>{
  for(const lang of ['zh-CN','en-US']){
    const r=fixture()
    r.hardware.ramMiB=8192
    r.limits={reasons:['gpu','cpu','vram','ram'],autoBelowRange:true,suggestion:null}
    await preview(r,lang)
    const words=lang==='zh-CN'?['预估无法达成','GPU 不足','CPU 不足','显存不足','内存不足','30 FPS 难达']:
      ['Target unlikely to be met','GPU limit','CPU limit','Insufficient VRAM','Insufficient RAM','30 FPS unlikely']
    for(const text of words)assert.ok(controls.innerHTML.includes(text),text)
    assert.ok(!controls.innerHTML.includes('data-gc="alternative"'))
    r.limits={reasons:['gpu'],autoBelowRange:false,suggestion:{width:1280,height:720,target:30}}
    await preview(r,lang)
    const b=action('alternative')
    assert.ok(b)
    r.limits={reasons:[],suggestion:null}
    r.autoTarget=30
    await b.onclick()
    const req=calls.at(-1)
    assert.deepEqual([req.op,req.width,req.height,req.target],['performance',1280,720,30])
    assert.ok(!controls.innerHTML.includes('class="gc-limits"'))
    assert.ok(calls.every(c=>c.op==='performance'))
  }
})

test('游戏目录查找与取消 / find the game without a save, cancel or protect edits',async()=>{
  const prior=state.config
  try{
    for(const locale of ['zh-CN','en-US']){
      state.config={dlcAvailable:locale==='en-US',canFindGame:true,gameFolder:'D:\\Games\\A & B\\Crimson Desert'}
      state.doc=null
      setLocale(locale)
      calls.length=0
      const search=select('#content-mode').onclick()
      assert.match(modal.innerHTML,/A &amp; B/)
      assert.match(modal.innerHTML,locale==='zh-CN'?/自动查找/:/Find game/)
      const button=modal.buttons.find(b=>b.dataset.close==='locate')
      assert.equal(button.disabled,false)
      button.onclick()
      await search
      assert.deepEqual(calls.map(c=>c.op),['findGameFolder'])
      assert.equal(select('#busy').hidden,true)
      state.doc={dirty:true}
      const locked=select('#content-mode').onclick()
      assert.equal(modal.buttons.find(b=>b.dataset.close==='locate').disabled,true)
      modal.close('locate')
      await locked
      assert.equal(calls.length,1)
    }
  }finally{state.doc=null;state.config=prior}
})
