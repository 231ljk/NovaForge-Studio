# NovaForge HA Relay Daemon Launcher
# No Chinese, no BOM. ASCII only.

$ErrorActionPreference = 'SilentlyContinue'
Write-Host "[NovaForge] Launching daemon..."

# Clean old
foreach ($p in 8801, 18701) {
  $c = Get-NetTCPConnection -LocalPort $p
  if ($c) {
    $c | ForEach-Object { Stop-Process -Id $_.OwningProcess -Force }
    Write-Host "  cleaned port $p"
  }
}
Start-Sleep 2

# Node path
$node = (Get-Command node).Source
Write-Host "  node: $node"

# Working dirs - use relative from PWD
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $root
Write-Host "  root: $root"

# --- Launch Relay as detached process ---
$relayLog = "$env:TEMP\nf-relay.log"
$relayProc = Start-Process -FilePath $node `
  -ArgumentList "index.js" `
  -WorkingDirectory "$root\server" `
  -Environment @{ TOKEN_SECRET='final-v1'; HA_DIRECT_URL='http://127.0.0.1:8123' } `
  -WindowStyle Hidden `
  -RedirectStandardOutput $relayLog `
  -PassThru
Write-Host "  Relay PID: $($relayProc.Id)"

Start-Sleep 5

# --- Launch Agent as detached process ---
$agentLog = "$env:TEMP\nf-agent.log"
$token = 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM'
$agentProc = Start-Process -FilePath $node `
  -ArgumentList "scripts\agent.js" `
  -WorkingDirectory "$root" `
  -Environment @{ RELAY_URL='http://127.0.0.1:8801'; HA_URL='http://127.0.0.1:8123'; HA_TOKEN=$token; WS_PROXY_PORT='18701' } `
  -WindowStyle Hidden `
  -RedirectStandardOutput $agentLog `
  -PassThru
Write-Host "  Agent  PID: $($agentProc.Id)"

Start-Sleep 4

# Verify
try {
  $r = Invoke-WebRequest -Uri 'http://127.0.0.1:8801/relay/peers' -UseBasicParsing -TimeoutSec 5
  Write-Host ""
  Write-Host "OK - Relay online: $($r.Content)"
} catch {
  Write-Host "FAIL: $_"
}
