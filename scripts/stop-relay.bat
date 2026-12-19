@echo off
REM 停止所有 NovaForge HA 中转进程
echo [NovaForge] 停止所有中转进程...

for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":8801.*LISTENING"') do (
    taskkill //F //PID %%a >nul 2>&1
    echo   已停止 Relay PID=%%a
)
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":18701.*LISTENING"') do (
    taskkill //F //PID %%a >nul 2>&1
    echo   已停止 Agent PID=%%a
)
for /f "tokens=2" %%a in ('tasklist ^| findstr "node.exe" ^| findstr /i "cmd.*NovaForge"') do (
    REM 兜底: 杀标题带 NovaForge 的 cmd
)

echo 完成。
pause
