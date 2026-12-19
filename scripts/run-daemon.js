#!/usr/bin/env node
/**
 * NovaForge HA Relay —— 守护启动器
 *
 * 用法: node scripts/run-daemon.js
 * 启动: 同时拉起 Relay (:8801) 和 Agent，任何一个崩溃自动重启
 * 停止: Ctrl+C（会自动清理子进程）
 * 后台: Start-Process -WindowStyle Hidden node scripts/run-daemon.js
 */

const { spawn } = require('node:child_process')
const path = require('node:path')

const ROOT = path.resolve(__dirname, '..')

// ==== 进程清单 ====
const PROCESSES = [
  {
    name: 'Relay',
    cwd: path.join(ROOT, 'server'),
    script: 'index.js',
    env: {
      ...process.env,
      PORT: '8801',
      TOKEN_SECRET: process.env.TOKEN_SECRET || 'final-v1',
      HA_DIRECT_URL: process.env.HA_DIRECT_URL || 'http://127.0.0.1:8123',
      HA_ACCESS_TOKEN:
        process.env.HA_ACCESS_TOKEN ||
        'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM',
    },
  },
  {
    name: 'Agent',
    cwd: ROOT,
    script: 'scripts/agent.js',
    env: {
      ...process.env,
      RELAY_URL: process.env.RELAY_URL || 'http://127.0.0.1:8801',
      HA_URL: process.env.HA_URL || 'http://127.0.0.1:8123',
      HA_TOKEN:
        process.env.HA_TOKEN ||
        'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM',
      WS_PROXY_PORT: process.env.WS_PROXY_PORT || '18701',
    },
  },
]

const children = new Map() // name -> ChildProcess

function launch(proc) {
  console.log(`[守护] 启动 ${proc.name} ...`)
  const child = spawn(process.execPath, [proc.script], {
    cwd: proc.cwd,
    env: proc.env,
    stdio: 'inherit',
    detached: false,
  })
  children.set(proc.name, child)

  child.on('exit', (code, signal) => {
    console.log(`[守护] ${proc.name} 退出 code=${code} signal=${signal}，3秒后重启...`)
    children.delete(proc.name)
    setTimeout(() => launch(proc), 3000)
  })

  child.on('error', (err) => {
    console.error(`[守护] ${proc.name} error: ${err.message}`)
  })
}

// ==== 优雅退出 ====
function shutdown() {
  console.log('\n[守护] 收到退出信号，关闭所有子进程...')
  for (const [name, child] of children) {
    try { child.kill('SIGTERM') } catch {}
  }
  setTimeout(() => {
    for (const [name, child] of children) {
      try { child.kill('SIGKILL') } catch {}
    }
    process.exit(0)
  }, 2000)
}
process.on('SIGINT', shutdown)
process.on('SIGTERM', shutdown)
process.on('exit', shutdown)

// ==== 启动 ====
console.log('╔══════════════════════════════════════════╗')
console.log('║  NovaForge HA Relay DAEMON               ║')
console.log('║  PID:', process.pid.toString().padEnd(30 - String(process.pid).length, ' '), '║')
console.log('╚══════════════════════════════════════════╝')
for (const p of PROCESSES) launch(p)
