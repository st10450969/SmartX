param(
    [string]$Mac = "AA:BB:CC:00:00:01",
    [string]$Base = "http://localhost:5279",
    [double]$Baseline = 100,
    [int]$Count = 40,
    [switch]$Spike
)

$ErrorActionPreference = "Stop"

for ($i = 1; $i -le $Count; $i++) {
    $value = $Baseline + (Get-Random -Minimum -3 -Maximum 4)
    if ($Spike -and $i -eq [math]::Floor($Count * 0.75)) { $value = $Baseline * 4 }

    $body = @{ mac = $Mac; value = $value; unit = "W" } | ConvertTo-Json
    $res = Invoke-RestMethod -Uri "$Base/api/stream/ingest" -Method Post -ContentType "application/json" -Body $body
    Write-Host "[$i/$Count] $Mac -> $value ($($res.lane) lane)"
    Start-Sleep -Milliseconds 400
}