import {api, dialog, esc, icon, state, toast} from './app.js'
import {t} from './i18n.js'

export function addingReward(command,data) {
  const key = command==='add' || command==='recoverItem' || (command==='editWarehouse' && data.action==='add') ? data.key :
    (command==='wear' || (command==='editAnimal' && data.action==='gear')) && !data.source ? data.item :
    command==='editCargo' && data.action==='add' ? data.item : 0
  return key && state.config.rewards?.[key]
}

export async function protectRewards(adding) {
  let info
  try { info = await api('rewardGuard') } catch (error) {
    info = {blocked:error.message}
  }
  if (adding && info.installed) return true
  const title = t('特典存档保护','Reward Guard')
  const note = t('不同版本的特典可能不显示，并可能在下次游戏保存时被移除。插件不会更改版本授权。',
    'Bonuses from other editions may be hidden or removed on the next in-game save. This plugin does not change entitlements.')
  const description = t('写入含特典的游戏槽位后，插件会在下次游戏启动时备份已标记的主存档和配套文件。可在「备份与恢复」中手动恢复整个槽位。',
    'After you save a slot containing bonuses, the plugin backs up the marked save pair at the next game launch. Restore the entire slot manually under Backups.')
  const status = info.installed ? t('已检测到保护插件','Reward Guard detected') :
    info.blocked ? t('请检查安装环境','Check installation') :
    info.present ? t('加载器未就绪','Loader unavailable') : t('未检测到保护插件','Reward Guard not installed')
  const action = info.needsLoader ? t('安装插件与加载器','Install plugin & loader') : t('安装保护插件','Install plugin')
  const actions = [['',adding?t('取消添加','Cancel'):t('关闭','Close')]]
  if (adding) actions.push(['skip',t('仅添加物品','Add without plugin')])
  if (!info.blocked && !info.installed) actions.push(['install',action,'primary'])
  const detail = info.blocked || (info.needsLoader ?
    t(`将从 GitHub 下载 Ultimate ASI Loader v${info.version} x64，校验后安装为 winmm.dll。`,
      `Download Ultimate ASI Loader v${info.version} x64 from GitHub, verify it and install as winmm.dll.`) :
    t('检测到组件 ','Detected ') + [info.dmm && 'DMM',info.loader].filter(Boolean).join(' · '))
  const answer = await dialog(title,`<div class="guard-status">${icon('shield-check',18)}${status}</div>
    <p>${note}</p><p>${description}</p><p class="guard-info">${esc(detail)}${info.bin ? '<br>'+esc(info.bin)+'\\PywelRewardGuard.asi' : ''}</p>`,actions,'archive')
  if (answer !== 'install') return answer === 'skip'
  const result = await api('installRewardGuard',{loader:info.needsLoader,bin:info.bin})
  if (!result.installed) throw Error(t('加载器状态有变化，请重新检查。','Loader state changed. Check again.'))
  toast(t('已安装特典保护插件。请在游戏启动后检查备份。','Reward Guard installed. Check Backups after launching the game.'))
  return true
}
