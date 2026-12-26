@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Missing .NET Framework 4.x compiler.
    exit /b 1
)
if not exist bin mkdir bin
"%CSC%" /nologo /optimize+ /target:winexe /codepage:65001 /win32icon:src\GalPen.ico /out:bin\GalPen.exe src\GalPen.cs
if errorlevel 1 exit /b 1
start "" /wait "bin\GalPen.exe" --self-test
if errorlevel 1 (
    echo Self-test failed.
    exit /b 1
)
echo Built bin\GalPen.exe and verified default bindings and input structure.
popd
