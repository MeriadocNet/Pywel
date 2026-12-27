// Optional local WebView test. Run node --test Tests/backup-list-ui.mjs with
// playwright-core and Microsoft Edge. All saves and responses are in memory.
import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFile} from 'node:fs/promises'
import {createRequire} from 'node:module'

let chromium
try{({chromium}=createRequire(import.meta.url)('playwright-core'))}
catch(e){if(e.code!=='MODULE_NOT_FOUND')throw e}

function mockHost(locale){
  window.pywelLanguage=locale
  const profiles=['profile-A','profile-B']
  const entries=Array.from({length:55},(_,i)=>{
    const originId=i===0?0:100+i%9
    return {token:'backup-token-'+i,reference:'display-'+i,name:'slot'+originId,originId,profile:i===2?'':profiles[i%2],
      kind:i===2?'legacy':i%2?'editor':'reward',current:i===0,interrupted:i===3,issue:i===4?'Broken metadata':null,
      savedAt:'2026-12-18 20:'+String(58-i).padStart(2,'0')+':57',gameDate:'2026-12-15 15:41:02',
      title:i===0?'Original':i===2?'Old snapshot':'<b id="bad">Backup</b> '+i,quest:1,mission:1,size:4589203}
  })
  const targets=[0,1,2,100,101,102,103,104,105,106,107,108].map((id,i)=>({
    id,name:'slot'+id,occupied:i%3!==1,issue:id===108?'Locked':null,current:id===0,
    gameDate:'2026-12-17 15:41:02',title:'Existing save with a long player-defined title',quest:1,mission:1,size:4554000
  }))
  // The physical order must not leak into tokens, destination IDs or chronological order.
  const fixture=window.fixture={entries:[...entries.slice(12),...entries.slice(0,12)],profiles,calls:[],unknown:[],running:false}
  const listeners=[]
  const send=data=>queueMicrotask(()=>listeners.forEach(fn=>fn({data:structuredClone(data)})))
  window.chrome??={}
  window.chrome.webview={
    addEventListener(type,fn){if(type==='message')listeners.push(fn)},
    postMessage(m){
      fixture.calls.push(m)
      const id=m.id
      switch(m.op){
        case 'config':return send({id,reply:{}})
        case 'init':return send(window.interruptedInit?{id,error:'Interrupted initial save. Open Backups.'}:{id,reply:null})
        case 'modsScan':return send({id,reply:{scan:{items:[],otherErrors:[],logs:[],game:'Game folder'}}})
        case 'backupStatus':return send({id,reply:{running:fixture.running,dirty:!!fixture.dirty}})
        case 'backups':return send({id,reply:['backups\\2026-12-18_20-58-57']})
        case 'backupList':return send({id,reply:{profiles,entries:fixture.entries,running:fixture.running}})
        case 'backupTargets':{
          const entry=entries.find(e=>e.token===m.token)
          if(!entry||!profiles.includes(m.profile)||(entry.profile&&m.profile!==entry.profile)){
            fixture.unknown.push(m)
            return send({id,error:'Wrong profile'})
          }
          const reply={ticket:m.token+'-'+m.profile,targets:[...targets].reverse(),running:fixture.running}
          if(m.token===fixture.hold)fixture.resume=()=>send({id,reply})
          else send({id,reply})
          return
        }
        case 'backupWrite':{
          if(fixture.changed)return send({id,error:'Destination changed'})
          const created=!targets.find(s=>s.id===m.slot).occupied
          const file={name:'slot'+m.slot,path:'fixture/save.save',gameDate:'2026-12-15 15:41:02'}
          const data={file,gameDate:file.gameDate,days:1,time:'12:00',used:3,capacity:50,version:'test',revision:7}
          return send({id,reply:{data:fixture.warning?null:data,warning:fixture.warning,folder:'fixture/slot'+m.slot,
            backup:created?null:'previous-copy',created}})
        }
        default:fixture.unknown.push(m);send({id,error:'Unexpected request'})
      }
    }
  }
}

async function openPage(t,browser,locale,interruptedInit=false){
  const ctx=await browser.newContext({viewport:{width:964,height:610},locale,offline:true,serviceWorkers:'block'})
  const errors=[]
  await ctx.addInitScript(mockHost,locale)
  if(interruptedInit)await ctx.addInitScript(()=>{window.interruptedInit=true})
  await ctx.route('**/*',async route=>{
    const {origin,pathname}=new URL(route.request().url())
    if(origin==='https://catalog.pywel.local'&&/^\/(quests|missions)\.json$/.test(pathname))
      return route.fulfill({json:{}})
    if(origin==='https://pywel.local'&&/^\/(?:index\.html|[a-z0-9.-]+\.(?:css|js))$/i.test(pathname)){
      const contentType=pathname.endsWith('.js')?'application/javascript':pathname.endsWith('.css')?'text/css':'text/html'
      return route.fulfill({contentType,body:await readFile(new URL('../ui'+pathname,import.meta.url))})
    }
    if(!['/CrimsonDesert.ico','/favicon.ico'].includes(pathname))errors.push(origin+pathname)
    return route.abort()
  })
  const page=await ctx.newPage()
  t.after(async()=>{
    const unknown=await page.evaluate(()=>window.fixture.unknown)
    await ctx.close()
    assert.deepEqual({errors,unknown},{errors:[],unknown:[]})
  })
  page.setDefaultTimeout(7000)
  page.on('pageerror',e=>errors.push(String(e)))
  await page.goto('https://pywel.local/index.html')
  await page.waitForSelector('#open-mods')
  assert.equal(await page.locator('link[href="backup-list.css"]').count(),1)
  const start=async (doc=null)=>{
    await page.evaluate(async doc=>{
      const {state}=await import('./app.js')
      state.doc=doc
      const {backupList}=await import('./backup-list.js')
      window.pending=backupList()
    },doc)
    await page.waitForSelector('#backup-search')
  }
  const command=cmd=>page.locator('#backup-picker [data-cmd="'+cmd+'"]').first()
  const click=cmd=>command(cmd).click()
  const row=i=>page.click('#backup-picker [data-backup="'+i+'"]')
  const slot=id=>page.locator('#backup-picker [data-id="'+id+'"]')
  const confirm=yes=>page.click('#modal[open] [data-close="'+(yes?'yes':'')+'"]')
  const done=()=>page.evaluate(()=>window.pending)
  const writes=()=>page.evaluate(()=>window.fixture.calls.filter(m=>m.op==='backupWrite'))
  const checkSize=async()=>{
    const clipped=await page.evaluate(()=>[...document.querySelectorAll(
      '#backup-picker,.bp-shell,.bp-content,.bp-filters,.bp-body,.bp-source,.bp-list,.bp-scroll,.bp-detail,.bp-grid,.bp-header,.bp-footer,.bp-row,#modal[open]'
    )].filter(e=>e.scrollWidth>e.clientWidth+2).map(e=>e.className||e.id))
    assert.deepEqual(clipped,[])
  }
  return {page,start,click,command,row,slot,confirm,done,writes,checkSize}
}

test('offline backup list', {skip:!chromium&&'Needs playwright-core and Microsoft Edge'},async t=>{
  let browser
  try{browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']})}
  catch(e){if(/not found|doesn.t exist|not installed/i.test(e.message))return t.skip('Needs Microsoft Edge');throw e}
  t.after(()=>browser.close())
  await t.test('source profile, scrolling, timestamps, filters and original autosave warning',async t=>{
    const {page,start,command,click,row,confirm,done,writes,checkSize}=await openPage(t,browser,'zh-CN')
    await start()
    assert.equal(await command('guard').count(),0)
    assert.equal(await command('current').count(),0)
    assert.equal(await page.locator('.bp-row').count(),55)
    assert.ok(await page.locator('.bp-scroll').evaluate(e=>e.scrollHeight>e.clientHeight))
    assert.equal(await page.locator('#bad,#backup-account').count(),0)
    const text=await page.innerText('.bp-detail')
    assert.match(text,/2026-12-18 20:58:57/)
    assert.match(text,/2026-12-15 15:41:02/)
    assert.match(await page.locator('.bp-row').first().innerText(),/Original/)
    assert.match(await page.locator('.bp-row').last().innerText(),/20:04:57/)
    await checkSize()
    await page.selectOption('#backup-profile','profile-A')
    await page.selectOption('#backup-slot','0')
    assert.equal(await page.locator('.bp-row').count(),1)
    await page.selectOption('#backup-profile','')
    await page.selectOption('#backup-slot','')
    await page.fill('#backup-search','no match')
    assert.equal(await page.locator('.bp-row').count(),0)
    await page.fill('#backup-search','')
    await page.selectOption('#backup-kind','legacy')
    assert.match(await page.innerText('.bp-detail'),/旧版整库/)
    assert.match(await page.innerText('.bp-detail'),/空的手动槽位/)
    await page.selectOption('#backup-kind','')
    await row(3)
    await page.locator('.bp-status').filter({hasText:'上次写入中断'}).waitFor()
    assert.match(await page.innerText('.bp-detail'),/中断前备份/)
    assert.ok(await command('origin').isEnabled())
    await row(4)
    assert.ok(await command('targets').isDisabled())
    assert.match(await page.innerText('.bp-detail'),/Broken metadata/)
    await row(0)
    await click('origin')
    assert.match(await page.innerText('#modal'),/覆盖原槽位/)
    assert.match(await page.innerText('#modal'),/自动保存/)
    assert.match(await page.innerText('#modal'),/自动备份/)
    await checkSize()
    await confirm(false)
    assert.equal((await writes()).length,0)
    await click('origin')
    await confirm(true)
    assert.equal((await done()).created,false)
    const [message]=await writes()
    assert.equal(message.ticket,'backup-token-0-profile-A')
    assert.equal(message.slot,0)
    assert.deepEqual(Object.keys(message).sort(),['id','language','op','slot','ticket'])
  })
  await t.test('legacy backup requires an explicit profile and empty manual slot, old replies cannot change its ticket',async t=>{
    const {page,start,click,command,row,slot,confirm,done,writes,checkSize}=await openPage(t,browser,'en-US')
    await start()
    await page.evaluate(()=>window.fixture.hold='backup-token-1')
    await row(1)
    await page.selectOption('#backup-kind','legacy')
    assert.equal(await page.locator('.bp-row').count(),1)
    assert.match(await page.innerText('.bp-detail'),/Legacy snapshot/)
    assert.match(await page.innerText('.bp-detail'),/empty manual slot/)
    assert.equal(await command('origin').count(),0)
    assert.ok(await command('targets').isDisabled())
    assert.equal(await page.inputValue('#backup-account'),'')
    await page.selectOption('#backup-account','profile-B')
    await click('targets')
    assert.match(await page.innerText('.bp-hint'),/Only empty manual slots/)
    assert.equal(await page.locator('.bp-card').count(),12)
    for(const id of [0,1,2,100,108])assert.ok(await slot(id).isDisabled())
    assert.ok(await command('write').isDisabled())
    await slot(101).click()
    await checkSize()
    await page.setViewportSize({width:1920,height:1080})
    await checkSize()
    await page.evaluate(()=>window.fixture.resume())
    await click('write')
    assert.match(await page.innerText('#modal'),/empty slot/)
    assert.match(await page.innerText('#modal'),/Only empty manual slots/)
    await confirm(false)
    assert.equal((await writes()).length,0)
    await click('back')
    assert.equal(await page.inputValue('#backup-account'),'profile-B')
    await click('targets');await slot(101).click();await click('write');await confirm(true)
    assert.equal((await done()).created,true)
    const [message]=await writes()
    assert.equal(message.ticket,'backup-token-2-profile-B')
    assert.equal(message.slot,101)
  })
  await t.test('refresh keeps a row across token rotation, never silently selects a substitute',async t=>{
    const {page,start,command,click,row,confirm,done,writes}=await openPage(t,browser,'en-US')
    await start({dirty:false})
    await row(3)
    await page.locator('.bp-status').filter({hasText:'A write was interrupted'}).waitFor()
    await page.evaluate(()=>{for(const e of window.fixture.entries)e.token+='-fresh'})
    await click('refresh')
    await page.waitForSelector('[data-backup="3"][aria-pressed="true"]')
    await click('origin')
    await confirm(false)
    assert.equal((await writes()).length,0)
    await page.evaluate(()=>{window.fixture.entries=window.fixture.entries.filter(e=>e.reference!=='display-3')})
    await click('refresh')
    await page.getByText('Backup changed or removed').waitFor()
    assert.equal(await page.locator('[data-backup][aria-pressed="true"]').count(),0)
    assert.ok(await command('targets').isDisabled())
    await row(1)
    await click('origin')
    await confirm(true)
    await done()
    assert.equal((await writes())[0].ticket,'backup-token-1-fresh-profile-B')
  })
  await t.test('pending edits and running game block writes, failed restore refreshes without closing the list',async t=>{
    const {page,start,command,click,slot,confirm,done,writes}=await openPage(t,browser,'en-US')
    await start({dirty:true})
    assert.ok(await command('current').isDisabled())
    assert.ok(await command('origin').isDisabled())
    assert.ok(await command('targets').isDisabled())
    await click('guard')
    assert.equal(await done(),'guard')
    await page.evaluate(()=>window.fixture.running=true)
    await start({dirty:false})
    assert.ok(await command('current').isDisabled())
    assert.ok(await command('targets').isDisabled())
    assert.match(await page.innerText('.bp-detail'),/game is running/)
    await page.evaluate(()=>{window.fixture.running=false;window.fixture.changed=true})
    await click('refresh')
    await click('targets')
    await slot(102).click()
    await click('write')
    assert.match(await page.innerText('#modal'),/Replace a different save/)
    assert.match(await page.innerText('#modal'),/original slot stays unchanged/)
    await confirm(true)
    await page.getByText('Destination changed').waitFor()
    await page.click('#modal[open] [data-close="ok"]')
    await page.waitForSelector('#backup-search')
    await page.evaluate(()=>window.fixture.changed=false)
    await page.click('[data-backup="1"]')
    await click('origin')
    assert.match(await page.innerText('#modal'),/empty original slot/)
    await confirm(true)
    const restored=await done()
    assert.equal(restored.restoredToSource,true)
    assert.equal(restored.created,true)
    assert.deepEqual((await writes()).map(m=>[m.slot,m.ticket]),[[102,'backup-token-0-profile-A'],[101,'backup-token-1-profile-B']])
    await page.evaluate(()=>window.fixture.entries=[])
    await start()
    assert.match(await page.innerText('.bp-list'),/No backups yet/)
    assert.ok(await command('targets').isDisabled())
    await click('close')
    assert.equal(await done(),null)
  })
  await t.test('a failed startup save still lets the user find the complete copy from the footer',async t=>{
    const {page,command,row,click,confirm,writes}=await openPage(t,browser,'en-US',true)
    await page.getByText('Interrupted initial save. Open Backups.').waitFor()
    await page.click('#modal[open] [data-close="ok"]')
    await page.click('#foot #backups')
    await row(3)
    await page.locator('.bp-status').filter({hasText:'A write was interrupted'}).waitFor()
    assert.match(await page.innerText('.bp-detail'),/Before interruption/)
    assert.ok(await command('origin').isEnabled())
    await click('origin')
    await confirm(false)
    await click('close')
    assert.deepEqual(await writes(),[])
  })
  await t.test('no-save footer reports committed files even if opening failed, with no stale editor left',async t=>{
    const {page,click,confirm,writes}=await openPage(t,browser,'zh-CN')
    await page.evaluate(()=>window.fixture.warning='Unable to reopen <b id="bad">save</b>')
    await page.click('#foot #backups')
    await click('origin')
    await confirm(true)
    await page.getByText('存档已写入，未能自动打开').waitFor()
    const body=await page.innerText('#modal')
    assert.match(body,/Unable to reopen/)
    assert.match(body,/无需再次恢复/)
    assert.match(body,/previous-copy/)
    assert.equal(await page.locator('#bad').count(),0)
    await page.click('#modal[open] [data-close=""]')
    assert.equal(await page.evaluate(async()=> (await import('./app.js')).state.doc),null)
    for(const control of ['#commit','#save-new','#export','[data-tab="bag"]'])assert.ok(await page.isDisabled(control))
    assert.equal((await writes()).length,1)
  })
  await t.test('footer switches to the restored document, checks current-file state twice and drops stale controls on reopen failure',async t=>{
    const {page,click,confirm,slot,writes}=await openPage(t,browser,'en-US')
    await page.click('#open-mods')
    await page.waitForSelector('.mm')
    await page.click('#foot #backups')
    await click('targets')
    await slot(101).click()
    await click('write')
    assert.match(await page.innerText('#modal'),/Create a save in an empty slot/)
    await confirm(true)
    await page.getByText('Created save from backup').waitFor()
    await page.click('#modal[open] [data-close=""]')
    assert.match(await page.innerText('#foot .slot'),/Manual Save 02/)
    assert.ok(await page.isEnabled('#export'))
    await page.click('#foot #backups')
    await page.evaluate(()=>window.fixture.dirty=true)
    await click('current')
    await page.getByText('Cannot restore now').waitFor()
    assert.match(await page.innerText('#modal'),/pending edits/)
    await page.click('#modal[open] [data-close="ok"]')
    assert.equal(await page.evaluate(()=>window.fixture.calls.filter(m=>m.op==='backups').length),0)
    await page.evaluate(()=>window.fixture.dirty=false)
    await page.click('#foot #backups')
    await click('current')
    await page.waitForSelector('#modal[open] .choice')
    await page.evaluate(()=>window.fixture.running=true)
    await page.click('#modal[open] .choice')
    await page.getByText('Cannot restore now').waitFor()
    assert.match(await page.innerText('#modal'),/game is running/)
    await page.click('#modal[open] [data-close="ok"]')
    assert.equal(await page.evaluate(()=>window.fixture.calls.filter(m=>m.op==='restore').length),0)
    await page.evaluate(()=>{window.fixture.running=false;window.fixture.warning='Test warning'})
    await page.click('#foot #backups')
    await click('origin')
    await confirm(true)
    await page.getByText('Save written but could not be opened').waitFor()
    await page.click('#modal[open] [data-close=""]')
    assert.ok(await page.isDisabled('#export'))
    assert.ok(await page.isDisabled('#save-new'))
    assert.ok(await page.isVisible('#open-mods'))
    assert.equal(await page.evaluate(async()=> (await import('./app.js')).state.doc),null)
    assert.equal((await writes()).length,2)
  })
})
