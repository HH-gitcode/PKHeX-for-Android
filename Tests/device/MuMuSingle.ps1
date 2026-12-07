param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Serial = '127.0.0.1:16384',
    [string]$Adb = 'C:/Program Files (x86)/Android/android-sdk/platform-tools/adb.exe'
)
$ErrorActionPreference = 'Stop'
if ($Serial -notmatch '^127\.0\.0\.1:\d+$') { throw '此测试只针对本机模拟器。' }
. (Join-Path $PSScriptRoot 'MuMuControls.ps1')
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$exportDir = '/sdcard/Download/PKHeX'
$importDir = '/sdcard/Download/PKHeX-Single-QA'
function OpenSingle([string]$file) {
    Tap '打开单只文件'; Tap '显示根目录'
    Press (Nodes | Where-Object { $_.text -eq '下载' } | Select-Object -Last 1)
    Tap 'PKHeX-Single-QA'; Tap $file
}
& $Adb connect $Serial | Out-Null
LaunchQA
Tap '创建宝可梦'; SearchId 20; Tap '白'; Tap 'ENG (English)'; Tap '从相遇模板创建'
SearchId 506; Tap '小约克'; SearchId 20; Tap '白'; Tap 'Wild Encounter (W) Grass · 1号道路 · Lv.2*'
if (!(FindControl '合法性 · 通过*')) { throw '独立创建的相遇个体未通过合法性检查' }
Tap '导出单只文件'; Tap '选择其他位置'
if (!(FindControl '保存')) { throw '未打开系统文件选择器' }
for ($step=0; $step -lt 8 -and (FindControl '保存'); $step++) {
    Device shell input keyevent 4
    Start-Sleep -Milliseconds 300
}
if (!(FindControl '合法性 · 通过*')) { throw '取消文件导出后没有返回当前草稿' }
$before = @(& $Adb -s $Serial shell ls $exportDir 2>$null)
Tap '导出单只文件'; Tap '保存到下载/PKHeX'
$entry = @()
for ($i=0; $i -lt 10; $i++) {
    $entry = @(Device shell ls $exportDir | Where-Object { $_ -notin $before -and $_ -like '*.pk5' })
    if ($entry.Count -eq 1) { break }
    Start-Sleep -Milliseconds 300
}
if ($entry.Count -ne 1) { throw '未找到独立相遇创建所导出的 PK5' }
$copy = Join-Path $OutputDirectory 'mumu-encounter.pk5'
Device pull "$exportDir/$($entry[0])" $copy
Device shell mkdir -p $importDir
Device push $copy "$importDir/Encounter.pk5" | Out-Null
$bad = Join-Path $OutputDirectory 'broken-fixture.pk5'
[IO.File]::WriteAllBytes($bad,[byte[]](1,2,3))
Device push $bad "$importDir/Broken.pk5" | Out-Null
foreach ($file in 'Encounter.pk5','Broken.pk5') {
    Device shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d "file://$importDir/$file" | Out-Null
}
Tap '返回'; Tap '放弃草稿'
OpenSingle 'Broken.pk5'
if (!(FindControl '*损坏*')) { throw '未提示单只文件损坏' }
Device shell input keyevent 4
OpenSingle 'Encounter.pk5'
if (!(FindControl '合法性 · 通过*')) { throw '重新打开相遇 PK5 后状态有误' }
Write-Output 'PASS 首页独立相遇创建、取消导出后保留草稿、成功导出、拒绝损坏文件、通过首页重开 PK5'
