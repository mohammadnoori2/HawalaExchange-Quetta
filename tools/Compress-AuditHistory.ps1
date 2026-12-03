[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9_]+$')][string]$DatabaseName,
    [string]$Server='.',
    [switch]$Apply,
    [string]$ConfirmDatabaseName
)
$ErrorActionPreference='Stop'
if($DatabaseName -in @('master','model','msdb','tempdb')){throw 'System databases are not allowed.'}
$sqlcmd=(Get-Command sqlcmd -ErrorAction Stop).Source
if($Apply){
    if($ConfirmDatabaseName -cne $DatabaseName){throw 'ConfirmDatabaseName must exactly match the database to compact.'}
    $sqlFile=Join-Path (Split-Path -Parent $PSScriptRoot) 'HawalaExchange.Infrastructure\Sql\Maintenance\CompactAuditPayloads.sql'
    $query="DECLARE @ExpectedDatabaseName sysname=N'$DatabaseName', @BatchSize int=50;`n"+(Get-Content -LiteralPath $sqlFile -Raw)
}else{
    $query="SET NOCOUNT ON; IF COL_LENGTH('dbo.AuditLogs','OldValueCompressed') IS NULL THROW 51000,'Apply the audit compression migration first; no data changed.',1; SELECT COUNT_BIG(*) AS AuditCount,SUM(CONVERT(bigint,COALESCE(DATALENGTH(OldValue),0)+COALESCE(DATALENGTH(NewValue),0)))/1048576.0 AS PlainMB,SUM(CONVERT(bigint,COALESCE(DATALENGTH(OldValueCompressed),0)+COALESCE(DATALENGTH(NewValueCompressed),0)))/1048576.0 AS CompressedMB FROM dbo.AuditLogs;"
}
& $sqlcmd -S $Server -d $DatabaseName -E -C -b -t 600 -Q $query
if($LASTEXITCODE -ne 0){throw 'Audit maintenance failed; completed batches remain valid and the operation can be retried.'}
