// Ordering belongs to the journal. Only objective links come from the quest graph.
export const flowGroup=r=>[r.kind,r.chapter,r.region,r.section,r.faction].join('/')
export function sliceFlow(group,start,end){
  if(!Number.isInteger(start)||!Number.isInteger(end)||Math.min(start,end)<0||Math.max(start,end)>=group.length)return []
  const rows=group.slice(Math.min(start,end),Math.max(start,end)+1)
  return rows.every(r=>flowGroup(r)===flowGroup(rows[0]))?rows:[]
}
export function summarizeFlow(rows,status){
  const pending=rows.filter(r=>!r.completed)
  const count=(field,type)=>new Set(pending.flatMap(r=>r[field]).filter(k=>status(type,k)!==5)).size
  const kept=new Set(pending.flatMap(r=>r.keptStages))
  return {pending,blocked:pending.filter(r=>r.blocked),missions:count('missions','mission'),stages:count('stages','stage'),kept:kept.size}
}

// Position each objective once. Roots go first, followed by disconnected
// components. Extra edges and cycles stay visible without recursive duplicates.
export function objectiveGraph(missions,edges){
  const children=new Map(missions.map(k=>[k,[]])),incoming=new Set(),links=[]
  for(const [from,to] of edges){
    if(!children.has(from)||!children.has(to)||children.get(from).includes(to))continue
    children.get(from).push(to);incoming.add(to);links.push([from,to])
  }
  const visited=new Map()
  function visit(key,depth,parent){
    if(visited.has(key))return
    visited.set(key,{key,depth,parent,index:visited.size})
    for(const next of children.get(key))visit(next,depth+1,key)
  }
  for(const key of missions)if(!incoming.has(key))visit(key,0,null)
  for(const key of missions)visit(key,0,null)
  const nodes=[...visited.values()]
  return {nodes,depth:Math.max(0,...nodes.map(n=>n.depth)),
    links:links.map(([a,b])=>({from:visited.get(a),to:visited.get(b),primary:visited.get(b).parent===a}))}
}
