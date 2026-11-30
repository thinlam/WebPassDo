# Kiem tra moi truong phat trien PassDo. Chi doc, khong cai dat hay sua gi.
# Chay: powershell -ExecutionPolicy Bypass -File scripts\check-env.ps1
# Exit code 1 neu thieu muc bat buoc. (Khong dung dau tieng Viet de PowerShell 5.1 doc dung.)

$root = Split-Path -Parent $PSScriptRoot
$script:failed = 0

function Report([bool]$ok, [string]$name, [string]$hint, [switch]$Optional) {
    if ($ok) { Write-Host "[OK]    $name"; return }
    if ($Optional) { Write-Host "[WARN]  $name -> $hint"; return }
    Write-Host "[THIEU] $name -> $hint"
    $script:failed++
}

function Has([string]$cmd) { [bool](Get-Command $cmd -ErrorAction SilentlyContinue) }

Report (Has git) 'Git' 'winget install Git.Git'

$sdks = if (Has dotnet) { dotnet --list-sdks } else { @() }
Report ([bool]($sdks -match '^8\.')) '.NET 8 SDK' 'winget install Microsoft.DotNet.SDK.8'
$runtimes = if (Has dotnet) { dotnet --list-runtimes } else { @() }
Report ([bool]($runtimes -match 'Microsoft\.AspNetCore\.App 8\.')) 'ASP.NET Core 8 runtime' 'winget install Microsoft.DotNet.SDK.8'
$tools = if (Has dotnet) { dotnet tool list --global } else { @() }
Report ([bool]($tools -match 'dotnet-ef\s+8\.')) 'dotnet-ef 8 (migration)' 'dotnet tool install --global dotnet-ef --version 8.0.11 (hoac update)'

$nodeMajor = 0
if (Has node) { $nodeMajor = [int]((node -v).TrimStart('v').Split('.')[0]) }
Report ($nodeMajor -ge 22) 'Node.js 22+' 'winget install OpenJS.NodeJS.LTS'
Report (Test-Path "$root\frontend\node_modules") 'frontend\node_modules' 'cd frontend; npm ci'

Report (Has docker) 'Docker CLI' 'winget install Docker.DockerDesktop'
$engine = $false
if (Has docker) {
    docker info --format '{{.ServerVersion}}' *> $null
    $engine = ($LASTEXITCODE -eq 0)
}
Report $engine 'Docker engine dang chay (Linux containers)' 'Mo Docker Desktop va doi "Engine running"'

$envFile = "$root\.env"
Report (Test-Path $envFile) 'File .env' 'Copy-Item .env.example .env roi dien gia tri'
if (Test-Path $envFile) {
    # Chi kiem tra ten bien co gia tri, khong in gia tri ra man hinh.
    $lines = Get-Content $envFile
    foreach ($key in 'MSSQL_SA_PASSWORD', 'MSSQL_DATABASE', 'JWT_KEY', 'JWT_ISSUER', 'JWT_AUDIENCE') {
        Report ([bool]($lines -match "^\s*$key\s*=\s*\S+")) ".env: $key" "Them $key vao .env (xem .env.example)"
    }
    Report (-not ($lines -match '^\s*JWT_KEY\s*=\s*replace-with')) '.env: JWT_KEY khong phai gia tri mau' 'Bat buoc doi khi ASPNETCORE_ENVIRONMENT khac Development' -Optional
}

if ($script:failed -gt 0) {
    Write-Host "`nThieu $($script:failed) muc bat buoc."
    exit 1
}
Write-Host "`nMoi truong san sang."
exit 0
