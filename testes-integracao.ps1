$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$jobs = @()
try {
    $zonas = @(
        @{ Id='sensor-sangue'; Ambiente='Área de coleta e armazenamento de sangue'; Categoria='sangue'; Porta=5101; Temperatura='5' },
        @{ Id='sensor-vacinas'; Ambiente='Armazenamento de vacinas'; Categoria='vacinas'; Porta=5102; Temperatura='2' },
        @{ Id='sensor-remedios'; Ambiente='Armazenamento de remédios'; Categoria='remédios'; Porta=5103; Temperatura='9' },
        @{ Id='sensor-insumos'; Ambiente='Armazenamento de insumos para criação'; Categoria='insumos'; Porta=5104; Temperatura='2' }
    )
    foreach ($zona in $zonas) {
        $jobs += Start-Job -ArgumentList $raiz,$zona -ScriptBlock {
            param($raiz,$zona)
            $env:SENSOR_ID=$zona.Id; $env:SENSOR_AMBIENTE=$zona.Ambiente; $env:SENSOR_CATEGORIA=$zona.Categoria; $env:SENSOR_TEMPERATURA=$zona.Temperatura
            dotnet run --no-build --project "$raiz\SensorSimulado\SensorSimulado.csproj" --urls "http://localhost:$($zona.Porta)"
        }
    }
    $jobs += Start-Job -ArgumentList $raiz -ScriptBlock {
        param($raiz)
        $env:Monitoramento__IntervaloSegundos='1'
        dotnet run --no-build --project "$raiz\ServidorCentral\ServidorCentral.csproj" --urls http://localhost:5200
    }
    $base = 'http://localhost:5200'
    $pronto = $false
    for ($i=0; $i -lt 40; $i++) {
        try { $sensores = @(Invoke-RestMethod "$base/api/sensores"); if ($sensores.Count -eq 4) { $pronto=$true; break } } catch { }
        Start-Sleep -Milliseconds 500
    }
    if (-not $pronto) { throw 'Quatro sensores não ficaram disponíveis.' }
    foreach ($zona in $zonas) {
        $leitura = Invoke-RestMethod "http://localhost:$($zona.Porta)/api/sensor"
        if ($leitura.sensor -ne $zona.Id) { throw "Sensor incorreto: $($zona.Id)" }
    }
    Invoke-RestMethod "$base/api/usuarios" -Method Post -ContentType 'application/json' -Body '{"usuario":"teste"}' | Out-Null
    try { Invoke-RestMethod "$base/api/sensores/sensor-vacinas/temperatura" -Method Put -ContentType 'application/json' -Body '{"usuario":"teste","temperatura":4,"localizacao":"teste","autorizado":false}' | Out-Null; throw 'Alteração sem autorização aceita.' } catch { if ($_.Exception.Message -eq 'Alteração sem autorização aceita.') { throw } }
    Invoke-RestMethod "$base/api/sensores/sensor-vacinas/temperatura" -Method Put -ContentType 'application/json' -Body '{"usuario":"teste","temperatura":4,"localizacao":"teste","autorizado":true}' | Out-Null
    Start-Sleep -Seconds 3
    $alertas = @(Invoke-RestMethod "$base/api/alertas")
    if (@($alertas | Where-Object { $_.sensor -eq 'sensor-vacinas' -and $_.tipo -eq 'limite' }).Count -ne 1) { throw 'Alerta de limite ausente ou repetido.' }
    $auditoria = @(Invoke-RestMethod "$base/api/auditoria")
    if ($auditoria.Count -ne 1 -or $auditoria[0].usuario -ne 'teste') { throw 'Auditoria incorreta.' }
    $relatorios = @(Invoke-RestMethod "$base/api/relatorios?periodoMinutos=15")
    $vacinas = $relatorios | Where-Object sensor -eq 'sensor-vacinas'
    if ($relatorios.Count -ne 4 -or $vacinas.minima -ne 2 -or $vacinas.maxima -ne 4 -or $vacinas.media -le 2 -or $vacinas.media -ge 4) { throw 'Relatório ou média incorretos.' }
    foreach ($valor in @(8,4,8,4)) {
        Invoke-RestMethod 'http://localhost:5102/api/sensor/temperatura' -Method Put -ContentType 'application/json' -Body "{`"temperatura`":$valor}" | Out-Null
        Start-Sleep -Milliseconds 1500
    }
    $alertas = @(Invoke-RestMethod "$base/api/alertas")
    if (@($alertas | Where-Object { $_.sensor -eq 'sensor-vacinas' -and $_.tipo -eq 'variação' }).Count -ne 1) { throw 'Alerta de variação ausente.' }
    Stop-Job $jobs[3]
    Start-Sleep -Seconds 3
    $insumos = @(Invoke-RestMethod "$base/api/sensores") | Where-Object sensor -eq 'sensor-insumos'
    if ($insumos.online) { throw 'Indisponibilidade não detectada.' }
    'PASSOU: quatro sensores, login, autorização, controle, auditoria, relatório, limite, variação e indisponibilidade.'
} finally {
    $jobs | Stop-Job -ErrorAction SilentlyContinue
    $jobs | Remove-Job -Force -ErrorAction SilentlyContinue
}
