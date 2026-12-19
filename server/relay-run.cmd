@echo off
cd /d "D:\??\ESP32????\server"
set TOKEN_SECRET=final-v1
set HA_DIRECT_URL=http://127.0.0.1:8123
node index.js
