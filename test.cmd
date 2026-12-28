@echo off
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /r:System.Security.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /platform:x64 /main:RoutingTests /resource:JenJen.ico,JenJen.ico /r:System.Net.Http.dll /codepage:65001 /out:RoutingTests.exe JenJen.cs RoutingTests.cs
if errorlevel 1 exit /b 1
RoutingTests.exe
