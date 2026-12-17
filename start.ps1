$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
    throw 'Docker не найден. Установи и запусти Docker Desktop.'
}
docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw 'Docker не запущен. Запусти Docker Desktop и повтори команду.'
}

$projectName = if ($env:STUDYGRAPH_COMPOSE_PROJECT) { $env:STUDYGRAPH_COMPOSE_PROJECT } else { 'studygraph' }
if ($projectName -notmatch '^[a-z0-9][a-z0-9_-]*$') { throw 'Некорректное имя проекта Docker.' }
$envPath = Join-Path $PSScriptRoot '.env'
$lines = [System.Collections.Generic.List[string]]::new()
if (Test-Path -LiteralPath $envPath) { $lines.AddRange([string[]](Get-Content -LiteralPath $envPath)) }

function New-LocalSecret {
    $bytes = New-Object byte[] 32
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}

function Set-MissingValue([string]$name, [string]$value, [string]$volume = '') {
    $indexes = @(for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match ('^\s*' + [regex]::Escape($name) + '\s*=')) { $i }
    })
    if ($indexes.Count -gt 1) { throw "Переменная $name указана в .env несколько раз." }
    if ($indexes.Count -eq 1 -and $lines[$indexes[0]] -match ('^\s*' + [regex]::Escape($name) + '\s*=\s*\S')) { return }
    if ($volume) {
        $existing = docker volume ls --quiet --filter "name=^${projectName}_${volume}$"
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось проверить существующие данные Docker.' }
        if ($existing) { throw "Для существующего хранилища $volume не задано значение $name в .env. Укажи прежнее значение, чтобы сохранить доступ к данным." }
    }
    $entry = "$name=$value"
    if ($indexes.Count -eq 1) { $lines[$indexes[0]] = $entry } else { $lines.Add($entry) }
}

Set-MissingValue 'POSTGRES_PASSWORD' (New-LocalSecret) 'postgres_data'
Set-MissingValue 'MONGODB_USER' 'studygraph' 'mongodb_data'
Set-MissingValue 'MONGODB_PASSWORD' (New-LocalSecret) 'mongodb_data'
Set-MissingValue 'RABBITMQ_USER' 'studygraph' 'rabbitmq_data'
Set-MissingValue 'RABBITMQ_PASSWORD' (New-LocalSecret) 'rabbitmq_data'
Set-MissingValue 'MINIO_ROOT_USER' 'studygraph' 'minio_data'
Set-MissingValue 'MINIO_ROOT_PASSWORD' (New-LocalSecret) 'minio_data'
Set-MissingValue 'JWT_KEY' (New-LocalSecret)
Set-MissingValue 'RABBITMQ_VHOST' 'studygraph'
Set-MissingValue 'FRONTEND_PORT' '5173'
Set-MissingValue 'OLLAMA_MODEL' 'qwen2.5:1.5b'
[System.IO.File]::WriteAllLines($envPath, $lines, [System.Text.UTF8Encoding]::new($false))

Write-Host 'Собираем и запускаем StudyGraph. При первом запуске загрузка может занять время.'
docker compose -p $projectName --profile ai build backend frontend
if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать StudyGraph. Проверь сообщения Docker выше.' }
docker compose -p $projectName --profile ai up -d
if ($LASTEXITCODE -ne 0) { throw 'Не удалось запустить StudyGraph. Проверь сообщения Docker выше.' }

$portLine = $lines | Where-Object { $_ -match '^\s*FRONTEND_PORT\s*=' } | Select-Object -First 1
$port = if ($env:FRONTEND_PORT) { $env:FRONTEND_PORT } else { ($portLine -split '=', 2)[1].Trim() }
if ($port -notmatch '^\d+$' -or [int]$port -lt 1 -or [int]$port -gt 65535) { throw 'В .env указан некорректный FRONTEND_PORT.' }
$url = "http://localhost:$port/"
$ready = $false
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    try {
        $health = Invoke-RestMethod -Uri "${url}api/health" -TimeoutSec 3
        if ($health.status -eq 'Healthy') { $ready = $true; break }
    } catch { Start-Sleep -Seconds 2 }
}
if (-not $ready) { throw 'Сервер StudyGraph не ответил. Проверь состояние контейнеров Docker.' }
Write-Host "StudyGraph запущен: $url"
if ($env:STUDYGRAPH_NO_BROWSER -ne '1') { Start-Process $url }
$modelLine = $lines | Where-Object { $_ -match '^\s*OLLAMA_MODEL\s*=' } | Select-Object -First 1
$model = if ($env:OLLAMA_MODEL) { $env:OLLAMA_MODEL } else { ($modelLine -split '=', 2)[1].Trim() }
& (Join-Path $PSScriptRoot 'start-model.ps1') -ProjectName $projectName -ModelName $model
