import { kinds } from './npc-groups.js'

const norm=x=>String(x??'').normalize('NFKC').toLowerCase().replace(/[\s_\-’']/g,'')
const groupOrder=Object.keys(kinds).filter(Boolean)
export const npcIdentity=({key,instance,playable})=>[key,instance||0,playable||0].join('/')
export function relationshipIndex(data,catalog,people,knowledge,en=false,extras={},trees=[]){
  const rows=[],seen=new Set(),protectedKeys=new Set(data.rewardOnly)
  const topics=new Map((data.topics||[]).map(r=>[r.key,r]))
  const title=key=>(en&&people[key]?.en)||people[key]?.name||people[key]?.en||'#'+key
  function add(r,source){
    const key=r.key,profile=catalog[key]??extras[key]
    const name=title(key),player=r.playable?title(r.playable):''
    const groups=profile?.groups||['other'],code=profile?.code||''
    const journalIds=[...new Set(profile?.journal||[])]
    const journal=[...new Set(journalIds.map(k=>knowledge[k]).filter(Boolean))]
    const paths=trees.flatMap(tree=>journalIds.map(k=>(tree.paths[k]||[]).map(i=>tree.groups[i])).filter(p=>p.length))
    const locations=[...new Set(paths.map(p=>p[1]?.name).filter(Boolean))]
    const aliases=paths.flat().flatMap(g=>[g.name,g.en,g.zh]).filter(Boolean)
    const labels=[people[key]?.name,people[key]?.en,...journal].filter(Boolean).map(norm)
    const index=[key,...labels,...aliases,code,player,...groups.flatMap(g=>kinds[g]||[])].map(norm).join('|')
    rows.push({...r,topics:r.playable?null:topics.get(key),name,player,code,source,labels,journal,journalIds,locations,groups,index,identity:npcIdentity(r)})
  }
  for(const r of data.rows){
    if(!r.playable)seen.add(r.key)
    add(r,r.playable?'bond':r.instance?'field':'global')
  }
  for(const [raw,p] of Object.entries(catalog)){
    const key=Number(raw)
    if(seen.has(key))continue
    const source=protectedKeys.has(key)?'protected':p.shared?'new':'waiting'
    add({key,instance:0,playable:0,editable:source==='new'&&data.canCreate,value:null,daily:[],copies:[]},source)
  }
  const rank={global:0,bond:1,field:2,new:3,waiting:4,protected:5}
  return rows.sort((a,b)=>rank[a.source]-rank[b.source]||
    groupOrder.indexOf(a.groups[0])-groupOrder.indexOf(b.groups[0])||a.key-b.key||
    a.instance-b.instance||a.playable-b.playable)
}

export function matchRelationships(rows,filter,presets={}){
  const query=filter.q.trim().normalize('NFKC')
  const words=query.split(/\s+/).filter(Boolean)
  const tests=words.map(part=>/^#\d+$/.test(part)?r=>r.key===Number(part.slice(1)):
    /^k#\d+$/i.test(part)?r=>r.journalIds.includes(Number(part.slice(2))):
    /^@\d+$/.test(part)?r=>r.instance===Number(part.slice(1))||r.copies?.includes(Number(part.slice(1))):
    r=>r.index.includes(norm(part)))
  const selected=rows.filter(r=>{
    if(filter.group&&!r.groups.includes(filter.group))return false
    if(filter.kind==='active'&&!['field','global','bond'].includes(r.source))return false
    if(filter.kind==='edit'&&!r.editable)return false
    if(filter.kind==='topics'&&!r.topics)return false
    if(filter.kind==='daily'&&!r.daily.length)return false
    if(filter.kind==='preset'&&(r.playable||!Object.hasOwn(presets,r.key)))return false
    if(['field','global','bond','new','waiting'].includes(filter.kind)&&r.source!==filter.kind)return false
    return tests.every(test=>test(r))
  })
  if(query){
    const needle=norm(query)
    const score=r=>String(r.key)===needle?0:r.labels.includes(needle)?1:r.labels.some(s=>s.startsWith(needle))?2:3
    selected.sort((a,b)=>score(a)-score(b))
  }
  return selected
}
