import {api, dialog, esc, icon, state, toast} from './app.js'
import {t} from './i18n.js'

export function addingReward(command,data) {
  const reward = key => !!state.config.rewards?.[key]
  switch (command) {
    case 'add': return reward(data.key)
    case 'recoverItem': return (data.bag===2 || data.bag===8) && reward(data.key)
    case 'editWarehouse': return data.action==='add' && reward(data.key)
    case 'editCargo': return data.action==='add' && reward(data.item)
    case 'wear': return !data.source && reward(data.item)
    case 'editAnimal': return data.action==='gear' && !data.source && reward(data.item)
    default: return false
  }
}

export async function protectRewards(afterAdd) {
  let info
  try { info = await api('rewardGuard') } catch (error) {
    info = {blocked:error.message}
  }
  if (afterAdd && info.installed) return
  if (afterAdd && info.present) {
    toast(t('特典物品已暂存。检测到插件文件，但保护未就绪。请在「备份与恢复 → 特典保护」中检查。',
      'Bonus item added. The plugin is present but not ready. Check Backups and restore → Reward Guard.'))
    return
  }
  const title = afterAdd && !info.blocked ? t('是否安装特典保护插件？','Install Reward Guard?') : t('特典存档保护','Reward Guard')
  const pending = t('特典物品已添加，尚未写入存档。暂不安装也会保留这次修改。',
    'The bonus item was added to your pending changes. Skipping installation keeps the edit.')
  const note = t('不同版本的特典可能不显示，并可能在下次游戏保存时被移除。插件不会更改版本授权。',
    'Bonuses from other editions may be hidden or removed on the next in-game save. This plugin does not change entitlements.')
  const description = t('写入含特典的游戏槽位后，插件会在下次游戏启动时备份已标记的主存档和配套文件。可在「备份与恢复」中手动恢复整个槽位。',
    'After you save a slot containing bonuses, the plugin backs up the marked save pair at the next game launch. Restore the entire slot manually under Backups.')
  const status = info.installed ? t('已检测到保护插件','Reward Guard detected') :
    info.blocked ? t('请检查安装环境','Check installation') :
    info.present ? t('加载器未就绪','Loader unavailable') : t('未检测到保护插件','Reward Guard not installed')
  const canInstall = !info.blocked && !info.installed
  const action = info.present ? t('安装加载器','Install loader') :
    info.needsLoader ? t('安装插件与加载器','Install plugin & loader') : t('安装保护插件','Install plugin')
  const actions = [['',afterAdd && canInstall ? t('暂不安装','Not now') : t('关闭','Close')]]
  if (canInstall) actions.push(['install',action,'primary'])
  const detail = info.blocked || (info.needsLoader ?
    t(`将从 GitHub 下载 Ultimate ASI Loader v${info.version} x64，校验后安装为 winmm.dll。`,
      `Download Ultimate ASI Loader v${info.version} x64 from GitHub, verify it and install as winmm.dll.`) :
    t('检测到组件 ','Detected ') + [info.dmm && 'DMM',info.loader].filter(Boolean).join(' · '))
  const answer = await dialog(title,`<div class="guard-status">${icon('shield-check',18)}${status}</div>
    ${afterAdd ? `<p>${pending}</p>` : ''}<p>${note}</p><p>${description}</p><p class="guard-info">${esc(detail)}${info.bin ? '<br>'+esc(info.bin)+'\\PywelRewardGuard.asi' : ''}</p>`,actions,'archive')
  if (answer !== 'install' || !canInstall) return
  try {
    const result = await api('installRewardGuard',{loader:info.needsLoader,bin:info.bin})
    if (!result.installed) throw Error(t('加载器状态有变化，请重新检查。','Loader state changed. Check again.'))
    toast(t('已安装特典保护插件。请在游戏启动后检查备份。','Reward Guard installed. Check Backups after launching the game.'))
  } catch (error) {
    const retry = t('可在「备份与恢复 → 特典保护」中重试。','Try again under Backups and restore → Reward Guard.')
    const kept = t('特典物品仍在待写入的修改中。','The bonus item is still in your pending changes. ')
    await dialog(t('特典保护安装未完成','Reward Guard installation incomplete'),
      `<p>${esc(error.message)}</p><p>${afterAdd ? kept : ''}${retry}</p>`,[['',t('关闭','Close')]],'triangle-alert')
  }
}
