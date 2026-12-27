param([Parameter(Mandatory)][ValidateSet('bootstrap','migrate','grant')][string]$Phase)
$ErrorActionPreference = 'Stop'
Import-Module SqlServer -MinimumVersion 22.0.0

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken -o tsv
if ($LASTEXITCODE -ne 0 -or !$token) { throw 'SQL token acquisition failed' }
Write-Host "::add-mask::$token"
$sql = @{
    ServerInstance = "tcp:$env:SQL_HOST,1433"
    Database = 'movies'
    AccessToken = $token
    Encrypt = 'Mandatory'
    ConnectionTimeout = 30
    QueryTimeout = 180
    AbortOnError = $true
    DisableCommands = $true
    DisableVariables = $true
}

# Only retry a read, never a possibly committed write.
$maxAttempts = if ($env:TARGET -eq 'demo' -and $Phase -eq 'bootstrap') { 21 } else { 5 }
for ($i = 1; ; $i++) {
    try {
        $state = Invoke-Sqlcmd @sql -Query 'SELECT USER_NAME() AS principal, is_read_committed_snapshot_on AS rcsi FROM sys.databases WHERE name = DB_NAME()'
        break
    } catch {
        if ($i -ge $maxAttempts) { throw }
        Start-Sleep -Seconds 15
    }
}
if (!$state.rcsi) { throw 'READ_COMMITTED_SNAPSHOT must be enabled' }
if ($Phase -eq 'migrate') {
    if ($state.principal -ne 'movies_migrator') { throw 'Unexpected migration identity' }
    Invoke-Sqlcmd @sql -InputFile 'release/migrations.sql'
    return
}

# Entra service principal SIDs use the client GUID in SQL byte order.
$runtime = [Convert]::ToHexString(([guid]$env:RUNTIME_ID).ToByteArray())
$migrator = [Convert]::ToHexString(([guid]$env:MIGRATION_CLIENT_ID).ToByteArray())
if ($runtime -eq $migrator) { throw 'Separate runtime and migration identities required' }
if ($Phase -eq 'bootstrap') {
    Invoke-Sqlcmd @sql -Query @"
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF DATABASE_PRINCIPAL_ID('movies_migrator') IS NULL
    CREATE USER [movies_migrator] WITH SID = 0x$migrator, TYPE = E;
IF DATABASE_PRINCIPAL_ID('movies_runtime') IS NULL
    CREATE USER [movies_runtime] WITH SID = 0x$runtime, TYPE = E;
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name='movies_runtime' AND sid=0x$runtime AND type='E')
    THROW 51000, 'Runtime identity mismatch', 1;
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name='movies_migrator' AND sid=0x$migrator AND type='E')
    THROW 51001, 'Migrator identity mismatch', 1;
ALTER USER [movies_migrator] WITH DEFAULT_SCHEMA = dbo;
GRANT CREATE TABLE TO [movies_migrator];
GRANT ALTER, REFERENCES, SELECT, INSERT ON SCHEMA::dbo TO [movies_migrator];
COMMIT;
"@
} else {
    Invoke-Sqlcmd @sql -Query @'
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Movies TO [movies_runtime];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CharacterCredits TO [movies_runtime];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MovieGenres TO [movies_runtime];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MovieDirectors TO [movies_runtime];
GRANT SELECT, INSERT ON dbo.People TO [movies_runtime];
GRANT SELECT, INSERT ON dbo.Genres TO [movies_runtime];
COMMIT;
'@
}
