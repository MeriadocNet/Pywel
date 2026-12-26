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
const plain = s => s.normalize('NFKD').toLowerCase().replace(/[\s\p{P}\p{S}\p{M}\p{Cf}]/gu,'')
const keywords = fields => fields.filter(Boolean).map(s => plain(String(s))).join('|')
const editions = new Map([
  ['特典','reward'],['特典物品','reward'],['全部特典','reward'],['所有特典','reward'],['全部特典与活动','reward'],
  ['bonus','reward'],['bonuses','reward'],['bonusitems','reward'],['allbonuses','reward'],
  ['allbonusitems','reward'],['allbonusesevents','reward'],['allbonusesandevents','reward'],['rewards','reward'],
  ['活动奖励','event'],['eventrewards','event'],['预购','preorder'],['预购特典','preorder'],
  ['preorder','preorder'],['preorderbonus','preorder'],['preorderbonuses','preorder'],
  ['deluxe','deluxe'],['deluxeedition','deluxe'],['豪华版','deluxe'],['豪华版特典','deluxe'],
  ['ultimate','ultimate'],['ultimatepack','ultimate'],['终极版','ultimate'],
  ['collector','collector'],['collectors','collector'],['collectorsedition','collector'],
  ['twitch','event'],['twitchdrops','event'],['dlc','dlc'],['未知征途','dlc'],
  ['典藏版','collector'],['收藏版','collector'],['典藏版特典','collector'],['ps5','ps5'],['playstation5','ps5']
])

// An item with no translation may be listed only under a developer code. Keep
// its original name, but allow searches by equipment type in either language.
const codeTypes = [
  [/red_dragon/i,'红龙'],[/growth/i,'成长'],[/speed/i,'速度'],[/horsearmor/i,'马具 坐骑装备'],
  [/lightsaber/i,'光剑'],[/sword/i,'剑'],[/axe/i,'斧'],[/lance/i,'长枪'],[/mace/i,'钝器'],[/shield/i,'盾牌'],
  [/helm/i,'头盔'],[/armor/i,'盔甲 护甲'],[/cloak/i,'披风'],[/gloves/i,'手套'],[/boots/i,'鞋子 靴子'],
  [/ring/i,'戒指'],[/neck/i,'项链'],[/saddle/i,'马鞍'],[/stirrup/i,'马镫']
]
// These are alternate search terms, never rules about what can be added or worn.
// Group membership comes from the installed game's ItemGroupInfo records.
const groupAliases = {
  '所有防具':'盔甲 防具 armor armour','防具':'盔甲 armour','神秘':'杂项 misc mystery',
  '饰品':'accessories','项链':'世界饰品全集 accessories','耳环':'世界饰品全集 accessories',
  '戒指':'世界饰品全集 accessories','眼镜':'世界饰品全集 accessories','面罩':'世界饰品全集 accessories',
  '特殊防具':'独特防具 unique armor 特殊装备制作方法','特殊武器':'独特武器 unique weapons 特殊装备制作方法',
  '特殊装备':'特殊装备制作方法','马匹装备':'马具 装备制作方法','坐骑装备':'马具 装备制作方法',
  '宠物装备':'装备制作方法','背囊':'装备制作方法','背包':'装备制作方法','嘟嘟鸟物品':'装备制作方法',
  '专用装备':'装备制作方法','工具':'装备制作方法','特殊坐骑消耗品':'装备制作方法',
  '损坏的装备':'破损的装备 damaged gear broken gear','摄取物':'食品 consumables',
  '武器':'weapons','臂铠':'gauntlets','材料':'materials','文件':'documents','家具':'收藏品 collectibles'
}
function groupTerms(info) {
  const terms = []
  for (const [zh,en] of info.groups || []) terms.push(zh,en,groupAliases[zh])
  return terms
}

// Resolve a pasted item page by its full internal identifier, locally. A
// substring match would also return every numbered variant of the same item.
function pageCode(value) {
  if (!/^https?:\/\/crimsondesert\.gaming\.tools\//i.test(value)) return ''
  try {
    const path = new URL(value).pathname
    const match = path.match(/^\/(?:[a-z-]+\/)?items\/([^/]+)\/?$/i)
    return match ? decodeURIComponent(match[1]).toLowerCase() : ''
  } catch { return '' }
}
export function searchableItem(key, info, extra = []) {
  const zh = plain(info.zh || info.name || '')
  const en = info.en || ''
  const aliases = []
  if (en.includes('Legerdemain')) aliases.push(en.replace('Legerdemain','Ledgermain'))
  if (/['’]s\b/.test(en)) aliases.push(en.replace(/['’]s\b/g,''))
  if (info.code && (info.name === info.code || en === info.code)) {
    const types = codeTypes.filter(([re]) => re.test(info.code)).map(([,label]) => label)
    const prefix = /test|_QA\b/i.test(info.code) ? '测试' : /^dev_/i.test(info.code) ? '开发' : ''
    aliases.push(...types,prefix + types.map(s=>s.split(' ')[0]).join(''))
    if (prefix) aliases.push(...types.map(type => prefix + type))
  }
  return {key, zh, en:plain(en), code:info.code?.toLowerCase(), text:keywords([key,info.name,en,info.zh,info.code,
    info.category,info.categoryEn,info.zhCategory,...aliases,...extra,...groupTerms(info)])}
}
export function inGroup(row, group) {
  switch (group) {
    case '': return true
    case 'reward': return !!row.reward
    case 'collector': return row.reward === 'deluxe' || row.reward === 'ultimate'
    case 'dlc': return row.dlc
    case 'story': return row.story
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
  const questItems = new Set(cfg.questItems), storyItems = new Set(cfg.storyItems)
  const byKey = new Map(), names = new Set(), repeated = new Set()
  for (const [id,info] of Object.entries(catalog)) {
    const key = Number(id)
    if (!cfg.dlc && dlc.has(key)) continue
    const access = local[id] ? accessByKey[id] || 'unknown' : 'archived'
    const kind = order.includes(access) ? access : 'restricted'
    const reward = bonuses[id]
    const questBag = access === 'bag5' || questItems.has(key)
    const story = questBag || storyItems.has(key) || /(?:^|_)(?:Quest|Story)(?:_|$)/i.test(info.code || '') ||
      !!info.groups?.some(([zh]) => ['任务物品','重要物品','特殊重要物品','任务奖励'].includes(zh))
    const row = {key,access,kind,reward,story,questBag,dlc:dlc.has(key),customizable:gear.has(key)}
    const name = info.name || info.en || info.code
    if (names.has(name)) repeated.add(name)
    names.add(name)
    const alias = [
      reward && '特典 奖励 bonus reward', ...(rewards[reward] || []),
      inGroup(row,'collector') && collector,
      info.code?.startsWith('Bilibili_') && 'B站 哔哩哔哩',
      /(?:^|_)(dev_|test|qa(?:_|$))/i.test(info.code) && '测试 开发 调试 test dev QA',
      key === 1006026 && '宠物鹦鹉 parrot',
      kind === 'experimental' && '实验性 试加 废案 experimental unused cut content',
      kind === 'archived' && '旧版 废案 已移除 archived removed unused cut content',
      kind === 'collection' && '收藏品 收藏箱 collection collectibles',
      story && '剧情物品 任务物品 quest item story item',
      (kind === 'restricted' || kind === 'archived') && '只读 原只读 restricted read only',
      kind !== 'normal' && '不可添加',
      dlc.has(key) && '未知征途 DLC Charting the Unknown'
    ]
    Object.assign(row, searchableItem(key,info,alias))
    byKey.set(key,row)
  }
  const options = [...byKey.values()].sort((a,b)=>order.indexOf(a.kind)-order.indexOf(b.kind))
  const index = {cfg,catalog,byKey,options,repeated,english}
  cache.set(local,index)
  return index
}

// A shortened Chinese name can omit a material or part in the middle, e.g.
// 摩斯肯分身 matches both 摩斯肯上半身分身 and 摩斯肯下半身分身. Only allow one
// short gap inside the actual title, never across unrelated metadata fields.
function shortened(title, query) {
  if (!title || title.length <= query.length) return false
  for (let split = 2; split < query.length; split++) {
    const start = title.indexOf(query.slice(0,split))
    if (start < 0) break
    const rest = title.indexOf(query.slice(split),start+split)
    if (rest >= 0 && rest-start-split <= 5) return true
  }
  return false
}

export function itemQuery(input) {
  const code = pageCode(input.trim())
  if (code) return (_,row) => row?.code === code
  let raw = input.normalize('NFKC').trim()
    .replace(/\s*·\s*(?:右键查看大图|Right-click to enlarge)$/i,'')
    .replace(/上(?:半身)?\s*[/、,和]?\s*下半身/g,'半身')
    .replace(/\bupper\s*[/&]\s*lower\s+(?=body\b)/ig,'')
  if (!raw) return () => true
  const numbers = raw.replace(/^(?:item\s*|物品)?(?:id|key|编号)\s*[:=]?\s*/i,'')
  // A single thousands-formatted ID such as 410,011 is not a pair of IDs.
  if (/^#?\s*\d{1,3}(?:,\d{3})+$/.test(numbers)) {
    const key = Number(numbers.replace(/[^\d]/g,''))
    return item => Number(item.key) === key
  }
  if ((numbers !== raw || numbers.startsWith('#')) && /^#?\s*\d+$/.test(numbers)) {
    const key = Number(numbers.replace(/[^\d]/g,''))
    return item => Number(item.key) === key
  }
  if (/^#?\s*\d+(?:[\s,/、|;]+#?\s*\d+)+$/.test(numbers)) {
    const ids = new Set(numbers.match(/\d+/g).map(Number))
    return item => ids.has(Number(item.key))
  }
  // Let players paste a displayed name with its number, without matching a
  // different entry whose ID merely contains the same digits.
  const labelled = raw.match(/^(.*?\S)\s*(?:[·-]\s*)?(?:#\s*(\d{3,10})|\(\s*#?\s*(\d{3,10})\s*\))$/)
  // Some real titles end with numbers, e.g. "Archive Entry #100".
  const fullTitle = labelled ? plain(raw) : ''
  const key = labelled ? Number(labelled[2] || labelled[3]) : null
  if (labelled) raw = labelled[1].trim()
  const whole = plain(raw)
  const edition = editions.get(whole)
  if (edition && key === null) return (_,row) => !!row && inGroup(row,edition)
  const parts = raw.split(/[\s,、/]+/).map(plain).filter(Boolean).map(term => ({
    term, group:editions.get(term), canShorten:/^[\p{Script=Han}]{3,32}$/u.test(term)
  }))
  return (item,row) => {
    if (key !== null && Number(item.key) !== key) return fullTitle === row?.en || fullTitle === row?.zh
    const text = row?.text || String(item.key)
    if (text.includes(whole)) return true
    const owner = item.ownerName && plain(item.ownerName)
    return parts.every(({term,group,canShorten}) => text.includes(term) || owner?.includes(term) ||
      (group && row && inGroup(row,group)) || (canShorten && shortened(row?.zh,term)))
  }
}
