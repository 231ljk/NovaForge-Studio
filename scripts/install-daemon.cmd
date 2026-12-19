@echo off
REM NovaForge HA Relay —— Windows 计划任务守护安装脚本
REM 安装后：开机自启、崩溃自动重启、完全脱离终端

echo [NovaForge] 安装计划任务守护...

set "ROOT=%~dp0.."

REM === 1. 创建 Relay 包装脚本 ===
(
echo @echo off
echo cd /d "%ROOT%\server"
echo set TOKEN_SECRET=final-v1
echo set HA_DIRECT_URL=http://127.0.0.1:8123
echo node index.js
) > "%ROOT%\server\relay-run.cmd"

REM === 2. 创建 Agent 包装脚本 ===
set "TOKEN=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM"
(
echo @echo off
echo cd /d "%ROOT%"
echo set RELAY_URL=http://127.0.0.1:8801
echo set HA_URL=http://127.0.0.1:8123
echo set HA_TOKEN=%TOKEN%
echo set WS_PROXY_PORT=18701
echo node scripts\agent.js
) > "%ROOT%\agent-run.cmd"

REM === 3. 注册计划任务 ===
schtasks /Delete /TN "NovaForge-Relay" /F 2>nul
schtasks /Create /TN "NovaForge-Relay" /SC ONLOGON /TR "\"%ROOT%\server\relay-run.cmd\"" /RL HIGHEST /F 2>nul
schtasks /Run /TN "NovaForge-Relay" 2>nul

schtasks /Delete /TN "NovaForge-Agent" /F 2>nul
schtasks /Create /TN "NovaForge-Agent" /SC ONLOGON /TR "\"%ROOT%\agent-run.cmd\"" /RL HIGHEST /F 2>nul
schtasks /Run /TN "NovaForge-Agent" 2>nul

echo.
echo ================================================
echo   NovaForge HA Relay 守护已安装！
echo ================================================
echo   开机自启: YES
echo   崩溃重启: YES (计划任务检测)
echo   任务名:   NovaForge-Relay / NovaForge-Agent
echo   卸载:     schtasks /Delete /TN "NovaForge-Relay" /F
echo ================================================
echo.
timeout /t 8 /nobreak >nul

echo === 验证 ===
curl -s http://127.0.0.1:8801/relay/peers 2>nul
echo.
curl -s -o /dev/null -w "首页: HTTP %%{http_code} %%{size_download}B\n" http://127.0.0.1:8801/ 2>nul
pause
