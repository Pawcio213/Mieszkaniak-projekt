param(
    [ValidateSet('app', 'tests', 'api', 'package')]
    [string]$Mode = 'app'
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$artifactsDir = Join-Path $projectRoot 'artifacts'
$appProject = Join-Path $projectRoot 'Projekt grupowy/Projekt grupowy.csproj'
$serviceTests = Join-Path $projectRoot 'tests/Services.Tests/Services.Tests.csproj'
$uiTests = Join-Path $projectRoot 'tests/UI.Tests/UI.Tests.csproj'
$buildLog = Join-Path $artifactsDir 'test-build.log'
New-Item -ItemType Directory -Path $artifactsDir -Force | Out-Null

function Invoke-DotNet {
    param([string[]]$Arguments, [string]$Step)
    Write-Host $Step -ForegroundColor Cyan
    & dotnet @Arguments 2>&1 | ForEach-Object {
        $line = $_.ToString()
        Add-Content -LiteralPath $buildLog -Value $line -Encoding utf8
        Write-Host $line
    }
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit $LASTEXITCODE). See $buildLog" }
}

try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'Install .NET SDK 9 and the maui-windows workload first.'
    }
    Set-Content -LiteralPath $buildLog -Value 'Mieszkaniak local tests and build. No API credentials are logged.' -Encoding utf8
    Invoke-DotNet -Arguments @('run', '--project', $serviceTests, '--configuration', 'Release') -Step 'Running service tests (no API calls)...'
    Invoke-DotNet -Arguments @('run', '--project', $uiTests, '--configuration', 'Release') -Step 'Running ViewModel and gallery tests (no API calls)...'

    if ($Mode -eq 'tests') {
        Write-Host 'All tests passed. No OpenAI requests were sent.' -ForegroundColor Green
        exit 0
    }

    if ($Mode -eq 'api') {
        Write-Host 'This mode sends a paid request to your own OpenAI API account.' -ForegroundColor Yellow
        $secureKey = Read-Host 'Enter your OpenAI API key (hidden)' -AsSecureString
        $searchQuery = Read-Host 'City and apartment requirements'
        if ([string]::IsNullOrWhiteSpace($searchQuery)) { throw 'A search query is required.' }
        $oldKey = $env:OPENAI_API_KEY
        $keyPointer = [IntPtr]::Zero
        try {
            $keyPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureKey)
            $env:OPENAI_API_KEY = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($keyPointer)
            # The key travels in the child process environment, never command-line arguments or a log file.
            & dotnet run --project $serviceTests --configuration Release --no-build -- --live $searchQuery
            if ($LASTEXITCODE -ne 0) { throw 'The live API check failed. The key was not saved.' }
        }
        finally {
            $env:OPENAI_API_KEY = $oldKey
            if ($keyPointer -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($keyPointer) }
            $secureKey.Dispose()
        }
        exit 0
    }

    $outputDir = Join-Path $artifactsDir 'windows-x64'
    Invoke-DotNet -Arguments @('publish', $appProject, '--configuration', 'Release',
        '--framework', 'net9.0-windows10.0.19041.0', '-p:TargetFrameworks=net9.0-windows10.0.19041.0',
        '-r', 'win-x64', '-p:SelfContained=true', '-p:WindowsAppSDKSelfContained=true',
        '-p:WindowsPackageType=None', '-p:UiPreview=false', '--output', $outputDir) -Step 'Building the local Windows application...'

    $exe = Join-Path $outputDir 'Projekt grupowy.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'The application executable was not produced.' }
    $startBat = "@echo off`r`nstart `"`" `"%~dp0Projekt grupowy.exe`"`r`n"
    [IO.File]::WriteAllText((Join-Path $outputDir 'START.bat'), $startBat, [Text.Encoding]::ASCII)

    if ($Mode -eq 'package') {
        $zipPath = Join-Path $artifactsDir 'Mieszkaniak-windows-x64.zip'
        Compress-Archive -Path (Join-Path $outputDir '*') -DestinationPath $zipPath -Force
        Write-Host "Local package: $zipPath" -ForegroundColor Green
    }
    else {
        Write-Host 'Starting Mieszkaniak. Enter your API key in the application.' -ForegroundColor Green
        $appProcess = Start-Process -FilePath $exe -WorkingDirectory $outputDir -PassThru -Wait
        if ($appProcess.ExitCode -ne 0) { throw "Application exited with code $($appProcess.ExitCode)." }
    }
    exit 0
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host 'For missing MAUI components, run: dotnet workload install maui-windows'
    exit 1
}
