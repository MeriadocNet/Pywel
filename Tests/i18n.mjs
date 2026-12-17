import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'

globalThis.document = {documentElement:{}}
const store = new Map()
globalThis.localStorage = {getItem:key=>store.get(key),setItem:(key,value)=>store.set(key,value)}
globalThis.pywelLanguage = 'zh-CN'
const {englishView,english,locale,setLocale,t} = await import('../ui/i18n.js')
const load = name => JSON.parse(readFileSync(new URL('../catalog/'+name+'.json', import.meta.url)))

test('locale switching updates the document and persists without changing data', async () => {
  assert.equal(t('中文','English'),'中文')
  setLocale('en-US')
  assert.ok(english())
  assert.equal(document.documentElement.lang,locale())
  assert.equal(t('中文','English'),'English')
  assert.throws(()=>setLocale('unsupported'))
  delete globalThis.pywelLanguage
  assert.equal((await import('../ui/i18n.js?reload')).locale(),'en-US')
  setLocale('zh-CN')
  assert.equal(locale(),'zh-CN')
})

test('translated catalogs use the same game keys and preserve original names', () => {
  for(const name of ['items','quests','missions','knowledge','stages']){
    const zh=load(name), before=JSON.stringify(zh)
    const en=['knowledge','stages'].includes(name) ? load(name+'-en') : englishView(name,zh)
    assert.deepEqual(Object.keys(en),Object.keys(zh))
    assert.equal(JSON.stringify(zh)===before,true)
    for(const row of Object.values(en)){
      const display=typeof row==='string'?row:[row.name,row.category,row.description,row.chapter].join(' ')
      assert.doesNotMatch(display,/\p{Script=Han}/u)
    }
  }
})

test('knowledge groups and all three skill trees retain their structure',()=>{
  const zh=load('knowledge-groups'), en=englishView('knowledge-groups',zh)
  assert.deepEqual(en.paths,zh.paths)
  for (const group of Object.values(en.groups)) assert.doesNotMatch(group.name,/\p{Script=Han}/u)
  const source=load('skill-tree'), translated=englishView('skill-tree',source)
  assert.deepEqual(translated.characters.map(c=>c.name),['Kliff','Oongka','Damiane'])
  for (const [id,s] of Object.entries(translated.skills)){
    assert.equal(s.key,source.skills[id].key)
    for (const l of s.levels){
      assert.doesNotMatch([s.name,s.group,l.title,l.description].join(' '),/\p{Script=Han}/u)
      assert.deepEqual(l.routes,source.skills[id].levels[l.level-1].routes)
    }
  }
})
