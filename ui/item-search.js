// The picker is indexed by item key. Never deduplicate translated names or
// use write permissions to decide whether a local row should be searchable.
export const rewards = {
  preorder: ['预购奖励','Pre-order bonus','预购特典 预订奖励 预售奖励 preorder reward'],
  deluxe: ['豪华版','Deluxe Edition','豪华组合包 豪华包 deluxe pack'],
  ultimate: ['典藏版 · 终极包','Collector’s · Ultimate','终极版 终极组合包 ultimate edition ultimate pack'],
  ps5: ['PS5 特典','PS5 bonus','PlayStation 5 exclusive PS5专属 PS5限定'],
  scout: ['侦察队活动','Scout event','直播掉宝 Twitch Drops'],
  ocean: ['海洋活动','Ocean event','直播掉宝 Twitch Drops 未知征途活动'],
  portal: ['格罗特班特提灯','Grotevant Lantern','PS Portal']
}
// Removed records have no current localization. Keep reference names and IDs
// intact and supply Chinese search/display aliases for historical entries.
const legacyZh = new Map([
  ['Sealed Abyss Artifact','被封印的阿比斯神器'],['Puppy Cloth Hat','狗狗布制帽子'],
  ['Puppy Cloth Outfit','狗狗布制服装'],['Island Storage','岛屿仓库'],
  ["Blueprint: Meticulous Carpenter's Cargo Hold",'制作方法：精巧木匠的货箱'],
  ["Blueprint: Meticulous Carpenter's Wheel",'制作方法：精巧木匠的轮子'],
  ["Blueprint: Meticulous Carpenter's Wagon Seat",'制作方法：精巧木匠的马夫座椅'],
  ['Blueprint: Wagon Lantern','制作方法：马车灯'],['Camp Timber Warehouse','营地木材仓库'],
  ['Camp Weapons Storage','营地武器仓库'],['Camp Stone Storage','营地石材仓库'],
  ['Camp Funds Storage','营地资金仓库'],['Camp Food Storage','营地口粮仓库'],
  ['Camp Trade Goods Storage','营地贸易品仓库'],['Camp Barracks','营地兵营'],
  ['Camp Inn','营地旅馆'],['Camp Garrison','营地驻军']
])
const collector = '典藏版 收藏版 collector collectors edition collector edition'
const plain = s => s.normalize('NFKC').toLowerCase().replace(/[\s\p{P}\p{S}]/gu,'')
const keywords = fields => fields.filter(Boolean).map(s => plain(String(s))).join('|')
const editions = new Map([
  ['deluxe','deluxe'],['deluxeedition','deluxe'],['豪华版','deluxe'],
  ['ultimate','ultimate'],['ultimatepack','ultimate'],['终极版','ultimate'],
  ['collector','collector'],['collectors','collector'],['collectorsedition','collector'],
  ['twitch','event'],['twitchdrops','event'],['dlc','dlc'],['未知征途','dlc'],
  ['典藏版','collector'],['收藏版','collector'],['ps5','ps5'],['playstation5','ps5']
])
export function inGroup(row, group) {
  switch (group) {
    case '': return true
    case 'reward': return !!row.reward
    case 'collector': return row.reward === 'deluxe' || row.reward === 'ultimate'
    case 'dlc': return row.dlc
    case 'event': return row.reward === 'scout' || row.reward === 'ocean'
    default: return row.kind === group || row.reward === group
  }
}
const order = ['normal','experimental','collection','restricted','archived']
const cache = new WeakMap()
export function itemIndex(local, cfg, english = false) {
  const cached = cache.get(local)
  if (cached?.cfg === cfg && cached.english === english) return cached
  const catalog = {...local}
  for (const [id,info] of Object.entries(cfg.archivedItems || {})) {
    const zh = legacyZh.get(info.en)
    catalog[id] ??= {...info,zh,name:(!english && zh) || info.name || info.code}
  }
  // A still-running 1.4.1 window may reload the UI during an upgrade.
  // In that case allow only the add operations the old process advertises.
  const accessByKey = cfg.itemAccess ?? Object.fromEntries(cfg.addable.map(k => [k,'normal']))
  const bonuses = cfg.rewards ?? Object.fromEntries(cfg.preorderItems.map(k => [k,'preorder']))
  const gear = new Set(cfg.customizable), dlc = new Set(cfg.dlcItems)
  const byKey = new Map(), names = new Set(), repeated = new Set()
  for (const [id,info] of Object.entries(catalog)) {
    const key = Number(id)
    if (!cfg.dlc && dlc.has(key)) continue
    const access = local[id] ? accessByKey[id] || 'unknown' : 'archived'
    const kind = order.includes(access) ? access : 'restricted'
    const reward = bonuses[id]
    const row = {key,access,kind,reward,dlc:dlc.has(key),customizable:gear.has(key)}
    const name = info.name || info.en || info.code
    if (names.has(name)) repeated.add(name)
    names.add(name)
    const alias = [
      reward && '特典 奖励 bonus reward', ...(rewards[reward] || []),
      inGroup(row,'collector') && collector,
      info.code?.startsWith('Bilibili_') && 'B站 哔哩哔哩',
      /(?:^|_)(dev_|test|qa_)/i.test(info.code) && '测试 开发 调试 test dev QA',
      key === 1006026 && '宠物鹦鹉 parrot',
      kind === 'experimental' && '实验性 试加 废案 experimental unused cut content',
      kind === 'archived' && '旧版 废案 已移除 archived removed unused cut content',
      kind === 'collection' && '收藏品 收藏箱 collection collectibles',
      kind === 'restricted' && '只读 restricted read only',
      kind !== 'normal' && '不可添加',
      dlc.has(key) && '未知征途 DLC Charting the Unknown'
    ]
    row.text = keywords([id,info.name,info.en,info.zh,info.code,info.category,info.categoryEn,info.zhCategory,...alias])
    byKey.set(key,row)
  }
  const options = [...byKey.values()].sort((a,b)=>order.indexOf(a.kind)-order.indexOf(b.kind))
  const index = {cfg,catalog,byKey,options,repeated,english}
  cache.set(local,index)
  return index
}

export function itemQuery(input) {
  const raw = input.normalize('NFKC').trim()
  if (!raw) return () => true
  if (/^#\s*\d+$/.test(raw)) {
    const key = Number(raw.slice(1))
    return item => item.key === key
  }
  const whole = plain(raw)
  const edition = editions.get(whole)
  if (edition) return (_,row) => !!row && inGroup(row,edition)
  const parts = raw.split(/\s+/).map(plain).filter(Boolean)
  return (item,row) => {
    const text = row?.text || String(item.key)
    const owner = item.ownerName && plain(item.ownerName)
    return text.includes(whole) || parts.every(p => text.includes(p) || owner?.includes(p))
  }
}
