// The same filtered set drives both the pager and the stored batch selection.
// Never derive a batch from the visible DOM or from the current page alone.
export function filteredLife(rows,filters){
  const q=filters.search.normalize('NFKC').toLowerCase().trim().split(/\s+/).filter(Boolean)
  return rows.filter(r=>(!filters.group||r.group===filters.group)&&
    (!filters.status||filters.status==='done'&&r.done||filters.status==='open'&&!r.done&&r.editable!==false||
     filters.status==='locked'&&r.editable===false)&&
    q.every(word=>r.search.includes(word)))
}
export function lifeSelection(rows,action){
  return rows.filter(r=>r.editable!==false&&(
    action==='forget'?r.done:action==='max'?r.level<r.max:!r.done
  )).map(r=>r.key)
}
export function colorHex(part){
  return part?.colored?[part.r,part.g,part.b].map(x=>x.toString(16).padStart(2,'0')).join(''):'c7ab7e'
}
export function lifePage(rows,index,size=48){
  const count=Math.max(1,Math.ceil(rows.length/size))
  const page=Math.min(count-1,Math.max(0,index))
  return {page,count,shown:rows.slice(page*size,(page+1)*size)}
}
export function guideBody(value){
  return (value||'').replace(/\{Key:([^{}]+)\}/g,'[$1]').replace(/\n{3,}/g,'\n\n').trim()
}
