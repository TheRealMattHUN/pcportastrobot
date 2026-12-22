@echo off
rem PGO build of kyty_emulator from a patched Kyty checkout, linked into kyty_gpu.dll by tools\hybrid\build_kyty_gpu.py.
rem "build" refuses a source that is not the pinned Kyty commit plus Source\kyty-hybrid, clears the old DLL and its
rem record, and writes .astrobot-kyty.json beside the DLL once the link succeeds (see record_kyty_build.ps1).
rem Usage: build-kyty-pgo.cmd [configure|build]
rem Folders, each overridable from the environment:
rem   KYTY_SRC    patched Kyty checkout; the default is the submodule, prepared by Tools\prepare_sources.py
rem   KYTY_BUILD  CMake build folder
rem   KYTY_GPU    folder that receives kyty_gpu.dll
rem   KYTY_LLVM   bin folder of LLVM 22.1.3; other versions may not read the PGO profile
rem   KYTY_JOBS   parallel compile jobs
rem glslang must be on PATH; the Vulkan SDK has it.
setlocal
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
if not defined KYTY_SRC set "KYTY_SRC=%ROOT%\Tools\KytyPS5-jetsku"
if not defined KYTY_BUILD set "KYTY_BUILD=%ROOT%\Build\kyty-pgo"
if not defined KYTY_GPU set "KYTY_GPU=%ROOT%\Build\kyty-gpu-pgo"
if not defined KYTY_LLVM set "KYTY_LLVM=C:\Program Files\LLVM\bin"
if not defined KYTY_JOBS set "KYTY_JOBS=10"
set "LLVM=%KYTY_LLVM:\=/%"
set "PGO=%KYTY_SRC:\=/%/tools/pgo/u59-int21-1.profdata"
set "RECORD=powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\Tools\hybrid\record_kyty_build.ps1""
set "VS="
for /f "usebackq delims=" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%I"
if not defined VS echo The C++ tools of Visual Studio are missing.& exit /b 10
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 10
set "PATH=%KYTY_LLVM%;%PATH%"
if defined VULKAN_SDK set "PATH=%VULKAN_SDK%\Bin;%PATH%"
if "%1"=="build" goto build
cmake -S "%KYTY_SRC%" -B "%KYTY_BUILD%" -G Ninja ^
  -DCMAKE_BUILD_TYPE=Release ^
  -DCMAKE_C_COMPILER="%LLVM%/clang-cl.exe" -DCMAKE_CXX_COMPILER="%LLVM%/clang-cl.exe" ^
  -DCMAKE_LINKER="%LLVM%/lld-link.exe" -DCMAKE_AR="%LLVM%/llvm-lib.exe" ^
  -DKYTY_BUILD_LAUNCHER=OFF -DKYTY_EMULATOR_IPO=ON -DKYTY_CP_DIAGNOSTICS=OFF ^
  -DKYTY_PGO_USE="%PGO%" ^
  -DKYTY_BUILD_ORIGIN=Source -DKYTY_MARCH= || exit /b 11
if "%1"=="configure" exit /b 0
:build
%RECORD% -Command Begin -Source "%KYTY_SRC%" -Out "%KYTY_GPU%" || exit /b 13
cmake --build "%KYTY_BUILD%" --target kyty_emulator --parallel %KYTY_JOBS% || exit /b 12
python -I "%KYTY_SRC%\tools\hybrid\build_kyty_gpu.py" "%KYTY_BUILD%" "%KYTY_GPU%" || exit /b 14
%RECORD% -Command Finish -Source "%KYTY_SRC%" -Out "%KYTY_GPU%" || exit /b 15
exit /b 0
