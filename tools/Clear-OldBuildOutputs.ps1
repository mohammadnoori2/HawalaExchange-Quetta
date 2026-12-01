[CmdletBinding(SupportsShouldProcess=$true)]
param(
    [string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path.TrimEnd('\')
if (!(Test-Path -LiteralPath (Join-Path $root 'HawalaExchange.Web\HawalaExchange.Web.csproj'))) {
    throw 'The target is not the HawalaExchange repository.'
}
$projects = @('HawalaExchange.Web','HawalaExchange.PerformanceTests','HawalaExchange.NavigationTests','HawalaExchange.Infrastructure','HawalaExchange.Application','HawalaExchange.Domain')
$keep = @('Debug','Release','appearance','codex-check')
$processes = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(dotnet|HawalaExchange.*|iisexpress|w3wp|testhost|vstest.*)\.exe$' })
$report = [System.Collections.Generic.List[object]]::new()
foreach ($project in $projects) {
    $obj = Join-Path $root ($project + '\obj')
    if (!(Test-Path -LiteralPath $obj)) { continue }
    foreach ($directory in Get-ChildItem -LiteralPath $obj -Directory) {
        if ($directory.Name -in $keep -or $directory.Name -match 'qa') { continue }
        # Resolve and validate every recursive target before enumerating or deleting it.
        $target = (Resolve-Path -LiteralPath $directory.FullName).Path
        if (!( $target.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            !([IO.Path]::GetDirectoryName($target).Equals($obj, [StringComparison]::OrdinalIgnoreCase)) -or
            ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unsafe target: $target" }
        $folders = @([IO.Directory]::EnumerateDirectories($target,'*',[IO.SearchOption]::AllDirectories))
        $unsafeLink = $false
        foreach ($folder in $folders) {
            if (([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $unsafeLink=$true; break }
        }
        if ($unsafeLink) { continue }
        $files = @([IO.Directory]::EnumerateFiles($target,'*',[IO.SearchOption]::AllDirectories))
        if (!($files | Where-Object { [IO.Path]::GetFileName($_) -match '^HawalaExchange\..*\.dll$' } | Select-Object -First 1)) { continue }
        $protected = $false
        foreach ($file in $files) {
            if ([IO.Path]::GetExtension($file) -match '^\.(bak|mdf|ldf|db|sqlite|sqlite3|trn|bkp|zip|7z|rar|dump)$' -or
                $file -match '[\\/](uploads|backups?|logs|data-protection-keys|App_Data)[\\/]') { $protected=$true; break }
        }
        if ($protected) { $report.Add([pscustomobject]@{Path=$target;Status='ProtectedData';Bytes=0}); continue }
        $active = $processes | Where-Object {
            ([string]$_.ExecutablePath).StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase) -or
            ([string]$_.CommandLine).IndexOf($target, [StringComparison]::OrdinalIgnoreCase) -ge 0
        }
        if ($active) { $report.Add([pscustomobject]@{Path=$target;Status='ActiveProcess';Bytes=0}); continue }
        # IIS process details may be unavailable. Exclusively opening binaries detects
        # assemblies held by a running process; a locked directory is skipped as a whole.
        $locked = $false
        if ($Apply) {
            foreach ($file in $files | Where-Object { [IO.Path]::GetFileName($_) -match '^HawalaExchange\..*\.(dll|exe)$' -or [IO.Path]::GetFileName($_) -eq 'web.config' }) {
                try { $handle=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None); $handle.Dispose() }
                catch { $locked=$true; break }
            }
        }
        if ($locked) { $report.Add([pscustomobject]@{Path=$target;Status='Locked';Bytes=0}); continue }
        $bytes = 0L
        foreach ($file in $files) { $bytes += [IO.FileInfo]::new($file).Length }
        $status = 'WouldRemove'
        if ($Apply -and $PSCmdlet.ShouldProcess($target,'Remove old generated build output')) {
            try { Remove-Item -LiteralPath $target -Recurse -Force; $status='Removed' }
            catch { $status='Failed'; Write-Warning "Cleanup incomplete for $target : $($_.Exception.Message)" }
        }
        $report.Add([pscustomobject]@{Path=$target;Status=$status;Bytes=$bytes})
    }
}
$manifestFolder = Join-Path $root 'obj'
New-Item -ItemType Directory -Path $manifestFolder -Force | Out-Null
$manifest = Join-Path $manifestFolder ('build-cleanup-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.json')
$report | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $manifest -Encoding UTF8
$report | Group-Object Status | ForEach-Object {
    [pscustomobject]@{Status=$_.Name;Directories=$_.Count;GiB=[math]::Round((($_.Group | Measure-Object Bytes -Sum).Sum)/1GB,2)}
} | Format-Table -AutoSize
Write-Output "Manifest: $manifest"
