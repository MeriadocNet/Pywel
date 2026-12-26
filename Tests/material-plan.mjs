import {test} from 'node:test'
import assert from 'node:assert/strict'
import {existsSync,readFileSync} from 'node:fs'
import {defaultMaterials,planMaterials} from '../ui/material-plan.js'

const read = path => JSON.parse(readFileSync(new URL(path,import.meta.url),'utf8'))
const manuals = read('../catalog/craft-manuals.json')
const arrow = manuals[10001].options.find(r => r.recipeId === 1)
const normal = (...keys) => ({itemAccess:Object.fromEntries(keys.map(key => [key,'normal'])),storyItems:[],rewards:{}})
const item = (key,quantity,bag=2,source='Inventory') => ({key,quantity:String(quantity),bag,source})

test('arrow batches count only Inventory bag 2, summing string amounts across records',()=>{
  const inventory = [item(710001,2),item(710001,3),item(720001,18,8),item(720001,20,13),
    item(720001,7,2,'Equipment'),item(720001,2,2,'Vendor'),item(720001,8,2,'Mercenary')]
  const config = normal(710001,720001)
  const choices = defaultMaterials(arrow,21,inventory,config)
  assert.deepEqual(choices,[710001,720001])
  assert.deepEqual(planMaterials(arrow,choices,21,inventory,config),{
    rows:[
      {key:710001,required:105,held:5,missing:100,blocked:false},
      {key:720001,required:21,held:0,missing:21,blocked:false}
    ],missing:121,blocked:false
  })
})

test('combine repeated keys before subtracting stock and reserve fixed inputs before groups',()=>{
  const recipe = {inputs:[{quantity:2,choices:[10,20]},{quantity:3,choices:[10]}]}
  const inventory = [item(10,7),item(20,3)]
  const config = normal(10,20)
  assert.deepEqual(defaultMaterials(recipe,2,inventory,config),[20,10])
  assert.deepEqual(planMaterials(recipe,[10,10],2,inventory,config),{
    rows:[{key:10,required:10,held:7,missing:3,blocked:false}],missing:3,blocked:false
  })
  assert.equal(planMaterials(recipe,[20,10],2,inventory,config).missing,1)
})

test('risk blocks only missing items, including story and reward keys with normal access',()=>{
  const keys = [1,2,3,4,5]
  const config = {itemAccess:{1:'normal',2:'normal',3:'experimental',4:'normal'},storyItems:[2],rewards:{4:'deluxe'}}
  const recipe = {inputs:keys.map(key => ({quantity:2,choices:[key]}))}
  const first = planMaterials(recipe,keys,1,keys.map(key => item(key,1)),config)
  assert.deepEqual(first.rows.map(row => row.blocked),[false,true,true,true,true])
  assert.equal(first.missing,5)
  assert.equal(first.blocked,true)
  const second = planMaterials(recipe,keys,1,keys.slice(1).map(key => item(key,2)),config)
  assert.equal(second.blocked,false)
  assert.equal(second.missing,2)
})

test('fish choice uses existing stock, avoids unsafe shortages and keeps catalog order for ties',()=>{
  const fish = manuals[15008].options.find(r => r.recipeId === 395)
  const [story,reward,a,b] = fish.inputs[1].choices
  const config = {...normal(752001,story,reward,a,b),storyItems:[story],rewards:{[reward]:'scout'}}
  const choose = (copies,inventory) => defaultMaterials(fish,copies,inventory,config)
  assert.deepEqual(choose(1,[]),[752001,a])
  const inventory = [item(story,8),item(reward,7),item(a,20,8),item(b,3)]
  assert.deepEqual(choose(1,inventory),[752001,b])
  assert.deepEqual(choose(5,inventory),[752001,story])
  assert.deepEqual(choose(10,inventory),[752001,b])
  assert.equal(planMaterials(fish,[752001,reward],10,inventory,config).blocked,true)
})

test('large quantities remain exact and excess never offsets another ingredient',()=>{
  const held = 9007199254740993n
  const plan = planMaterials(arrow,[710001,720001],100,[item(710001,held),item(710001,2)],normal(710001,720001))
  assert.equal(plan.rows[0].held,held + 2n)
  assert.equal(plan.rows[0].missing,0)
  assert.equal(plan.missing,100)
  assert.equal(plan.blocked,false)
})

test('reject invalid batches, mismatched choices and keys outside a recipe group',()=>{
  const keys = [710001,720001], config = normal(...keys)
  for (const copies of [0,101,-1,1.5,'2',NaN]) {
    assert.throws(()=>defaultMaterials(arrow,copies,[],config),RangeError)
    assert.throws(()=>planMaterials(arrow,keys,copies,[],config),RangeError)
  }
  for (const choices of [[710001],[...keys,720001],[720001,710001],['710001',720001]])
    assert.throws(()=>planMaterials(arrow,choices,1,[],config),RangeError)
  const fish = manuals[15008].options.find(r => r.recipeId === 395)
  assert.throws(()=>planMaterials(fish,[752001,710001],1,[],config),RangeError)
})

for (const base of ['catalog','expansion/catalog']) {
  const path = '../'+base+'/craft-manuals.json'
  if (!existsSync(new URL(path,import.meta.url))) continue
  test(base+' manuals produce valid defaults and zero shortages when restocked',()=>{
    const recipes = Object.values(read(path)).flatMap(m => m.options || [])
    assert.ok(recipes.length)
    for (const recipe of recipes) {
      const config = normal(...recipe.inputs.flatMap(input => input.choices))
      const choices = defaultMaterials(recipe,100,[],config)
      const first = planMaterials(recipe,choices,100,[],config)
      assert.equal(first.blocked,false)
      assert.equal(first.missing,recipe.inputs.reduce((n,r)=>n + r.quantity * 100,0))
      const inventory = first.rows.map(row => item(row.key,row.required))
      const full = planMaterials(recipe,choices,100,inventory,config)
      assert.equal(full.missing,0)
      assert.equal(full.blocked,false)
    }
  })
}
