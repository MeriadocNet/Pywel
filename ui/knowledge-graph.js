// The in-game group tree may have both direct knowledge and subgroups.
export function knowledgeGraph(tree,limits,names,levels,dlc,dlcOnly=false,unread=new Set()) {
  const groups=new Map(),paths=new Map(),labels=new Map()
  const root={id:0,name:'',keys:[],members:[],children:[],path:[]}
  groups.set(0,root)
  const norm=s=>String(s||'').normalize('NFKC').toLowerCase()
  function collect(id,parent){
    const g=tree.groups[id]
    if(!g||groups.has(id)||g.parent!==parent.id)throw Error('Invalid knowledge group #'+id)
    const path=[...parent.path,id]
    const item={id,name:g.name,children:[],keys:[],members:[],path}
    groups.set(id,item)
    const words=path.flatMap(i=>[tree.groups[i].name,tree.groups[i].en,tree.groups[i].zh])
    for(const key of g.keys){
      if(!(limits[key]>0)||dlcOnly&&!dlc.has(key))continue
      if(paths.has(key))throw Error('Duplicate knowledge key #'+key)
      item.keys.push(key);item.members.push(key)
      paths.set(key,path)
      labels.set(key,norm([key,names[key],tree.codes?.[key],...words].join(' ')))
    }
    for(const child of g.children)collect(child,item)
    if(!item.members.length){groups.delete(id);return}
    parent.children.push(id)
    parent.members.push(...item.members)
  }
  for(const id of tree.roots)collect(id,root)
  for(const node of groups.values()){
    node.known=node.members.reduce((sum,key)=>sum+Number(!!levels[key]),0)
    node.maxed=node.members.reduce((sum,key)=>sum+Number((levels[key]||0)>=limits[key]),0)
  }
  function search(query,status){
    const terms=norm(query).trim().split(/\s+/).filter(Boolean)
    const matches=new Set(),counts=new Map()
    for(const [key,words] of labels){
      const level=levels[key]||0
      if((status==='new'&&(!level||!unread.has(key)))||(status==='learned'&&!level)||(status==='missing'&&level)||(status==='max'&&level<limits[key])
        ||(status==='partial'&&(!level||level>=limits[key])))continue
      if(!terms.every(term=>/^#\d+$/.test(term)?Number(term.slice(1))===key:words.includes(term)))continue
      matches.add(key)
      for(const id of paths.get(key))counts.set(id,(counts.get(id)||0)+1)
    }
    counts.set(0,matches.size)
    return {matches,counts}
  }
  return {groups,root,paths,search}
}

export function knowledgeRange(visible,start,end){
  if(!Number.isInteger(start)||!Number.isInteger(end)||start<0||end<0||Math.max(start,end)>=visible.length)return []
  const rows=visible.slice(Math.min(start,end),Math.max(start,end)+1)
  if(!rows.every(r=>r.group===rows[0].group&&r.editable))return []
  return rows.map(r=>r.key)
}

export function knowledgeChanges(keys,action,levels,limits){
  return keys.filter(key=>{
    const level=levels[key]||0
    return action==='learn'?!level:action==='forget'?!!level:action==='max'?level<limits[key]:false
  })
}
