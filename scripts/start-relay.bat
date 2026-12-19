@echo off
REM ================================================================
REM NovaForge HA 中转 —— Windows 一键守护启动脚本
REM 用法: 双击本文件，或右键"以管理员身份运行"
REM 启动后会在后台持久运行，关闭终端、关闭 Trae 都不会停
REM 停止: 运行 stop-relay.bat 或在任务管理器结束 node.exe
REM ================================================================

setlocal
cd /d "%~dp0.."

echo [NovaForge HA Relay] 启动中...
echo 工作目录: %cd%

REM ---- 1. 检查端口占用，清理旧进程 ----
echo [1/3] 清理旧进程...
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":8801.*LISTENING"') do (
    echo   杀掉 PID=%%a
    taskkill //F //PID %%a >nul 2>&1
)
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":18701.*LISTENING"') do (
    echo   杀掉 PID=%%a
    taskkill //F //PID %%a >nul 2>&1
)
timeout /t 1 /nobreak >nul

REM ---- 2. 启动 Relay 服务器（守护: 崩溃自动重启）----
echo [2/3] 启动 Relay 服务器 :8801
start "NovaForge-Relay" /MIN cmd /c "cd /d "%cd%\server" && for /l %%i in (1,1,9999) do ( set TOKEN_SECRET=final-v1 && set HA_DIRECT_URL=http://127.0.0.1:8123 && node index.js && echo [Relay] 退出，5秒后重启... && timeout /t 5 /nobreak >nul )"

REM ---- 3. 启动 Agent（守护: 崩溃自动重启）----
echo [3/3] 启动 Relay Agent
timeout /t 2 /nobreak >nul
start "NovaForge-Agent" /MIN cmd /c "cd /d "%cd%" && for /l %%i in (1,1,9999) do ( set RELAY_URL=http://127.0.0.1:8801 && set HA_URL=http://127.0.0.1:8123 && set HA_TOKEN=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM && set WS_PROXY_PORT=18701 && node scripts\agent.js && echo [Agent] 退出，3秒后重启... && timeout /t 3 /nobreak >nul )"

REM ---- 4. 等待就绪 ----
timeout /t 4 /nobreak >nul

echo.
echo ================================================================
echo  ✅ NovaForge HA 中转已启动
echo ================================================================
echo  Relay 服务器:  http://127.0.0.1:8801
echo  Agent 节点:    已连接
echo  手机访问:      http://192.168.1.101:8801
echo  HA Token:      (用你那枚 JWT)
echo.
echo  状态检查:  curl http://127.0.0.1:8801/relay/peers
echo  停止:     运行 stop-relay.bat
echo ================================================================
echo.

REM 验证一下
curl -s http://127.0.0.1:8801/relay/peers 2>nul && echo.
curl -s -o /dev/null -w "首页大小: %{size_download}B (应该 10707B)\n" http://127.0.0.1:8801/ 2>nul

echo.
echo 窗口 5 秒后自动关闭，服务会在后台继续运行
timeout /t 5 /nobreak >nul
