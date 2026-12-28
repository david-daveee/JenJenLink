@echo off
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /r:System.Security.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /target:winexe /platform:x64 /optimize+ /win32icon:JenJen.ico /resource:JenJen.ico,JenJen.ico /codepage:65001 /r:System.Net.Http.dll /out:JenJenLink.exe JenJen.cs


