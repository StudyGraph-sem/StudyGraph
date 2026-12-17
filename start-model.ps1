param(
    [Parameter(Mandatory = $true)][string]$ProjectName,
    [Parameter(Mandatory = $true)][string]$ModelName
)

$ErrorActionPreference = 'Stop'
if ($ModelName -notmatch '^[a-zA-Z0-9][a-zA-Z0-9._:/-]*$') { throw 'Некорректное имя модели.' }

$originalPreference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
docker compose -p $ProjectName --profile ai exec -T ollama ollama show $ModelName 2>$null | Out-Null
$installed = $LASTEXITCODE -eq 0
$ErrorActionPreference = $originalPreference
if ($installed) {
    Write-Host 'Модель помощника уже установлена.'
    return
}

if ($ModelName -ne 'qwen2.5:1.5b') {
    Write-Host "Загружаем модель $ModelName. Это может занять несколько минут."
    docker compose -p $ProjectName --profile ai exec -T ollama ollama pull $ModelName
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось загрузить модель. Проверь подключение к интернету и повтори запуск.' }
    return
}

Write-Host 'Загружаем модель учебного помощника. При первом запуске это может занять несколько минут.'
$registry = 'https://registry.ollama.ai/v2/library/qwen2.5'
$manifest = Invoke-RestMethod -Uri "$registry/manifests/1.5b" -TimeoutSec 60
$weights = @($manifest.layers | Where-Object { $_.mediaType -eq 'application/vnd.ollama.image.model' })
$templateLayer = @($manifest.layers | Where-Object { $_.mediaType -eq 'application/vnd.ollama.image.template' })
if ($weights.Count -ne 1 -or $templateLayer.Count -ne 1 -or
    $weights[0].digest -notmatch '^sha256:[a-f0-9]{64}$' -or
    $templateLayer[0].digest -notmatch '^sha256:[a-f0-9]{64}$') {
    throw 'Не удалось проверить состав модели.'
}
$tempRoot = if ($env:STUDYGRAPH_MODEL_TEMP) { $env:STUDYGRAPH_MODEL_TEMP } else { [IO.Path]::GetTempPath() }
$downloadId = [guid]::NewGuid().ToString('N')
$tempDirectory = Join-Path $tempRoot "studygraph-model-$downloadId"
$weightsPath = Join-Path $tempDirectory 'model.gguf'
$templatePath = Join-Path $tempDirectory 'template.txt'
$modelFile = Join-Path $tempDirectory 'Modelfile'
$containerWeights = "/tmp/studygraph-$downloadId.gguf"
$containerModelFile = "/tmp/studygraph-$downloadId.Modelfile"
$containers = @(docker compose -p $ProjectName --profile ai ps -q ollama)
if ($LASTEXITCODE -ne 0 -or $containers.Count -ne 1) { throw 'Контейнер Ollama не запущен.' }
$container = $containers[0]
[IO.Directory]::CreateDirectory($tempDirectory) | Out-Null

try {
    Invoke-WebRequest -UseBasicParsing -Uri "$registry/blobs/$($templateLayer[0].digest)" -OutFile $templatePath -TimeoutSec 60
    $templateHash = (Get-FileHash -LiteralPath $templatePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ("sha256:$templateHash" -ne $templateLayer[0].digest) { throw 'Шаблон модели не прошёл проверку целостности.' }
    $template = [IO.File]::ReadAllText($templatePath, [Text.Encoding]::UTF8)
    $downloaded = $false
    for ($attempt = 1; $attempt -le 8; $attempt++) {
        $ErrorActionPreference = 'Continue'
        & curl.exe --location --fail --continue-at - --retry 2 --retry-all-errors --connect-timeout 20 --max-time 180 --silent --show-error --output $weightsPath "$registry/blobs/$($weights[0].digest)"
        $downloadExit = $LASTEXITCODE
        $ErrorActionPreference = $originalPreference
        if ($downloadExit -eq 0 -and (Test-Path -LiteralPath $weightsPath) -and (Get-Item -LiteralPath $weightsPath).Length -eq [long]$weights[0].size) { $downloaded = $true; break }
        Write-Host "Загрузка прервалась, продолжаем с сохранённого места ($attempt из 8)."
    }
    if (-not $downloaded) { throw 'Не удалось полностью загрузить модель. Проверь подключение и повтори запуск.' }
    $actualHash = (Get-FileHash -LiteralPath $weightsPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ("sha256:$actualHash" -ne $weights[0].digest) { throw 'Файл модели не прошёл проверку целостности.' }
    $content = "FROM $containerWeights`n" + 'TEMPLATE """' + $template + '"""' + "`nPARAMETER stop <|im_start|>`nPARAMETER stop <|im_end|>`n"
    [IO.File]::WriteAllText($modelFile, $content, [Text.UTF8Encoding]::new($false))
    docker cp $weightsPath "${container}:$containerWeights"
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось передать модель в Ollama.' }
    docker cp $modelFile "${container}:$containerModelFile"
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось передать настройки модели в Ollama.' }
    docker compose -p $ProjectName --profile ai exec -T ollama ollama create $ModelName -f $containerModelFile
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось установить модель в Ollama.' }
    Write-Host 'Учебный помощник готов к работе.'
}
finally {
    $ErrorActionPreference = 'Continue'
    docker compose -p $ProjectName --profile ai exec -T ollama rm -f $containerWeights $containerModelFile 2>$null | Out-Null
    if (Test-Path -LiteralPath $weightsPath) { Remove-Item -LiteralPath $weightsPath -Force }
    if (Test-Path -LiteralPath $templatePath) { Remove-Item -LiteralPath $templatePath -Force }
    if (Test-Path -LiteralPath $modelFile) { Remove-Item -LiteralPath $modelFile -Force }
    if (Test-Path -LiteralPath $tempDirectory) { Remove-Item -LiteralPath $tempDirectory -Force }
    $ErrorActionPreference = $originalPreference
}
