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
    $shared = @('src/Sensors.cs','src/Monitor.cs','src/Embedded.cs','src/CpuMonitor.cs','src/LibreCpu.cs',
        'src/CpuChannel.cs','src/PawnInstaller.cs')
    $ui = @('src/App.cs','src/CpuSetup.cs')
    New-Item -ItemType Directory -Path 'out' -Force | Out-Null
    # Only load managed runtime files from the locked dependency graph, never arbitrary output files.
    dotnet restore dependencies/CpuPackages.csproj --locked-mode --packages out/packages --verbosity quiet
    if ($LASTEXITCODE) { throw 'CPU dependency restore failed' }
    $assets = Get-Content -Raw dependencies/obj/project.assets.json | ConvertFrom-Json -AsHashtable
    # SDKs can spell the framework as either a full name or a short TFM.
    # Use only the single Windows runtime graph, never the reference-only graph.
    $runtimeKeys = @($assets.targets.Keys | Where-Object { $_ -like '*/win-x64' })
    Write-Host "SDK $sdk, NuGet targets: $($assets.targets.Keys -join ' | ')"
    if ($runtimeKeys.Count -ne 1) { throw 'Expected exactly one win-x64 target in project.assets.json' }
    $target = $assets.targets[$runtimeKeys[0]]
    $lhm = $null
    foreach ($id in ($target.Keys | Sort-Object)) {
        $pkg = $target[$id]
        if (-not $pkg.Contains('runtime') -or $null -eq $pkg.runtime) { continue }
        foreach ($entry in ($pkg.runtime.Keys | Sort-Object)) {
            if (-not $entry.EndsWith('.dll')) { continue }
            $name = [IO.Path]::GetFileName($entry)
            $path = Join-Path 'out/packages' $assets.libraries[$id].path $entry
            $flags += "/resource:$path,PCPulse.Lib.$name"
            if ($name -eq 'LibreHardwareMonitorLib.dll') { $lhm = $path }
        }
    }
    if (-not $lhm) { throw 'Missing LibreHardwareMonitorLib runtime' }
    $refs += "/reference:$lhm"
    $notices = foreach ($file in (Get-ChildItem dependencies/notices -File -Filter '*.txt' | Sort-Object @{Expression={$_.Name -ne 'README.txt'}}, Name)) {
        "----- $($file.Name) -----"
        (Get-Content -Raw -LiteralPath $file.FullName).TrimEnd()
    }
    if (-not $notices) { throw 'Missing third-party notices' }
    [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'out/THIRD-PARTY.txt'), ($notices -join "`n`n") + "`n")
    $flags += '/resource:out/THIRD-PARTY.txt,PCPulse.NOTICES'
    dotnet $compiler @flags @refs @gui /out:out/PCPulse.exe @shared @ui
    if ($LASTEXITCODE) { throw 'Application build failed' }
    $version = (Get-Item -LiteralPath 'out/PCPulse.exe').VersionInfo.ProductVersion
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid product version $version" }
    Write-Host "Built PC Pulse $version"

    if ($Test -or $Package) {
        dotnet $compiler @flags @refs /target:exe /out:out/PulseTests.exe @shared tests/PulseTests.cs tests/CpuTests.cs tests/PawnInstallerTests.cs tests/CpuChannelTests.cs
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & './out/PulseTests.exe'
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
    if ($Preview) {
        dotnet $compiler @flags @refs @gui /main:Pulse.Preview /out:out/Preview.exe @shared @ui tests/Preview.cs
        if ($LASTEXITCODE) { throw 'Preview build failed' }
        $previewProcess = Start-Process -FilePath (Resolve-Path 'out/Preview.exe').Path -WindowStyle Hidden -Wait -PassThru
        if ($previewProcess.ExitCode -ne 0) { throw 'Preview failed' }
    }
    if ($Package) {
        $name = "PCPulse-$version-windows.zip"
        $items = @('out/PCPulse.exe','LICENSE','README.txt','out/THIRD-PARTY.txt')
        Compress-Archive -LiteralPath $items -DestinationPath "out/$name" -Force
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path "out/$name").Path)
        try {
            if (($zip.Entries.FullName | Sort-Object) -join ',' -ne 'LICENSE,PCPulse.exe,README.txt,THIRD-PARTY.txt') {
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
} catch {
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $detail = $_.Exception.Message -replace '[\r\n]+',' '
        Write-Host "::error file=build.ps1,line=$($_.InvocationInfo.ScriptLineNumber)::$detail"
    }
    throw
} finally {
    Pop-Location
}
