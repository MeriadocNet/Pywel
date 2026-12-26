import { t } from './i18n.js'
import { confirmBox } from './app.js'

export const riskLabel = () => t('无视风险继续添加','Ignore risks and add anyway')

export function riskReason(row) {
  if (!row) return ''
  const story = row.story ? t('剧情物品可能改变任务判定、造成重复或阻断后续流程。添加物品不会同步任务进度。','Story items may change quest checks, create duplicates or block progress. Adding the item does not update quest progress.') : ''
  return [story, specialRisk(row)].filter(Boolean).join('\n')
}

function specialRisk(row) {
  if (row.kind === 'archived')
    return t('当前游戏物品表已无此编号。只会写入旧版记录，游戏可能无法识别。','This archived ID is absent from the current game. The game may not recognize it.')
  if (row.kind === 'collection')
    return t('直接放入背包或仓库不会登记收藏进度，可能与已有文件重复。','Putting this in a bag will not register it in the collection and may duplicate an existing document.')
  if (row.access === 'charges')
    return t('物品需要专用充能或冷却记录，使用次数与冷却可能异常。','Charge counts or cooldowns may not work as expected.')
  if (row.access === 'money' || row.access === 'bag1' || row.access === 'bag3')
    return t('货币放在普通物品栏中可能无法结算。若需修改余额，请在钱袋中编辑。','Currency in a regular inventory may not count towards your balance. Edit the Coin Pouch to change the balance.')
  if (row.kind === 'restricted' && row.access !== 'bag5')
    return t('物品通常使用专用容器，直接放入普通物品栏可能无法显示或使用。','This item normally needs a special container. It may not appear or function in a regular inventory.')
  if (row.kind === 'experimental')
    return t('此物品原标记为不可添加，可能是废案或任务物品。','This item was excluded from normal additions and may be unused or quest-related.')
  return ''
}

export function confirmRisk(row,name,value,target,detail=riskReason(row)) {
  const message = [
    name + ' · #' + row.key + ' × ' + value + ' → ' + target,
    detail,
    t('游戏可能删除物品、异常退出或无法读档。请先保留备份，使用「保存至新槽位」测试。',
      'The game may remove this item, crash or fail to load the save. Keep a backup and use Save to New Slot.')
  ].join('\n\n')
  return confirmBox(t('高风险物品添加','High-risk item addition'),message,riskLabel())
}
