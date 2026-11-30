# Chay build va test backend trong container .NET 8 (dung khi may chan DLL vua build, vd Smart App Control).
# Chay: powershell -ExecutionPolicy Bypass -File scripts\test-docker.ps1
#       powershell -ExecutionPolicy Bypass -File scripts\test-docker.ps1 -AddMigration TenMigration
param([string]$AddMigration)

$root = Split-Path -Parent $PSScriptRoot
$cmd = 'mkdir -p /work && cd /src && tar --exclude=bin --exclude=obj -cf - . | tar -xf - -C /work && cd /work && rm -f global.json'
$ef = 'dotnet tool install --global dotnet-ef --version 8.0.11 >/dev/null && export PATH=$PATH:/root/.dotnet/tools'
$proj = '-p src/PassDo.Infrastructure -s src/PassDo.Api'

if ($AddMigration) {
    if ($AddMigration -notmatch '^[A-Za-z][A-Za-z0-9]*$') { throw 'Ten migration chi gom chu va so.' }
    # Sinh migration trong container roi chep thu muc Migrations ve may.
    $cmd += " && $ef && dotnet ef migrations add $AddMigration $proj -o Persistence/Migrations && cp src/PassDo.Infrastructure/Persistence/Migrations/* /out/"
    docker run --rm -v "$root\backend:/src:ro" -v "$root\backend\src\PassDo.Infrastructure\Persistence\Migrations:/out" mcr.microsoft.com/dotnet/sdk:8.0 sh -c $cmd
}
else {
    $cmd += " && dotnet test PassDo.sln --nologo -v q && $ef && dotnet ef migrations has-pending-model-changes $proj"
    docker run --rm -v "$root\backend:/src:ro" mcr.microsoft.com/dotnet/sdk:8.0 sh -c $cmd
}
exit $LASTEXITCODE
