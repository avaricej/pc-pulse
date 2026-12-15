# Build with Roslyn from the installed .NET SDK and the local .NET Framework.
[CmdletBinding()]
param([switch]$Test, [switch]$Package, [switch]$Preview)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    if (-not (Test-Path -LiteralPath $fx)) {
        $fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
    }
    $sdk = (dotnet --version).Trim()
    $compiler = Join-Path (Split-Path -Parent (Get-Command dotnet.exe).Source) "sdk/$sdk/Roslyn/bincore/csc.dll"
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'Install a .NET SDK with Roslyn.' }

    $refs = @('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms',
        'System.IO.Compression','System.IO.Compression.FileSystem') | ForEach-Object {
        '/reference:' + (Join-Path $fx ($_ + '.dll'))
    }
    $flags = @('/noconfig','/nologo','/nostdlib+','/optimize+','/deterministic+','/platform:anycpu',
        '/langversion:latest','/codepage:65001','/warnaserror+',"/pathmap:$PSScriptRoot=/_/")
    $gui = @('/target:winexe','/win32icon:src/pulse.ico','/win32manifest:src/pulse.manifest','/resource:LICENSE,PCPulse.LICENSE')
    $shared = @('src/Sensors.cs','src/Monitor.cs')
    New-Item -ItemType Directory -Path 'out' -Force | Out-Null
    dotnet $compiler @flags @refs @gui /out:out/PCPulse.exe @shared src/App.cs
    if ($LASTEXITCODE) { throw 'Application build failed' }
    $version = (Get-Item -LiteralPath 'out/PCPulse.exe').VersionInfo.ProductVersion
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid product version $version" }
    Write-Host "Built PC Pulse $version"

    if ($Test -or $Package) {
        dotnet $compiler @flags @refs /target:exe /out:out/PulseTests.exe @shared tests/PulseTests.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & './out/PulseTests.exe'
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
    if ($Preview) {
        dotnet $compiler @flags @refs @gui /main:Pulse.Preview /out:out/Preview.exe @shared src/App.cs tests/Preview.cs
        if ($LASTEXITCODE) { throw 'Preview build failed' }
        $previewProcess = Start-Process -FilePath (Resolve-Path 'out/Preview.exe').Path -WindowStyle Hidden -Wait -PassThru
        if ($previewProcess.ExitCode -ne 0) { throw 'Preview failed' }
    }
    if ($Package) {
        $name = "PCPulse-$version-windows.zip"
        $items = @('out/PCPulse.exe','LICENSE','README.txt')
        Compress-Archive -LiteralPath $items -DestinationPath "out/$name" -Force
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path "out/$name").Path)
        try {
            if (($zip.Entries.FullName | Sort-Object) -join ',' -ne 'LICENSE,PCPulse.exe,README.txt') {
                throw 'Unexpected package contents'
            }
        } finally { $zip.Dispose() }
        $sums = foreach ($file in @($name,'PCPulse.exe')) {
            $hash = (Get-FileHash -LiteralPath "out/$file" -Algorithm SHA256).Hash.ToLowerInvariant()
            "$hash  $file"
        }
        Set-Content -LiteralPath 'out/SHA256SUMS.txt' -Value $sums -Encoding ascii
        $sums
    }
} finally {
    Pop-Location
}
