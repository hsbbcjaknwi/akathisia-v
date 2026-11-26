@echo off
chcp 936 >nul
title akathisia-v monitor fix
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0fix-monitor.ps1"
exit /b
