/**
 * dsh-cursor-whale — Host 半边。
 *
 * 做的事只有三件：
 *  1. 把随包携带的 DSH-Hotkey.exe / whale-alpha.png 复制到 %LOCALAPPDATA%\DSH-Hotkey
 *     （不覆盖用户已有的 hotkey.ini）
 *  2. 启动这个托盘程序
 *  3. 插件卸载/进程退出时把它收掉
 *
 * 真正的热键与窗口逻辑都在那个 exe 里，它通过 dsh-mini 的 /dsh-mini/open 接口操作小窗。
 */

import { spawn } from 'node:child_process'
import { copyFileSync, existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const PLUGIN_ROOT = join(dirname(fileURLToPath(import.meta.url)), '..')

let child = null

function localAppData() {
  return process.env.LOCALAPPDATA || join(homedir(), 'AppData', 'Local')
}

function defaultIni() {
  return [
    '# DSH 折叠热键配置。改完保存，约 2 秒内自动生效。',
    '# 写法：修饰键（Ctrl/Alt/Shift/Win）+ 一个按键；鼠标侧键写 XButton1 / XButton2。',
    '',
    'toggle = XButton1',
    'follow = Ctrl+Alt+`',
    'openMini = XButton2',
    'quit = Ctrl+Alt+Shift+Q',
    '',
    'blockMouseButton = true',
    '',
    '# 跟随鼠标的鲸鱼：宽度 = 系统指针宽度 × whaleScale',
    'whaleScale = 3',
    'whaleOffsetX = 16',
    'whaleOffsetY = 16',
    'whaleImage = whale-alpha.png',
    ''
  ].join('\n')
}

function ensureAssets(targetDir) {
  mkdirSync(targetDir, { recursive: true })
  for (const file of ['DSH-Hotkey.exe', 'whale-alpha.png']) {
    const source = join(PLUGIN_ROOT, 'app', file)
    const target = join(targetDir, file)
    if (!existsSync(source)) continue
    try {
      copyFileSync(source, target)
    } catch {
      // 目标可能正在运行（EBUSY）：保持现有文件即可
    }
  }
  const ini = join(targetDir, 'hotkey.ini')
  if (!existsSync(ini)) {
    try {
      writeFileSync(ini, defaultIni(), 'utf8')
    } catch {}
  }
}

export function apply(ctx) {
  if (process.platform !== 'win32') {
    ctx.logger?.warn?.('dsh-cursor-whale: Windows only, skipped')
    return
  }

  const dir = join(localAppData(), 'DSH-Hotkey')
  const exe = join(dir, 'DSH-Hotkey.exe')

  try {
    ensureAssets(dir)
  } catch {}

  if (!existsSync(exe)) {
    ctx.logger?.warn?.('dsh-cursor-whale: DSH-Hotkey.exe missing, run skipped')
    return
  }

  try {
    child = spawn(exe, [], { cwd: dir, windowsHide: true, stdio: 'ignore' })
    child.on('exit', () => {
      child = null
    })
    child.on('error', () => {
      child = null
    })
  } catch {
    child = null
  }

  ctx.effect(() => () => {
    if (child && !child.killed) {
      try {
        child.kill()
      } catch {}
      child = null
    }
  })
}
