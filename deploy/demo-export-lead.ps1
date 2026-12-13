# The demo server only (docs/demo.md, "Loading a lead"): packs a lead prepared on this PC for the demo server.
# Run it on the PC that holds the lead's local database and files, then copy the folder it makes to the server and run
# demo-load.sh there.
#
#   .\deploy\demo-export-lead.ps1 -Database bad_demo -FilesPath <...\App_Data\files> -PortalPath <...\App_Data\portal-content>
#
# The database is dumped from the local MySQL container (the development one by default) without a database name, so it
# loads into the demo's own database. The dump asks for the container's root password.
param(
    [Parameter(Mandatory)] [string] $Database,
    [Parameter(Mandatory)] [string] $FilesPath,
    [string] $PortalPath = "",
    [string] $Container = "id-indetails-mysql",
    [string] $Out = (Join-Path (Get-Location) "demo-lead")
)
$ErrorActionPreference = "Stop"

$incoming = Join-Path $Out "incoming"
if (Test-Path $incoming) { Remove-Item -Recurse -Force $incoming }
New-Item -ItemType Directory -Force (Join-Path $incoming "files"), (Join-Path $incoming "portal-content") | Out-Null

$password = Read-Host "MySQL root password of $Container" -AsSecureString
$plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($password))

Write-Host "Dumping $Database"
# inside the container, so no MySQL tools are needed on this PC; the password travels as an environment variable only
$dump = Join-Path $incoming "db.sql"
docker exec -e "MYSQL_PWD=$plain" $Container mysqldump -u root --single-transaction --routines --no-tablespaces `
    --default-character-set=utf8mb4 --result-file=/tmp/demo-lead.sql $Database
if ($LASTEXITCODE -ne 0) { throw "mysqldump failed" }
docker cp "${Container}:/tmp/demo-lead.sql" $dump
docker exec $Container rm -f /tmp/demo-lead.sql
$plain = $null

Write-Host "Copying the files"
robocopy $FilesPath (Join-Path $incoming "files") /E /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copying $FilesPath failed" }
if ($PortalPath) {
    robocopy $PortalPath (Join-Path $incoming "portal-content") /E /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying $PortalPath failed" }
}
if (-not (Test-Path (Join-Path $incoming "files\demo\presentation.json"))) {
    Write-Warning "No files\demo\presentation.json: the demo will have no presentation."
}

Write-Host ""
Write-Host "Ready in $incoming. Copy it to the demo server and load it there:"
Write-Host "  scp -r `"$incoming`" <user>@<demo server>:/opt/id-indetails/"
Write-Host "  ssh <user>@<demo server> 'cd /opt/id-indetails && ./demo-load.sh'"
exit 0
