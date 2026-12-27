// Optional integration tests. Run node --test Tests/mods-ui.mjs with playwright-core and Edge.
// Only the shipped UI is served. No application, network, account or game files are involved.
import {test} from 'node:test'
import assert from 'node:assert/strict'
import {createRequire} from 'node:module'
import {readFile} from 'node:fs/promises'
import {join} from 'node:path'

let chromium
try { ({chromium}=createRequire(import.meta.url)('playwright-core')) }
catch(e){if(e.code!=='MODULE_NOT_FOUND')throw e}

const shots=process.env.PYWEL_MOD_UI_SHOTS
function webView({locale,preferences}){
  window.pywelLanguage=locale
  const game='Q:\\SteamLibrary\\steamapps\\common\\Crimson Desert', library='Q:\\DMM\\mods\\'
  const item=(filename,name,values={})=>({
    filename,key:'bin/'+filename,kind:'asi',name,path:game+'\\bin64\\'+filename,version:'1.2.3',
    date:'2026-12-22T12:00:00Z',canToggle:true,digest:'hash:'+filename,disabled:false,...values
  })
  const model=window.fixture={
    calls:[],unknown:[],backup:false,...preferences,
    scan:{game,gameDate:'2026-12-19T12:00:00Z',steam:true,account:null,running:false,dmmRunning:false,
      dmm:{folder:'Q:\\DMM',mods:library,version:'5.6.5'},
      logs:['DmmRuntime.log','winmm.log'],otherErrors:['Unresolved entry in DMM log'],
      items:[
        item('DMM.exe','Definitive Mod Manager',{key:'manager/DMM.exe',path:'Q:\\DMM\\DMM.exe',kind:'manager',nexusId:633,canToggle:false,version:'5.6.5'}),
        item('winmm.dll','Ultimate ASI Loader',{kind:'loader',stale:true,version:'9.7.4',date:'2026-12-08T12:00:00Z'}),
        item('Camera.asi','Cinematic Camera',{error:'Failed to load Camera.asi. Missing dependency.',errorLog:'winmm.log',nexusId:321}),
        item('Custom.asi','Advanced Weather',{version:'2.4.8',nexusId:456,dmmSource:library+'My archive',registeredName:'Advanced Weather'}),
        item('mod.json','Village Lanterns',{kind:'data',key:'lib/Lanterns/mod.json',path:library+'Lanterns\\mod.json',dmmSource:library+'Lanterns'}),
        item('Color.asi','Natural Colors',{disabled:true,path:game+'\\bin64\\Color.asi.disabled'}),
        item('Trails.asi','Enhanced Trails',{conflict:true,canToggle:false}),
        item('Effects.asi','World Effects',{version:'1.0.8'})
      ]}
  }
  const remote={name:'Mountain Climates',id:712,author:'Sample team',version:'2.0.0',updated:'2026-12-23T12:00:00Z',
    downloads:6430,endorsements:500,category:'Environment',summary:'Adds cold weather and snow to high-altitude regions.',
    details:{tags:['Gameplay','Weather'],category:'Environment',imageCount:2,uniqueDownloads:3100,endorsements:500,
      description:'Mountain weather follows local seasons.\n\nRequirements\nInstall the latest ASI loader.\n<em>Plain text</em>'}}
  const file={name:'Mountain Climates',version:'2.0.0',category:'main',fileId:781,uploaded:remote.updated,size:1048576,canDownload:true}
  const listeners=[],send=data=>queueMicrotask(()=>listeners.forEach(fn=>fn({data:structuredClone(data)})))
  const protectedId=id=>model.adult&&id===712
  const permitted=()=>!model.withhold&&(model.remember||model.approved)
  const listed=id=>protectedId(id)?{...remote,name:'PrivateTitle'+(model.profile||''),author:'PrivateAuthor',adult:true,
    summary:'PrivateSummary',locked:!permitted(),details:{...remote.details,adult:true,description:'PrivateDescription'+(model.profile||'')}}:
    {...remote,id,name:id===714?'Mountain Snow':remote.name}
  const listing=id=>{
    const entry=listed(id)
    return {...entry,details:{...entry.details,imageCount:model.noImages?0:entry.details.imageCount,canTranslate:model.translate}}
  }
  const state=()=>({scan:{...model.scan,items:model.scan.items.map(m=>m.adult?{...m,locked:!permitted(),
    name:permitted()?listing(m.nexusId).name:'Nexus Mods · #'+m.nexusId}:m)},backup:model.backup,rememberAdult:!!model.remember,
    keySaved:!!model.keySaved,keyUnreadable:!!model.keyUnreadable,keyNotice:model.keyNotice||null})
  const plan=(ticket,pairs)=>model.preview={ticket,names:pairs.map(([key])=>key.split('/').pop()),notes:[],
    count:pairs.length,replacing:pairs.filter(([,v])=>v==='replace').length,native:true,
    files:pairs.map(([key,action])=>({key,action}))}
  function reply(m){
    const {scan}=model
    if(model.cancelOp===m.op)return null
    switch(m.op){
      case 'config':return {dlc:true,dlcAvailable:true,canFindGame:true,gameFolder:game,unfinishedMods:model.unfinishedMods??true}
      case 'init':return null
      case 'setLanguage':return true
      case 'modsScan':return state()
      case 'modsToggle':{
        const row=scan.items.find(i=>i.key===m.key)
        if(row.digest!==m.digest || row.disabled===m.disable || !row.canToggle)throw Error('Invalid toggle')
        row.disabled=m.disable
        row.path=row.path.replace(/\.disabled$/,'')+(m.disable?'.disabled':'')
        return state()
      }
      case 'modsLogin':
        if(Object.keys(m).sort().join()!=='id,language,op'||document.querySelector('dialog[open]'))
          model.unknown.push('Sign-in must be a parameterless native request with no intermediate dialog')
        if(model.login==='cancel')return null
        if(model.login==='error')throw Error('Could not verify account.')
        model.keySaved=!!model.manualRemember
        model.keyNotice=null
        model.approved=false
        scan.account={name:model.profile||'SampleUser',premium:!!model.premium}
        return state()
      case 'modsAutoLogin':
        if(!model.keySaved||model.keyUnreadable||scan.account)model.unknown.push('Unexpected automatic login')
        if(model.auto==='network')throw Error('Offline')
        if(model.auto==='expired'){
          model.keySaved=false
          model.keyNotice='Expired <img src="unexpected" onerror="alert(1)"> & invalid'
          return state()
        }
        if(model.auto==='failed'){model.keyNotice='Saved login failed';return state()}
        model.keyNotice=null
        model.approved=false
        scan.account={name:model.profile||'SampleUser',premium:!!model.premium}
        return state()
      case 'modsRemember':
        if(typeof m.remember!=='boolean'||m.remember&&!scan.account)model.unknown.push('Unexpected saved-key request')
        model.keySaved=m.remember
        model.keyUnreadable=false
        model.keyNotice=null
        return state()
      case 'modsTranslate':
        if(model.translate!==true||protectedId(m.modId)&&!permitted())model.unknown.push('Unexpected translation request')
        return true
      case 'modsBrowserProxy':return model.proxyResult??null
      case 'modsDisconnect':scan.account=null;model.gallery=null;model.approved=false;return state()
      case 'modsResetAdult':model.approved=model.remember=false;model.gallery=null;return state()
      case 'modsWebsite':return true
      case 'modsDetail':
        if(protectedId(m.modId)){
          if(m.interactive&&model.approve){
            model.approved=true
            model.remember=model.approve==='remember'
          }
          if(!permitted())return {id:m.modId,adult:true,locked:true}
        }
        model.gallery=m.modId
        return listing(m.modId)
      case 'modsCover':
        if(protectedId(m.modId)&&!permitted())model.unknown.push('Unapproved image request')
        if(model.gallery!==m.modId){model.unknown.push({staleCover:m.modId,gallery:model.gallery});return null}
        return model.images?'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=':null
      case 'modsMatches':return {ticket:'match-set',matches:[{key:'bin/Effects.asi',title:'MountainClimates',author:'Sample team',suggested:0,
          candidates:[listing(712),listing(714)]},...(model.mixed?[{key:'bin/Color.asi',title:'Mountain Snow',suggested:714,candidates:[listing(714)]}]:[])]}
      case 'modsLinkMatches':
        for(const c of m.choices){
          if(protectedId(c.modId)&&!permitted())model.unknown.push('Unapproved candidate included in batch')
          scan.items.find(r=>r.key===c.key).nexusId=c.modId
        }
        return state()
      case 'modsSearch':{
        const sorts=m.query?['overall','relevance','downloads']:['downloads','endorsements','updated']
        if(!sorts.includes(m.sort)||!['asc','desc'].includes(m.direction)||typeof m.category!=='string'||typeof m.refresh!=='boolean')
          model.unknown.push(m)
        if(m.expand)model.partial=false
        if(model.dateSamples){
          const dates=['2026-12-18T23:59:59Z','2026-10-01T09:00:00Z','2026-12-19T00:00:00Z',
            '2026-12-20T11:00:00Z',null,'invalid date','2026-12-19T23:59:59Z']
          const mods=dates.map((updated,i)=>({...listing(i?713+i:712),updated,
            summary:i?'A long description that will wrap beyond the maximum summary height. '.repeat(12):'PrivateSummary'}))
          return {mods,page:1,total:mods.length,next:false,partial:false,categories:['Environment']}
        }
        return {page:m.page,next:m.page===1,total:32,partial:!!model.partial,
          categories:['Environment','Gameplay','Uncategorized',...(!model.partial?['Tools & Utilities for advanced users']:[])],
          mods:[listing(712),{...listing(714),downloads:320,summary:'Extra details on frozen peaks.'}]}
      }
      case 'modsFiles':
        if(protectedId(m.modId)&&!permitted())return null
        model.gallery=m.modId
        if(!scan.account)return {mod:listing(m.modId),groups:[],versions:[]}
        if(model.fileError)throw Error('Could not load file list.')
        return {mod:listing(m.modId),selected:m.group||'81',groups:[{id:'81',name:'Main'},{id:'82',name:'Alternate'}],
        versions:protectedId(m.modId)?[{...file,name:'PrivateFile'+(model.profile||'')}]:
          m.group==='82'?[{...file,fileId:782,name:'Mountain Climates - Winter',category:'optional'}]:[file,{...file,name:'Testing',fileId:783,canDownload:false}]}
      case 'modsDownload':
        if(!scan.account)throw Error('Download without authorization')
        return plan('download',[['bin/Mountain.asi','add']])
      case 'modsLoader':return plan('loader',[['bin/winmm.dll','add']])
      case 'modsDmmAuto':return state()
      case 'modsBind':scan.items.find(r=>r.key===m.key).nexusId=Number(m.source);return state()
      case 'modsImport':return plan('import',[['bin/Local.asi','add']])
      case 'modsRestore':return plan('restore',[['bin/Local.asi','remove']])
      case 'modsCancel':model.preview=null;return true
      case 'modsUpdates':{
        const keys=['bin/winmm.dll','bin/Custom.asi']
        const updates=scan.items.filter(r=>!m.key||r.key===m.key).map(({key})=>({key,status:keys.includes(key)?'available':'current',latest:keys[0]===key?'10.1.4':'3.0.0'}))
        return {updates,preview:m.download?plan('updates',updates.filter(u=>u.status==='available').map(u=>[u.key,'replace'])):null}
      }
      case 'modsCommit':
        if(m.ticket!==model.preview?.ticket)throw Error('Unverified ticket')
        if(model.changed)throw Error('Files changed since preview.')
        if(m.ticket==='loader')scan.items.push(item('winmm.dll','Ultimate ASI Loader',{kind:'loader'}))
        if(m.ticket==='download')scan.items.push(item('Mountain.asi',remote.name,{nexusId:remote.id}))
        if(m.ticket==='import')scan.items.push(item('Local.asi','Local File'))
        if(m.ticket==='restore')scan.items=scan.items.filter(r=>r.key!=='bin/Local.asi')
        if(m.ticket==='updates')for(const f of model.preview.files)scan.items.find(r=>r.key===f.key).version=f.key.endsWith('.dll')?'10.1.4':'3.0.0'
        model.preview=null;model.backup=true;return state()
      default:model.unknown.push(m);throw Error('Unexpected request '+m.op)
    }
  }
  window.chrome??={}
  window.chrome.webview={
    addEventListener(type,fn){if(type==='message')listeners.push(fn)},
    postMessage(m){
      model.calls.push(m)
      const expected={modsAutoLogin:'id,language,op',modsRemember:'id,language,op,remember',modsTranslate:'id,language,modId,op',
        modsBrowserProxy:'id,language,op'}[m.op]
      if(expected&&Object.keys(m).sort().join()!==expected)model.unknown.push('Unexpected bridge parameters for '+m.op)
      if(Object.keys(m).some(k=>/^(password|secret|apiKey|credential|nxm|token)$/i.test(k)))
        model.unknown.push('A credential reached the frontend bridge')
      if(m.cancelModJob){
        const op=model.calls.find(x=>x.id===m.cancelModJob)?.op
        if(m.cancelModJob!==model.waiting&&!['modsDetail','modsCover'].includes(op))model.unknown.push(m)
        send({id:m.cancelModJob,error:'Download cancelled'})
        if(model.languageBlock===m.cancelModJob){
          model.languageBlock=null
          if(model.waitingLanguage)send({id:model.waitingLanguage,reply:true})
        }
        return
      }
      if(m.op==='setLanguage'&&model.languageBlock){model.waitingLanguage=m.id;return}
      if(m.op===model.holdPreview&&['modsDetail','modsCover'].includes(m.op))return
      if(m.op===model.hold){
        model.waiting=m.id
        if(m.op==='modsAutoLogin')return
        if(m.op==='modsSearch'){
          send({requestId:m.id,modProgress:{current:400,count:2000,mode:'catalog',label:'Reading the Nexus catalog'}})
          return
        }
        send({modProgress:{current:1,count:2,bytes:16777216,total:33554432,mode:'parallel',label:'Mountain Climates'}})
        model.progress=payload=>send({requestId:m.id,modProgress:{current:1,count:2,total:33554432,mode:'parallel',label:'Mountain Climates',...payload}})
        return
      }
      try {send({id:m.id,reply:reply(m)})}
      catch(e){send({id:m.id,error:e.message})}
    }
  }
}

const small={width:964,height:610},large={width:1920,height:1080}
async function noOverflow(page){
  const clipped=await page.evaluate(()=>{
    const nodes=document.querySelectorAll('.mm,.mm-top,.mm-tools,.mm-grid,.mm-master,.mm-detail,.mm-rows,.mm-results,.mm-loglist,.mm-row,.mm-result,.mm-result-row,.mm-pagination,.mm-restricted,.mm-actions,.mm-description-heading,.mm-key-notice,.mm-result-warning,.mm-proxy,#modal[open]')
    return [...nodes].filter(n=>n.scrollWidth>n.clientWidth+2).map(n=>[n.className||n.id,n.scrollWidth,n.clientWidth])
  })
  assert.deepEqual(clipped,[])
}
async function harness(t,browser,locale='zh-CN',viewport={width:1440,height:880},preferences={}){
  const ctx=await browser.newContext({viewport,locale,offline:true,serviceWorkers:'block',timezoneId:'UTC'})
  const errors=[]
  t.after(async()=>{
    const unknown=await page.evaluate(()=>window.fixture.unknown)
    await ctx.close()
    assert.deepEqual({errors,unknown},{errors:[],unknown:[]})
  })
  await ctx.addInitScript(webView,{locale,preferences})
  await ctx.route('**/*',async route=>{
    const {origin,pathname}=new URL(route.request().url())
    if(origin==='https://pywel.local'&&/^\/(?:index\.html|[a-z0-9.-]+\.(?:css|js))$/i.test(pathname)){
      const contentType=pathname.endsWith('.js')?'application/javascript':pathname.endsWith('.css')?'text/css':'text/html'
      return route.fulfill({contentType,body:await readFile(new URL('../ui'+pathname,import.meta.url))})
    }
    if(!['/CrimsonDesert.ico','/favicon.ico'].includes(pathname))errors.push('Unexpected URL '+origin+pathname)
    return route.abort()
  })
  const page=await ctx.newPage()
  page.setDefaultTimeout(8000)
  page.on('pageerror',e=>errors.push(String(e)))
  await page.goto('https://pywel.local/index.html')
  assert.equal(await page.isDisabled('[data-tab="bag"]'),true)
  assert.equal(await page.isEnabled('[data-tab="mods"]'),true)
  if(preferences.checkNotice){
    await page.waitForSelector('#open-mods')
    const badges=page.locator('#open-mods .mm-preview-title, [data-tab="mods"] .mm-preview-title')
    assert.equal(await badges.count(),preferences.unfinishedMods?2:0)
    if(preferences.unfinishedMods){
      const text=locale==='zh-CN'?'尚未完成':'Unfinished'
      assert.deepEqual(await badges.locator('small').allTextContents(),[text,text])
      if(shots)await page.screenshot({path:join(shots,'preview-start-'+locale+'.png'),animations:'disabled'})
    }
  }
  await page.click(locale==='zh-CN'?'#open-mods':'[data-tab="mods"]')
  await page.waitForSelector('.mm-row,.mm-result')
  const mm=name=>page.locator('[data-mm="'+name+'"]').first()
  const click=name=>mm(name).click()
  const close=name=>page.click('#modal[open] [data-close="'+name+'"]')
  const calls=op=>page.evaluate(op=>window.fixture.calls.filter(x=>x.op===op),op)
  const shot=async name=>{
    if(!shots)return
    await page.locator('#toast').waitFor({state:'hidden'})
    await page.screenshot({path:join(shots,name+'.png'),animations:'disabled'})
  }
  const row=key=>page.locator('.mm-row[data-key="bin/'+key+'"]')
  return {page,mm,click,close,calls,shot,row}
}

test('offline WebView mod manager', {skip:!chromium&&'Needs playwright-core and Microsoft Edge'}, async t=>{
  let browser
  try{browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']})}
  catch(e){if(/not found|doesn.t exist|not installed/i.test(e.message))return t.skip('Needs Microsoft Edge');throw e}
  t.after(()=>browser.close())
  for(const locale of ['zh-CN','en-US'])await t.test('red unfinished labels on preview builds only in '+locale,async t=>{
    const {page,click,shot}=await harness(t,browser,locale,small,{checkNotice:true,unfinishedMods:true})
    for(const size of [small,{width:1280,height:720},{width:1366,height:768},large]){
      await page.setViewportSize(size)
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))))
      const labels=page.locator('[data-tab="mods"].on .mm-preview-title, .mm-strip .mm-preview-title')
      assert.equal(await labels.count(),2)
      for(const label of await labels.all()){
        assert.match(await label.getAttribute('title'),/SSO slug/)
        assert.equal(await label.locator('small').innerText(),locale==='zh-CN'?'尚未完成':'Unfinished')
        const style=await label.evaluate(node=>{
          const badge=node.querySelector('small'),box=badge.getBoundingClientRect()
          const area=node.closest('button,.mm-strip').getBoundingClientRect()
          return [getComputedStyle(node).color,getComputedStyle(badge).color,box.top>=area.top-1&&box.bottom<=area.bottom+1&&box.left>=area.left-1&&box.right<=area.right+1]
        })
        assert.deepEqual(style,['rgb(255, 129, 129)','rgb(255, 135, 135)',true])
      }
      await noOverflow(page)
      if(size===small||size===large)await shot('preview-manager-'+locale+'-'+size.width)
    }
    await click('page-nexus')
    assert.equal(await page.locator('.mm-strip .mm-preview-title').count(),1)
    const stable=await harness(t,browser,locale,small,{checkNotice:true,unfinishedMods:false})
    assert.equal(await stable.page.locator('.mm-preview-title').count(),0)
  })
  for(const locale of ['zh-CN','en-US'])await t.test('web proxy stays in the native dialog and reports only a successful save in '+locale,async t=>{
    const {page,click,close,calls,shot}=await harness(t,browser,locale,small)
    const zh=locale==='zh-CN'
    for(const result of [null,false,true]){
      await page.evaluate(value=>window.fixture.proxyResult=value,result)
      await click('setup')
      assert.equal(await page.innerText('[data-close=web-proxy]'),zh?'网页代理':'Web proxy')
      const hint=await page.innerText('.mm-proxy p')
      assert.match(hint,zh?/仅用于内置 Nexus 登录和 Google 翻译/:/Only for the built-in Nexus sign-in and Google Translate/)
      assert.match(hint,zh?/默认跟随系统.*直连/:/system settings by default.*directly without a proxy/)
      assert.match(hint,zh?/不会更改系统设置.*不影响 MOD 下载/:/System settings and mod downloads are unaffected/)
      assert.equal(await page.locator('.mm-proxy input').count(),0)
      await noOverflow(page)
      if(result===null)await shot('proxy-settings-'+locale)
      const before=await page.evaluate(()=>window.fixture.calls.length)
      await close('web-proxy')
      await page.waitForFunction(n=>window.fixture.calls.length>n,before)
      assert.deepEqual(await page.evaluate(n=>window.fixture.calls.slice(n).map(m=>m.op),before),['modsBrowserProxy'])
      assert.equal(await page.isVisible('#toast'),result===true)
    }
    assert.equal(await page.innerText('#toast'),zh?'网页代理已更新':'Web proxy updated')
    assert.equal((await calls('modsBrowserProxy')).length,3)
    assert.equal((await calls('modsLogin')).length,0)
  })
  for(const locale of ['zh-CN','en-US'])await t.test('saved key connects once, deleting keeps the session and disconnect is explicit in '+locale,async t=>{
    const {page,click,close,calls}=await harness(t,browser,locale,small,{keySaved:true})
    await page.waitForSelector('.mm-result')
    assert.equal((await calls('modsAutoLogin')).length,1)
    assert.equal((await calls('modsSearch')).length,1)
    assert.equal((await calls('modsLogin')).length,0)
    await click('account')
    assert.match(await page.innerText('#modal'),locale==='zh-CN'?/下次打开 MOD 管理器时会自动连接/:/will reconnect automatically the next time/)
    await noOverflow(page)
    await close('forget')
    assert.equal((await calls('modsDisconnect')).length,0)
    assert.match(await page.innerText('.mm-user'),/SampleUser/)
    await click('account')
    assert.match(await page.innerText('[data-close=remember]'),/记住密钥|Remember key/)
    await close('remember')
    assert.deepEqual((await calls('modsRemember')).map(x=>x.remember),[false,true])
    assert.equal((await calls('modsSearch')).length,1)
    await click('account')
    await close('logout')
    await click('page-library')
    await click('refresh')
    await click('setup')
    assert.equal((await calls('modsAutoLogin')).length,1)
    await close('retry-nexus')
    await page.waitForSelector('.mm-result')
    assert.equal((await calls('modsAutoLogin')).length,2)
    assert.equal((await calls('modsSearch')).length,2)
    assert.equal((await calls('modsDisconnect')).length,1)
  })
  await t.test('a cancelled automatic connection stays offline until the user starts a manual login',async t=>{
    const {page,click,calls,row}=await harness(t,browser,'en-US',small,{keySaved:true,hold:'modsAutoLogin'})
    await page.click('#mm-progress [data-mm=stop]')
    await page.waitForSelector('#mm-progress',{state:'detached'})
    assert.equal(await page.locator('dialog[open]').count(),0)
    assert.equal(await page.isVisible('.mm-key-notice'),false)
    await row('Effects.asi').click()
    await click('refresh')
    assert.equal((await calls('modsAutoLogin')).length,1)
    assert.equal((await calls('modsSearch')).length,0)
    await click('account')
    await page.waitForSelector('.mm-result')
    assert.equal((await calls('modsLogin')).length,1)
  })
  await t.test('offline saved login still allows local diagnostics, deleting the key and manually remembering it',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'zh-CN',small,{keySaved:true,auto:'network',manualRemember:true})
    await page.waitForSelector('.mm-key-notice')
    assert.match(await page.innerText('.mm-key-notice'),/本地 MOD/)
    await click('page-logs')
    await page.waitForSelector('.mm-loglist')
    await click('setup')
    await noOverflow(page)
    await close('forget')
    assert.deepEqual((await calls('modsRemember')).map(x=>x.remember),[false])
    assert.equal((await calls('modsAutoLogin')).length,1)
    assert.equal((await calls('modsDisconnect')).length,0)
    assert.equal(await page.isVisible('.mm-key-notice'),false)
    await click('account')
    await page.waitForSelector('.mm-result')
    await click('account')
    assert.match(await page.innerText('[data-close=forget]'),/删除已保存的密钥/)
    await close('')
  })
  await t.test('expired key notices are plain text, never markup or automatic retries',async t=>{
    const {page,click,calls}=await harness(t,browser,'en-US',small,{keySaved:true,auto:'expired'})
    await page.waitForSelector('.mm-key-notice')
    assert.match(await page.innerText('.mm-key-notice'),/<img src="unexpected"/)
    assert.equal(await page.locator('.mm-key-notice img').count(),0)
    await click('refresh')
    assert.equal((await calls('modsAutoLogin')).length,1)
    assert.equal((await calls('modsSearch')).length,0)
    await click('account')
    await page.waitForSelector('.mm-result')
    assert.equal(await page.isVisible('.mm-key-notice'),false)
  })
  await t.test('unreadable credentials are removable and never trigger a reconnect',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'en-US',small,{keySaved:true,keyUnreadable:true,keyNotice:'Stored key unavailable'})
    assert.equal(await page.innerText('.mm-key-notice'),'Stored key unavailable')
    await click('setup')
    assert.match(await page.innerText('#modal'),/could not be read/)
    assert.equal(await page.locator('[data-close=retry-nexus]').count(),0)
    await close('forget')
    assert.equal((await calls('modsRemember'))[0].remember,false)
    assert.equal((await calls('modsAutoLogin')).length,0)
    assert.equal(await page.isVisible('.mm-key-notice'),false)
  })
  for(const locale of ['zh-CN','en-US'])await t.test('description translation needs permission and only sends the ID in '+locale,async t=>{
    const {page,click,close,calls,row,shot}=await harness(t,browser,locale,small,{adult:true,translate:'true'})
    await click('page-nexus')
    await click('search')
    await page.waitForSelector('.mm-restricted')
    assert.equal(await page.locator('.mm-translate').count(),0)
    await page.click('[data-peek="714"]')
    await page.waitForSelector('.mm-portal')
    assert.equal(await page.locator('.mm-translate').count(),0)
    await page.evaluate(()=>window.fixture.translate=true)
    await page.click('[data-peek="714"]')
    const button=page.locator('.mm-description-heading .mm-translate')
    assert.equal(await button.innerText(),locale==='zh-CN'?'Google 翻译':'Google Translate')
    assert.match(await button.getAttribute('title'),locale==='zh-CN'?/仅将介绍文本.*Google.*简体中文/:/only the description text.*Google.*Simplified Chinese/)
    assert.equal((await calls('modsTranslate')).length,0)
    if(shots){
      await button.scrollIntoViewIfNeeded()
      await shot('translation-'+locale)
    }
    await button.evaluate(b=>{b.click();b.click()})
    assert.equal((await calls('modsTranslate')).length,1)
    await page.click('[data-remote="714"]')
    await page.waitForSelector('.mm-downloads')
    await page.evaluate(()=>window.fixture.cancelOp='modsTranslate')
    await button.click()
    assert.equal(await button.isEnabled(),true)
    assert.equal(await page.locator('dialog[open]').count(),0)
    await page.evaluate(()=>{
      window.fixture.cancelOp=''
      Object.assign(window.fixture.scan.items.at(-1),{registeredName:'MountainClimates',dmmSource:'DMM'})
    })
    await click('page-library')
    await click('refresh')
    await row('Camera.asi').click()
    await page.click('.mm-linked .mm-translate')
    await noOverflow(page)
    await row('Effects.asi').click()
    await click('match')
    await page.waitForSelector('.mm-matches .mm-restricted')
    assert.equal(await page.locator('.mm-matches .mm-translate').count(),0)
    await page.selectOption('.mm-candidates select','714')
    await page.click('.mm-matches .mm-translate')
    await noOverflow(page)
    await close('')
    assert.deepEqual((await calls('modsTranslate')).map(m=>m.modId),[714,714,321,714])
    assert.equal((await calls('modsLinkMatches')).length,0)
  })
  await t.test('a file description without images cannot reuse translation eligibility from a previous session',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'en-US',small,{noImages:true,translate:true})
    await click('account')
    await page.click('[data-remote="714"]')
    await page.waitForSelector('#mm-group')
    await page.waitForSelector('.mm-translate')
    const before=(await calls('modsDetail')).length
    await page.evaluate(()=>window.fixture.translate=false)
    await click('account')
    await close('logout')
    await page.waitForSelector('.mm-downloads [data-mm=account]')
    await page.waitForSelector('.mm-portal')
    assert.equal(await page.locator('.mm-translate').count(),0)
    assert.equal((await calls('modsDetail')).length,before+1)
    await page.evaluate(()=>Object.assign(window.fixture,{profile:'Next',translate:true}))
    await click('account')
    await page.waitForSelector('#mm-group')
    await page.click('.mm-translate')
    assert.equal((await calls('modsTranslate'))[0].modId,714)
    assert.equal((await calls('modsDetail')).length,before+1)
    assert.equal((await calls('modsCover')).length,0)
  })
  for(const locale of ['zh-CN','en-US'])await t.test('browse and keyword results flag only older calendar dates, fully visible in '+locale,async t=>{
    const {page,click,calls,shot}=await harness(t,browser,locale,small,{adult:true,dateSamples:true})
    const warning=locale==='zh-CN'?'此mod尚未跟进更新，可能损坏或无效':'This mod predates the game update and may be broken or ineffective.'
    const verify=async()=>{
      const labels=page.locator('.mm-result-warning')
      assert.deepEqual(await labels.allInnerTexts(),[warning,warning])
      assert.deepEqual(await labels.evaluateAll(nodes=>nodes.map(n=>Number(n.closest('[data-peek]').dataset.peek))),[712,714])
      assert.equal(await labels.evaluateAll(nodes=>nodes.every(n=>n.clientHeight>0&&n.scrollHeight<=n.clientHeight+1&&
        n.scrollWidth<=n.clientWidth+1&&!n.closest('.mm-summary'))),true)
      assert.doesNotMatch(await page.innerText('[data-peek="712"]'),/Private|2026/)
      assert.equal((await calls('modsDetail')).length,0)
      assert.equal((await calls('modsCover')).length,0)
      await noOverflow(page)
    }
    await click('page-nexus')
    await click('search')
    await verify()
    await page.fill('#mm-query','Mountain')
    await page.press('#mm-query','Enter')
    await verify()
    await shot('compatibility-'+locale)
    await page.setViewportSize(large)
    await page.selectOption('#mm-direction','asc')
    await verify()
    await page.fill('#mm-query','')
    await click('search')
    await verify()
    await click('page-library')
    await page.evaluate(()=>window.fixture.scan.gameDate='invalid date')
    await click('refresh')
    await click('page-nexus')
    assert.equal(await page.locator('.mm-result-warning').count(),0)
  })
  await t.test('no-save entry, local search, status, diagnostics and explicit enable/disable', async t=>{
    const {page,mm,click,close,calls,shot,row}=await harness(t,browser)
    assert.equal(await page.locator('.mm-row').count(),8)
    await row('winmm.dll').click()
    assert.match(await page.innerText('.mm-detail'),/可能损坏/)
    await noOverflow(page)
    await shot('library-zh')
    await page.fill('#mm-local','#456')
    assert.equal(await page.locator('.mm-row').count(),1)
    assert.match(await page.innerText('.mm-detail'),/Advanced Weather/)
    await page.fill('#mm-local','custom.asi')
    assert.equal(await row('Custom.asi').count(),1)
    await page.fill('#mm-local','')
    await page.selectOption('#mm-filter','issues')
    assert.equal(await page.locator('.mm-row').count(),3)
    await row('Trails.asi').click()
    assert.equal(await mm('toggle').isDisabled(),true)
    await click('page-logs')
    assert.match(await page.innerText('.mm-loglist'),/Camera\.asi/)
    assert.match(await page.innerText('.mm-loglist'),/Unresolved entry/)
    await shot('diagnostics-zh')
    await page.click('[data-switch]')
    assert.match(await page.innerText('#modal'),/Camera\.asi\.disabled/)
    await close('')
    assert.equal((await calls('modsToggle')).length,0)
    await page.click('[data-switch]')
    await close('yes')
    await click('page-library')
    await page.selectOption('#mm-filter','disabled')
    assert.equal(await page.locator('.mm-row').count(),2)
    await row('Camera.asi').click()
    assert.match(await page.innerText('.mm-detail'),/Camera\.asi\.disabled/)
    await click('toggle');await close('yes')
    assert.equal(await row('Camera.asi').count(),0)
    assert.deepEqual((await calls('modsToggle')).map(x=>[x.key,x.disable,x.digest]),[true,false].map(v=>['bin/Camera.asi',v,'hash:Camera.asi']))
    await page.click('#language')
    await page.getByText('Install file',{exact:true}).waitFor()
    assert.equal((await calls('setLanguage'))[0].value,'en-US')
    for(const viewport of [large,small]){
      await page.setViewportSize(viewport)
      await row('Camera.asi').click()
      await noOverflow(page)
      await shot('library-en-'+viewport.width)
      await click('page-logs');await noOverflow(page);await click('page-library')
    }
  })
  await t.test('DMM titles, unconfirmed alternatives, safe Nexus details and live selection',async t=>{
    const {page,click,close,calls,shot,row}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>Object.assign(window.fixture.scan.items.at(-1),{dmmSource:'DMM',registeredName:'MountainClimates',registeredAuthor:'Sample team'}))
    await click('refresh')
    await noOverflow(page)
    await row('Effects.asi').click()
    await click('match')
    await page.waitForSelector('.mm-matches .mm-portal')
    assert.equal(await page.inputValue('.mm-candidates select'),'0')
    assert.equal((await calls('modsLinkMatches')).length,0)
    await page.selectOption('.mm-candidates select','714')
    await page.waitForSelector('.mm-matches h2:has-text("Mountain Snow")')
    assert.equal(await page.locator('.mm-body em').count(),0)
    assert.match(await page.innerText('.mm-body'),/<em>Plain text<\/em>/)
    await noOverflow(page)
    await page.setViewportSize({width:1440,height:880})
    await shot('dmm-selection')
    await close('ok')
    await page.waitForFunction(()=>window.fixture.calls.some(m=>m.op==='modsLinkMatches'))
    assert.deepEqual((await calls('modsLinkMatches'))[0].choices,[{key:'bin/Effects.asi',modId:714}])
    await row('Effects.asi').click()
    await page.waitForSelector('.mm-linked h2:has-text("Mountain Snow")')
  })
  await t.test('Nexus public search, account linking, files, NXM and preview with cancel and commit',async t=>{
    const {page,click,close,calls,shot,row}=await harness(t,browser,'en-US',small)
    await click('page-nexus')
    await page.fill('#mm-query','Mountain')
    await page.press('#mm-query','Enter')
    await page.waitForSelector('.mm-result')
    await page.waitForSelector('.mm-portal')
    assert.match(await page.innerText('.mm-portal'),/Sample team/)
    await page.click('.mm-gallery-next')
    assert.equal((await calls('modsCover')).at(-1).index,1)
    assert.equal((await calls('modsSearch'))[0].query,'Mountain')
    await click('next');await click('prev')
    await page.selectOption('#mm-sort','downloads')
    assert.deepEqual((await calls('modsSearch')).map(x=>x.page),[1,2,1,1])
    assert.equal((await calls('modsSearch')).at(-1).sort,'downloads')
    await page.click('[data-peek="714"]')
    await page.waitForSelector('.mm-detail h2:has-text("Mountain Snow")')
    assert.equal((await calls('modsDownload')).length,0)
    await noOverflow(page)
    await shot('browse-en')
    await page.click('[data-remote="712"]')
    assert.equal(await page.locator('.mm-file').count(),0)
    assert.match(await page.innerText('.mm-downloads'),/Personal API Key/)
    await page.fill('#mm-query','Draft search')
    await page.evaluate(()=>window.fixture.login='cancel')
    await page.click('.mm-downloads [data-mm="account"]')
    assert.equal((await calls('modsLogin')).length,1)
    assert.equal((await calls('modsFiles')).length,1)
    assert.equal(await page.inputValue('#mm-query'),'Draft search')
    assert.equal(await page.inputValue('#mm-sort'),'downloads')
    assert.equal(await page.locator('dialog[open],.mm-file').count(),0)
    assert.equal((await calls('modsDownload')).length,0)
    await page.evaluate(()=>window.fixture.login='success')
    await page.click('.mm-downloads [data-mm="account"]')
    await page.waitForSelector('#mm-group')
    assert.ok(await page.evaluate(()=>document.querySelector('.mm-detail').getBoundingClientRect().left>document.querySelector('.mm-downloads').getBoundingClientRect().left))
    assert.equal((await calls('modsLogin')).length,2)
    assert.equal((await calls('modsConnect')).length,0)
    assert.equal((await calls('modsFiles')).at(-1).modId,712)
    assert.equal(await page.inputValue('#mm-query'),'Draft search')
    assert.equal(await page.locator('[data-mm="download-783"]').count(),0)
    await noOverflow(page)
    await page.selectOption('#mm-group','82')
    await page.waitForSelector('[data-mm="nxm-782"]')
    await noOverflow(page)
    await shot('nexus-en-small')
    await page.setViewportSize({width:1440,height:880})
    await noOverflow(page)
    await shot('nexus-en')
    await click('nxm-782')
    await page.waitForSelector('.mm-preview')
    assert.match(await page.innerText('#modal'),/bin64\/Mountain\.asi/)
    assert.equal((await calls('modsCommit')).length,0)
    await close('')
    assert.equal((await calls('modsCancel')).length,1)
    await click('download-782')
    await page.waitForSelector('.mm-preview')
    await shot('preview-en')
    await close('yes')
    await row('Mountain.asi').waitFor()
    assert.deepEqual((await calls('modsDownload')).map(x=>[x.modId,x.fileId,x.group,x.useNxm]),[[712,782,'82',true],[712,782,'82',false]])
    assert.equal((await calls('modsCommit'))[0].ticket,'download')
    await click('account')
    assert.match(await page.innerText('#modal'),/SampleUser · Standard/)
    await close('logout')
    assert.equal((await calls('modsDisconnect')).length,1)
    assert.match(await page.innerText('.mm-user'),/Connect Nexus/)
  })
  await t.test('Chinese native sign-in keeps an installed replacement target, filters and file group',async t=>{
    const {page,click,calls,close,row}=await harness(t,browser,'zh-CN',small)
    await page.fill('#mm-local','Camera')
    await page.selectOption('#mm-filter','issues')
    await row('Camera.asi').click()
    await click('versions')
    assert.match(await page.innerText('.mm-downloads'),/个人 API 密钥/)
    assert.equal((await calls('modsFiles')).at(-1).key,'bin/Camera.asi')
    await click('page-library')
    await page.evaluate(()=>window.fixture.premium=true)
    await click('account')
    assert.deepEqual((await calls('modsLogin')).map(m=>m.language),['zh-CN'])
    await page.waitForSelector('#mm-group')
    assert.equal((await calls('modsFiles')).length,2)
    assert.equal((await calls('modsSearch')).length,1)
    await click('page-library')
    assert.equal(await page.inputValue('#mm-local'),'Camera')
    assert.equal(await page.inputValue('#mm-filter'),'issues')
    assert.equal(await row('Camera.asi').getAttribute('aria-pressed'),'true')
    assert.equal((await calls('modsFiles')).length,2)
    await click('page-nexus')
    await page.waitForSelector('#mm-group')
    await page.selectOption('#mm-group','82')
    await page.waitForSelector('[data-mm="download-782"]')
    await click('account')
    assert.match(await page.innerText('#modal'),/SampleUser · Premium/)
    await close('logout')
    assert.equal(await page.locator('.mm-file,#mm-group').count(),0)
    assert.match(await page.innerText('.mm-downloads'),/#321/)
    assert.equal((await calls('modsDisconnect')).length,1)
    await page.evaluate(()=>window.fixture.fileError=true)
    await page.click('.mm-downloads [data-mm="account"]')
    await page.waitForSelector('#modal[open]')
    assert.match(await page.innerText('#modal'),/Could not load file list/)
    await close('ok')
    assert.match(await page.innerText('.mm-user'),/SampleUser/)
    await page.evaluate(()=>window.fixture.fileError=false)
    await click('retry-files')
    await page.waitForSelector('[data-mm="download-782"]')
    assert.equal((await calls('modsLogin')).length,2)
    assert.equal(await page.inputValue('#mm-group'),'82')
    const {modId,key,group}=(await calls('modsFiles')).at(-1)
    assert.deepEqual({modId,key,group},{modId:321,key:'bin/Camera.asi',group:'82'})
    assert.equal((await calls('modsDownload')).length,0)
    await noOverflow(page)
  })
  await t.test('update report and public browse use the same native login, with failure and retry',async t=>{
    const {page,click,calls,close}=await harness(t,browser,'en-US')
    await click('check')
    await close('account')
    assert.equal((await calls('modsLogin')).length,1)
    assert.equal((await calls('modsUpdates')).length,1)
    assert.equal((await calls('modsCommit')).length,0)
    await click('account')
    await close('logout')
    await click('page-nexus')
    await page.fill('#mm-query','Still typing')
    await page.evaluate(()=>window.fixture.login='error')
    await click('account')
    await page.waitForSelector('#modal[open]')
    assert.match(await page.innerText('#modal'),/Could not verify account/)
    await close('ok')
    assert.equal(await page.inputValue('#mm-query'),'Still typing')
    await page.evaluate(()=>window.fixture.login='success')
    await click('account')
    assert.match(await page.innerText('.mm-user'),/SampleUser/)
    assert.equal(await page.inputValue('#mm-query'),'Still typing')
    assert.equal((await calls('modsLogin')).length,3)
    assert.equal((await calls('modsConnect')).length,0)
    assert.equal((await calls('modsDownload')).length,0)
  })
  for(const locale of ['zh-CN','en-US'])await t.test('native sign-in loads the catalog, categories, both orders and every ranking in '+locale,async t=>{
    const {page,click,calls,shot}=await harness(t,browser,locale,small)
    await page.evaluate(()=>window.fixture.partial=true)
    await click('account')
    await page.waitForSelector('.mm-result')
    const last=async()=>(await calls('modsSearch')).at(-1)
    const options=()=>page.locator('#mm-sort option').evaluateAll(nodes=>nodes.map(n=>n.value))
    const request=await last()
    assert.deepEqual([request.query,request.sort,request.direction,request.category,request.page,request.refresh],['','updated','desc','',1,true])
    assert.equal(await page.getAttribute('[data-mm=page-nexus]','aria-pressed'),'true')
    assert.deepEqual(await options(),['updated','downloads','endorsements'])
    assert.match(await page.innerText('.mm-results'),/Environment/)
    assert.match(await page.innerText('.mm-results'),/500/)
    assert.match(await page.innerText('.mm-pagination'),/部分结果|Partial/)
    assert.equal((await calls('modsDetail'))[0].interactive,false)
    await noOverflow(page)
    await shot('catalog-'+locale)
    await page.selectOption('#mm-category','Environment')
    await click('next')
    await click('expand')
    assert.deepEqual([(await last()).expand,(await last()).page,(await last()).category,(await last()).refresh],[true,2,'Environment',false])
    assert.equal(await page.locator('[data-mm=expand]').count(),0)
    await page.selectOption('#mm-category','Tools & Utilities for advanced users')
    assert.equal((await last()).category,'Tools & Utilities for advanced users')
    await noOverflow(page)
    await page.selectOption('#mm-category','Uncategorized')
    assert.equal((await last()).category,'Uncategorized')
    await page.selectOption('#mm-category','*')
    assert.equal((await last()).expand,true)
    assert.equal((await last()).category,'')
    for(const sort of ['downloads','endorsements','updated']){
      await page.selectOption('#mm-sort',sort)
      assert.equal((await last()).sort,sort)
    }
    await page.selectOption('#mm-direction','asc')
    assert.equal((await last()).direction,'asc')
    await page.fill('#mm-query','Mountain')
    assert.deepEqual(await options(),['overall','relevance','downloads'])
    await page.press('#mm-query','Enter')
    assert.equal((await last()).sort,'overall')
    await page.selectOption('#mm-sort','relevance')
    await page.selectOption('#mm-direction','desc')
    assert.deepEqual([(await last()).query,(await last()).sort,(await last()).direction],['Mountain','relevance','desc'])
    await page.selectOption('#mm-sort','downloads')
    assert.equal((await last()).sort,'downloads')
    await click('refresh')
    assert.equal((await last()).refresh,true)
    await page.fill('#mm-query','')
    assert.deepEqual(await options(),['updated','downloads','endorsements'])
    await noOverflow(page)
  })
  await t.test('connecting keeps public search criteria, page and selection, and an active session auto-loads on re-entry',async t=>{
    const {page,click,calls}=await harness(t,browser,'en-US',small)
    await click('page-nexus')
    await page.fill('#mm-query','Mountain')
    await click('search')
    await page.selectOption('#mm-sort','relevance')
    await page.selectOption('#mm-direction','asc')
    await page.selectOption('#mm-category','Environment')
    await click('next')
    await page.click('[data-peek="714"]')
    await click('account')
    await page.waitForSelector('[data-peek="714"][aria-pressed=true]')
    const {page:current,query,sort,direction,category}=(await calls('modsSearch')).at(-1)
    assert.deepEqual([current,query,sort,direction,category],[2,'Mountain','relevance','asc','Environment'])
    const previous=(await calls('modsSearch')).length
    await page.click('#language')
    await page.waitForFunction(n=>window.fixture.calls.filter(m=>m.op==='modsSearch').length>n,previous)
    await page.waitForSelector('.mm-portal')
    assert.equal(await page.getAttribute('[data-mm=page-nexus]','aria-pressed'),'true')
    assert.equal((await calls('modsLogin')).length,1)
    await noOverflow(page)
  })
  await t.test('unconfirmed adult projects never leak fields or trigger native confirmation on automatic selection',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>Object.assign(window.fixture,{adult:true,images:true}))
    const masked=async()=>{
      await page.waitForSelector('.mm-restricted')
      assert.doesNotMatch(await page.locator('body').innerHTML(),/PrivateTitle|PrivateAuthor|PrivateSummary|PrivateDescription/)
      assert.equal(await page.locator('.mm-photo img').count(),0)
    }
    await click('account')
    await masked()
    await noOverflow(page)
    assert.match(await page.innerText('[data-peek="712"]'),/#712.*18\+/s)
    assert.equal((await calls('modsDetail')).length,0)
    assert.equal((await calls('modsCover')).length,0)
    await page.click('[data-remote="712"]')
    await masked()
    assert.equal(await page.locator('dialog[open],.mm-downloads').count(),0)
    await page.click('[data-peek="712"]')
    await masked()
    assert.equal((await calls('modsDetail')).at(-1).interactive,true)
    assert.equal((await calls('modsCover')).length,0)
    await page.evaluate(()=>window.fixture.approve='remember')
    await page.click('.mm-reveal')
    await page.waitForFunction(()=>document.querySelector('.mm-photo img')?.naturalWidth>0)
    assert.match(await page.innerText('.mm-detail'),/PrivateDescription/)
    assert.match(await page.innerText('[data-peek="712"]'),/PrivateTitle/)
    assert.equal((await calls('modsDetail')).at(-1).interactive,true)
    await click('setup')
    await close('reset-adult')
    await masked()
    assert.equal((await calls('modsResetAdult')).length,1)
    assert.equal((await calls('modsSearch')).at(-1).refresh,true)
    assert.equal((await calls('modsDetail')).length,2)
    await click('setup')
    assert.equal(await page.locator('[data-close="reset-adult"]').count(),0)
    await close('')
    await page.evaluate(()=>window.fixture.approve=true)
    await page.click('.mm-reveal')
    await page.waitForSelector('.mm-portal')
    await click('account')
    await close('logout')
    await masked()
    assert.equal((await calls('modsDisconnect')).length,1)
  })
  await t.test('sign-in retracts session-only adult approval without auto-opening a second native prompt',async t=>{
    const {page,click,calls}=await harness(t,browser,'zh-CN',small)
    await page.evaluate(()=>Object.assign(window.fixture,{adult:true,approve:true,images:true}))
    await click('page-nexus')
    await click('search')
    await page.click('.mm-reveal')
    await page.waitForSelector('.mm-portal')
    await page.click('[data-remote="712"]')
    await page.waitForSelector('.mm-downloads')
    const covers=(await calls('modsCover')).length
    await page.click('.mm-downloads [data-mm="account"]')
    await page.waitForSelector('.mm-restricted')
    assert.match(await page.innerText('.mm-downloads'),/#712/)
    assert.doesNotMatch(await page.locator('body').innerHTML(),/PrivateTitle|PrivateAuthor|PrivateSummary|PrivateDescription/)
    assert.equal((await calls('modsDetail')).length,1)
    assert.equal((await calls('modsCover')).length,covers)
    assert.equal((await calls('modsFiles')).length,1)
    await click('page-library')
    await click('page-nexus')
    await page.waitForSelector('.mm-reveal')
    assert.equal((await calls('modsFiles')).length,1)
    await page.click('.mm-reveal')
    await page.waitForSelector('.mm-portal')
    await click('retry-files')
    await page.waitForSelector('#mm-group')
    assert.equal((await calls('modsFiles')).length,2)
  })
  await t.test('a remembered prompt never reuses adult media, files or approval from the previous account',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>Object.assign(window.fixture,{adult:true,approve:'remember',images:true,profile:'Alpha'}))
    await click('account')
    await page.click('.mm-reveal')
    await page.waitForSelector('.mm-portal')
    await page.click('[data-remote="712"]')
    await page.selectOption('#mm-group','82')
    await page.waitForFunction(()=>document.querySelector('.mm-photo img')?.naturalWidth>0)
    assert.match(await page.innerText('.mm-downloads'),/PrivateFileAlpha/)
    assert.match(await page.innerText('.mm-body'),/PrivateDescriptionAlpha/)
    const files=(await calls('modsFiles')).length,images=(await calls('modsCover')).length
    const hidden=async()=>{
      await page.waitForSelector('.mm-restricted')
      assert.doesNotMatch(await page.locator('body').innerHTML(),/PrivateTitle|PrivateDescription|PrivateFile|PrivateSummary|PrivateAuthor/)
      assert.equal(await page.locator('.mm-photo img,.mm-file,#mm-group').count(),0)
      assert.equal((await calls('modsFiles')).length,files)
      assert.equal((await calls('modsCover')).length,images)
      assert.equal((await calls('modsDetail')).length,1)
    }
    await click('account')
    await close('logout')
    assert.equal(await page.evaluate(()=>window.fixture.remember),true)
    await hidden()
    await page.evaluate(()=>Object.assign(window.fixture,{profile:'Beta',withhold:true}))
    await click('account')
    await hidden()
    await click('account')
    await close('logout')
    await hidden()
    await page.evaluate(()=>Object.assign(window.fixture,{profile:'Gamma',withhold:false}))
    await click('account')
    await page.waitForSelector('#mm-group')
    assert.equal(await page.inputValue('#mm-group'),'81')
    assert.equal((await calls('modsFiles')).at(-1).group,'')
    assert.equal((await calls('modsFiles')).length,files+1)
    assert.equal((await calls('modsDetail')).length,1)
    assert.match(await page.innerText('.mm-downloads'),/PrivateFileGamma/)
    assert.match(await page.innerText('.mm-body'),/PrivateDescriptionGamma/)
    assert.doesNotMatch(await page.locator('body').innerHTML(),/Private(?:Title|Description|File)(?:Alpha|Beta)/)
  })
  await t.test('installed and DMM previews separate explicit selection from automatic adult previews',async t=>{
    const {page,click,close,calls,row}=await harness(t,browser,'zh-CN',small)
    await page.evaluate(()=>{
      const f=window.fixture
      f.adult=true
      Object.assign(f.scan.items[2],{nexusId:712,adult:true,locked:true})
      Object.assign(f.scan.items.at(-1),{dmmSource:'DMM',registeredName:'MountainClimates'})
    })
    await click('refresh')
    await page.fill('#mm-local','Camera')
    await page.waitForSelector('.mm-linked .mm-reveal')
    assert.equal((await calls('modsDetail')).length,0)
    await row('Camera.asi').click()
    await page.waitForSelector('.mm-linked .mm-reveal')
    assert.equal((await calls('modsDetail')).at(-1).interactive,true)
    await page.evaluate(()=>window.fixture.cancelOp='modsWebsite')
    await click('website')
    await page.evaluate(()=>window.fixture.cancelOp='modsBind')
    await click('bind')
    await close('ok')
    assert.equal(await row('Camera.asi').getAttribute('aria-pressed'),'true')
    await page.fill('#mm-local','Effects')
    await row('Effects.asi').click()
    await click('match')
    await page.waitForSelector('.mm-matches .mm-reveal')
    assert.match(await page.innerText('.mm-matches .mm-reveal'),/查看成人内容/)
    assert.doesNotMatch(await page.locator('.mm-matches').innerHTML(),/PrivateTitle|PrivateAuthor|PrivateSummary/)
    assert.equal((await calls('modsDetail')).length,1)
    await page.selectOption('.mm-candidates select','712')
    assert.equal((await calls('modsDetail')).at(-1).interactive,true)
    assert.equal(await page.inputValue('.mm-candidates select'),'0')
    assert.equal((await calls('modsCover')).length,0)
    await close('')
    assert.equal((await calls('modsLinkMatches')).length,0)
  })
  await t.test('a cancelled adult enable never displays a success toast and approval unlocks the installed name',async t=>{
    const {page,click,close,calls,row}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>{
      const f=window.fixture
      Object.assign(f,{adult:true,cancelOp:'modsToggle'})
      Object.assign(f.scan.items.find(m=>m.filename==='Color.asi'),{adult:true,nexusId:712})
    })
    await click('refresh')
    await page.fill('#mm-local','Color')
    await page.waitForSelector('.mm-linked .mm-reveal')
    assert.equal((await calls('modsDetail')).length,0)
    assert.match(await row('Color.asi').innerText(),/18\+.*#712/s)
    assert.match(await page.innerText('.mm-title'),/18\+ Confirmation required/)
    await noOverflow(page)
    await click('toggle')
    await close('yes')
    await page.waitForFunction(()=>window.fixture.calls.some(m=>m.op==='modsToggle'))
    assert.equal(await page.isVisible('#toast'),false)
    assert.equal(await page.innerText('#toast'),'')
    assert.equal(await page.innerText('[data-mm=toggle]'),'Enable')
    assert.match(await row('Color.asi').getAttribute('class'),/inactive/)
    await page.evaluate(()=>Object.assign(window.fixture,{approve:'remember',cancelOp:''}))
    await page.click('.mm-linked .mm-reveal')
    await page.waitForSelector('.mm-portal')
    assert.match(await row('Color.asi').innerText(),/18\+.*PrivateTitle/s)
    assert.match(await page.innerText('.mm-title'),/PrivateTitle/)
    assert.doesNotMatch(await page.innerText('.mm-title'),/Confirmation required/)
    await click('refresh')
    assert.match(await row('Color.asi').innerText(),/PrivateTitle/)
    await click('setup')
    await close('reset-adult')
    await page.waitForSelector('.mm-linked .mm-reveal')
    assert.doesNotMatch(await page.locator('body').innerHTML(),/PrivateTitle|PrivateAuthor|PrivateDescription/)
    assert.match(await row('Color.asi').innerText(),/18\+.*#712/s)
  })
  await t.test('declined and null DMM previews stay skipped in mixed batches, approved selections are retained',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'zh-CN',small)
    await page.evaluate(()=>{
      const f=window.fixture
      Object.assign(f,{adult:true,mixed:true})
      for(const name of ['Effects.asi','Color.asi'])Object.assign(f.scan.items.find(m=>m.filename===name),{dmmSource:'DMM',registeredName:name})
    })
    await click('refresh')
    await click('match-all')
    const first=page.locator('[data-match-index="0"] select')
    const other=page.locator('[data-match-index="1"] select')
    for(const cancelOp of ['','modsDetail']){
      await page.evaluate(value=>window.fixture.cancelOp=value,cancelOp)
      await first.selectOption('712')
      await page.waitForSelector('.mm-matches .mm-reveal')
      assert.equal(await first.inputValue(),'0')
      assert.equal(await other.inputValue(),'714')
    }
    await page.evaluate(()=>window.fixture.cancelOp='')
    await close('ok')
    await page.waitForFunction(()=>window.fixture.calls.some(m=>m.op==='modsLinkMatches'))
    assert.deepEqual((await calls('modsLinkMatches'))[0].choices,[{key:'bin/Color.asi',modId:714}])
    assert.equal((await calls('modsDetail')).filter(m=>m.modId===712).length,2)
    await page.evaluate(()=>Object.assign(window.fixture,{mixed:false,approve:true}))
    await click('match-all')
    await first.selectOption('712')
    await page.waitForSelector('.mm-matches .mm-portal')
    assert.equal(await first.inputValue(),'712')
    await close('ok')
    await page.waitForFunction(()=>window.fixture.calls.filter(m=>m.op==='modsLinkMatches').length===2)
    assert.deepEqual((await calls('modsLinkMatches'))[1].choices,[{key:'bin/Effects.asi',modId:712}])
  })
  await t.test('cancelling a native file or download prompt leaves the chosen group and page intact',async t=>{
    const {page,click,calls}=await harness(t,browser,'en-US')
    await click('account')
    await page.click('[data-remote="712"]')
    await page.waitForSelector('#mm-group')
    await page.evaluate(()=>window.fixture.cancelOp='modsFiles')
    await page.selectOption('#mm-group','82')
    assert.equal(await page.inputValue('#mm-group'),'81')
    await page.evaluate(()=>window.fixture.cancelOp='modsDownload')
    await click('download-781')
    assert.equal(await page.locator('dialog[open]').count(),0)
    assert.equal(await page.inputValue('#mm-group'),'81')
    assert.equal((await calls('modsCommit')).length,0)
  })
  await t.test('file gallery is rebound after inspecting another installed mod',async t=>{
    const {page,click,calls,row}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>window.fixture.images=true)
    await click('page-nexus')
    await click('search')
    const image=()=>page.waitForFunction(()=>document.querySelector('.mm-photo img')?.naturalWidth>0)
    await image()
    await page.click('[data-remote="712"]')
    await page.waitForSelector('.mm-downloads')
    await image()
    assert.deepEqual((await calls('modsDetail')).map(m=>m.modId),[712])
    await click('page-library')
    await row('Camera.asi').click()
    await image()
    assert.equal(await page.evaluate(()=>window.fixture.gallery),321)
    await click('page-nexus')
    await page.waitForSelector('.mm-downloads')
    await image()
    await page.click('.mm-gallery-next')
    await image()
    assert.deepEqual((await calls('modsDetail')).map(m=>m.modId),[712,321,712])
    assert.deepEqual((await calls('modsCover')).slice(-2).map(m=>[m.modId,m.index]),[[712,0],[712,1]])
  })
  await t.test('obsolete preview jobs cancel by ID without cancelling a deployment or another preview',async t=>{
    const {page,click,close,calls,row}=await harness(t,browser,'en-US')
    const hold=op=>page.evaluate(op=>window.fixture.holdPreview=op,op)
    const cancelled=async id=>page.waitForFunction(id=>window.fixture.calls.some(m=>m.cancelModJob===id),id)
    await hold('modsDetail')
    await page.evaluate(()=>{
      const field=document.querySelector('#mm-local')
      for(const text of ['Cam','Came','Camer','Camera']){
        field.value=text
        field.dispatchEvent(new Event('input'))
      }
    })
    await page.waitForFunction(()=>window.fixture.calls.some(x=>x.op==='modsDetail'))
    const detail=await calls('modsDetail')
    assert.deepEqual(detail.map(m=>m.modId),[321])
    await click('page-logs')
    await cancelled(detail[0].id)
    await hold('modsCover')
    await click('page-nexus')
    await click('search')
    await page.waitForSelector('.mm-gallery-next')
    const first=(await calls('modsCover')).at(-1)
    await page.click('.mm-gallery-next')
    await cancelled(first.id)
    const second=(await calls('modsCover')).at(-1)
    assert.equal(second.index,1)
    await hold(null)
    await page.click('[data-peek="714"]')
    await cancelled(second.id)
    await page.waitForSelector('.mm-detail h2:has-text("Mountain Snow")')
    assert.equal((await calls('modsCover')).at(-1).modId,714)
    await click('page-library')
    await page.fill('#mm-local','')
    await row('Custom.asi').click()
    await page.waitForSelector('.mm-linked .mm-portal')
    await hold('modsDetail')
    await click('all')
    await page.waitForSelector('.mm-changes')
    const background=(await calls('modsDetail')).at(-1)
    assert.equal(background.modId,456)
    await hold(null)
    await close('yes')
    await cancelled(background.id)
    assert.equal((await calls('modsCancel')).length,0)
    assert.equal((await calls('modsCommit')).at(-1).ticket,'updates')
    assert.equal(await page.locator('#modal[open]').count(),0)
  })
  await t.test('closing a candidate dialog aborts its pending preview even while the dialog remains attached',async t=>{
    const {page,click,close,calls,row}=await harness(t,browser,'en-US')
    await page.evaluate(()=>{
      Object.assign(window.fixture.scan.items.at(-1),{dmmSource:'DMM',registeredName:'MountainClimates'})
      window.fixture.holdPreview='modsDetail'
    })
    await click('refresh')
    await row('Effects.asi').click()
    await click('match')
    await page.waitForSelector('.mm-matches .mm-wait')
    const request=(await calls('modsDetail')).at(-1)
    await close('')
    await page.waitForFunction(id=>window.fixture.calls.some(m=>m.cancelModJob===id),request.id)
    assert.equal((await calls('modsLinkMatches')).length,0)
    assert.equal(await page.locator('#modal[open]').count(),0)
  })
  await t.test('a foreground dialog and the shared WebView queue take priority over a stalled preview',async t=>{
    const {page,click,close,calls,row}=await harness(t,browser,'en-US')
    await page.evaluate(()=>window.fixture.holdPreview='modsDetail')
    await row('Camera.asi').click()
    const first=(await calls('modsDetail')).at(-1)
    await click('setup')
    await page.waitForFunction(id=>window.fixture.calls.some(m=>m.cancelModJob===id),first.id)
    await close('')
    await page.getByRole('button',{name:'Reload preview'}).click()
    const second=(await calls('modsDetail')).at(-1)
    assert.notEqual(first.id,second.id)
    // As in the native request gate, language cannot complete until the older request exits.
    await page.evaluate(id=>window.fixture.languageBlock=id,second.id)
    await page.click('#language')
    await page.getByText('连接 Nexus',{exact:true}).waitFor()
    assert.equal(await page.evaluate(()=>window.fixture.languageBlock),null)
    assert.equal((await calls('modsLogin')).length,0)
  })
  await t.test('batch preview updates both loader and mods, local install and restore require confirmation',async t=>{
    const {page,click,close,calls,shot,row}=await harness(t,browser)
    await click('check')
    await page.waitForSelector('.mm-check')
    assert.equal((await calls('modsCommit')).length,0)
    await close('all')
    await page.waitForSelector('.mm-changes')
    const paths=await page.innerText('.mm-changes')
    assert.match(paths,/winmm\.dll/)
    assert.match(paths,/Custom\.asi/)
    await shot('batch-zh')
    await close('yes')
    assert.match(await row('winmm.dll').innerText(),/10\.1\.4/)
    assert.match(await row('Custom.asi').innerText(),/3\.0\.0/)
    assert.deepEqual((await calls('modsUpdates')).map(x=>x.download),[false,true])
    await click('import')
    assert.equal((await calls('modsCommit')).length,1)
    await close('yes')
    await row('Local.asi').waitFor()
    await click('setup');await close('restore')
    await page.waitForSelector('.mm-changes')
    assert.match(await page.innerText('.mm-changes'),/移除/)
    await close('yes')
    await row('Local.asi').waitFor({state:'detached'})
    assert.deepEqual((await calls('modsCommit')).map(x=>x.ticket),['updates','import','restore'])
  })
  await t.test('catalog progress and cancellation leave the previous category and page intact',async t=>{
    const {page,click,close,calls}=await harness(t,browser,'en-US',small)
    await click('account')
    await click('next')
    await page.waitForSelector('.mm-pagination [data-mm=next]:disabled')
    await page.evaluate(()=>window.fixture.hold='modsSearch')
    await page.selectOption('#mm-category','Gameplay')
    await page.waitForSelector('#mm-progress progress')
    assert.equal(await page.locator('#mm-progress progress').evaluate(n=>n.value),0.2)
    assert.match(await page.innerText('#mm-progress b'),/400 \/ 2,000/)
    await click('stop')
    await close('ok')
    assert.equal(await page.inputValue('#mm-category'),'')
    assert.equal(await page.innerText('.mm-pagination b'),'2')
    assert.match(await page.innerText('.mm-results'),/Mountain Climates/)
    assert.equal((await calls('modsSearch')).at(-1).category,'Gameplay')
    assert.equal((await calls('modsDownload')).length,0)
  })
  await t.test('progress, cancellation, untrusted text and game running lock',async t=>{
    const {page,mm,click,close,calls}=await harness(t,browser,'en-US')
    await page.evaluate(()=>window.fixture.hold='modsUpdates')
    await click('all')
    await page.waitForSelector('#mm-progress progress')
    assert.equal(await page.locator('#mm-progress progress').evaluate(n=>n.value),0.25)
    assert.match(await page.innerText('#mm-progress small'),/4 parallel streams.*16\.0 MiB \/ 32\.0 MiB/)
    await page.evaluate(async()=>{
      await new Promise(resolve=>setTimeout(resolve,450))
      window.fixture.progress({bytes:18874368})
    })
    await page.locator('#mm-progress small').filter({hasText:/iB\/s/}).waitFor()
    await page.evaluate(()=>window.fixture.progress({current:2,bytes:1048576,mode:'single'}))
    await page.locator('#mm-progress small').filter({hasText:'Single stream'}).waitFor()
    assert.doesNotMatch(await page.innerText('#mm-progress small'),/iB\/s/)
    await click('stop')
    await page.waitForSelector('#modal[open]')
    assert.match(await page.innerText('#modal'),/cancelled/)
    await close('ok')
    assert.equal((await calls('modsCommit')).length,0)
    await page.evaluate(()=>{
      const {scan}=window.fixture
      scan.running=true
      scan.items[0].name='<b id="untrusted">Test</b>'
    })
    await click('refresh')
    assert.equal(await page.locator('#untrusted').count(),0)
    assert.match(await page.innerText('.mm-title'),/untrusted/)
    for(const name of ['import','all','update'])assert.equal(await mm(name).isDisabled(),true)
  })
  await t.test('manual association, DMM lock and file changed between preview and commit',async t=>{
    const {page,row,mm,click,close,calls}=await harness(t,browser,'en-US')
    await row('Effects.asi').click()
    await click('bind')
    await page.fill('#mm-source','912')
    await close('ok')
    await page.getByText('Nexus Mods #912').waitFor()
    assert.equal((await calls('modsBind'))[0].key,'bin/Effects.asi')
    await page.evaluate(()=>{window.fixture.scan.dmmRunning=true;window.fixture.changed=true})
    await click('refresh')
    await row('Custom.asi').click()
    for(const name of ['replace','update','toggle'])assert.equal(await mm(name).isDisabled(),true)
    await click('import')
    await close('yes')
    await page.locator('#modal[open] [data-close="ok"]').waitFor()
    assert.match(await page.innerText('#modal'),/changed since preview/)
    assert.equal((await calls('modsCancel')).length,1)
    await close('ok')
    assert.equal(await row('Local.asi').count(),0)
  })
  await t.test('empty library and logs, installing ASI Loader requires explicit approval',async t=>{
    const {page,row,click,close,calls}=await harness(t,browser,'en-US',small)
    await page.evaluate(()=>Object.assign(window.fixture.scan,{items:[],logs:[],otherErrors:[],dmm:null}))
    await click('refresh')
    await page.getByText('No mods detected').waitFor()
    await noOverflow(page)
    await click('page-logs')
    assert.match(await page.innerText('.mm-loglist'),/No readable logs/)
    await click('page-library')
    await click('setup')
    assert.equal(await page.isDisabled('[data-close="restore"]'),true)
    await close('auto')
    await click('loader')
    await page.waitForSelector('.mm-preview')
    assert.match(await page.innerText('.mm-preview'),/winmm\.dll/)
    assert.equal((await calls('modsCommit')).length,0)
    await close('yes')
    await row('winmm.dll').waitFor()
    assert.equal((await calls('modsCommit'))[0].ticket,'loader')
  })
})
