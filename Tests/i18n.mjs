import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'

globalThis.document = {documentElement:{}}
const store = new Map()
globalThis.localStorage = {getItem:key=>store.get(key),setItem:(key,value)=>store.set(key,value)}
globalThis.pywelLanguage = 'zh-CN'
const {englishView,english,locale,setLocale,t} = await import('../ui/i18n.js')
const load = name => JSON.parse(readFileSync(new URL('../catalog/'+name+'.json', import.meta.url)))

test('research, trading and occupation catalogs preserve IDs and references', () => {
  const trees=Object.values(load('research')), posts=Object.values(load('royal'))
  const zh=load('knowledge'), en=load('knowledge-en'), items=load('items')
  assert.ok(trees.length>=6 && trees.flatMap(r=>r.Projects).length>=44)
  for(const tree of trees){
    const previous=new Set([0])
    assert.ok(zh[tree.Location]&&en[tree.Location])
    for(const p of tree.Projects){
      assert.ok(previous.has(p.Parent)&&!previous.has(p.Key))
      assert.ok(p.Description&&p.DescriptionEn&&[p.Key,...p.Clues].every(k=>zh[k]&&en[k]))
      previous.add(p.Key)
    }
  }
  assert.equal(posts.length,4)
  for(const post of posts){
    assert.ok(post.name&&post.en&&post.goods.length>0)
    for(const g of post.goods)assert.ok(g.name&&g.en&&items[g.key]&&g.amounts.length&&g.amounts.every(n=>n>0))
  }
  const places=Object.values(load('strongholds'))
  assert.ok(places.some(r=>r.ruin)&&places.some(r=>r.occupation))
  assert.ok(places.every(r=>zh[r.knowledge]&&en[r.knowledge]))
})

test('Kuku tree uses all six journal categories, verified ingredients and bilingual text', () => {
  const book=load('kuku'),groups=load('knowledge-groups').groups,items=load('items')
  assert.deepEqual(new Set(Object.keys(book).map(Number)),new Set(groups[145].members))
  assert.equal(Object.keys(book).length,31)
  assert.equal(Object.values(book).filter(row=>row.parent===1000083).length,5)
  for(const [k,row] of Object.entries(book)){
    assert.ok(groups[row.group].members.includes(Number(k)))
    assert.ok(!row.item||items[row.item])
    assert.ok(row.description&&row.descriptionEn&&!/[{}]/.test(row.description+row.descriptionEn))
    if(+k===1000083)assert.equal(row.parent,0)
    else assert.ok(row.parent===1000083||book[row.parent]?.parent===1000083)
  }
  assert.equal(book[1003311].parent,1002246)
  assert.equal(book[1004342].parent,1004148)
})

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
