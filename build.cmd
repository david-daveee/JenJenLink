@echo off
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /win32icon:Sakura.ico /resource:Sakura.ico,Sakura.ico /codepage:65001 /r:System.Net.Http.dll /out:SakuraLink.exe Sakura.cs


