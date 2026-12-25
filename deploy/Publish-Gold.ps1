# From the repository root, run without switches for a read-only check.
[CmdletBinding()]
param([switch]$Publish)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$python = Join-Path $root '.venv\Scripts\python.exe'
$file = Join-Path $root 'data\crossselliq_gold.duckdb'
$app = @('--name', 'crossselliq', '--resource-group', 'rg-crossselliq')
$share = @('--account-name', 'stcrossselliq1057', '--share-name', 'gold-data')

function Invoke-ProjectAzure {
    param([string[]]$Arguments)
    $result = & az @Arguments --only-show-errors
    if ($LASTEXITCODE -ne 0) { throw 'Azure CLI failed. Check your login, subscription and permissions.' }
    return $result
}

function Get-ProjectRevision {
    $query = "{image:properties.template.containers[0].image,path:properties.template.containers[0].env[?name=='Database__Path'].value,ready:properties.latestReadyRevisionName,latest:properties.latestRevisionName,host:properties.configuration.ingress.fqdn}"
    $revision = Invoke-ProjectAzure (@('containerapp', 'show') + $app + @('--query', $query, '-o', 'json')) | ConvertFrom-Json
    if ($revision.path.Count -ne 1) { throw 'Expected one configured database path.' }
    $revision.path = $revision.path[0]
    return $revision
}

function Test-ProjectApi {
    param([string]$Domain)
    if ($Domain -ne 'crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io') {
        throw 'Unexpected production hostname.'
    }
    $base = "https://$Domain"
    if ((Invoke-RestMethod "$base/health" -TimeoutSec 90) -ne 'Healthy') { throw 'Health check failed.' }
    $examples = Invoke-RestMethod "$base/api/example-customers" -TimeoutSec 60
    if (!$examples.Count) { throw 'The demo has no eligible customers.' }
    $results = Invoke-RestMethod "$base/api/model-evaluation" -TimeoutSec 60
    $rows = @($results | Where-Object {
        $_.chosen -and $_.split -eq 'test' -and
        (($_.level -eq 'category' -and $_.k -eq 5) -or ($_.level -eq 'product' -and $_.k -eq 12))
    })
    if ($rows.Count -ne 2) { throw 'Expected two selected test results.' }
    Write-Host "Healthy. Demo customers: $($examples.Count)"
    $rows | Select-Object level, model, customers, k, mapAtK | Format-Table
}

Push-Location -LiteralPath $root
try {
    $before = Get-ProjectRevision
    if ($before.ready -ne $before.latest -or $before.path -notmatch '^/data/crossselliq_gold(-[0-9a-f]+)?\.duckdb$') {
        throw 'Check the active revision and database path before proceeding.'
    }
    Write-Host "Ready revision: $($before.ready). Image: $($before.image)"
    Write-Host "Current Gold path: $($before.path)"
    Test-ProjectApi $before.host
    $quota = Invoke-ProjectAzure @('storage', 'share-rm', 'show', '-g', 'rg-crossselliq', '--storage-account',
                                  'stcrossselliq1057', '--name', 'gold-data', '--query', 'shareQuota', '-o', 'tsv')
    $files = Invoke-ProjectAzure (@('storage', 'file', 'list') + $share +
        @('--query', '[].{name:name,size:properties.contentLength}', '-o', 'json')) | ConvertFrom-Json
    if (!$files -or ($files | Where-Object { $null -eq $_.size })) { throw 'Check the share contents manually.' }
    $free = [long]$quota * 1GB - ($files | Measure-Object -Property size -Sum).Sum
    Write-Host "Share quota: $quota GiB. Free space estimate: $free bytes."
    if (!$Publish) {
        if (Test-Path -LiteralPath $file) {
            Write-Host "Local export size: $((Get-Item -LiteralPath $file).Length) bytes."
        }
        Write-Host 'Read-only check complete. No changes made.'
        return
    }

    & $python -B -c "import sys; sys.path.insert(0, 'ml'); import run_ml; sys.exit(0 if run_ml.up_to_date() else 1)"
    if ($LASTEXITCODE -ne 0) { throw 'Complete the local ML run first.' }
    & $python -B pipeline\export_gold.py
    if ($LASTEXITCODE -ne 0) { throw 'Gold export failed.' }
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $name = "crossselliq_gold-$($hash.Substring(0,16)).duckdb"
    if ($files.name -contains $name) { throw 'This filename is already present. No file was replaced.' }
    if ($free -lt (Get-Item -LiteralPath $file).Length) { throw 'Insufficient space for a second export. See docs/deployment.md.' }
    Invoke-ProjectAzure (@('storage', 'file', 'upload') + $share +
        @('--source', $file, '--path', $name, '--validate-content', '-o', 'none'))

    # Verify a full round trip before switching away from the previous database.
    $copy = Join-Path $root "data\verify-$([guid]::NewGuid().ToString('N')).duckdb"
    try {
        Invoke-ProjectAzure (@('storage', 'file', 'download') + $share +
            @('--path', $name, '--dest', $copy, '-o', 'none'))
        if ((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash -ne $hash) { throw 'Upload verification failed.' }
    } finally {
        if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy }
    }
    $current = Get-ProjectRevision
    if ($current.latest -ne $before.ready -or $current.ready -ne $before.ready) {
        throw 'The app changed during upload. Check the revision before switching.'
    }
    Write-Host "Rollback path: $($before.path)"
    Invoke-ProjectAzure (@('containerapp', 'update') + $app +
        @('--set-env-vars', "Database__Path=/data/$name", '-o', 'none'))
    for ($i = 0; $i -lt 30; $i++) {
        $after = Get-ProjectRevision
        if ($after.ready -ne $before.ready -and $after.ready -eq $after.latest -and $after.path -eq "/data/$name") {
            Test-ProjectApi $after.host
            Write-Host "Ready: $($after.ready). Gold path: $($after.path)"
            return
        }
        Start-Sleep -Seconds 5
    }
    throw 'The new revision is not confirmed. Check Azure before retrying.'
} finally {
    Pop-Location
}
