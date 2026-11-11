param([string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Release\uYouWin.exe'))
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
$root = Split-Path $PSScriptRoot
$AssemblyPath = (Resolve-Path $AssemblyPath).Path
$bin = Split-Path $AssemblyPath
$temp = Join-Path ([IO.Path]::GetTempPath()) ('uYouWin-native-probe-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$process = $null
$previousAssemblyPath = $env:UYOUWIN_TEST_ASSEMBLY_PATH
function Wait-ProbeProcess($child) {
    $remaining = [Math]::Max(0, 30000 - [int]$clock.ElapsedMilliseconds)
    if (!$child.WaitForExit($remaining)) {
        $child.Kill()
        throw 'TIMEOUT: Native regression action was terminated at the 30-second limit.'
    }
    $child.WaitForExit()
}
try {
    Get-ChildItem $bin -File |
        Where-Object { $_.Extension -in '.dll', '.winmd', '.pri' } |
        Copy-Item -Destination $temp
    $automation = [System.Management.Automation.PowerShell].Assembly.Location
    Copy-Item $automation $temp
    $exe = Join-Path $temp 'NativeSurfaceProbeHost.exe'
    $out = Join-Path $temp 'out.txt'
    $err = Join-Path $temp 'err.txt'
    $arguments = '/nologo /target:exe /platform:x64 /out:"' + $exe + '" /reference:"' + $automation +
        '" /win32manifest:"' + (Join-Path $PSScriptRoot 'NativeSurfaceProbe.manifest') + '" "' +
        (Join-Path $PSScriptRoot 'NativeSurfaceProbeHost.cs.txt') + '"'
    $compileOut = Join-Path $temp 'compiler-out.txt'
    $compileErr = Join-Path $temp 'compiler-err.txt'
    $process = Start-Process "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -ArgumentList $arguments -PassThru -WindowStyle Hidden -RedirectStandardOutput $compileOut -RedirectStandardError $compileErr
    Wait-ProbeProcess $process
    Get-Content $compileOut
    Get-Content $compileErr
    if (![IO.File]::Exists($exe)) { throw 'Native probe compilation failed.' }
    $process.Dispose()
    $env:UYOUWIN_TEST_ASSEMBLY_PATH = $AssemblyPath
    $process = Start-Process $exe -ArgumentList ('"' + (Join-Path $PSScriptRoot 'Run-NativeSurfaceRegression.ps1') + '"') -PassThru -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err
    Wait-ProbeProcess $process
    Get-Content $out
    Get-Content $err
    if ([IO.File]::ReadAllText($out) -notmatch 'Native surface checks passed') {
        throw ('Native probe failed. Exit=' + $process.ExitCode + '; stdout=' + [IO.File]::ReadAllText($out) + '; stderr=' + [IO.File]::ReadAllText($err))
    }
}
finally {
    if ($process) {
        if (!$process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
    $env:UYOUWIN_TEST_ASSEMBLY_PATH = $previousAssemblyPath
    $resolvedTemp = [IO.Path]::GetFullPath($temp)
    $expectedTemp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (!$resolvedTemp.StartsWith($expectedTemp, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolvedTemp) -notlike 'uYouWin-native-probe-*') {
        throw 'Refusing to clean a path outside the native probe temporary directory.'
    }
    Remove-Item -LiteralPath $resolvedTemp -Recurse -Force -ErrorAction SilentlyContinue
}
