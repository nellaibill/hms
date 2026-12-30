<#
.SYNOPSIS
    Run the HMS app on this PC: status, update to main, build, tests, migrations, start, stop.

.DESCRIPTION
    One helper for the local HMS checkout (API on http://localhost:58158, web on
    http://localhost:5173, PostgreSQL from backend/src/HMS.Api/appsettings.Development.json).

    Run it with no action for a menu, or give an action:

      status      Branch, servers, API health, pending migrations
      start       Start API and web, each in its own PowerShell window, then wait until both answer
      stop        Stop API and web (also the leftover HMS.Api.exe that closing a window leaves behind)
      restart     stop, then start
      update      Switch to main and fast-forward to origin/main (only when that loses nothing)
      build       Rebuild @hms/shared, type-check + build the web app, dotnet build backend/HMS.sln
      test        Unit tests + architecture tests (integration tests need Docker, so they are skipped)
      migrations  List pending EF migrations for the tenant database (default hms_lhs)
      migrate     Apply those pending migrations with dotnet ef (asks first unless -Yes)
      ready       Everything: stop, update, build, migrate, start

    Nothing here drops, resets or deletes data. Passwords are read from
    appsettings.Development.json and never printed.

.EXAMPLE
    .\scripts\dev-local\HmsLocal.ps1
.EXAMPLE
    .\scripts\dev-local\HmsLocal.ps1 ready -WithTests
.EXAMPLE
    .\scripts\dev-local\HmsLocal.ps1 migrations -Tenant hms_demo_hospital
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('menu', 'status', 'start', 'stop', 'restart', 'update', 'build', 'test', 'migrations', 'migrate', 'ready')]
    [string]$Action = 'menu',

    # Tenant database whose migrations are checked/applied.
    [string]$Tenant = 'hms_lhs',

    # Don't ask before applying migrations.
    [switch]$Yes,

    # 'ready' also runs the unit and architecture tests.
    [switch]$WithTests,

    # Don't open the login page in the browser after start.
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Continue'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$ApiPort = 58158
$WebPort = 5173
$ApiUrl = "http://localhost:$ApiPort"
$WebUrl = "http://localhost:$WebPort"
$MigrationsProject = 'backend/src/Database/HMS.Database.Migrations'
$StateDir = Join-Path $env:LOCALAPPDATA 'HmsLocal'
$StateFile = Join-Path $StateDir 'windows.json'

# Same order as backend/src/HMS.Api/Provisioning/TenantMigrationService.cs.
$TenantModuleOrder = @(
    'Identity', 'Documents', 'Patients', 'Branding', 'Masters', 'Products', 'HR', 'Calendar', 'IPD',
    'Pharmacy', 'Billing', 'Laboratory', 'Notifications', 'Messaging', 'DischargeSummary', 'Radiology',
    'ActivityLog', 'OpdConsultation', 'Sync'
)

# ---------------------------------------------------------------- output helpers

function Write-Step([string]$Text) { Write-Host ''; Write-Host "== $Text" -ForegroundColor Cyan }
function Write-Ok([string]$Text) { Write-Host "   OK   $Text" -ForegroundColor Green }
function Write-Warn([string]$Text) { Write-Host "   WARN $Text" -ForegroundColor Yellow }
function Write-Bad([string]$Text) { Write-Host "   FAIL $Text" -ForegroundColor Red }
function Write-Info([string]$Text) { Write-Host "        $Text" }

function Invoke-Native {
    # Runs a native command from the repo root; returns $true when it exits 0.
    param([string]$Exe, [string[]]$Arguments)
    Push-Location -LiteralPath $RepoRoot
    try {
        # Out-Host keeps the tool's output on screen and out of this function's return value.
        & $Exe @Arguments | Out-Host
        return ($LASTEXITCODE -eq 0)
    }
    finally { Pop-Location }
}

function Invoke-Git {
    # Returns git's stdout lines; sets $script:GitExit.
    param([string[]]$Arguments)
    $out = & git -C $RepoRoot @Arguments 2>$null
    $script:GitExit = $LASTEXITCODE
    return $out
}

# ---------------------------------------------------------------- database helpers

function Get-DevConnection {
    $file = Join-Path $RepoRoot 'backend/src/HMS.Api/appsettings.Development.json'
    if (-not (Test-Path $file)) { throw "Not found: $file" }
    $json = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $cs = $json.ConnectionStrings.Platform
    $parts = @{}
    foreach ($pair in $cs.Split(';')) {
        if ($pair -match '^\s*([^=]+?)\s*=\s*(.*)$') { $parts[$Matches[1].ToLowerInvariant()] = $Matches[2] }
    }
    $port = '5432'
    if ($parts.ContainsKey('port')) { $port = $parts['port'] }
    return [pscustomobject]@{
        ConnectionString = $cs
        Host             = $parts['host']
        Port             = $port
        User             = $parts['username']
        Password         = $parts['password']
    }
}

function Get-PsqlPath {
    $cmd = Get-Command psql.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $found = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
        Sort-Object { [int]($_.Directory.Parent.Name -replace '\D', '') } -Descending |
        Select-Object -First 1
    if ($found) { return $found.FullName }
    return $null
}

function Invoke-Psql {
    # Runs one SQL statement against $Database; returns @{ Ok; Lines }.
    param([string]$Database, [string]$Sql)
    $conn = Get-DevConnection
    $psql = Get-PsqlPath
    if (-not $psql) { throw 'psql.exe not found (looked on PATH and in C:\Program Files\PostgreSQL\*\bin).' }
    $old = $env:PGPASSWORD
    $env:PGPASSWORD = $conn.Password
    try {
        # SQL goes in on stdin so its double quotes reach psql intact.
        $lines = $Sql | & $psql -X -At -v ON_ERROR_STOP=1 -h $conn.Host -p $conn.Port -U $conn.User -d $Database 2>$null
        return @{ Ok = ($LASTEXITCODE -eq 0); Lines = @($lines | Where-Object { $_ }) }
    }
    finally { $env:PGPASSWORD = $old }
}

function ConvertTo-SnakeCase([string]$Name) {
    return ([regex]::Replace($Name, '([a-z])([A-Z])', '$1_$2')).ToLowerInvariant()
}

function Get-MigrationStatus {
    # One row per tenant module: repo migrations vs the schema's __ef_migrations_history.
    param([string]$Database)
    $base = Join-Path $RepoRoot $MigrationsProject
    $rows = @()
    foreach ($module in $TenantModuleOrder) {
        $dir = Join-Path $base $module
        if (-not (Test-Path $dir)) { continue }
        $schema = ConvertTo-SnakeCase $module
        if ($module -eq 'HR') { $schema = 'hr' }
        if ($module -eq 'IPD') { $schema = 'ipd' }
        $files = @(Get-ChildItem -LiteralPath $dir -Recurse -Filter '*.cs' |
                Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -and $_.Name -match '^\d{14}_[^.]+\.cs$' } |
                ForEach-Object { $_.BaseName } | Sort-Object)
        $result = Invoke-Psql -Database $Database -Sql "select ""MigrationId"" from $schema.__ef_migrations_history order by 1;"
        if (-not $result.Ok) {
            $rows += [pscustomobject]@{ Module = $module; Repo = $files.Count; Applied = $null; Pending = $files; NoHistory = $true }
            continue
        }
        $applied = $result.Lines
        $pending = @($files | Where-Object { $applied -notcontains $_ })
        $rows += [pscustomobject]@{ Module = $module; Repo = $files.Count; Applied = $applied.Count; Pending = $pending; NoHistory = $false }
    }
    return $rows
}

# ---------------------------------------------------------------- process helpers

function Get-Listener([int]$Port) {
    $conns = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue
    $ids = @($conns | Select-Object -ExpandProperty OwningProcess -Unique)
    foreach ($procId in $ids) {
        $p = Get-CimInstance Win32_Process -Filter "ProcessId=$procId" -ErrorAction SilentlyContinue
        if ($p) { $p }
    }
}

function Test-Url([string]$Url) {
    try {
        $r = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5
        return [pscustomobject]@{ Ok = ($r.StatusCode -eq 200); Code = $r.StatusCode; Body = [string]$r.Content }
    }
    catch {
        $code = $null
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        return [pscustomobject]@{ Ok = $false; Code = $code; Body = '' }
    }
}

function Stop-Tree([int]$ProcessId, [string]$Label) {
    & taskkill.exe /PID $ProcessId /T /F *> $null
    if ($LASTEXITCODE -eq 0) { Write-Ok "Stopped $Label (pid $ProcessId and its child processes)" }
    else { Write-Warn "Could not stop $Label (pid $ProcessId); taskkill exit $LASTEXITCODE" }
}

function Save-ServerWindows([int[]]$Ids) {
    # Remember the windows this script opened (pid + start time, so a reused pid is never closed).
    if (-not (Test-Path $StateDir)) { New-Item -ItemType Directory -Path $StateDir -Force | Out-Null }
    $list = @(Get-ServerWindows)
    foreach ($procId in $Ids) {
        $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
        if ($p) { $list += [pscustomobject]@{ Id = $procId; Start = $p.StartTime.ToString('o') } }
    }
    ConvertTo-Json -InputObject @($list) | Set-Content -LiteralPath $StateFile -Encoding ASCII
}

function Get-ServerWindows {
    if (-not (Test-Path $StateFile)) { return @() }
    # Windows PowerShell's ConvertFrom-Json emits a JSON array as one object; ForEach-Object unrolls it.
    try { return @(Get-Content -LiteralPath $StateFile -Raw | ConvertFrom-Json | ForEach-Object { $_ }) } catch { return @() }
}

function Start-ServerWindow([string]$Title, [string]$Command) {
    $script = "`$host.UI.RawUI.WindowTitle = '$Title'; Set-Location -LiteralPath '$RepoRoot'; Write-Host '$Title  (close with Ctrl-C, or run HmsLocal.ps1 stop)' -ForegroundColor Cyan; $Command"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoExit', '-ExecutionPolicy', 'Bypass', '-EncodedCommand', $encoded) -PassThru
    return $p.Id
}

# ---------------------------------------------------------------- actions

function Show-Status {
    Write-Step "HMS local status  ($RepoRoot)"
    $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD')) | Select-Object -First 1
    $head = (Invoke-Git @('log', '--oneline', '-1')) | Select-Object -First 1
    $main = (Invoke-Git @('log', '--oneline', '-1', 'origin/main')) | Select-Object -First 1
    Write-Info "Branch      $branch"
    Write-Info "HEAD        $head"
    Write-Info "origin/main $main   (as of the last fetch)"
    $same = Invoke-Git @('diff', '--quiet', 'HEAD', 'origin/main')
    if ($script:GitExit -eq 0) { Write-Ok 'Checkout has the same code as origin/main' }
    else {
        $behind = (Invoke-Git @('rev-list', '--count', 'HEAD..origin/main')) | Select-Object -First 1
        $ahead = (Invoke-Git @('rev-list', '--count', 'origin/main..HEAD')) | Select-Object -First 1
        Write-Warn "Checkout differs from origin/main: $behind commit(s) behind, $ahead ahead"
    }
    $changed = @(Invoke-Git @('status', '--porcelain', '--untracked-files=no'))
    if ($changed.Count -gt 0) {
        Write-Warn "$($changed.Count) uncommitted change(s) in tracked files:"
        $changed | Select-Object -First 10 | ForEach-Object { Write-Info "  $_" }
    }

    Write-Step 'Servers'
    $api = @(Get-Listener $ApiPort)
    if ($api.Count -gt 0) {
        $h = Test-Url "$ApiUrl/health"
        if ($h.Ok) { Write-Ok "API  $ApiUrl  health: $($h.Body)  ($($api[0].Name), pid $($api[0].ProcessId))" }
        else { Write-Warn "API  port $ApiPort is taken by $($api[0].Name) (pid $($api[0].ProcessId)) but /health answered $($h.Code)" }
    }
    else { Write-Info "API  stopped" }
    $web = @(Get-Listener $WebPort)
    if ($web.Count -gt 0) {
        $w = Test-Url "$WebUrl/login"
        if ($w.Ok) { Write-Ok "Web  $WebUrl  login page 200  ($($web[0].Name), pid $($web[0].ProcessId))" }
        else { Write-Warn "Web  port $WebPort is taken by $($web[0].Name) (pid $($web[0].ProcessId)) but /login answered $($w.Code)" }
    }
    else { Write-Info "Web  stopped" }

    Write-Step "Migrations ($Tenant)"
    try {
        $rows = Get-MigrationStatus -Database $Tenant
        $pending = @($rows | Where-Object { $_.Pending.Count -gt 0 })
        if ($pending.Count -eq 0) { Write-Ok "No pending migrations in $($rows.Count) modules" }
        else { foreach ($r in $pending) { Write-Warn "$($r.Module): $($r.Pending.Count) pending  ($($r.Pending -join ', '))" } }
    }
    catch { Write-Warn "Could not check migrations: $($_.Exception.Message)" }
}

function Stop-Hms {
    Write-Step 'Stopping HMS'
    $any = $false
    foreach ($p in @(Get-Listener $ApiPort)) {
        $any = $true
        $isApi = ($p.Name -eq 'HMS.Api.exe') -or ($p.CommandLine -match 'HMS\.Api')
        if (-not $isApi) { Write-Warn "Port $ApiPort is used by $($p.Name) (pid $($p.ProcessId)), not the HMS API; left alone"; continue }
        # dotnet run starts HMS.Api.exe as a child; stop the parent tree so nothing is left behind.
        $parent = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.ParentProcessId)" -ErrorAction SilentlyContinue
        if ($parent -and $parent.Name -eq 'dotnet.exe' -and $parent.CommandLine -match 'HMS\.Api') { Stop-Tree $parent.ProcessId 'API (dotnet run)' }
        else { Stop-Tree $p.ProcessId 'API' }
    }
    foreach ($p in @(Get-Listener $WebPort)) {
        $any = $true
        if ($p.CommandLine -notmatch 'vite') { Write-Warn "Port $WebPort is used by $($p.Name) (pid $($p.ProcessId)), not Vite; left alone"; continue }
        Stop-Tree $p.ProcessId 'web (Vite)'
    }
    # Close the PowerShell windows this script opened.
    foreach ($saved in @(Get-ServerWindows)) {
        $w = Get-Process -Id $saved.Id -ErrorAction SilentlyContinue
        if ($w -and $w.ProcessName -eq 'powershell' -and $w.StartTime.ToString('o') -eq $saved.Start) {
            Stop-Process -Id $saved.Id -Force -ErrorAction SilentlyContinue
            Write-Ok "Closed server window (pid $($saved.Id))"
        }
    }
    if (Test-Path $StateFile) { Remove-Item -LiteralPath $StateFile -Force }
    Start-Sleep -Seconds 1
    $left = @(Get-Listener $ApiPort) + @(Get-Listener $WebPort)
    if (-not $any) { Write-Info 'Nothing was running.' }
    elseif ($left.Count -eq 0) { Write-Ok "Ports $ApiPort and $WebPort are free" }
    else { Write-Warn ("Still listening: " + (($left | ForEach-Object { "$($_.Name) pid $($_.ProcessId)" }) -join ', ')) }
}

function Start-Hms {
    Write-Step 'Starting HMS'
    $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD')) | Select-Object -First 1
    Write-Info "Branch: $branch"
    $ids = @()
    if (@(Get-Listener $ApiPort).Count -gt 0) { Write-Info "API already listening on $ApiPort; not starting another" }
    else {
        $ids += Start-ServerWindow "HMS API :$ApiPort" "dotnet run --project backend/src/HMS.Api --urls $ApiUrl"
        Write-Ok "API window opened"
    }
    if (@(Get-Listener $WebPort).Count -gt 0) { Write-Info "Web already listening on $WebPort; not starting another" }
    else {
        # predev rebuilds @hms/shared; --strictPort fails instead of drifting to 5174.
        # npm.cmd, not npm: the npm.ps1 shim swallows the "--" in Windows PowerShell.
        $ids += Start-ServerWindow "HMS Web :$WebPort" "npm.cmd --prefix frontend/web run dev -- --port $WebPort --strictPort"
        Write-Ok "Web window opened"
    }
    if ($ids.Count -gt 0) { Save-ServerWindows $ids }

    Write-Info 'Waiting for the API (/health) and the web app (/login), up to 4 minutes...'
    $deadline = (Get-Date).AddMinutes(4)
    $apiOk = $false; $webOk = $false
    while ((Get-Date) -lt $deadline -and -not ($apiOk -and $webOk)) {
        if (-not $apiOk) { $h = Test-Url "$ApiUrl/health"; if ($h.Ok) { $apiOk = $true; Write-Ok "API  $ApiUrl  health: $($h.Body)" } }
        if (-not $webOk) { $w = Test-Url "$WebUrl/login"; if ($w.Ok) { $webOk = $true; Write-Ok "Web  $WebUrl/login  200" } }
        if (-not ($apiOk -and $webOk)) { Start-Sleep -Seconds 3 }
    }
    if (-not $apiOk) { Write-Bad "API did not answer $ApiUrl/health in time; look at the 'HMS API' window" }
    if (-not $webOk) { Write-Bad "Web did not answer $WebUrl/login in time; look at the 'HMS Web' window" }
    if ($apiOk -and $webOk) {
        Write-Info 'Known, harmless: the API window shows daily-backup "fail:" lines (pg_dump is not on PATH),'
        Write-Info 'and the login page gets 401s for branding/logo before you sign in.'
        if (-not $NoBrowser) { Start-Process "$WebUrl/login" }
    }
    return ($apiOk -and $webOk)
}

function Update-ToMain {
    Write-Step 'Updating to origin/main'
    Invoke-Git @('fetch', 'origin', '--prune') | Out-Null
    if ($script:GitExit -ne 0) { Write-Bad 'git fetch failed (network?)'; return $false }
    $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD')) | Select-Object -First 1
    $changed = @(Invoke-Git @('status', '--porcelain', '--untracked-files=no'))
    if ($changed.Count -gt 0) {
        Write-Warn "Branch $branch has $($changed.Count) uncommitted change(s) in tracked files; staying on it:"
        $changed | Select-Object -First 10 | ForEach-Object { Write-Info "  $_" }
        return $false
    }
    if ($branch -ne 'main') {
        Invoke-Git @('merge-base', '--is-ancestor', 'HEAD', 'origin/main') | Out-Null
        if ($script:GitExit -ne 0) {
            Write-Warn "Branch $branch has commits that are not in origin/main; staying on it (merge or push it first)."
            return $false
        }
        Write-Info "Branch $branch is fully merged into origin/main; switching to main"
        if (-not (Invoke-Native 'git' @('checkout', 'main'))) { Write-Bad 'git checkout main failed'; return $false }
    }
    if (-not (Invoke-Native 'git' @('merge', '--ff-only', 'origin/main'))) { Write-Bad 'Fast-forward to origin/main failed'; return $false }
    Write-Ok ("Now on main at " + ((Invoke-Git @('log', '--oneline', '-1')) | Select-Object -First 1))
    return $true
}

function Build-Hms {
    if ((@(Get-Listener $ApiPort).Count + @(Get-Listener $WebPort).Count) -gt 0) {
        Write-Info 'Servers are running (the API locks bin\Debug); stopping them before the build.'
        Stop-Hms
    }
    if (-not (Test-Path (Join-Path $RepoRoot 'frontend/node_modules'))) {
        Write-Step 'npm install (frontend workspace)'
        if (-not (Invoke-Native 'npm.cmd' @('--prefix', 'frontend', 'install'))) { Write-Bad 'npm install failed'; return $false }
    }
    Write-Step '@hms/shared (clean build)'
    $dist = Join-Path $RepoRoot 'frontend/shared/dist'
    if (Test-Path $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
    if (-not (Invoke-Native 'npm.cmd' @('--prefix', 'frontend/shared', 'run', 'build'))) { Write-Bad '@hms/shared build failed'; return $false }
    Write-Ok '@hms/shared built'

    Write-Step 'Web: type-check + vite build'
    if (-not (Invoke-Native 'npm.cmd' @('--prefix', 'frontend/web', 'run', 'build'))) { Write-Bad 'Web build failed'; return $false }
    Write-Ok 'Web built'

    Write-Step 'Backend: dotnet build backend/HMS.sln (errors only)'
    if (-not (Invoke-Native 'dotnet' @('build', 'backend/HMS.sln', '--nologo', '-v', 'q', '-clp:ErrorsOnly'))) { Write-Bad 'dotnet build failed'; return $false }
    Write-Ok 'Backend built, 0 errors'
    return $true
}

function Test-Hms {
    $ok = $true
    foreach ($proj in @('backend/tests/HMS.UnitTests', 'backend/tests/HMS.ArchitectureTests')) {
        Write-Step "dotnet test $proj"
        if (Invoke-Native 'dotnet' @('test', $proj, '--nologo', '-v', 'q')) { Write-Ok "$proj passed" }
        else { Write-Bad "$proj failed"; $ok = $false }
    }
    Write-Info 'HMS.IntegrationTests skipped (they need Docker/Testcontainers).'
    return $ok
}

function Show-Migrations {
    Write-Step "Pending migrations in $Tenant"
    $rows = Get-MigrationStatus -Database $Tenant
    foreach ($r in $rows) {
        if ($r.NoHistory) { Write-Warn ("{0,-17} no history table yet ({1} in repo)" -f $r.Module, $r.Repo); continue }
        $line = "{0,-17} repo {1,3}  applied {2,3}  pending {3}" -f $r.Module, $r.Repo, $r.Applied, $r.Pending.Count
        if ($r.Pending.Count -gt 0) { Write-Warn "$line  ($($r.Pending -join ', '))" } else { Write-Info $line }
    }
    $total = ($rows | ForEach-Object { $_.Pending.Count } | Measure-Object -Sum).Sum
    if ($total -eq 0) { Write-Ok "No pending migrations" } else { Write-Warn "$total pending" }
    return $rows
}

function Invoke-Migrate {
    $rows = @(Show-Migrations | Where-Object { $_.Pending.Count -gt 0 })
    if ($rows.Count -eq 0) { return $true }
    if (-not $Yes) {
        $answer = Read-Host "Apply these migrations to $Tenant now? (y/N)"
        if ($answer -notmatch '^(y|yes)$') { Write-Info 'Skipped.'; return $false }
    }
    Write-Step "Building $MigrationsProject"
    if (-not (Invoke-Native 'dotnet' @('build', $MigrationsProject, '--nologo', '-v', 'q', '-clp:ErrorsOnly'))) { Write-Bad 'Build failed'; return $false }

    $conn = Get-DevConnection
    $tenantCs = [regex]::Replace($conn.ConnectionString, '(?i)Database=[^;]*', "Database=$Tenant")
    $old = $env:HMS_DESIGN_TIME_CONNECTION_STRING
    $env:HMS_DESIGN_TIME_CONNECTION_STRING = $tenantCs
    $ok = $true
    try {
        foreach ($r in $rows) {
            $context = "$($r.Module)DbContext"
            Write-Step "dotnet ef database update --context $context  ($Tenant)"
            if (Invoke-Native 'dotnet' @('ef', 'database', 'update', '--project', $MigrationsProject, '--context', $context, '--no-build')) {
                Write-Ok "$($r.Module) up to date"
            }
            else { Write-Bad "$($r.Module) migration failed; stopping here (later modules not touched)"; $ok = $false; break }
        }
    }
    finally { $env:HMS_DESIGN_TIME_CONNECTION_STRING = $old }
    if ($ok) {
        Write-Info 'If a migration added new permissions, also run Platform admin > Hospitals > Migrate in the app'
        Write-Info '(it re-syncs Super Admin permissions), then sign in again.'
    }
    return $ok
}

function Invoke-Ready {
    Stop-Hms
    $updated = Update-ToMain
    if (-not $updated) { Write-Warn 'Not updated to main; continuing on the current branch.' }
    if (-not (Build-Hms)) { Write-Bad 'Stopping: build failed.'; return }
    if ($WithTests -and -not (Test-Hms)) { Write-Bad 'Stopping: tests failed.'; return }
    if (-not (Invoke-Migrate)) {
        $left = @(Get-MigrationStatus -Database $Tenant | Where-Object { $_.Pending.Count -gt 0 })
        if ($left.Count -gt 0) { Write-Warn 'Migrations are still pending; starting anyway.' }
    }
    Start-Hms | Out-Null
}

function Show-Menu {
    while ($true) {
        $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD')) | Select-Object -First 1
        $apiState = 'stopped'; if (@(Get-Listener $ApiPort).Count -gt 0) { $apiState = 'running' }
        $webState = 'stopped'; if (@(Get-Listener $WebPort).Count -gt 0) { $webState = 'running' }
        Write-Host ''
        Write-Host "HMS local  |  $RepoRoot  |  branch $branch  |  API $apiState  |  Web $webState  |  tenant $Tenant" -ForegroundColor Cyan
        Write-Host '  1  Status'
        Write-Host '  2  Start API + web'
        Write-Host '  3  Stop'
        Write-Host '  4  Restart'
        Write-Host '  5  Update to latest main'
        Write-Host '  6  Build (shared, web, backend)'
        Write-Host '  7  Run unit + architecture tests'
        Write-Host '  8  Check pending migrations'
        Write-Host '  9  Apply pending migrations'
        Write-Host ' 10  Get everything ready (stop, update, build, migrate, start)'
        Write-Host '  0  Exit'
        $choice = Read-Host 'Choose'
        switch ($choice) {
            '1' { Show-Status }
            '2' { Start-Hms | Out-Null }
            '3' { Stop-Hms }
            '4' { Stop-Hms; Start-Hms | Out-Null }
            '5' { Update-ToMain | Out-Null }
            '6' { Build-Hms | Out-Null }
            '7' { Test-Hms | Out-Null }
            '8' { Show-Migrations | Out-Null }
            '9' { Invoke-Migrate | Out-Null }
            '10' { Invoke-Ready }
            '0' { return }
            default { Write-Host 'Pick a number from the list.' }
        }
    }
}

switch ($Action) {
    'menu' { Show-Menu }
    'status' { Show-Status }
    'start' { if (-not (Start-Hms)) { exit 1 } }
    'stop' { Stop-Hms }
    'restart' { Stop-Hms; if (-not (Start-Hms)) { exit 1 } }
    'update' { if (-not (Update-ToMain)) { exit 1 } }
    'build' { if (-not (Build-Hms)) { exit 1 } }
    'test' { if (-not (Test-Hms)) { exit 1 } }
    'migrations' { Show-Migrations | Out-Null }
    'migrate' { if (-not (Invoke-Migrate)) { exit 1 } }
    'ready' { Invoke-Ready }
}
