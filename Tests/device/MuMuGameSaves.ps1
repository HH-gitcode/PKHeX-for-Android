param(
    [Parameter(Mandatory)][string]$Samples,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('pokemon_red.sav','pokemon_crystal.sav','pokemon_emerald.sav','pokemon_platinum.sav','X-main','Shield-main')]
    [string[]]$Games = @('pokemon_red.sav','pokemon_crystal.sav','pokemon_emerald.sav','pokemon_platinum.sav','X-main','Shield-main'),
    [string]$Serial = '127.0.0.1:16384',
    [string]$Adb = 'C:/Program Files (x86)/Android/android-sdk/platform-tools/adb.exe'
)
$ErrorActionPreference = 'Stop'
if ($Serial -notmatch '^127\.0\.0\.1:\d+$') { throw '此测试只针对本机模拟器。' }
. (Join-Path $PSScriptRoot 'MuMuControls.ps1')
$root = 'PKHeX-Game-QA'
$download = '/sdcard/Download'
$exports = "$download/PKHeX"
[void][IO.Directory]::CreateDirectory($OutputDirectory)
& $Adb connect $Serial | Out-Null
foreach ($game in $games) {
    $name = if ($game.EndsWith('-main')) { 'main' } else { $game }
    $directory = "$download/$root/$game-input"
    Device shell mkdir -p $directory
    Device push (Join-Path $Samples $game) "$directory/$name" | Out-Null
    Device shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d "file://$directory/$name" | Out-Null
}
LaunchQA
$open = '打开存档'
foreach ($game in $games) {
    Tap $open
    Tap '显示根目录'
    Press (Nodes | Where-Object { $_.text -eq '下载' } | Select-Object -Last 1)
    Tap $root; Tap "$game-input"
    $name = if ($game.EndsWith('-main')) { 'main' } else { $game }
    Tap $name
    $title = FindControl '宝可梦 · *'
    if (!$title) { throw "未能打开 $game" }
    if ($game -eq 'pokemon_red.sav' -and $title.text -ne '宝可梦 · 红') { throw "红版识别有误：$($title.text)" }
    $before = @(& $Adb -s $Serial shell ls $exports 2>$null)
    Tap '导出存档副本'; Tap '保存到下载/PKHeX'
    $files = @()
    for ($i=0; $i -lt 10; $i++) {
        $files = @(Device shell ls $exports | Where-Object { $_ -notin $before -and $_ -notlike '.*' })
        if ($files.Count -eq 1) { break }
        Start-Sleep -Milliseconds 300
    }
    if ($files.Count -ne 1) { throw "未找到 $game 导出的文件" }
    Device pull "$exports/$($files[0])" (Join-Path $OutputDirectory $game) | Out-Null
    Write-Output "PASS $game — $($title.text)"
    $open = '打开其他存档'
}
