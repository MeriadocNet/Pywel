// A locale change only affects presentation. Save data, keys and edit arguments are language-neutral.
const storageKey = 'pywel.language'
let lang = globalThis.pywelLanguage
if (!lang) {
  try { lang = localStorage.getItem(storageKey) } catch {}
}
if (lang !== 'zh-CN' && lang !== 'en-US') lang = /^en\b/i.test(navigator.language) ? 'en-US' : 'zh-CN'
export const locale = () => lang
export const english = () => lang === 'en-US'
export const t = (zh,en) => english() ? en : zh
export function setLocale(value) {
  if (!['zh-CN','en-US'].includes(value)) throw new Error('Unsupported language')
  lang = value
  try { localStorage.setItem(storageKey,lang) } catch {}
  document.documentElement.lang = lang
}
document.documentElement.lang = lang

// Keep the original Chinese data in the fetch cache. The English views have separate
// objects so switching languages never mutates the other tab's display or search index.
const translateRows = (rows,fn) => Object.fromEntries(Object.entries(rows).map(([id,row]) => [id,fn(row)]))
const byName = row => ({...row,zh:row.name,name:row.en || row.code || row.name})
export function englishView(name,data) {
  switch (name) {
    case 'items': return translateRows(data,row => ({...byName(row),zhCategory:row.category,
      category:row.categoryEn || 'Other',description:row.descriptionEn || ''}))
    case 'quests': return translateRows(data,row => ({...byName(row),chapter:row.chapterEn || ''}))
    case 'missions': return translateRows(data,byName)
    case 'knowledge-hidden':
    case 'knowledge-groups': return {...data,groups:translateRows(data.groups,byName)}
    case 'skill-tree': return {...data,
      characters:data.characters.map(c => ({...byName(c),nodes:c.nodes.map(byName)})),
      skills:translateRows(data.skills,s => ({...byName(s),group:s.groupEn || s.group,
        levels:s.levels.map(l => ({...l,title:l.titleEn || l.title,description:l.descriptionEn ?? l.description}))}))}
    default: return data
  }
}
