@echo off
chcp 936 >nul
cd /d "%~dp0"
title MacroForge 构建

rem 输出目录：程序本体所在的文件夹（可以随意改名，改下面这行即可）
set "OUT=%~dp0MacroForge"

echo ================================================
echo   MacroForge 键鼠宏工坊 - 构建与打包
echo   输出目录：%OUT%
echo ================================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [错误] 没有找到 dotnet 命令，请先安装 .NET 8 SDK。
    echo        下载地址：https://dotnet.microsoft.com/download/dotnet/8.0
    echo.
    pause
    exit /b 1
)

echo [1/2] 正在编译并打包 ...
echo.
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "%OUT%" --nologo
if errorlevel 1 (
    echo.
    echo [失败] 编译出错，请查看上面的信息。
    pause
    exit /b 1
)

if exist "%~dp0使用说明.md" copy /y "%~dp0使用说明.md" "%OUT%\使用说明.md" >nul

echo.
echo [2/2] 完成！输出：%OUT%\MacroForge.exe
echo        （data 文件夹里的设置、宏与录制不会被覆盖）
echo.
start "" "%OUT%"
pause