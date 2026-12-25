param([switch] $Test, [switch] $Screenshots)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $importer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools\x64\TlbImp.exe'
    if (-not (Test-Path -LiteralPath $importer)) { throw 'TlbImp.exe not found. Install the .NET Framework 4.8 SDK.' }
    New-Item -ItemType Directory -Force -Path 'build' | Out-Null
    & $importer "$env:WINDIR\System32\hnetcfg.dll" '/out:build\NetSharing.dll' '/namespace:NetSharing' /machine:X64 /nologo
    if ($LASTEXITCODE) { throw 'COM import failed.' }
    & $compiler /nologo /target:exe /platform:x64 /out:build\MakeIcon.exe /r:System.Drawing.dll tools\MakeIcon.cs
    if ($LASTEXITCODE) { throw 'Icon generator did not compile.' }
    & .\build\MakeIcon.exe build\Kablo.ico
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    $common = @('/nologo', '/platform:x64', '/optimize+', '/codepage:65001', '/warnaserror+',
        '/link:build\NetSharing.dll', '/r:System.ServiceProcess.dll', '/r:System.Web.Extensions.dll',
        'src\Network.cs', 'src\Backup.cs', 'src\Cable.cs', 'src\Sharing.cs', 'src\L.cs')
    $ui = @("/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\WindowsBase.dll",
        "/r:$framework\WPF\PresentationCore.dll", '/r:System.Xaml.dll', '/resource:src\Main.xaml,Main.xaml',
        'src\Program.cs')
    & $compiler /target:winexe /out:build\Kablo.exe /win32manifest:src\app.manifest /win32icon:build\Kablo.ico @common @ui
    if ($LASTEXITCODE) { throw 'Kablo build failed.' }
    & $compiler /target:exe /out:build\Inspect.exe @common tests\Inspect.cs
    if ($LASTEXITCODE) { throw 'Inspection tool build failed.' }
    if ($Test -or $Screenshots) {
        & $compiler /target:exe /out:build\Tests.exe /main:Kablo.Tests @common @ui tests\Tests.cs
        if ($LASTEXITCODE) { throw 'Test build failed.' }
        & .\build\Tests.exe
        if ($LASTEXITCODE) { throw 'Tests failed.' }
        if ($Screenshots) {
            New-Item -ItemType Directory -Force -Path 'docs' | Out-Null
            foreach ($state in 'ready','active','turkish') {
                Copy-Item -LiteralPath "build\$state.png" -Destination "docs\$state.png" -Force
            }
        }
    }
    Get-Item -LiteralPath '.\build\Kablo.exe' | Select-Object Name, Length, LastWriteTime
} finally {
    Pop-Location
}
