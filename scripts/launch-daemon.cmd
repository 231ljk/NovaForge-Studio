@echo off
REM NovaForge HA Relay Daemon — Pure ASCII .cmd launcher
REM Double-click or run from any shell. Chinese paths OK.

echo [NovaForge] Killing old processes...
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":8801.*LISTENING"') do taskkill /F /PID %%a >nul 2>&1
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":18701.*LISTENING"') do taskkill /F /PID %%a >nul 2>&1
timeout /t 2 /nobreak >nul

set "ROOT=%~dp0.."
echo [NovaForge] ROOT=%ROOT%

REM Launch Relay in MINIMIZED window (detached from this terminal)
echo [NovaForge] Starting Relay :8801...
start "NFRelay" /MIN cmd /c "cd /d "%ROOT%\server" && set TOKEN_SECRET=final-v1 && set HA_DIRECT_URL=http://127.0.0.1:8123 && node index.js"

timeout /t 5 /nobreak >nul

REM Launch Agent in MINIMIZED window
echo [NovaForge] Starting Agent :18701...
set "TOKEN=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiI1MmNlYzY5ZDRkNGU0NTM3OGY1N2I3NzEzMjEzMWM5ZCIsImlhdCI6MTc5NzY1NTIzMiwiZXhwIjoyMTEzMDE1MjMyfQ.YsfaQHJEj4l8uj0itEfiFREGgt22QXfS6PfBDT9D3PM"
start "NFAgent" /MIN cmd /c "cd /d "%ROOT%" && set RELAY_URL=http://127.0.0.1:8801 && set HA_URL=http://127.0.0.1:8123 && set HA_TOKEN=%TOKEN% && set WS_PROXY_PORT=18701 && node scripts\agent.js"

timeout /t 4 /nobreak >nul

echo.
echo ================================================
echo   NovaForge HA Relay DAEMON started!
echo ================================================
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":8801.*LISTENING"') do echo   Relay PID=%%a
for /f "tokens=5" %%a in ('netstat -ano ^| findstr ":18701.*LISTENING"') do echo   Agent  PID=%%a
echo   Relay URL: http://127.0.0.1:8801
echo ================================================
pause
